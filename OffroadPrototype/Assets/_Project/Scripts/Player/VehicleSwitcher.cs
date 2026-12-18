using System;
using System.Collections.Generic;
using Offroad.Terrain;
using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.Player
{
    /// <summary>
    /// Who you are right now: the driver of one vehicle, or a person on foot.
    /// E (or B on a controller) gets out, or gets into the nearest vehicle you're standing next to.
    /// Vehicles you leave stay where they are with the brakes on.
    /// Sets itself up when a scene with a truck starts, and adds a second truck to switch to.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class VehicleSwitcher : MonoBehaviour
    {
        public static VehicleSwitcher Instance { get; private set; }
        /// <summary>Tests turn this off to keep a scene exactly as built.</summary>
        public static bool AutoSetup = true;

        [Tooltip("How close (metres from the vehicle's body) you must stand to get in.")]
        public float reach = 1.8f;

        public OnFootPlayer player;
        public ChaseCamera chaseCamera;

        /// <summary>The vehicle you're driving, or null when on foot.</summary>
        public PickupTruck Current { get; private set; }
        /// <summary>The vehicle you'd get into if you pressed E now (on foot only).</summary>
        public PickupTruck InReach { get; private set; }
        public bool OnFoot => Current == null;
        public event Action<PickupTruck> CurrentChanged;
        /// <summary>The vehicle you just climbed out of.</summary>
        public event Action<PickupTruck> LeftVehicle;

        // Co-op hooks (set by CoopSession). With nobody else around these stay empty and nothing changes.
        /// <summary>Asked before you get in: true = get in now; false = wait (co-op asks the host first and puts you in when it says yes).</summary>
        public static Func<PickupTruck, bool> AskToDrive;
        /// <summary>True for a vehicle someone else is driving: you can't get in.</summary>
        public static Func<PickupTruck, bool> DrivenByOther;
        /// <summary>Joining a game: start on foot and let co-op hand you a truck.</summary>
        public static bool StartOnFoot;
        /// <summary>
        /// The game loop start (-onfoot): no starter truck, you start on foot in town, and the only vehicles you
        /// can drive are ones you built yourself on the garage stand. The sandbox keeps its micro truck.
        /// </summary>
        public static bool ScratchStart;
        /// <summary>Where you start on foot in the game loop: in town, near the first scrap pile.</summary>
        public static readonly Vector3 ScratchSpot = new Vector3(640f, 0f, 472f);

        /// <summary>In the game loop, only what you built can be driven.</summary>
        public static bool MayDrive(PickupTruck v) => !ScratchStart || (v != null && v.name.StartsWith("Stand "));

        /// <summary>Adds a vehicle made after the start (co-op adds trucks for more players).</summary>
        public void Register(PickupTruck v) { if (!vehicles.Contains(v)) { vehicles.Add(v); v.hasDriver = false; } }

        readonly List<PickupTruck> vehicles = new List<PickupTruck>();
        public IReadOnlyList<PickupTruck> Vehicles => vehicles;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            Offroad.Garage.GarageBuilder.EnsureExists();
            Offroad.Salvage.SalvageHands.EnsureExists();
            vehicles.AddRange(FindObjectsByType<PickupTruck>());
            foreach (var v in vehicles) v.hasDriver = false;
            // Start in the truck the scene's camera was following, or the first one.
            PickupTruck first = chaseCamera != null && chaseCamera.target != null ? chaseCamera.target.GetComponent<PickupTruck>() : null;
            var starter = vehicles.Find(Offroad.Vehicle.Parts.StarterTrucks.IsStarter);
            if (starter != null) first = starter;
            if (first == null && vehicles.Count > 0) first = vehicles[0];
            if (ScratchStart)
            {
                Offroad.Garage.PartsBin.Restore(new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<float>>());   // nothing in the bin yet
                Offroad.Garage.MaterialStock.Reset();
            }
            if (ScratchStart)
            {
                Vector3 at = ScratchSpot;
                at.y = Offroad.Terrain.DeformableTerrain.At(at) != null ? Offroad.Terrain.DeformableTerrain.HeightAt(at) + 0.1f : (first != null ? first.transform.position.y : 1f);
                player.Teleport(at, 230f);
                GetOut();
                Offroad.UI.Notice.Show("No truck yet. Strip the scrap piles, carry the parts to the garage, build something on the stand (B inside).");
            }
            else if (StartOnFoot && first != null)
            {
                player.Teleport(ExitPoint(first), first.transform.eulerAngles.y);
                GetOut();
            }
            else if (first != null) EnterVehicle(first);
            else GetOut();
        }

        void Update()
        {
            var input = InputReader.Instance;
            InReach = OnFoot ? NearestInReach() : null;
            if (input == null || Busy) return;
            HitchHint = OnFoot ? null : MakeHitchHint(Current, input);
            if (input.HitchPressed)
            {
                if (!OnFoot) ToggleHitch(Current);
                else if (InReach != null && InReach.isTrailer) Offroad.UI.Notice.Show($"Get in a truck and back its tow hook up to the {InReach.displayName} tongue, then press X");
            }
            if (!input.InteractPressed) return;
            if (OnFoot && OnFootInteract != null && OnFootInteract()) return;   // salvage: pick up / put down
            if (!OnFoot) GetOut();
            else if (InReach != null && InReach.isTrailer)
            {
                var anchor = InReach.GetComponent<EarthAnchor>();
                Offroad.UI.Notice.Show(anchor != null ? anchor.Toggle() : $"{InReach.displayName}: back a truck up to its tongue and press X to tow it");
            }
            else if (InReach != null && !MayDrive(InReach)) Offroad.UI.Notice.Show($"The {InReach.displayName} isn't yours: build your own on the stand in the garage");
            else if (InReach != null && (AskToDrive == null || AskToDrive(InReach))) EnterVehicle(InReach);
        }

        /// <summary>Asked first when E is pressed on foot (carrying parts); true means it used the press.</summary>
        public static Func<bool> OnFootInteract;

        /// <summary>Something else has the controls (the garage build mode): E and X do nothing.</summary>
        public static bool Busy;

        /// <summary>A line for the screen while driving near a trailer: how far its tongue is, or that X will hitch it.</summary>
        public static string HitchHint { get; private set; }

        static string MakeHitchHint(PickupTruck truck, InputReader input)
        {
            if (truck == null || truck.isTrailer) return null;
            string x = input.Btn("X", "D-pad right", "Hat right");
            var towing = TrailerHitch.TowedByTruck(truck);
            if (towing != null) return $"Towing {towing.Trailer.displayName}.   {x}  drop it";
            var near = TrailerHitch.NearestFree(truck, 10f, out float d);
            if (near == null) return null;
            if (d <= TrailerHitch.Reach) return $"{near.Trailer.displayName} is in reach.   {x}  hitch it up";
            return $"{near.Trailer.displayName}: tongue {d:0.0} m from your tow hook. Reverse up to it (within {TrailerHitch.Reach:0.#} m)";
        }

        /// <summary>X while driving: hitch the trailer behind you, or drop the one you're towing.</summary>
        public static void ToggleHitch(PickupTruck truck)
        {
            if (truck == null || truck.isTrailer) return;
            var towing = TrailerHitch.TowedByTruck(truck);
            if (towing != null) { towing.Detach(); Offroad.UI.Notice.Show($"Dropped {towing.Trailer.displayName}"); return; }
            var near = TrailerHitch.NearestFree(truck);
            if (near == null) { Offroad.UI.Notice.Show($"No trailer tongue near your tow hook: reverse up to one (within {TrailerHitch.Reach:0.#} m)"); return; }
            if (DrivenByOther != null && DrivenByOther(near.Trailer)) { Offroad.UI.Notice.Show("Someone else has that trailer"); return; }
            var anchor = near.GetComponent<EarthAnchor>();
            if (anchor != null && anchor.Planted) { Offroad.UI.Notice.Show("Its anchor is planted: pull it up first (E on foot)"); return; }
            near.Attach(truck);
            Offroad.UI.Notice.Show($"Hitched {near.Trailer.displayName}. X to drop it.");
        }

        public void EnterVehicle(PickupTruck v)
        {
            if (Current != null) Current.hasDriver = false;
            Current = v;
            v.hasDriver = true;
            player.gameObject.SetActive(false);
            if (chaseCamera != null) chaseCamera.Follow(v.transform, onFoot: false);
            CurrentChanged?.Invoke(v);
        }

        public void GetOut()
        {
            PickupTruck v = Current;
            if (v != null)
            {
                v.hasDriver = false;
                player.Teleport(ExitPoint(v), v.transform.eulerAngles.y);
            }
            Current = null;
            player.gameObject.SetActive(true);
            if (chaseCamera != null) chaseCamera.Follow(player.transform, onFoot: true);
            CurrentChanged?.Invoke(null);
            if (v != null) LeftVehicle?.Invoke(v);
        }

        /// <summary>Beside the driver's door if there's room, else the other side, else on the roof.</summary>
        Vector3 ExitPoint(PickupTruck v)
        {
            Transform t = v.transform;
            Vector3 up = Vector3.up;
            foreach (Vector3 side in new[] { -t.right, t.right, -t.forward })
            {
                float sideDist = side == -t.forward ? 3.8f : 1.7f;
                Vector3 p = t.position + side * sideDist + t.forward * (side == -t.forward ? 0f : 0.4f);
                float ground = DeformableTerrain.HeightAt(p, t.position.y);
                p.y = Mathf.Max(ground, t.position.y - 1f) + 0.05f;
                bool blocked = Physics.CheckCapsule(p + up * 0.4f, p + up * 1.5f, 0.35f, ~0, QueryTriggerInteraction.Ignore);
                if (!blocked) return p;
            }
            return t.position + up * 2.5f;
        }

        static readonly List<Collider> reachColliders = new List<Collider>();

        PickupTruck NearestInReach()
        {
            if (player == null) return null;
            Vector3 p = player.transform.position + Vector3.up * 0.9f;
            PickupTruck best = null;
            float bestDist = reach;
            foreach (var v in vehicles)
            {
                if (v == null || (DrivenByOther != null && DrivenByOther(v))) continue;
                v.GetComponentsInChildren(reachColliders);
                foreach (var c in reachColliders)
                {
                    if (c.isTrigger || c is TerrainCollider) continue;
                    float d = Vector3.Distance(c.ClosestPoint(p), p);
                    if (d < bestDist) { bestDist = d; best = v; }
                }
            }
            return best;
        }

        // ------------------------------------------------------------------ set-up for any scene with a truck

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => AutoInstall();

        static void AutoInstall()
        {
            if (!AutoSetup || FindAnyObjectByType<VehicleSwitcher>() != null) return;
            var trucks = FindObjectsByType<PickupTruck>();
            if (trucks.Length == 0) return;
            PickupTruck main = trucks[0];

            // A second truck beside the first: green, on 37" mud tyres, aired down. Swap to it with E.
            if (trucks.Length == 1)
            {
                Transform t = main.transform;
                Vector3 pos = t.position - t.right * 7f;
                if (DeformableTerrain.At(pos) != null) pos.y = DeformableTerrain.HeightAt(pos) + 0.6f;
                var second = Instantiate(main, pos, t.rotation);
                second.name = "Pickup (mud build)";
                second.displayName = "Mud build";
                second.tyreSize = 4;   // 37 x 12.5
                second.tyreTread = 4;  // mud-terrain
                second.tyrePressureKPa = 18f * 6.895f;
                second.rearLocker = true;
                second.ApplyTyres();
                Repaint(second.gameObject, "TruckPaint", new Color(0.12f, 0.3f, 0.14f));
            }

            // Players start in an old micro truck; the pickups stay on the map.
            if (!ScratchStart) Offroad.Vehicle.Parts.StarterTrucks.Ensure(0);
            Offroad.Vehicle.Parts.StarterTrucks.EnsureTrailers();
            Offroad.Salvage.Wreck.EnsureAll();

            Material skin = CopyOf(main.gameObject, "TruckPaint", new Color(0.85f, 0.66f, 0.52f));
            Material clothes = CopyOf(main.gameObject, "TruckPaint", new Color(0.9f, 0.45f, 0.08f));
            var player = OnFootPlayer.Create(skin, clothes);
            player.gameObject.SetActive(false);
            // The game loop starts with nothing on the road: the map's trucks and trailers go (after the wrecks were copied
            // from the pickup). The only vehicles are the ones you build on the garage stand.
            if (ScratchStart)
                foreach (var t in FindObjectsByType<PickupTruck>())
                    if (!t.name.StartsWith("Stand ")) { t.gameObject.SetActive(false); Destroy(t.gameObject); }

            var go = new GameObject("VehicleSwitcher");
            var sw = go.AddComponent<VehicleSwitcher>();
            sw.player = player;
            sw.chaseCamera = FindAnyObjectByType<ChaseCamera>();
        }

        public static void Repaint(GameObject root, string materialName, Color color)
        {
            Material copy = null;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].name.StartsWith(materialName)) continue;
                    if (copy == null) { copy = new Material(mats[i]); SetColor(copy, color); }
                    mats[i] = copy;
                }
                r.sharedMaterials = mats;
            }
        }

        static Material CopyOf(GameObject root, string materialName, Color color)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>())
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.name.StartsWith(materialName))
                    {
                        var copy = new Material(m);
                        SetColor(copy, color);
                        return copy;
                    }
            return null;
        }

        static void SetColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }
    }
}
