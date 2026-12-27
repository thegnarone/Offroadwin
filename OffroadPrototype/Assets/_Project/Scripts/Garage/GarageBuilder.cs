using System;
using System.Collections.Generic;
using Offroad.Player;
using Offroad.Terrain;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// Garage build mode (first rough pass). Drive into the town garage's open bay and press B: the
    /// vehicle goes up on the lift and the camera swings round it. Drag parts from the bin onto the
    /// glowing spots, right-click a spot to take its part off, and Test drive the result; B while
    /// testing puts it back on the lift. Trailers parked by the garage can go up on the lift too.
    ///
    /// Every change rebuilds the vehicle in place from its blueprint (same object, same name), and
    /// <see cref="Rebuilt"/> lets co-op send the new blueprint to the other players.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class GarageBuilder : MonoBehaviour
    {
        public static GarageBuilder Instance { get; private set; }
        public static bool Open => Instance != null && Instance.open;
        /// <summary>A vehicle was rebuilt here from a changed blueprint (co-op tells the others).</summary>
        public static event Action<PickupTruck> Rebuilt;
        /// <summary>Something outside the garage changed what a vehicle is made of (a beam snapped): co-op tells the others.</summary>
        public static void TellChanged(PickupTruck t) => Rebuilt?.Invoke(t);

        const float LiftHeight = 1.15f;
        static Vector3 BayOut => SandboxTown.Home(658f, 0f, 520f);       // on the floor, facing out
        static Vector3 TestSpot => SandboxTown.Home(658f, 0f, 505.5f);   // out front, facing the street
        static Vector3 WaitSpot => SandboxTown.Home(666f, 0f, 509f);                  // your truck while a trailer is up

        bool open;
        PickupTruck myTruck, onLift, testing;
        Blueprint bp;
        List<BuildSlot> slots = new List<BuildSlot>();
        Blueprint undoBp;
        Dictionary<string, List<float>> undoBin;
        PickupTruck undoFor;

        // Camera
        float yaw = 215f, pitch = 22f, dist = 6.5f;
        ChaseCamera chase;
        Vector3 pan;
        bool looking;

        // Placing a part from the bin: dragged, or clicked (picked) then a spot clicked
        string dragging, picked, pressId;
        Vector2 pressAt;
        // What the card is about: the part or empty spot last clicked, and the spot under the mouse
        PartPlacement selPart;
        BuildSlot selSlot, hoverSlot;
        Vector2 mouse;

        // Bolting: how far each part being worked on is bolted (absent = tight), the tool in hand, and
        // the part the mouse is holding a button on.
        readonly Dictionary<string, float> bolts = new Dictionary<string, float>();
        HandTool tool = HandTool.Wrench;
        string workingKey;
        float ratchetWait; int ratchetCount;
        int workDir;
        PartPlacement hoverPart;

        // Looks
        static Texture2D glow;
        GUIStyle panel, title, small, row, rowSmall, button, rowBox, hotBox, pickedBox, chosen, tag, tagGood, tagBad, centred, dim, head, hint, warn, keyVal, bad;
        Vector2 binScroll;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        public static void EnsureExists()
        {
            if (Instance != null) return;
            new GameObject("GarageBuilder").AddComponent<GarageBuilder>();
        }

        // ------------------------------------------------------------------ opening and closing

        public static bool InBay(PickupTruck t)
        {
            if (t == null) return false;
            Vector3 p = t.transform.position;
            return SandboxTown.LiftBay.Contains(new Vector2(p.x, p.z));
        }

        void Update()
        {
            if (DrawMode) DrawerFollow();
            var input = InputReader.Instance;
            var sw = VehicleSwitcher.Instance;
            if (input == null || sw == null) return;
            if (!open)
            {
                if (!input.BuildPressed) return;
                if (sw.Current == null) { OpenOnFoot(sw); return; }
                if (sw.Current.isTrailer) return;
                if (testing != null) { OpenOn(sw.Current, testing); return; }   // Reset: back on the lift
                if (InBay(sw.Current)) OpenOn(sw.Current, sw.Current);
                return;
            }
            if (input.BuildPressed && !Typing) Close(test: false);
            if (!open) return;
            PadUpdate(input);
            // Holding a mouse button on a part turns its nuts (left: off, right: on). Letting go keeps the progress.
            if (workingKey != null && onLift != null)
            {
                var p = bp.parts.Find(x => Key(x) == workingKey);
                if (p == null) workingKey = null;
                else
                {
                    Work(p, workDir, Time.deltaTime);
                    ratchetWait -= Time.deltaTime;
                    if (ratchetWait <= 0f) { ratchetWait = ++ratchetCount % 5 == 0 ? 0.3f : 0.075f; Offroad.Audio.Sfx.At("ratchet", onLift.transform.position + Vector3.up, 0.6f, 1f, 3f); }
                }
            }
        }

        /// <summary>B on foot inside the garage: work on what's in the lift bay, or the build stand.</summary>
        void OpenOnFoot(VehicleSwitcher sw)
        {
            if (sw.player == null) return;
            Vector3 p = sw.player.transform.position;
            if (!SandboxTown.GarageFloor.Contains(new Vector2(p.x, p.z)) && !SandboxTown.LiftBay.Contains(new Vector2(p.x, p.z))) return;
            if (!Offroad.Tools.Hotbar.Has(Offroad.Tools.Tool.Wrench)) { Notice.Show("You need a wrench to build anything. Try the toolbox on the bench"); return; }
            // A friend in somebody else's game draws on a stand where it stands (the host's PC moves it, so it can't go up
            // on their lift); the lift and its part slots are the host's.
            bool guest = Offroad.Building.LiveBuild.Guest();
            PickupTruck target = null;
            if (!guest) foreach (var t in FindObjectsByType<PickupTruck>()) if (!t.isTrailer && InBay(t)) { target = t; break; }
            if (target == null) { var st = Stands(); if (st.Count > 0) target = st[0]; }
            if (target == null) { Notice.Show(guest ? "Nothing to draw on: the build stand isn't here" : "Nothing to work on: drive something into the lift bay"); return; }
            OpenOn(null, target);
        }

        /// <summary>E at the stand's sign: build on the stand (not whatever is in the lift bay).</summary>
        public void OpenStand()
        {
            if (open) return;
            if (!Offroad.Tools.Hotbar.Has(Offroad.Tools.Tool.Wrench)) { Notice.Show("You need a wrench to build anything. Try the toolbox on the bench"); return; }
            var st = Stands();
            if (st.Count == 0) { Notice.Show("The build stand isn't ready yet"); return; }
            OpenOn(null, st[0]);
        }

        /// <summary>On foot, your person steps out of the way (and stands still) while the build screen is up.</summary>
        void HideWalker(bool hide)
        {
            var sw = VehicleSwitcher.Instance;
            if (sw == null || sw.player == null || !sw.OnFoot) return;
            if (hide)
            {
                Vector3 p = sw.player.transform.position;
                if (SandboxTown.LiftBay.Contains(new Vector2(p.x, p.z))) sw.player.Teleport(SandboxTown.Home(663f, SandboxTown.Ground + 0.1f, 512.5f), 0f);
                // Opened again while already open: it is still hidden from the first time, so keep that (or it never comes back).
                if (sw.player.gameObject.activeSelf) { walkerHidden = true; sw.player.gameObject.SetActive(false); }
            }
            else if (walkerHidden) { sw.player.gameObject.SetActive(true); walkerHidden = false; }
        }
        bool walkerHidden;

        /// <summary>Open the build mode: `truck` is yours (the one you drove in), `target` goes on the lift.</summary>
        public void OpenOn(PickupTruck truck, PickupTruck target)
        {
            myTruck = truck;
            testing = null;
            undoFor = null;
            HidePanels = false;
            open = true;
            VehicleSwitcher.Busy = true;
            if (myTruck != null) myTruck.hasDriver = false;
            HideWalker(true);
            chase = FindAnyObjectByType<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            var towing = myTruck != null ? TrailerHitch.TowedByTruck(myTruck) : null;
            if (towing != null && towing.Trailer != target) towing.Detach();
            Lift(target);
        }

        /// <summary>Put a vehicle on the lift (what was there goes back down to the side).</summary>
        public void Lift(PickupTruck v)
        {
            if (v == null) return;
            if (onLift != null && onLift != v)
            {
                if (LooseCount() > 0) { Notice.Show("Bolt down (or Undo) what's loose before you switch"); return; }
                PutDown(onLift);
            }
            if (onLift != v) bolts.Clear();
            if (v.isTrailer && !IsStand(v))   // a trailer built on the stand stays on the stand
            {
                var hitch = v.GetComponent<TrailerHitch>();
                if (myTruck == null) { Notice.Show("Drive a truck in to work on a trailer (it holds the trailer up)"); return; }
                if (hitch.TowedBy != null && hitch.TowedBy != myTruck) { Notice.Show("Someone else has that trailer"); return; }
                v.GetComponent<EarthAnchor>()?.SetPlanted(false, false);
                hitch.Attach(myTruck);   // held by you: in co-op it's yours to move while it's up
                hitch.OnLift = true;
                if (v != myTruck) Place(myTruck, WaitSpot, 180f, kinematic: false);
            }
            else if (v != myTruck && myTruck != null && InBay(myTruck)) Place(myTruck, WaitSpot, 180f, kinematic: false);
            onLift = v;
            Place(v, new Vector3(SandboxTown.LiftX, 0f, SandboxTown.LiftZ), 0f, kinematic: true, lift: LiftHeight);
            if (IsDrawn(v)) { DrawCleanup(); bool empty = !LoadBlueprint(v).parts.Exists(p => p.IsTube); DrawSetView(DrawView.Free); yaw = tYaw; pitch = tPitch; dist = tDist; }
            bp = LoadBlueprint(v);
            slots = BuildSlots.For(bp);
            if (undoFor != v) { undoFor = v; undoBp = bp.Copy(); undoBin = PartsBin.Snapshot(); ForgetSteps(); }
        }

        /// <summary>The vehicle's blueprint with every part's wear written in, so nothing is re-rolled on rebuilds.</summary>
        public static Blueprint LoadBlueprint(PickupTruck v)
        {
            var asm = v.GetComponent<VehicleAssembly>();
            var b = asm.Blueprint;
            foreach (var p in asm.parts)
                if (p.index >= 0 && p.index < b.parts.Count) b.parts[p.index].condition = p.condition;
            return b;
        }

        void PutDown(PickupTruck v)
        {
            if (v.isTrailer && !IsStand(v))   // a trailer built on the stand stays on the stand
            {
                v.GetComponent<TrailerHitch>()?.Detach();
                int i = Array.FindIndex(StarterTrucks.Trailers, t => t.name == v.name);
                Vector3 home = i >= 0 ? StarterTrucks.Trailers[i].spot : WaitSpot + Vector3.right * 4f;
                Place(v, home, 180f, kinematic: false);
            }
            else if (IsStand(v)) Place(v, StandHome, 180f, kinematic: false);
            else Place(v, BayOut, 180f, kinematic: false);
        }

        /// <summary>Where the build stand waits, inside the garage by the closed bay.</summary>
        public static Vector3 StandHome => StarterTrucks.StandSpot;

        /// <summary>A build that started on the dolly stand (still on it, or turned into a buggy).</summary>
        public static bool IsStand(PickupTruck v) => v != null && v.name.StartsWith("Stand ");

        /// <summary>Stands (and what's built on them) parked near the lift: they can go up.</summary>
        static List<PickupTruck> Stands()
        {
            var list = new List<PickupTruck>();
            foreach (var t in FindObjectsByType<PickupTruck>())
                if (IsStand(t) && Vector3.Distance(t.transform.position, new Vector3(SandboxTown.LiftX, t.transform.position.y, SandboxTown.LiftZ)) < 25f) list.Add(t);
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list;
        }

        /// <summary>The Test drive button: down off the lift and out front, ready to drive.</summary>
        public bool TestDrive() => Close(test: true);
        /// <summary>The Done button.</summary>
        public bool Done() => Close(test: false);

        bool Close(bool test)
        {
            Typing = false; GUI.FocusControl(null);
            bool machine = DrawMode && Offroad.Building.BuildGuide.Purpose(bp) == Offroad.Building.BuildPurpose.Machine;
            if (test && machine && Offroad.Building.BuildGuide.Next(bp) != null)
            {
                Notice.Show(Offroad.Building.BuildGuide.StillNeeds(bp));
                return false;
            }
            if (test && DrawMode && !machine && (VehicleFactory.RunsOnDolly(bp) || !VehicleFactory.CanBuild(bp, out _)))
            {
                Notice.Show("It's still on the dolly: it needs its own axles with a wheel on each end to drive");
                return false;
            }
            int loose = onLift != null ? LooseCount() : 0;
            if (loose > 0)
            {
                Notice.Show($"{loose} part{(loose == 1 ? " isn't" : "s aren't")} bolted down: hold {RightBtn} on {(loose == 1 ? "it" : "them")} (or Undo all)");
                return false;
            }
            open = false;
            workingKey = null;
            dragging = null; picked = null; selPart = null; selSlot = null; looking = false;
            DrawCleanup();
            ClearTints();
            DestroyGhost();
            VehicleSwitcher.Busy = false;
            if (chase != null) chase.enabled = true;
            if (onLift != null)
            {
                if (test && onLift.isTrailer && myTruck != null)
                {
                    // Trailer test: your truck out front with the trailer already hitched behind it.
                    Place(myTruck, TestSpot + Vector3.back * 1.5f, 180f, kinematic: false);
                    var hitch = onLift.GetComponent<TrailerHitch>();
                    hitch.OnLift = false;
                    Quaternion rot = Quaternion.Euler(0f, 180f, 0f);
                    Vector3 hook = myTruck.transform.TransformPoint(TrailerHitch.TowPointOf(myTruck));
                    Vector3 pos = hook - rot * hitch.coupler;
                    SetPose(onLift, pos, rot, kinematic: false);
                    hitch.Detach();
                    hitch.Attach(myTruck);
                }
                else if (test) { Place(onLift, TestSpot, 180f, kinematic: false); if (machine) onLift.GetComponent<EarthAnchor>()?.SetPlanted(true, false); }
                else PutDown(onLift);
            }
            testing = test ? onLift : null;
            onLift = null;
            if (myTruck != null) myTruck.hasDriver = VehicleSwitcher.Instance != null && VehicleSwitcher.Instance.Current == myTruck;
            HideWalker(false);
            // On foot, a test drive puts you in the seat.
            if (myTruck == null && test && testing != null && testing.isTrailer) Notice.Show("Built as a trailer: back a truck up to its tongue and hitch on");
            else if (myTruck == null && test && testing != null && VehicleSwitcher.Instance != null && VehicleSwitcher.Instance.OnFoot) VehicleSwitcher.Instance.EnterVehicle(testing);
            if (!test) Notice.Show("Done building.");   // a test drive has its own line on screen
            return true;
        }

        static void Place(PickupTruck v, Vector3 ground, float yawDeg, bool kinematic, float lift = 0f)
        {
            if (v.Remote) return;   // another PC simulates it (a friend on the host's stand): it stays where that PC has it
            float y = DeformableTerrain.At(ground) != null ? DeformableTerrain.HeightAt(ground) : SandboxTown.Ground;
            if (!kinematic && !v.Remote)
            {
                // Set it down on its springs, already carrying its weight: no drop, no bounce.
                v.Body.isKinematic = false;
                v.SetDown(new Vector3(ground.x, y, ground.z), Quaternion.Euler(0f, yawDeg, 0f));
                return;
            }
            SetPose(v, new Vector3(ground.x, y + (lift > 0f ? lift : 0.35f), ground.z), Quaternion.Euler(0f, yawDeg, 0f), kinematic);
        }

        static void SetPose(PickupTruck v, Vector3 pos, Quaternion rot, bool kinematic)
        {
            var rb = v.Body;
            v.GetComponent<Winch>()?.Release();
            if (!v.Remote) rb.isKinematic = kinematic;
            rb.position = pos;
            rb.rotation = rot;
            v.transform.SetPositionAndRotation(pos, rot);
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            if (!kinematic) v.Settle();
            foreach (var w in v.Wheels) if (w != null) { w.Omega = 0f; w.Prime(); }
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------------ changing parts

        /// <summary>
        /// Put a part from the bin into an empty slot (or one whose parts are all unbolted: those go
        /// back in the bin). It goes on loose: hold right click on it to bolt it down.
        /// </summary>
        public bool Drop(string partId, BuildSlot slot)
        {
            var spec = PartCatalog.Get(partId);
            if (spec == null || slot == null || spec.kind != slot.kind) return false;
            if (!CanDrop(partId, slot, out string why))
            {
                if (why.StartsWith("Unbolt")) why += slot.swapOnly ? $": hold {LeftBtn} on each" : $": hold {LeftBtn} on it";
                Notice.Show(why);
                return false;
            }
            Remember($"fit {spec.name}");
            if (spec.kind == PartKind.Frame) bp.displayName = partId == PartIds.BuggyFrame ? "Buggy" : partId == PartIds.DollyStand ? "Build stand" : bp.displayName;
            var old = bp.parts.FindAll(slot.Holds);
            foreach (var p in old) { bolts.Remove(Key(p)); PartsBin.Put(p.part, p.condition); bp.parts.Remove(p); }
            foreach (var spot in slot.spots)
            {
                bp.Add(partId, spot, PartsBin.Take(partId));
                bolts[Key(bp.parts[bp.parts.Count - 1])] = 0f;
            }
            if (!Apply($"{spec.name} is on, loose. Hold {RightBtn} on it to bolt it down.")) return false;
            // Clunk, sparks and a little settle on each spot it went into.
            Offroad.Audio.Sfx.At("clunk", onLift.transform.TransformPoint(slot.marker), 0.9f, 0.95f + 0.1f * UnityEngine.Random.value, 3f);
            int n = 0;
            foreach (var p in bp.parts)
            {
                if (p.part != partId || !slot.Holds(p)) continue;
                var vp = PartObject(p);
                if (vp != null) Wobble.On(vp.transform);
                var g = SparkPoint(vp) ?? GrabPoint(p);
                if (g.HasValue) JoinFx.Sparks(g.Value, onLift.transform.up, 14, ++n * 7919 + Time.frameCount);
            }
            return true;
        }

        // ------------------------------------------------------------------ bolting

        /// <summary>How far a part is bolted on: 1 = tight, 0 = free. Parts not being worked on are tight.</summary>
        public float Progress(PartPlacement p) => bolts.TryGetValue(Key(p), out float v) ? v : 1f;

        static string Key(PartPlacement p) => p.part + "@" + p.position.x.ToString("F2") + "," + p.position.y.ToString("F2") + "," + p.position.z.ToString("F2");

        /// <summary>Parts that aren't fully bolted down (they stop you driving off).</summary>
        public int LooseCount()
        {
            int n = 0;
            foreach (var p in bp.parts) if (Progress(p) < 1f) n++;
            return n;
        }

        /// <summary>
        /// Turn a part's nuts for `seconds`: direction -1 unbolts, +1 bolts on. Speed comes from the tool
        /// (BoltTuning). Unbolted all the way, a part drops free into the bin; a wheel just comes off its hub
        /// (the truck needs a full set back on before it can roll).
        /// </summary>
        public bool Work(PartPlacement p, int direction, float seconds)
        {
            var spec = PartCatalog.Get(p.part);
            if (spec == null || FindSlot(p) == null) return false;
            float before = Progress(p);
            float rate = BoltTuning.Speed(Tool) / Mathf.Max(0.01f, BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut);
            float now = Mathf.Clamp01(before + direction * rate * seconds);
            if (Mathf.Approximately(now, before)) return false;
            buildVersion++;
            string key = Key(p);
            if (now >= 1f)
            {
                bolts.Remove(key);
                Notice.Show($"{spec.name}: bolted on");
                var g = GrabPoint(p);
                if (g.HasValue)
                {
                    Offroad.Audio.Sfx.At("clunk", g.Value, 0.55f, 1.15f, 3f);
                    JoinFx.Sparks(g.Value, onLift.transform.up, 8);
                }
                return true;
            }
            bolts[key] = now;
            if (now > 0f) return true;
            if (spec.kind == PartKind.Wheel) { Notice.Show("Wheel off. Take the others off too, then drag a new set on."); return true; }
            if (FindSlot(p).swapOnly) { Notice.Show($"{spec.name} unbolted. Drag the new one on to swap it."); return true; }
            Remember($"take off {spec.name}", key);
            bolts.Remove(key);
            PartsBin.Put(p.part, p.condition);
            bp.parts.Remove(p);
            return Apply($"{spec.name} came off: it's in the bin");
        }

        /// <summary>The top of a part, where sparks fly from when it goes on.</summary>
        static Vector3? SparkPoint(VehiclePart vp)
        {
            if (vp == null) return null;
            var rs = vp.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return null;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return new Vector3(b.center.x, b.max.y, b.center.z);
        }

        BuildSlot FindSlot(PartPlacement p)
        {
            foreach (var s in slots) if (s.Holds(p)) return s;
            return null;
        }

        /// <summary>Where you grab a part: the outside of a wheel's hub, else its slot's marker.</summary>
        Vector3? GrabPoint(PartPlacement p)
        {
            var slot = FindSlot(p);
            if (slot == null) return null;
            var spec = PartCatalog.Get(p.part);
            if (spec != null && spec.kind == PartKind.Wheel)
            {
                foreach (var vp in onLift.GetComponent<VehicleAssembly>().parts)
                {
                    if (vp == null || vp.partId != p.part || (vp.transform.localPosition - p.position).sqrMagnitude > 0.0004f) continue;
                    var rw = vp.GetComponentInChildren<RaycastWheel>();
                    if (rw == null || rw.visual == null) break;
                    return rw.visual.position + onLift.transform.right * Mathf.Sign(p.position.x) * (rw.width * 0.5f + 0.03f);
                }
            }
            return onLift.transform.TransformPoint(slot.spots.Length == 1 ? slot.marker : p.position + Vector3.up * 0.4f);
        }

        public void UndoAll()
        {
            if (undoBp == null || onLift == null) return;
            Remember("undo all");
            bp = undoBp.Copy();
            PartsBin.Restore(undoBin);
            bolts.Clear();
            Apply("Back to how it was");
        }

        bool Apply(string say)
        {
            buildVersion++;
            return ApplyBuild(say);
        }

        bool ApplyBuild(string say)
        {
            if (!VehicleFactory.Rebuild(onLift, bp))
            {
                Notice.Show("That won't build");
                bp = LoadBlueprint(onLift);
                return false;
            }
            bp = LoadBlueprint(onLift);
            slots = BuildSlots.For(bp);
            Notice.Show(say);
            Rebuilt?.Invoke(onLift);
            return true;
        }

        public PickupTruck OnLift => onLift;
        /// <summary>The bolting tool in hand. In the scratch game that's the best one you've made at the workbench.</summary>
        public HandTool Tool { get => Offroad.Crafting.Workbench.Free ? tool : Offroad.Crafting.Workbench.BestTool; set => tool = value; }
        /// <summary>Pick a bin part as if clicked (null puts it back).</summary>
        public void Pick(string id) { picked = id; selPart = null; selSlot = null; }
        /// <summary>Show a fitted part on the card as if clicked.</summary>
        public void Select(PartPlacement p) { selPart = p; selSlot = null; picked = null; }
        public IReadOnlyList<BuildSlot> Slots => slots;
        public Blueprint CurrentBlueprint => bp;

        // ------------------------------------------------------------------ camera and highlights

        void LateUpdate()
        {
            ClearTints();
            if (!open || onLift == null) { HideGhost(); return; }
            if (DrawMode) { HideGhost(); DrawLateUpdate(); return; }
            var asm = onLift.GetComponent<VehicleAssembly>();
            // A wheel unbolted all the way is off its hub: hide it.
            foreach (var vp in asm.parts)
            {
                if (vp == null || vp.Spec == null || vp.Spec.kind != PartKind.Wheel) continue;
                var rw = vp.GetComponentInChildren<RaycastWheel>();
                if (rw == null || rw.visual == null) continue;
                bool on = !bolts.TryGetValue(vp.partId + "@" + vp.transform.localPosition.x.ToString("F2") + "," + vp.transform.localPosition.y.ToString("F2") + "," + vp.transform.localPosition.z.ToString("F2"), out float b) || b > 0f;
                if (rw.visual.gameObject.activeSelf != on) rw.visual.gameObject.SetActive(on);
            }
            // Loose parts glow orange; the part you're pointing at (or working on, or picked) glows blue.
            foreach (var p in bp.parts)
                if (Progress(p) < 1f) Tint(PartObject(p), new Color(1f, 0.55f, 0.1f), 0.45f);
            var hot = Focus();
            if (hot != null) Tint(PartObject(hot), new Color(0.3f, 0.9f, 1f), 0.45f + 0.15f * Mathf.Sin(Time.unscaledTime * 6f));

            var cam = Camera.main;
            if (cam == null) return;
            Vector3 centre = onLift.transform.position + Vector3.up * 0.55f + pan;
            Quaternion r = Quaternion.Euler(pitch, yaw, 0f);
            cam.transform.SetPositionAndRotation(centre - r * Vector3.forward * dist, r);
            UpdateGhost(cam);
        }

        /// <summary>The part the card is about: the one being turned, else the one pointed at, else the one clicked.</summary>
        PartPlacement Focus()
        {
            if (workingKey != null) { var w = bp.parts.Find(x => Key(x) == workingKey); if (w != null) return w; }
            if (hoverPart != null) return hoverPart;
            if (selPart != null && bp.parts.Contains(selPart)) return selPart;
            return null;
        }

        /// <summary>The built object of a part in the blueprint.</summary>
        VehiclePart PartObject(PartPlacement p)
        {
            if (p == null || onLift == null) return null;
            foreach (var vp in onLift.GetComponent<VehicleAssembly>().parts)
                if (vp != null && vp.partId == p.part && (vp.transform.localPosition - p.position).sqrMagnitude < 0.0004f) return vp;
            return null;
        }

        static MaterialPropertyBlock mpb;
        readonly List<Renderer> tinted = new List<Renderer>();

        void Tint(VehiclePart vp, Color to, float amount)
        {
            if (vp == null) return;
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in vp.GetComponentsInChildren<Renderer>())
            {
                var m = r.sharedMaterial;
                if (m == null) continue;
                string prop = m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
                if (prop == null) continue;
                mpb.Clear();
                mpb.SetColor(prop, Color.Lerp(m.GetColor(prop), to, amount));
                r.SetPropertyBlock(mpb);
                tinted.Add(r);
            }
        }

        void ClearTints()
        {
            foreach (var r in tinted) if (r != null) r.SetPropertyBlock(null);
            tinted.Clear();
        }

        // ------------------------------------------------------------------ screen layout

        const float Pad = 10f, BinW = 310f, SideW = 340f, TopH = 46f;
        Rect TopRect => new Rect(Screen.width * 0.5f - 430f, 8f, 860f, TopH);
        Rect BinRect => new Rect(Pad, TopH + 18f, BinW, Screen.height - TopH - 28f);
        Rect StatsRect => new Rect(Screen.width - SideW - Pad, TopH + 18f, SideW, 36f + StatRows * 18f + 14f + 24f + Mathf.Max(1, CardChecks.Count) * 18f + 10f);
        Rect KeysRect => new Rect(Screen.width - SideW - Pad, StatsRect.yMax + 8f, SideW, 186f);
        int StatRows => onLift != null && onLift.isTrailer ? 12 : 10;

        List<BuildCard.Check> cardChecks = new List<BuildCard.Check>();
        int cardFrame = -1, cardVersion = -1, buildVersion;
        /// <summary>The build card's checklist for what's on the lift now (worked out once a frame).</summary>
        public List<BuildCard.Check> CardChecks
        {
            get
            {
                if ((cardFrame == Time.frameCount && cardVersion == buildVersion) || onLift == null || bp == null) return cardChecks;
                cardVersion = buildVersion;
                cardFrame = Time.frameCount;
                int wheelsOff = 0;
                foreach (var p in bp.parts)
                    if (Progress(p) <= 0f && PartCatalog.Get(p.part)?.kind == PartKind.Wheel) wheelsOff++;
                cardChecks = BuildCard.Problems(onLift, bp, LooseCount(), wheelsOff, PeakHp(onLift));
                return cardChecks;
            }
        }
        Rect BottomRect => new Rect(Screen.width * 0.5f - 330f, Screen.height - 62f, 660f, 54f);
        Rect CardRect => new Rect(Screen.width * 0.5f - 290f, Screen.height - 62f - 8f - CardH, 580f, CardH);
        const float CardH = 176f;

        bool OverPanels(Vector2 m) => !HidePanels && (
            TopRect.Contains(m) || BinRect.Contains(m) || StatsRect.Contains(m) || KeysRect.Contains(m) || BottomRect.Contains(m) || CardRect.Contains(m));

        /// <summary>H hides the panels to get a clear look at the build (H again, or Esc, brings them back).</summary>
        public static bool HidePanels;

        /// <summary>The bin part being placed: dragged, or clicked in the bin.</summary>
        string Placing => dragging ?? picked;

        void OnGUI()
        {
            MakeStyles();
            var sw = VehicleSwitcher.Instance;
            if (!open)
            {
                if (sw == null || sw.Current == null || sw.Current.isTrailer) return;
                string hint = testing != null ? $"Testing your build.   {LeaveBtn}  back on the garage lift"
                            : InBay(sw.Current) ? $"{LeaveBtn}  put it up on the lift and build" : null;
                if (hint != null) GUI.Box(new Rect(Screen.width * 0.5f - 210, 110, 420, 30), hint, panel);
                return;
            }
            if (onLift == null) return;
            if (DrawMode) { TestPress(); DrawModeGui(); return; }
            PadEvents();
            DrawOpen();
            DrawPadPointer();
        }

        void DrawOpen()
        {
            var cam = Camera.main;
            Event e = Event.current;
            if (OnPad) e.mousePosition = padCursor;
            mouse = e.mousePosition;
            bool overUi = OverPanels(mouse);

            PartKind? placingKind = Placing != null ? PartCatalog.Get(Placing)?.kind : null;
            if (!hoverPinned && (e.type == EventType.MouseMove || e.type == EventType.MouseDown || e.type == EventType.Repaint))
            {
                hoverPart = Placing == null && !overUi && !looking ? PartUnder(cam, mouse) : null;
                hoverSlot = overUi || looking ? null
                          : placingKind.HasValue ? SlotUnder(cam, mouse, placingKind)
                          : hoverPart == null ? SlotUnder(cam, mouse, null) : null;
            }
            HandleMouse(e, overUi);
            DrawMarkers(cam);
            DrawNuts(cam);
            if (!HidePanels)
            {
                DrawTop();
                DrawBin();
                DrawStats();
                DrawKeys();
                DrawCard();
                DrawBottom();
            }
            else GUI.Box(new Rect(Screen.width * 0.5f - 130, 8, 260, 26), "H  show the panels", panel);
            // A small name tag by the mouse; the card below has the details.
            if (Placing != null && hoverSlot != null && PartCatalog.Get(Placing)?.kind == hoverSlot.kind)
            {
                bool fits = CanDrop(Placing, hoverSlot, out string why);
                Tag(why, fits ? tagGood : tagBad);
            }
            else if (dragging != null) Tag(PartCatalog.Get(dragging)?.name ?? dragging);
            else if (hoverPart != null) Tag(PartCatalog.Get(hoverPart.part)?.name);
            else if (hoverSlot != null) Tag(hoverSlot.name);
            if (Notice.Visible) GUI.Box(new Rect(Screen.width * 0.5f - 300, TopH + 18f, 600, 32), Notice.Text, panel);
        }

        void Tag(string text, GUIStyle style = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            style ??= tag;
            var size = style.CalcSize(new GUIContent(text));
            float x = Mathf.Min(mouse.x + 18f, Screen.width - size.x - 16f);
            GUI.Box(new Rect(x, mouse.y + 14f, size.x + 12f, 24f), text, style);
        }

        void HandleMouse(Event e, bool overUi)
        {
            if (UndoKeys(e)) return;
            if (e.type == EventType.ScrollWheel && !overUi) { dist = Mathf.Clamp(dist + e.delta.y * 0.25f, 2.5f, 12f); e.Use(); }

            // Hold the mouse wheel: look around (with Shift: slide the view).
            if (e.type == EventType.MouseDown && e.button == 2 && !overUi) { looking = true; e.Use(); return; }
            if (e.type == EventType.MouseDrag && e.button == 2 && looking)
            {
                if (e.shift) MovePan(e.delta);
                else { yaw += e.delta.x * 0.35f; pitch = Mathf.Clamp(pitch + e.delta.y * 0.25f, -5f, 75f); }
                e.Use();
                return;
            }
            if (e.type == EventType.MouseUp && e.button == 2) { looking = false; e.Use(); return; }

            // Let go of a dragged part: on a spot fits it, anywhere else keeps it picked.
            if (e.type == EventType.MouseUp && e.button == 0 && dragging != null)
            {
                if (hoverSlot != null) { Drop(dragging, hoverSlot); picked = null; }
                else if (!overUi) picked = null;
                else picked = dragging;
                dragging = null;
                e.Use();
                return;
            }
            if (e.type == EventType.MouseUp && (e.button == 0 || e.button == 1) && workingKey != null) { workingKey = null; e.Use(); return; }
            if (overUi) return;

            if (e.type == EventType.MouseDown && (e.button == 0 || e.button == 1))
            {
                if (Placing != null)
                {
                    // A part is picked: click a glowing spot to fit it, anywhere else (or right click) to put it back.
                    if (e.button == 0 && hoverSlot != null)
                    {
                        string id = picked;
                        if (Drop(id, hoverSlot) && PartsBin.Count(id) == 0) picked = null;
                    }
                    else picked = null;
                    e.Use();
                    return;
                }
                if (hoverPart != null)
                {
                    // On a part: left button unbolts, right button bolts, for as long as it's held.
                    selPart = hoverPart; selSlot = null;
                    workingKey = Key(hoverPart);
                    workDir = e.button == 0 ? -1 : 1;
                    e.Use();
                    return;
                }
                if (e.button == 0)
                {
                    selSlot = hoverSlot;   // an empty spot (or nothing: clears the card)
                    selPart = null;
                    e.Use();
                    return;
                }
                // Right-drag on empty space still turns the view.
                looking = true;
                e.Use();
                return;
            }
            if (e.type == EventType.MouseDrag && e.button == 1 && looking)
            {
                yaw += e.delta.x * 0.35f;
                pitch = Mathf.Clamp(pitch + e.delta.y * 0.25f, -5f, 75f);
                e.Use();
            }
            if (e.type == EventType.MouseUp && e.button == 1) { looking = false; e.Use(); }

            if (e.type == EventType.KeyDown)
            {
                switch (e.keyCode)
                {
                    case KeyCode.Escape:
                        if (HidePanels) HidePanels = false;
                        else if (Placing != null || selPart != null || selSlot != null) { picked = null; dragging = null; selPart = null; selSlot = null; }
                        else Close(test: false);
                        e.Use();
                        break;
                    // Keys turn the view too (A/D, W/S zoom, F to re-centre), for a trackpad.
                    case KeyCode.A: yaw += 8f; break;
                    case KeyCode.D: yaw -= 8f; break;
                    case KeyCode.W: dist = Mathf.Max(2.5f, dist - 0.5f); break;
                    case KeyCode.S: dist = Mathf.Min(12f, dist + 0.5f); break;
                    case KeyCode.F: pan = Vector3.zero; dist = 6.5f; break;
                    case KeyCode.H: HidePanels = !HidePanels; e.Use(); break;
                }
            }
        }

        void MovePan(Vector2 delta)
        {
            var cam = Camera.main;
            if (cam == null) return;
            float k = dist * 0.0016f;
            pan += -cam.transform.right * delta.x * k + cam.transform.up * delta.y * k;
            pan = Vector3.ClampMagnitude(pan, 2.5f);
        }

        Vector2 ScreenOf(Camera cam, BuildSlot s, out bool visible)
        {
            Vector3 p = cam.WorldToScreenPoint(onLift.transform.TransformPoint(s.marker));
            visible = p.z > 0f;
            return new Vector2(p.x, Screen.height - p.y);
        }

        /// <summary>The marker nearest the mouse: any empty one, or (while placing) only ones that take `kind`.</summary>
        BuildSlot SlotUnder(Camera cam, Vector2 at, PartKind? kind)
        {
            if (cam == null) return null;
            BuildSlot best = null;
            float bestD = kind.HasValue ? 80f : 26f;
            foreach (var s in slots)
            {
                if (kind.HasValue && s.kind != kind.Value) continue;
                if (!kind.HasValue && bp.parts.Exists(s.Holds)) continue;   // filled spots: point at the part itself
                Vector2 p = ScreenOf(cam, s, out bool vis);
                if (!vis) continue;
                float d = Vector2.Distance(p, at);
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        /// <summary>
        /// Spots on the vehicle. Normally only empty ones show (amber); while placing a part, the spots that
        /// take it pulse blue and the rest fade out.
        /// </summary>
        void DrawMarkers(Camera cam)
        {
            if (cam == null) return;
            PartKind? kind = Placing != null ? PartCatalog.Get(Placing)?.kind : null;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
            foreach (var s in slots)
            {
                Vector2 p = ScreenOf(cam, s, out bool vis);
                if (!vis) continue;
                bool filled = bp.parts.Exists(s.Holds);
                bool target = kind.HasValue && s.kind == kind.Value;
                if (!kind.HasValue && filled) continue;
                if (kind.HasValue && !target) continue;
                float size = target ? 50f * pulse : 26f;
                if (s == hoverSlot || s == selSlot) size *= 1.35f;
                GUI.color = !target ? new Color(1f, 0.75f, 0.2f, 0.85f)
                          : s == hoverSlot ? (CanDrop(Placing, s, out _) ? new Color(0.35f, 1f, 0.45f, 0.95f) : new Color(1f, 0.3f, 0.25f, 0.95f))
                          : new Color(0.3f, 0.9f, 1f, 0.95f);
                GUI.DrawTexture(new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size), Glow);
                GUI.color = Color.white;
                string label = target && filled ? s.name + " (swap)" : s.name;
                GUI.Label(new Rect(p.x - 90, p.y + size * 0.45f, 180, 20), label, centred);
            }
        }

        /// <summary>The part whose grab point is nearest the mouse.</summary>
        PartPlacement PartUnder(Camera cam, Vector2 at)
        {
            if (cam == null) return null;
            PartPlacement best = null;
            float bestD = 40f;
            foreach (var p in bp.parts)
            {
                var g = GrabPoint(p);
                if (!g.HasValue) continue;
                Vector3 s = cam.WorldToScreenPoint(g.Value);
                if (s.z <= 0f) continue;
                float d = Vector2.Distance(new Vector2(s.x, Screen.height - s.y), at);
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        /// <summary>
        /// The nuts on the focused part and on every loose part: each one spins out and fades as it comes
        /// off (one at a time), and spins back in as it goes on. Other bolted parts show a faint dot to aim at.
        /// </summary>
        void DrawNuts(Camera cam)
        {
            if (cam == null || Placing != null) return;
            int n = Mathf.Max(1, BoltTuning.NutsPerPart);
            var focus = Focus();
            foreach (var p in bp.parts)
            {
                float b = Progress(p);
                var g = GrabPoint(p);
                if (!g.HasValue) continue;
                Vector3 s = cam.WorldToScreenPoint(g.Value);
                if (s.z <= 0f) continue;
                Vector2 c = new Vector2(s.x, Screen.height - s.y);
                if (b >= 1f && p != focus)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.35f);
                    GUI.DrawTexture(new Rect(c.x - 6f, c.y - 6f, 12f, 12f), Glow);
                    GUI.color = Color.white;
                    continue;
                }
                bool turning = workingKey != null && Key(p) == workingKey;
                for (int k = 0; k < n; k++)
                {
                    // Nut k is on while progress is past k/n; the last one in is the first one out.
                    float f = Mathf.Clamp01(b * n - k);
                    float r = 14f + (1f - f) * 22f;
                    Vector2 at = c + new Vector2(Mathf.Cos(k * Mathf.PI * 2f / n), Mathf.Sin(k * Mathf.PI * 2f / n)) * r;
                    float size = 13f + (turning && f > 0f && f < 1f ? 4f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 20f)) : 0f);
                    GUI.color = new Color(Mathf.Lerp(1f, 0.6f, f), Mathf.Lerp(0.45f, 0.95f, f), 0.3f, Mathf.Lerp(0.25f, 1f, f));
                    var m = GUI.matrix;
                    GUIUtility.RotateAroundPivot(turning && f > 0f && f < 1f ? Time.unscaledTime * 720f * workDir : k * 15f, at);
                    GUI.DrawTexture(new Rect(at.x - size * 0.5f, at.y - size * 0.5f, size, size), Nut);
                    GUI.matrix = m;
                }
                GUI.color = Color.white;
            }
        }

        // ------------------------------------------------------------------ panels

        void DrawTop()
        {
            var r = TopRect;
            GUI.Box(r, "", panel);
            float x = r.x + 10f, y = r.y + 10f;
            GUI.Label(new Rect(x, y + 2, 70, 22), "On lift:", dim);
            x += 64f;
            var choices = new List<PickupTruck>();
            if (myTruck != null) choices.Add(myTruck);
            foreach (var h in TrailerHitch.All)
                if (myTruck != null && h.Trailer != null && Vector3.Distance(h.transform.position, new Vector3(SandboxTown.LiftX, h.transform.position.y, SandboxTown.LiftZ)) < 60f
                    && (h.TowedBy == null || h.TowedBy == myTruck))
                    choices.Add(h.Trailer);
            foreach (var s in Stands())
                if (!choices.Contains(s)) choices.Add(s);
            foreach (var c in choices)
            {
                bool cur = c == onLift;
                if (GUI.Button(new Rect(x, y, 116, 26), c.displayName, cur ? chosen : button) && !cur)
                {
                    Lift(c);
                    picked = null; selPart = null; selSlot = null; pan = Vector3.zero;
                }
                x += 120f;
            }
            x = r.xMax - 10f - 3 * 120f - 52f;
            GUI.Label(new Rect(x, y + 2, 50, 22), "Tool:", dim);
            x += 48f;
            foreach (HandTool t in Enum.GetValues(typeof(HandTool)))
            {
                if (GUI.Button(new Rect(x, y, 116, 26), BoltTuning.Name(t), t == Tool ? chosen : button)) { if (Offroad.Crafting.Workbench.Has(t)) tool = t; else Notice.Show($"{BoltTuning.Name(t)}: make one at the workbench"); }
                x += 120f;
            }
        }

        void DrawBin()
        {
            var r = BinRect;
            GUI.Box(r, "", panel);
            GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 20, 24), "PARTS BIN", title);
            GUI.Label(new Rect(r.x + 12, r.y + 30, r.width - 20, 20), "Click a part, then a glowing spot. Or drag it.", dim);
            var ids = PartsBin.Ids();
            const float rowH = 66f, headH = 26f;
            // Group by what kind of part it is, with a header for each.
            float total = 0f; PartKind? last = null;
            foreach (var id in ids) { var k = PartCatalog.Get(id)?.kind; if (k != last) { total += headH; last = k; } total += rowH; }
            var view = new Rect(r.x + 4, r.y + 56, r.width - 8, r.height - 62 - 52);
            GUI.Label(new Rect(r.x + 12, r.yMax - 52, r.width - 20, 18), "MATERIALS IN STOCK", head);
            GUI.Label(new Rect(r.x + 12, r.yMax - 34, r.width - 20, 32), MaterialStock.Summary(), rowSmall);
            binScroll = GUI.BeginScrollView(view, binScroll, new Rect(0, 0, view.width - 18, Mathf.Max(view.height, total)));
            float y = 0f; last = null;
            Event e = Event.current;
            foreach (var id in ids)
            {
                var spec = PartCatalog.Get(id);
                if (spec == null) continue;
                if (spec.kind != last)
                {
                    GUI.Label(new Rect(6, y + 4, view.width - 30, 20), KindName(spec.kind).ToUpperInvariant(), head);
                    y += headH; last = spec.kind;
                }
                var row = new Rect(0, y, view.width - 22, rowH - 4);
                y += rowH;
                bool fits = slots.Exists(s => s.kind == spec.kind);
                bool isPicked = id == Placing;
                bool hot = row.Contains(e.mousePosition);
                GUI.Box(row, "", isPicked ? pickedBox : hot && fits ? hotBox : rowBox);
                GUI.color = fits ? Color.white : new Color(1f, 1f, 1f, 0.45f);
                GUI.Label(new Rect(row.x + 8, row.y + 4, row.width - 60, 22), spec.name, this.row);
                GUI.Label(new Rect(row.xMax - 46, row.y + 4, 42, 22), $"x{PartsBin.Count(id)}", this.row);
                GUI.Label(new Rect(row.x + 8, row.y + 25, row.width - 14, 38),
                    fits ? spec.blurb : $"Doesn't fit the {onLift.displayName.ToLowerInvariant()}", rowSmall);
                GUI.color = Color.white;
                if (!fits) continue;
                if (e.type == EventType.MouseDown && e.button == 0 && hot) { pressId = id; pressAt = e.mousePosition; e.Use(); }
                if (e.type == EventType.MouseDrag && pressId == id && (e.mousePosition - pressAt).sqrMagnitude > 64f) { dragging = id; pressId = null; e.Use(); }
                if (e.type == EventType.MouseUp && e.button == 0 && pressId == id)
                {
                    picked = picked == id ? null : id;   // click again to put it back
                    selPart = null; selSlot = null; pressId = null;
                    e.Use();
                }
            }
            if (ids.Count == 0) GUI.Label(new Rect(8, 4, view.width - 30, 40), "Empty. Parts you unbolt land here.", rowSmall);
            GUI.EndScrollView();
            if (e.type == EventType.MouseUp && e.button == 0) pressId = null;
        }

        static string KindName(PartKind k) => k switch
        {
            PartKind.Wheel => "Wheels and tyres",
            PartKind.Engine => "Engines",
            PartKind.Springs => "Springs",
            PartKind.Tool => "Tools and weights",
            _ => k.ToString(),
        };

        void DrawStats()
        {
            var r = StatsRect;
            GUI.Box(r, "", panel);
            GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 20, 24), onLift.displayName.ToUpperInvariant(), title);
            GUI.Label(new Rect(r.xMax - 112, r.y + 10, 100, 20), "BUILD CARD", head);
            KeyRows(new Rect(r.x + 12, r.y + 36, r.width - 20, StatRows * 18f), StatsText(onLift, bp), 104f);
            // The checklist: what stops it working (red), what makes it hard work (amber), or all clear (green).
            float y = r.y + 36f + StatRows * 18f + 14f;
            var checks = CardChecks;
            bool blocked = checks.Exists(c => c.blocking);
            GUI.Label(new Rect(r.x + 12, y, r.width - 20, 22), blocked ? "WON'T WORK BECAUSE" : checks.Count > 0 ? "WORKS, BUT WATCH OUT" : "READY TO DRIVE", head);
            y += 24f;
            if (checks.Count == 0) Dot(new Rect(r.x + 12, y, r.width - 20, 18), new Color(0.4f, 0.95f, 0.45f), "Nothing missing, everything bolted down", small);
            foreach (var c in checks)
            {
                Dot(new Rect(r.x + 12, y, r.width - 20, 18), c.blocking ? new Color(1f, 0.3f, 0.25f) : new Color(1f, 0.7f, 0.2f), c.text, c.blocking ? bad : warn);
                y += 18f;
            }
        }

        void Dot(Rect r, Color c, string text, GUIStyle style)
        {
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y + 4f, 10f, 10f), Glow);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x + 16f, r.y, r.width - 16f, r.height + 2f), text, style);
        }

        void DrawKeys()
        {
            var r = KeysRect;
            GUI.Box(r, "", panel);
            GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 20, 22), "CONTROLS", title);
            string keys = OnPad
                ? "Left stick          move the pointer\n" +
                  "Hold A              unbolt the part you point at\n" +
                  "Hold X              bolt it on\n" +
                  "A                   pick a part, press a button\n" +
                  "Right stick         turn the view\n" +
                  "Triggers            zoom      Y  re-centre\n" +
                  "D-pad left / right  undo / redo\n" +
                  "B                   put a part back, or leave"
                : "Hold left click     unbolt the part you point at\n" +
                "Hold right click    bolt it on\n" +
                "Hold mouse wheel    look around\n" +
                "Shift + wheel       slide the view\n" +
                "Scroll              zoom\n" +
                "F                   re-centre the view\n" +
                "Ctrl+Z / Ctrl+Y     undo / redo\n" +
                "Esc                 put a part back, or leave";
            KeyRows(new Rect(r.x + 12, r.y + 34, r.width - 20, r.height - 40), keys, 118f);
        }

        /// <summary>
        /// The card above the buttons: everything about what you're pointing at or picked. A bin part shows
        /// what it would change; a part on the vehicle shows its bolts and what each mouse button does;
        /// an empty spot lists what in the bin fits it.
        /// </summary>
        void DrawCard()
        {
            var r = CardRect;
            GUI.Box(r, "", panel);
            float x = r.x + 14f, w = r.width - 28f, y = r.y + 10f;
            var focus = Focus();
            if (Placing != null)
            {
                var spec = PartCatalog.Get(Placing);
                float cond = PartsBin.Best(Placing);
                GUI.Label(new Rect(x, y, w, 24), spec.name, title);
                GUI.Label(new Rect(x, y + 24, w, 20), $"{KindName(spec.kind)}   ·   {VehiclePart.Describe(cond)}   ·   {spec.massKg:0} kg each", dim);
                var slot = hoverSlot ?? slots.Find(s => s.kind == spec.kind);
                KeyRows(new Rect(x, y + 48, w * 0.6f, 92), Compare(spec, cond, slot), 74f);
                GUI.Label(new Rect(x + w * 0.66f, y + 48, w * 0.34f, 92), spec.job ?? spec.blurb, rowSmall);
                bool need4 = slot != null && slot.spots.Length > 1;
                GUI.Label(new Rect(x, r.yMax - 30, w, 22),
                    (need4 ? $"Goes on as a set of {slot.spots.Length}.  " : "") + (OnPad ? "A on a glowing spot fits it.  B: put it back." : "Click a glowing spot to fit it.  Esc or right click: put it back."), hint);
                return;
            }
            if (focus != null)
            {
                var spec = PartCatalog.Get(focus.part);
                var slot = FindSlot(focus);
                float b = Progress(focus);
                GUI.Label(new Rect(x, y, w, 24), spec?.name, title);
                GUI.Label(new Rect(x, y + 24, w, 20), $"{slot?.name}   ·   {VehiclePart.Describe(focus.condition)}   ·   {spec?.massKg:0} kg", dim);
                GUI.Label(new Rect(x, y + 48, 70, 20), "Bolts", small);
                Bar(new Rect(x + 70, y + 51, 220, 14), b, b >= 1f ? new Color(0.4f, 0.9f, 0.4f) : new Color(1f, 0.6f, 0.15f));
                int nuts = Mathf.RoundToInt(b * BoltTuning.NutsPerPart);
                string state = b >= 1f ? "tight" : b <= 0f ? "off" : $"{nuts} of {BoltTuning.NutsPerPart} nuts on";
                GUI.Label(new Rect(x + 300, y + 48, 160, 20), state, small);
                GUI.Label(new Rect(x, y + 72, 70, 20), "Wear", small);
                Bar(new Rect(x + 70, y + 75, 220, 14), focus.condition, Color.Lerp(new Color(0.9f, 0.3f, 0.2f), new Color(0.4f, 0.9f, 0.4f), focus.condition));
                GUI.Label(new Rect(x + 300, y + 72, 160, 20), VehiclePart.Describe(focus.condition), small);
                if (spec?.job != null) GUI.Label(new Rect(x, y + 96, w, 36), spec.job, rowSmall);
                float secs = BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut / BoltTuning.Speed(Tool);
                string what = b <= 0f && spec != null && spec.kind == PartKind.Wheel
                    ? "Off its hub. Once all four are off, pick a set of wheels in the bin."
                    : $"Hold LEFT click: unbolt ({secs * b:0.0} s)      Hold RIGHT click: bolt on ({secs * (1f - b):0.0} s)      {BoltTuning.Name(Tool)}";
                GUI.Label(new Rect(x, r.yMax - 30, w, 22), what, hint);
                return;
            }
            var es = hoverSlot ?? selSlot;
            if (es != null)
            {
                GUI.Label(new Rect(x, y, w, 24), es.name + ": empty", title);
                GUI.Label(new Rect(x, y + 24, w, 20), "These in your bin fit here:", dim);
                float bx = x, by = y + 50;
                bool any = false;
                foreach (var id in PartsBin.Ids())
                {
                    var spec = PartCatalog.Get(id);
                    if (spec == null || spec.kind != es.kind || PartsBin.Count(id) < es.spots.Length) continue;
                    any = true;
                    if (GUI.Button(new Rect(bx, by, 270, 28), spec.name, button)) { Drop(id, es); selSlot = null; }
                    bx += 276; if (bx > r.xMax - 280) { bx = x; by += 32; }
                }
                if (!any) GUI.Label(new Rect(x, by, w, 22), "Nothing in the bin fits. Find or salvage one.", small);
                GUI.Label(new Rect(x, r.yMax - 30, w, 22), $"{(OnPad ? "Press" : "Click")} one to fit it. It goes on loose: then hold {RightBtn} on it to bolt it down.", hint);
                return;
            }
            int loose = LooseCount();
            GUI.Label(new Rect(x, y, w, 24), "Point at a part to work on it", title);
            GUI.Label(new Rect(x, y + 30, w, 70),
                "Every part on the " + onLift.displayName.ToLowerInvariant() + " has a dot: point at it to see it, hold " + LeftBtn + " to unbolt it.\n" +
                "Pick a part in the bin on the left to see what it would change, then click where it goes.\n" +
                "Empty spots glow amber.", small);
            if (loose > 0)
                GUI.Label(new Rect(x, r.yMax - 30, w, 22), $"{loose} part{(loose == 1 ? " is" : "s are")} loose (orange). Bolt {(loose == 1 ? "it" : "them")} down before you drive.", warn);
        }

        /// <summary>"Label   value" lines (two or more spaces between) drawn as two neat columns.</summary>
        void KeyRows(Rect r, string text, float keyW)
        {
            float y = r.y;
            foreach (var line in text.Split('\n'))
            {
                var m = System.Text.RegularExpressions.Regex.Match(line, @"^(\S.*?)\s{2,}(.*)$");
                if (m.Success)
                {
                    GUI.Label(new Rect(r.x, y, keyW, 20), m.Groups[1].Value, dim);
                    GUI.Label(new Rect(r.x + keyW, y, r.width - keyW, 20), m.Groups[2].Value, keyVal);
                }
                else GUI.Label(new Rect(r.x, y, r.width, 20), line, keyVal);
                y += 18f;
            }
        }

        void Bar(Rect r, float v, Color c)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.18f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(v), r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        /// <summary>What fitting `spec` (in `slot`) would change, as "now → then" lines.</summary>
        string Compare(PartSpec spec, float cond, BuildSlot slot)
        {
            if (slot == null) return "Nowhere on this one to fit it.";
            var old = bp.parts.FindAll(slot.Holds);
            int n = slot.spots.Length;
            float oldMass = 0f;
            foreach (var p in old) oldMass += PartCatalog.Get(p.part)?.massKg ?? 0f;
            float mass = onLift.mass - oldMass + spec.massKg * n;
            var lines = new List<string> { Line("Weight", $"{onLift.mass:0}", $"{mass:0} kg", mass - onLift.mass, "kg", lowerIsBetter: true) };
            var oldSpec = old.Count > 0 ? PartCatalog.Get(old[0].part) : null;
            if (spec.engine != null)
            {
                float before = PeakHp(onLift);
                float after = SpecHp(spec.engine) * (spec.engine.wornPowerMin + (1f - spec.engine.wornPowerMin) * cond);
                lines.Add(Line("Power", $"{before:0}", $"{after:0} hp", after - before, "hp"));
            }
            if (spec.wheel != null)
            {
                var a = TyreCatalog.Sizes[spec.wheel.tyreSize];
                var b0 = onLift.CurrentSize;
                lines.Add($"Tyres      {b0.name}  →  {a.name}");
                lines.Add($"Tread      {onLift.CurrentTread.name}  →  {TyreCatalog.Treads[spec.wheel.tyreTread].name}");
                float dh = (a.Radius - b0.Radius) * 100f;
                lines.Add(Line("Height", "", "", dh, "cm"));
            }
            if (spec.springs != null)
            {
                float before = oldSpec?.springs?.lift ?? -0.05f;
                lines.Add(Line("Height", "", "", (spec.springs.lift - before) * 100f, "cm"));
                float stiff = spec.springs.rateScale / Mathf.Max(0.01f, oldSpec?.springs?.rateScale ?? 0.3f);
                lines.Add($"Ride       {(stiff > 1.15f ? "stiffer" : stiff < 0.87f ? "softer" : "about the same")}, {(spec.springs.travelScale > (oldSpec?.springs?.travelScale ?? 1f) + 0.05f ? "more" : spec.springs.travelScale < (oldSpec?.springs?.travelScale ?? 1f) - 0.05f ? "less" : "same")} travel");
            }
            if (old.Count > 0) lines.Add($"Replaces   {oldSpec?.name}{(n > 1 ? $" x{n}" : "")}");
            return string.Join("\n", lines);
        }

        static string Line(string label, string from, string to, float delta, string unit, bool lowerIsBetter = false)
        {
            string d = Mathf.Abs(delta) < 0.5f ? "no change" : $"{(delta > 0 ? "+" : "")}{delta:0} {unit}";
            string body = from == "" ? d : $"{from}  →  {to}   ({d})";
            return $"{label,-10} {body}";
        }

        static float SpecHp(EngineStats e)
        {
            if (e?.torqueNm == null) return 0f;
            float best = 0f;
            for (int i = 0; i < e.torqueNm.Length; i++) best = Mathf.Max(best, e.torqueNm[i] * e.torqueRpm[i] / 7121f);
            return best;
        }

        /// <summary>The numbers that matter, in words: weight, power for that weight, balance, tyres, springs, tools.</summary>
        public static string StatsText(PickupTruck t, Blueprint b)
        {
            float hp = PeakHp(t);
            float perTonne = hp / Mathf.Max(0.1f, t.mass / 1000f);
            string power = t.isTrailer ? "none: tow it" : hp < 1f ? "Won't move (no engine)"
                         : perTonne < 40f ? "Sluggish" : perTonne < 62f ? "OK" : "Zippy";
            float az = Mathf.Abs(t.frontLeft.transform.parent.localPosition.z);
            float front = Mathf.Clamp01((t.centerOfMass.z + az) / (2f * az)) * 100f;
            var stock = TyreCatalog.Sizes[TyreCatalog.MicroStockSize];
            float lift = 0f; int n = 0;
            string fs = "none", rs = "none";
            var tools = new List<string>();
            foreach (var p in b.parts)
            {
                var s = PartCatalog.Get(p.part);
                if (s == null) continue;
                if (s.kind == PartKind.Springs) { lift += s.springs.lift; n++; if (p.position.z > 0f) fs = s.name; else rs = s.name; }
                if (s.kind == PartKind.Tool) tools.Add(s.name);
            }
            if (n < 2) lift -= 0.05f * (2 - n);
            float height = (t.CurrentSize.Radius - stock.Radius) + lift / 2f;
            return $"Weight        {t.mass:0} kg\n" +
                   $"Power         {(t.isTrailer ? "" : $"{hp:0} hp  ")}{power}\n" +
                   $"Balance       {front:0}% front / {100f - front:0}% rear\n" +
                   $"Tyres         {t.CurrentSize.name}, {t.CurrentTread.name}\n" +
                   $"Grip          {BuildCard.Grip(t.CurrentTread)}\n" +
                   $"Ride height   {(height >= 0f ? "+" : "")}{height * 100f:0} cm vs stock\n" +
                   $"Springs F     {fs}\n" +
                   $"Springs R     {rs}\n" +
                   $"Tools         {(tools.Count == 0 ? "none" : string.Join(", ", tools))}\n" +
                   $"Parts         {b.parts.Count}\n" +
                   (t.isTrailer ? "\nTow it: back a truck up to the tongue, X." : "");
        }

        static float PeakHp(PickupTruck t)
        {
            if (t.engineTorqueScale <= 0f || t.torqueNm == null) return 0f;
            float best = 0f;
            for (int i = 0; i < t.torqueNm.Length; i++) best = Mathf.Max(best, t.torqueNm[i] * t.engineTorqueScale * t.torqueRpm[i] / 7121f);
            return best;
        }

        void DrawBottom()
        {
            var r = BottomRect;
            GUI.Box(r, "", panel);
            bool ready = LooseCount() == 0;
            float bx = r.x + 10, by = r.y + 7;
            GUI.color = ready ? Color.white : new Color(1f, 1f, 1f, 0.5f);
            if (GUI.Button(new Rect(bx, by, 140, 40), "Test drive", button)) Close(test: true);
            GUI.color = undoSteps.Count > 0 ? Color.white : new Color(1f, 1f, 1f, 0.5f);
            if (GUI.Button(new Rect(bx + 150, by, 110, 40), "Undo", button)) Undo();
            GUI.color = redoSteps.Count > 0 ? Color.white : new Color(1f, 1f, 1f, 0.5f);
            if (GUI.Button(new Rect(bx + 265, by, 110, 40), "Redo", button)) Redo();
            GUI.color = Color.white;
            if (GUI.Button(new Rect(bx + 385, by, 110, 40), "Undo all", button)) { UndoAll(); picked = null; selPart = null; selSlot = null; }
            GUI.color = ready ? Color.white : new Color(1f, 1f, 1f, 0.5f);
            if (GUI.Button(new Rect(bx + 505, by, 135, 40), $"Done  ({LeaveBtn})", button)) Close(test: false);
            GUI.color = Color.white;
        }

        public static Texture2D NutTexture => Nut;
        public static Texture2D GlowTexture => Glow;
        static Texture2D nut;
        /// <summary>A little hex nut with a hole, drawn in code.</summary>
        static Texture2D Nut
        {
            get
            {
                if (nut != null) return nut;
                const int n = 32;
                nut = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                Vector2 c = new Vector2(n * 0.5f, n * 0.5f);
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Vector2 d = new Vector2(x + 0.5f, y + 0.5f) - c;
                    // Hexagon: the largest of three projections.
                    float hex = Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.x * 0.5f + d.y * 0.866f), Mathf.Abs(d.x * 0.5f - d.y * 0.866f));
                    float a = hex < n * 0.46f && d.magnitude > n * 0.17f ? 1f : 0f;
                    float shade = hex > n * 0.38f ? 0.7f : 1f;
                    nut.SetPixel(x, y, new Color(shade, shade, shade, a));
                }
                nut.Apply();
                return nut;
            }
        }

        static Texture2D Glow
        {
            get
            {
                if (glow != null) return glow;
                const int n = 64;
                glow = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                    float core = Mathf.Clamp01(1f - d / 0.35f);
                    float halo = Mathf.Clamp01(1f - d);
                    float a = Mathf.Clamp01(core + halo * halo * 0.7f);
                    glow.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                glow.Apply();
                return glow;
            }
        }

        void MakeStyles()
        {
            if (panel != null) return;
            var dark = new Texture2D(1, 1); dark.SetPixel(0, 0, new Color(0.06f, 0.07f, 0.08f, 0.82f)); dark.Apply();
            var mid = new Texture2D(1, 1); mid.SetPixel(0, 0, new Color(0.16f, 0.18f, 0.2f, 0.9f)); mid.Apply();
            var hot = new Texture2D(1, 1); hot.SetPixel(0, 0, new Color(0.25f, 0.42f, 0.5f, 0.95f)); hot.Apply();
            panel = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontSize = 15, wordWrap = true };
            panel.normal.background = dark; panel.normal.textColor = Color.white;
            title = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
            title.normal.textColor = new Color(1f, 0.85f, 0.45f);
            small = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
            small.normal.textColor = Color.white;
            row = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip };
            row.normal.textColor = Color.white;
            rowBox = new GUIStyle(GUI.skin.box); rowBox.normal.background = mid;
            hotBox = new GUIStyle(GUI.skin.box); hotBox.normal.background = hot;
            rowSmall = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
            rowSmall.normal.textColor = new Color(0.8f, 0.82f, 0.85f);
            button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
            button.normal.background = mid; button.hover.background = hot; button.active.background = hot;
            button.normal.textColor = button.hover.textColor = button.active.textColor = Color.white;
            var pick = new Texture2D(1, 1); pick.SetPixel(0, 0, new Color(0.15f, 0.5f, 0.65f, 0.97f)); pick.Apply();
            pickedBox = new GUIStyle(GUI.skin.box); pickedBox.normal.background = pick;
            chosen = new GUIStyle(button) { fontStyle = FontStyle.Bold };
            chosen.normal.background = chosen.hover.background = chosen.active.background = pick;
            tag = new GUIStyle(panel) { fontSize = 13, padding = new RectOffset(6, 6, 3, 3) };
            var good = new Texture2D(1, 1); good.SetPixel(0, 0, new Color(0.1f, 0.42f, 0.18f, 0.92f)); good.Apply();
            var red = new Texture2D(1, 1); red.SetPixel(0, 0, new Color(0.55f, 0.1f, 0.08f, 0.92f)); red.Apply();
            tagGood = new GUIStyle(tag) { fontStyle = FontStyle.Bold }; tagGood.normal.background = good;
            tagBad = new GUIStyle(tag) { fontStyle = FontStyle.Bold }; tagBad.normal.background = red;
            centred = new GUIStyle(small) { alignment = TextAnchor.UpperCenter, fontSize = 13 };
            dim = new GUIStyle(small) { fontSize = 13 }; dim.normal.textColor = new Color(0.72f, 0.75f, 0.8f);
            head = new GUIStyle(small) { fontSize = 12, fontStyle = FontStyle.Bold }; head.normal.textColor = new Color(1f, 0.85f, 0.45f, 0.85f);
            hint = new GUIStyle(small) { fontSize = 13, fontStyle = FontStyle.Bold }; hint.normal.textColor = new Color(0.55f, 0.9f, 1f);
            warn = new GUIStyle(hint); warn.normal.textColor = new Color(1f, 0.65f, 0.25f);
            bad = new GUIStyle(hint); bad.normal.textColor = new Color(1f, 0.42f, 0.36f);
            keyVal = new GUIStyle(small) { fontSize = 13, wordWrap = false, clipping = TextClipping.Clip };
        }
    }
}
