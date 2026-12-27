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
        public bool OnFoot => Current == null && Riding == null;
        /// <summary>The vehicle you ride in as a passenger (someone else drives it), or null.</summary>
        public PickupTruck Riding { get; private set; }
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
        /// <summary>Where you start on foot in the game loop: on the road, looking at the gate of the yard you just bought.</summary>
        public static Vector3 ScratchSpot => Offroad.World.SandboxYard.Arrive;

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
            Busy = false;   // a new map starts with no screen open, however the last one was left
            Offroad.Garage.GarageBuilder.EnsureExists();
            Offroad.Salvage.SalvageHands.EnsureExists();
            Offroad.Tools.Hotbar.EnsureExists();
            Offroad.Tools.ToolPickup.EnsureAll();
            Offroad.Crafting.Workbench.EnsureExists();
            Offroad.Yard.YardJobs.EnsureExists();
            Offroad.UI.FirstSteps.EnsureExists();
            Offroad.UI.MaterialHud.EnsureExists();
            Offroad.Building.LiveBuild.EnsureExists();
            Offroad.Town.TownFolk.EnsureExists();
            FuelSystem.Needed = ScratchStart;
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
                Offroad.Garage.Wallet.Reset();
                Offroad.Garage.WeldRods.Reset();
                Offroad.Salvage.SalvageHands.Drained.Clear();
                Offroad.Crafting.Crafted.PutFirstCan();
            }
            if (ScratchStart)
            {
                Vector3 at = ScratchSpot;
                at.y = Offroad.Terrain.DeformableTerrain.At(at) != null ? Offroad.Terrain.DeformableTerrain.HeightAt(at) + 0.1f : (first != null ? first.transform.position.y : 1f);
                player.Teleport(at, 0f);
                GetOut();
                if (chaseCamera != null) chaseCamera.Face(0f, 12f);   // looking in through the gate
                Offroad.UI.Notice.Show("So this is the yard you bought. It looked better in the photo. See what's in the garage");
            }
            else if (StartOnFoot && first != null)
            {
                player.Teleport(ExitPoint(first), first.transform.eulerAngles.y);
                GetOut();
            }
            else if (first != null) EnterVehicle(first);
            else GetOut();
            Offroad.Saving.SaveGame.EnsureExists();
        }

        void Update()
        {
            UpdateGhosted();
            if (ScratchStart && Time.time > standCheck) { standCheck = Time.time + 2f; NextStand(); }
            var input = InputReader.Instance;
            InReach = OnFoot ? NearestInReach() : null;
            if (input == null || Busy) return;
            HitchHint = OnFoot ? null : MakeHitchHint(Current, input);
            if (input.HitchPressed)
            {
                if (!OnFoot) ToggleHitch(Current);
                else if (InReach != null && InReach.isTrailer) Offroad.UI.Notice.Show($"Get in a truck and back its tow hook up to the {InReach.displayName} tongue, then press X");
                else if (InReach != null && InReach.Skids && InReach.TryGetComponent(out EarthAnchor spike)) Offroad.UI.Notice.Show(spike.Toggle() + (spike.Planted ? "" : ": hook a truck's winch to it to drag it"));
            }
            if (!input.InteractPressed) return;
            if (OnFoot && OnFootInteract != null && OnFootInteract()) return;   // salvage: pick up / put down
            if (!OnFoot) GetOut();
            else if (InReach != null && InReach.isTrailer)
            {
                var anchor = InReach.GetComponent<EarthAnchor>();
                Offroad.UI.Notice.Show(anchor != null ? anchor.Toggle() : $"{InReach.displayName}: back a truck up to its tongue and press X to tow it");
            }
            else if (CanRide(InReach)) Ride(InReach);
            else if (InReach != null && !MayDrive(InReach)) Offroad.UI.Notice.Show($"The {InReach.displayName} isn't yours: build your own on the stand in the garage");
            else if (InReach != null && InReach.Locked) Offroad.UI.Notice.Show("It's still on the stand: it needs its own axles with a wheel on each end before it goes anywhere");
            else if (InReach != null && (AskToDrive == null || AskToDrive(InReach))) EnterVehicle(InReach);
        }

        float standCheck = 4f;
        public const int MostBuilds = 6;

        /// <summary>Once what you built has driven out of the garage, there's an empty stand for the next one.</summary>
        void NextStand()
        {
            // With a second bay there are two places for one.
            if (StandAt(Offroad.Vehicle.Parts.StarterTrucks.StandSpot, first: true)) return;
            if (Offroad.Yard.YardJobs.Has(Offroad.Yard.YardJobs.Job.SecondBay)) StandAt(Offroad.World.SandboxYard.SecondStand, first: false);
        }

        /// <summary>Put an empty stand here if nothing you built is in the way. The first spot waits until you have built something.</summary>
        bool StandAt(Vector3 spot, bool first)
        {
            int builds = 0;
            foreach (var v in vehicles)
            {
                if (!Offroad.Garage.GarageBuilder.IsStand(v)) continue;
                builds++;
                Vector3 gap = v.transform.position - spot;
                if (new Vector2(gap.x, gap.z).magnitude < (first ? 7f : 4f)) return false;
            }
            if (builds == 0 || builds >= MostBuilds) return false;
            for (int n = 2; n <= MostBuilds; n++)
            {
                string name = "Stand " + n;
                if (vehicles.Exists(v => v != null && v.name == name)) continue;
                var s = Offroad.Vehicle.Parts.StarterTrucks.MakeStand(name, spot);
                if (s != null) Register(s);
                return s != null;
            }
            return false;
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
            Riding = null;
            if (v != null && v.Skids) Offroad.UI.Notice.Show("A machine: it works where it sits. R hooks its winch; to move it, pull its anchor up (X on foot) and drag it with a truck's winch");
            else if (v != null && Offroad.Garage.GarageBuilder.IsDrawn(v) && v.TryGetComponent(out Offroad.Vehicle.Parts.VehicleAssembly vasm) && vasm.Peek != null && Offroad.Vehicle.Parts.VehicleFactory.RunsOnDolly(vasm.Peek))
            {
                var stuck = Offroad.Building.BuildGuide.Next(vasm.Peek);
                Offroad.UI.Notice.Show(stuck != null ? "It won't drive yet. " + stuck.how : "It won't drive yet: it needs its own axles with a wheel on each end");
            }
            else if (v != null && !v.isTrailer && v.TryGetComponent(out Offroad.Vehicle.Parts.VehicleAssembly asm2) && asm2.Peek != null && !asm2.Peek.parts.Exists(p => Offroad.Vehicle.Parts.PartCatalog.Get(p.part)?.kind == Offroad.Vehicle.Parts.PartKind.Engine))
                Offroad.UI.Notice.Show("No engine: it'll only roll. Bolt an engine on to drive it");
            Current = v;
            v.hasDriver = true;
            player.gameObject.SetActive(false);
            if (chaseCamera != null) chaseCamera.Follow(v.transform, onFoot: false);
            CurrentChanged?.Invoke(v);
        }

        // ------------------------------------------------------------------ riding along

        /// <summary>How many people it seats: its seats (a bench takes two), or two in a factory cab.</summary>
        public static int Seats(PickupTruck v)
        {
            if (v == null || v.isTrailer) return 0;
            if (!v.TryGetComponent(out Offroad.Vehicle.Parts.VehicleAssembly asm) || asm.Peek == null) return 2;
            int n = 0;
            foreach (var p in asm.Peek.parts)
                if (Offroad.Vehicle.Parts.PartCatalog.Get(p.part)?.kind == Offroad.Vehicle.Parts.PartKind.Seat) n += p.part == Offroad.Vehicle.Parts.PartIds.BenchSeat ? 2 : 1;
            return n;
        }

        /// <summary>A friend is driving it and there's a spare seat: E gets you in beside them.</summary>
        public static bool CanRide(PickupTruck v) => v != null && DrivenByOther != null && DrivenByOther(v) && Seats(v) >= 2;

        /// <summary>Climb in as a passenger: you go where it goes, and E gets you out again.</summary>
        public void Ride(PickupTruck v)
        {
            if (v == null) return;
            Riding = v;
            player.gameObject.SetActive(false);
            if (chaseCamera != null) chaseCamera.Follow(v.transform, onFoot: false);
            Offroad.UI.Notice.Show($"Riding along in the {v.displayName}. E to get out");
        }

        void LateUpdate()
        {
            if (Riding == null) return;
            if (!Riding.gameObject.activeInHierarchy) { GetOut(); return; }
            player.transform.position = Riding.transform.position;   // (hidden: so saves and the map know where you are)
        }

        public void GetOut()
        {
            PickupTruck v = Current ?? Riding;
            bool rode = Current == null && Riding != null;
            Riding = null;
            if (v != null)
            {
                if (!rode) v.hasDriver = false;
                player.Teleport(ExitPoint(v), v.transform.eulerAngles.y);
            }
            Current = null;
            player.gameObject.SetActive(true);
            if (v != null) IgnoreUntilClear(v);
            if (chaseCamera != null) chaseCamera.Follow(player.transform, onFoot: true);
            if (rode) return;
            CurrentChanged?.Invoke(null);
            if (v != null) LeftVehicle?.Invoke(v);
        }

        // The player's body is a solid capsule that can't be pushed. If it ends up touching a light home-made buggy
        // the physics shoves the buggy out of the way, hard. So the two pass through each other until you've stepped clear.
        PickupTruck ghostedFrom;
        readonly List<Collider> ghosted = new List<Collider>();
        float ghostSince;

        void IgnoreUntilClear(PickupTruck v)
        {
            RestoreGhosted();
            var me = player.GetComponent<Collider>();
            if (me == null) return;
            v.GetComponentsInChildren(ghosted);
            ghosted.RemoveAll(c => c == null || c.isTrigger || c is TerrainCollider);
            foreach (var c in ghosted) Physics.IgnoreCollision(me, c, true);
            ghostedFrom = v;
            ghostSince = Time.time;
        }

        void RestoreGhosted()
        {
            var me = player != null ? player.GetComponent<Collider>() : null;
            if (me != null) foreach (var c in ghosted) if (c != null) Physics.IgnoreCollision(me, c, false);
            ghosted.Clear();
            ghostedFrom = null;
        }

        /// <summary>Called every frame: once you're clear of the vehicle you got out of (or back in), it's solid again.</summary>
        void UpdateGhosted()
        {
            if (ghostedFrom == null) return;
            if (Current != null || !player.gameObject.activeInHierarchy) { RestoreGhosted(); return; }
            if (Time.time - ghostSince < 0.5f) return;
            Bounds b = VehicleBounds(ghostedFrom);
            b.Expand(0.2f);
            var me = player.GetComponent<Collider>();
            if (me == null || !b.Intersects(me.bounds)) RestoreGhosted();
        }

        static readonly List<Collider> boundsColliders = new List<Collider>();

        /// <summary>The space the vehicle takes up in the world (solid parts only).</summary>
        public static Bounds VehicleBounds(PickupTruck v)
        {
            v.GetComponentsInChildren(boundsColliders);
            Bounds b = new Bounds(v.transform.position, Vector3.one * 0.5f); bool any = false;
            foreach (var c in boundsColliders)
            {
                if (c == null || c.isTrigger || c is TerrainCollider || !c.enabled) continue;
                if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
            }
            foreach (var w in v.GetComponentsInChildren<RaycastWheel>())
                b.Encapsulate(new Bounds(w.transform.position, Vector3.one * (w.radius * 2f + 0.1f)));
            return b;
        }

        /// <summary>
        /// Somewhere to stand that's clear of the vehicle, however big or odd a shape it is: beside the driver's side
        /// if there's room, else the other side, behind, in front, then further out. Never inside or on top of it.
        /// </summary>
        Vector3 ExitPoint(PickupTruck v)
        {
            Transform t = v.transform;
            Vector3 up = Vector3.up;
            Bounds b = VehicleBounds(v);
            Vector3 c = b.center;
            Vector3 right = Vector3.ProjectOnPlane(t.right, up).normalized, fwd = Vector3.ProjectOnPlane(t.forward, up).normalized;
            if (right.sqrMagnitude < 0.5f) { right = Vector3.right; fwd = Vector3.forward; }
            // How far the vehicle reaches in each direction from its centre, then a step beyond.
            float reachSide = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(right.x), Mathf.Abs(right.y), Mathf.Abs(right.z))));
            float reachLong = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(fwd.x), Mathf.Abs(fwd.y), Mathf.Abs(fwd.z))));
            const float Clear = 0.6f;
            var tries = new (Vector3 dir, float dist)[] { (-right, reachSide), (right, reachSide), (-fwd, reachLong), (fwd, reachLong) };
            for (int ring = 0; ring < 4; ring++)
                foreach (var (dir, dist) in tries)
                {
                    Vector3 p = c + dir * (dist + Clear + ring * 1.2f);
                    float ground = DeformableTerrain.HeightAt(p, b.min.y);
                    p.y = Mathf.Max(ground, b.min.y - 1f) + 0.05f;
                    if (FootRoom(p, v)) return p;
                }
            // Hemmed in on all sides: stand behind it anyway (you pass through it until you're clear).
            Vector3 q = c - fwd * (reachLong + Clear);
            q.y = DeformableTerrain.HeightAt(q, b.min.y) + 0.05f;
            return q;
        }

        static readonly Collider[] roomHits = new Collider[16];

        /// <summary>Room for a person at p: nothing solid there, the vehicle itself included.</summary>
        static bool FootRoom(Vector3 p, PickupTruck v)
        {
            int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * 0.45f, p + Vector3.up * 1.5f, 0.4f, roomHits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!(roomHits[i] is TerrainCollider)) return false;
            return true;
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
                if (v == null || (DrivenByOther != null && DrivenByOther(v) && !CanRide(v))) continue;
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

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            FuelSystem.Needed = ScratchStart;   // a new map starts by its own rules, whatever the last one used
            AutoInstall();
        }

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
            // A worn paint carries its old colour in its picture: put the plain grime back under the new colour.
            if (m.name.Contains("(wear") && m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", Offroad.Vehicle.Parts.Looks.LookTextures.Grime);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }
    }
}
