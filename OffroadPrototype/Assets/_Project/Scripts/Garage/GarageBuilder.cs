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

        const float LiftHeight = 1.15f;
        static readonly Vector3 BayOut = new Vector3(SandboxTown.LiftX, 0f, 520f);       // on the floor, facing out
        static readonly Vector3 TestSpot = new Vector3(SandboxTown.LiftX, 0f, 505.5f);   // out front, facing the street
        static readonly Vector3 WaitSpot = new Vector3(666f, 0f, 509f);                  // your truck while a trailer is up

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
        Vector2 rightDown;
        bool orbiting;

        // Dragging a part from the bin
        string dragging;
        Vector2 mouse;

        // Bolting: how far each part being worked on is bolted (absent = tight), the tool in hand, and
        // the part the mouse is holding a button on.
        readonly Dictionary<string, float> bolts = new Dictionary<string, float>();
        HandTool tool = HandTool.Wrench;
        string workingKey;
        int workDir;
        PartPlacement hoverPart;

        // Looks
        static Texture2D glow;
        GUIStyle panel, title, small, row, rowSmall, button, rowBox, hotBox;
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
            var input = InputReader.Instance;
            var sw = VehicleSwitcher.Instance;
            if (input == null || sw == null) return;
            if (!open)
            {
                if (!input.BuildPressed || sw.Current == null || sw.Current.isTrailer) return;
                if (testing != null) { OpenOn(sw.Current, testing); return; }   // Reset: back on the lift
                if (InBay(sw.Current)) OpenOn(sw.Current, sw.Current);
                return;
            }
            if (input.BuildPressed) Close(test: false);
            // Holding a mouse button on a part turns its nuts (left: off, right: on). Letting go keeps the progress.
            if (workingKey != null && onLift != null)
            {
                var p = bp.parts.Find(x => Key(x) == workingKey);
                if (p == null) workingKey = null;
                else Work(p, workDir, Time.deltaTime);
            }
        }

        /// <summary>Open the build mode: `truck` is yours (the one you drove in), `target` goes on the lift.</summary>
        public void OpenOn(PickupTruck truck, PickupTruck target)
        {
            myTruck = truck;
            testing = null;
            undoFor = null;
            open = true;
            VehicleSwitcher.Busy = true;
            myTruck.hasDriver = false;
            chase = FindAnyObjectByType<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            var towing = TrailerHitch.TowedByTruck(myTruck);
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
            if (v.isTrailer)
            {
                var hitch = v.GetComponent<TrailerHitch>();
                if (hitch.TowedBy != null && hitch.TowedBy != myTruck) { Notice.Show("Someone else has that trailer"); return; }
                v.GetComponent<EarthAnchor>()?.SetPlanted(false, false);
                hitch.Attach(myTruck);   // held by you: in co-op it's yours to move while it's up
                hitch.OnLift = true;
                if (v != myTruck) Place(myTruck, WaitSpot, 180f, kinematic: false);
            }
            onLift = v;
            Place(v, new Vector3(SandboxTown.LiftX, 0f, SandboxTown.LiftZ), 0f, kinematic: true, lift: LiftHeight);
            bp = LoadBlueprint(v);
            slots = BuildSlots.For(bp);
            if (undoFor != v) { undoFor = v; undoBp = bp.Copy(); undoBin = PartsBin.Snapshot(); }
        }

        /// <summary>The vehicle's blueprint with every part's wear written in, so nothing is re-rolled on rebuilds.</summary>
        static Blueprint LoadBlueprint(PickupTruck v)
        {
            var asm = v.GetComponent<VehicleAssembly>();
            var b = asm.Blueprint;
            foreach (var p in asm.parts)
                if (p.index >= 0 && p.index < b.parts.Count) b.parts[p.index].condition = p.condition;
            return b;
        }

        void PutDown(PickupTruck v)
        {
            if (v.isTrailer)
            {
                v.GetComponent<TrailerHitch>()?.Detach();
                int i = Array.FindIndex(StarterTrucks.Trailers, t => t.name == v.name);
                Vector3 home = i >= 0 ? StarterTrucks.Trailers[i].spot : WaitSpot + Vector3.right * 4f;
                Place(v, home, 180f, kinematic: false);
            }
            else Place(v, BayOut, 180f, kinematic: false);
        }

        /// <summary>The Test drive button: down off the lift and out front, ready to drive.</summary>
        public bool TestDrive() => Close(test: true);
        /// <summary>The Done button.</summary>
        public bool Done() => Close(test: false);

        bool Close(bool test)
        {
            int loose = onLift != null ? LooseCount() : 0;
            if (loose > 0)
            {
                Notice.Show($"{loose} part{(loose == 1 ? " isn't" : "s aren't")} bolted down: hold right click on {(loose == 1 ? "it" : "them")} (or Undo all)");
                return false;
            }
            open = false;
            workingKey = null;
            dragging = null;
            VehicleSwitcher.Busy = false;
            if (chase != null) chase.enabled = true;
            if (onLift != null)
            {
                if (test && onLift.isTrailer)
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
                else if (test) Place(onLift, TestSpot, 180f, kinematic: false);
                else PutDown(onLift);
            }
            testing = test ? onLift : null;
            onLift = null;
            if (myTruck != null) myTruck.hasDriver = VehicleSwitcher.Instance != null && VehicleSwitcher.Instance.Current == myTruck;
            Notice.Show(test ? "Testing. B puts it back on the lift." : "Done building.");
            return true;
        }

        static void Place(PickupTruck v, Vector3 ground, float yawDeg, bool kinematic, float lift = 0f)
        {
            float y = DeformableTerrain.At(ground) != null ? DeformableTerrain.HeightAt(ground) : SandboxTown.Ground;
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
            foreach (var w in v.Wheels) if (w != null) w.Omega = 0f;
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
            int need = slot.spots.Length;
            int have = PartsBin.Count(partId);
            var old = bp.parts.FindAll(slot.Holds);
            if (old.Count > 0 && old.TrueForAll(p => p.part == partId)) { Notice.Show("That's already on"); return false; }
            if (old.Exists(p => Progress(p) > 0f))
            {
                Notice.Show(slot.swapOnly ? $"Unbolt all of the {slot.name.ToLowerInvariant()} first: hold left click on each"
                                          : "Unbolt the old one first: hold left click on it");
                return false;
            }
            if (have < need) { Notice.Show($"Need {need} of those, you have {have}"); return false; }
            foreach (var p in old) { bolts.Remove(Key(p)); PartsBin.Put(p.part, p.condition); bp.parts.Remove(p); }
            foreach (var spot in slot.spots)
            {
                bp.Add(partId, spot, PartsBin.Take(partId));
                bolts[Key(bp.parts[bp.parts.Count - 1])] = 0f;
            }
            return Apply($"{spec.name} is on, loose. Hold right click on it to bolt it down.");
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
            float rate = BoltTuning.Speed(tool) / Mathf.Max(0.01f, BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut);
            float now = Mathf.Clamp01(before + direction * rate * seconds);
            if (Mathf.Approximately(now, before)) return false;
            string key = Key(p);
            if (now >= 1f) { bolts.Remove(key); Notice.Show($"{spec.name}: bolted on"); return true; }
            bolts[key] = now;
            if (now > 0f) return true;
            if (spec.kind == PartKind.Wheel) { Notice.Show("Wheel off. Take the others off too, then drag a new set on."); return true; }
            bolts.Remove(key);
            PartsBin.Put(p.part, p.condition);
            bp.parts.Remove(p);
            return Apply($"{spec.name} came off: it's in the bin");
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
            bp = undoBp.Copy();
            PartsBin.Restore(undoBin);
            bolts.Clear();
            Apply("Back to how it was");
        }

        bool Apply(string say)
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
        public HandTool Tool { get => tool; set => tool = value; }
        public IReadOnlyList<BuildSlot> Slots => slots;
        public Blueprint CurrentBlueprint => bp;

        // ------------------------------------------------------------------ camera

        void LateUpdate()
        {
            if (!open || onLift == null) return;
            // A wheel unbolted all the way is off its hub: hide it.
            foreach (var vp in onLift.GetComponent<VehicleAssembly>().parts)
            {
                if (vp == null || vp.Spec == null || vp.Spec.kind != PartKind.Wheel) continue;
                var rw = vp.GetComponentInChildren<RaycastWheel>();
                if (rw == null || rw.visual == null) continue;
                bool on = !bolts.TryGetValue(vp.partId + "@" + vp.transform.localPosition.x.ToString("F2") + "," + vp.transform.localPosition.y.ToString("F2") + "," + vp.transform.localPosition.z.ToString("F2"), out float b) || b > 0f;
                if (rw.visual.gameObject.activeSelf != on) rw.visual.gameObject.SetActive(on);
            }
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 centre = onLift.transform.position + Vector3.up * 0.55f;
            Quaternion r = Quaternion.Euler(pitch, yaw, 0f);
            cam.transform.SetPositionAndRotation(centre - r * Vector3.forward * dist, r);
        }

        // ------------------------------------------------------------------ screen

        void OnGUI()
        {
            MakeStyles();
            var sw = VehicleSwitcher.Instance;
            if (!open)
            {
                if (sw == null || sw.Current == null || sw.Current.isTrailer) return;
                string hint = testing != null ? "Testing your build.   B  back on the garage lift"
                            : InBay(sw.Current) ? "B  put it up on the lift and build" : null;
                if (hint != null) GUI.Box(new Rect(Screen.width * 0.5f - 210, 110, 420, 30), hint, panel);
                return;
            }
            if (onLift == null) return;
            var cam = Camera.main;
            Event e = Event.current;
            mouse = e.mousePosition;

            bool overPanels = mouse.x < 340f || mouse.x > Screen.width - 350f || mouse.y < 92f || mouse.y > Screen.height - 76f;
            BuildSlot hover = dragging != null ? SlotUnder(cam, mouse, PartCatalog.Get(dragging)?.kind) : null;
            if (e.type == EventType.MouseMove || e.type == EventType.MouseDown || e.type == EventType.Repaint)
                hoverPart = dragging == null && !overPanels ? PartUnder(cam, mouse) : null;
            if (dragging == null && hoverPart == null && !overPanels) hover = SlotUnder(cam, mouse, null);
            HandleMouse(e, cam, hover);
            DrawMarkers(cam, hover);
            DrawNuts(cam);
            DrawBin();
            DrawStats();
            DrawTop();
            DrawBottom();
            if (dragging == null && hoverPart != null) DrawPartTooltip(hoverPart);
            else if (hover != null && dragging == null) DrawTooltip(hover);
            if (dragging != null)
            {
                var spec = PartCatalog.Get(dragging);
                GUI.Box(new Rect(mouse.x + 14, mouse.y + 6, 260, 26), spec != null ? spec.name : dragging, panel);
            }
            if (Notice.Visible) GUI.Box(new Rect(Screen.width * 0.5f - 300, 96, 600, 32), Notice.Text, panel);
        }

        void HandleMouse(Event e, Camera cam, BuildSlot hover)
        {
            if (e.type == EventType.ScrollWheel) { dist = Mathf.Clamp(dist + e.delta.y * 0.25f, 3f, 12f); e.Use(); }
            // On a part: left button unbolts, right button bolts, for as long as it's held.
            if (e.type == EventType.MouseDown && (e.button == 0 || e.button == 1) && hoverPart != null && dragging == null)
            {
                workingKey = Key(hoverPart);
                workDir = e.button == 0 ? -1 : 1;
                e.Use();
                return;
            }
            if (e.type == EventType.MouseUp && (e.button == 0 || e.button == 1) && workingKey != null)
            {
                workingKey = null;
                e.Use();
                return;
            }
            // Off a part: right-drag turns the view.
            if (e.type == EventType.MouseDown && e.button == 1) { rightDown = e.mousePosition; orbiting = true; }
            if (e.type == EventType.MouseDrag && e.button == 1 && orbiting)
            {
                yaw += e.delta.x * 0.35f;
                pitch = Mathf.Clamp(pitch + e.delta.y * 0.25f, -5f, 70f);
                e.Use();
            }
            if (e.type == EventType.MouseUp && e.button == 1) { orbiting = false; e.Use(); }
            if (e.type == EventType.MouseUp && e.button == 0 && dragging != null)
            {
                if (hover != null) Drop(dragging, hover);
                dragging = null;
                e.Use();
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { Close(test: false); e.Use(); }
            // Keys turn the view too (A/D, W/S zoom), for a trackpad.
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.A) yaw += 8f;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.D) yaw -= 8f;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.W) dist = Mathf.Max(3f, dist - 0.5f);
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.S) dist = Mathf.Min(12f, dist + 0.5f);
        }

        Vector2 ScreenOf(Camera cam, BuildSlot s, out bool visible)
        {
            Vector3 p = cam.WorldToScreenPoint(onLift.transform.TransformPoint(s.marker));
            visible = p.z > 0f;
            return new Vector2(p.x, Screen.height - p.y);
        }

        /// <summary>The marker nearest the mouse (only ones that take `kind`, while dragging).</summary>
        BuildSlot SlotUnder(Camera cam, Vector2 at, PartKind? kind)
        {
            if (cam == null) return null;
            BuildSlot best = null;
            float bestD = kind.HasValue ? 80f : 26f;
            foreach (var s in slots)
            {
                if (kind.HasValue && s.kind != kind.Value) continue;
                Vector2 p = ScreenOf(cam, s, out bool vis);
                if (!vis) continue;
                float d = Vector2.Distance(p, at);
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        void DrawMarkers(Camera cam, BuildSlot hover)
        {
            if (cam == null) return;
            PartKind? kind = dragging != null ? PartCatalog.Get(dragging)?.kind : null;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
            foreach (var s in slots)
            {
                Vector2 p = ScreenOf(cam, s, out bool vis);
                if (!vis) continue;
                bool filled = bp.parts.Exists(s.Holds);
                bool target = kind.HasValue && s.kind == kind.Value;
                float size = target ? 54f * pulse : 30f;
                if (s == hover) size *= 1.3f;
                Color c = target ? new Color(0.3f, 0.95f, 1f, 0.95f)
                        : kind.HasValue ? new Color(1f, 1f, 1f, 0.15f)
                        : filled ? new Color(0.45f, 1f, 0.45f, 0.75f) : new Color(1f, 0.75f, 0.2f, 0.85f);
                GUI.color = c;
                GUI.DrawTexture(new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size), Glow);
                GUI.color = Color.white;
                if (!kind.HasValue || target)
                    GUI.Label(new Rect(p.x - 80, p.y + size * 0.45f, 160, 20), s.name, small);
            }
        }

        void DrawTooltip(BuildSlot s)
        {
            var on = bp.parts.Find(s.Holds);
            string text = on == null ? $"{s.name}: empty. Drag a part here from the bin." : $"{s.name}";
            Tip(text, 380f, 32f);
        }

        void DrawPartTooltip(PartPlacement p)
        {
            var spec = PartCatalog.Get(p.part);
            float b = Progress(p);
            string state = b >= 1f ? "bolted on" : b <= 0f ? "off its hub" : b < 0.05f ? "loose" : $"{b * BoltTuning.NutsPerPart:0} of {BoltTuning.NutsPerPart} nuts on";
            string text = $"{FindSlot(p)?.name}: {spec?.name} ({VehiclePart.Describe(p.condition)}), {state}\n" +
                          $"Hold left click: unbolt.   Hold right click: bolt on.   ({BoltTuning.Name(tool)})";
            Tip(text, 560f, 58f);
        }

        /// <summary>A tooltip by the mouse, kept on screen.</summary>
        void Tip(string text, float w, float h)
        {
            float x = Mathf.Min(mouse.x + 16f, Screen.width - w - 6f), y = Mathf.Min(mouse.y + 12f, Screen.height - h - 6f);
            GUI.Box(new Rect(x, y, w, h), text, panel);
        }

        /// <summary>The part whose grab point is nearest the mouse.</summary>
        PartPlacement PartUnder(Camera cam, Vector2 at)
        {
            if (cam == null) return null;
            PartPlacement best = null;
            float bestD = 34f;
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
        /// The nuts on the part under the mouse and on every loose part: each one spins out and fades
        /// as it comes off (one at a time), and spins back in as it goes on.
        /// </summary>
        void DrawNuts(Camera cam)
        {
            if (cam == null || dragging != null) return;
            int n = Mathf.Max(1, BoltTuning.NutsPerPart);
            foreach (var p in bp.parts)
            {
                float b = Progress(p);
                bool hot = p == hoverPart || (workingKey != null && Key(p) == workingKey);
                if (b >= 1f && !hot) continue;
                var g = GrabPoint(p);
                if (!g.HasValue) continue;
                Vector3 s = cam.WorldToScreenPoint(g.Value);
                if (s.z <= 0f) continue;
                Vector2 c = new Vector2(s.x, Screen.height - s.y);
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

        void DrawBin()
        {
            const float w = 320f;
            float h = Screen.height - 200f;
            GUI.Box(new Rect(10, 96, w, h), "", panel);
            GUI.Label(new Rect(22, 102, w - 20, 24), "PARTS BIN   (drag onto a glowing spot)", title);
            var ids = PartsBin.Ids();
            float rowH = 62f;
            binScroll = GUI.BeginScrollView(new Rect(14, 130, w - 8, h - 40), binScroll, new Rect(0, 0, w - 30, Mathf.Max(h - 40, ids.Count * rowH)));
            for (int i = 0; i < ids.Count; i++)
            {
                var spec = PartCatalog.Get(ids[i]);
                if (spec == null) continue;
                var r = new Rect(0, i * rowH, w - 30, rowH - 4);
                bool hot = r.Contains(Event.current.mousePosition);
                GUI.Box(r, "", hot ? hotBox : rowBox);
                GUI.Label(new Rect(r.x + 8, r.y + 3, r.width - 60, 22), spec.name, row);
                GUI.Label(new Rect(r.xMax - 50, r.y + 3, 46, 22), $"x{PartsBin.Count(ids[i])}", row);
                GUI.Label(new Rect(r.x + 8, r.y + 24, r.width - 12, 36), $"{spec.kind}: {spec.blurb}", rowSmall);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && hot)
                {
                    dragging = ids[i];
                    Event.current.Use();
                }
            }
            if (ids.Count == 0) GUI.Label(new Rect(8, 4, w - 40, 40), "Empty. Take parts off to put them here.", rowSmall);
            GUI.EndScrollView();
        }

        void DrawStats()
        {
            const float w = 330f;
            float x = Screen.width - w - 10;
            GUI.Box(new Rect(x, 96, w, 250), "", panel);
            GUI.Label(new Rect(x + 12, 102, w - 20, 24), onLift.displayName.ToUpperInvariant(), title);
            GUI.Label(new Rect(x + 12, 130, w - 20, 210), StatsText(onLift, bp), small);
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
                   $"Ride height   {(height >= 0f ? "+" : "")}{height * 100f:0} cm vs stock\n" +
                   $"Springs F     {fs}\n" +
                   $"Springs R     {rs}\n" +
                   $"Tools         {(tools.Count == 0 ? "none" : string.Join(", ", tools))}\n" +
                   (t.isTrailer ? "\nTow it: back a truck up to the tongue, X." : "");
        }

        static float PeakHp(PickupTruck t)
        {
            if (t.engineTorqueScale <= 0f || t.torqueNm == null) return 0f;
            float best = 0f;
            for (int i = 0; i < t.torqueNm.Length; i++) best = Mathf.Max(best, t.torqueNm[i] * t.engineTorqueScale * t.torqueRpm[i] / 7121f);
            return best;
        }

        void DrawTop()
        {
            float w = 760f, x = Screen.width * 0.5f - w * 0.5f;
            GUI.Box(new Rect(x, 8, w, 80), "", panel);
            GUI.Label(new Rect(x + 12, 12, 90, 22), "Work on:", small);
            float bx = x + 90;
            var choices = new List<PickupTruck> { myTruck };
            foreach (var h in TrailerHitch.All)
                if (h.Trailer != null && Vector3.Distance(h.transform.position, new Vector3(SandboxTown.LiftX, h.transform.position.y, SandboxTown.LiftZ)) < 60f
                    && (h.TowedBy == null || h.TowedBy == myTruck))
                    choices.Add(h.Trailer);
            foreach (var c in choices)
            {
                bool cur = c == onLift;
                if (GUI.Button(new Rect(bx, 12, 120, 22), cur ? $"[{c.displayName}]" : c.displayName, button) && !cur) Lift(c);
                bx += 126;
            }
            GUI.Label(new Rect(x + 12, 38, 90, 22), "Tool:", small);
            bx = x + 90;
            foreach (HandTool t in Enum.GetValues(typeof(HandTool)))
            {
                if (GUI.Button(new Rect(bx, 38, 120, 22), t == tool ? $"[{BoltTuning.Name(t)}]" : BoltTuning.Name(t), button)) tool = t;
                bx += 126;
            }
            GUI.Label(new Rect(bx + 6, 38, 260, 22), $"{BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut / BoltTuning.Speed(tool):0.0} s a part", small);
            GUI.Label(new Rect(x + 12, 62, w - 20, 22), "On a part: hold left click to unbolt, right click to bolt on.  Right-drag elsewhere or A/D: turn.  Scroll: zoom.", small);
        }

        void DrawBottom()
        {
            float w = 470f, x = Screen.width * 0.5f - w * 0.5f, y = Screen.height - 64;
            GUI.Box(new Rect(x, y - 6, w, 54), "", panel);
            if (GUI.Button(new Rect(x + 10, y, 140, 40), "Test drive", button)) Close(test: true);
            if (GUI.Button(new Rect(x + 165, y, 140, 40), "Undo all", button)) UndoAll();
            if (GUI.Button(new Rect(x + 320, y, 140, 40), "Done  (B)", button)) Close(test: false);
        }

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
            row = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            row.normal.textColor = Color.white;
            rowBox = new GUIStyle(GUI.skin.box); rowBox.normal.background = mid;
            hotBox = new GUIStyle(GUI.skin.box); hotBox.normal.background = hot;
            rowSmall = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
            rowSmall.normal.textColor = new Color(0.8f, 0.82f, 0.85f);
            button = new GUIStyle(GUI.skin.button) { fontSize = 15 };
            button.normal.background = mid; button.hover.background = hot; button.active.background = hot;
            button.normal.textColor = button.hover.textColor = button.active.textColor = Color.white;
        }
    }
}
