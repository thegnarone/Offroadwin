using System;
using Offroad.Garage;
using Offroad.Player;
using Offroad.UI;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// Your hands on foot. Look at a wreck's wheel or engine and hold left click to unbolt it; look at a loose
    /// part and press E to pick it up (E again puts it down); hold left click on a part sitting in a truck bed
    /// or on a trailer deck to strap it down (or undo the straps). Heavy things slow you right down.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class SalvageHands : MonoBehaviour
    {
        static string Hold => InputReader.Button("left click", "RB", "R");
        static string Use => InputReader.Button("E", "B", "A");
        static string LiftHint => InputReader.Button("Scroll", "D-pad up/down", "Scroll");
        static string Turn => InputReader.Button("R", "Y", "X");
        public static SalvageHands Instance { get; private set; }
        /// <summary>This PC's player id in co-op (0 alone).</summary>
        public static Func<int> LocalPlayer = () => 0;

        public const float Reach = 2.6f;
        public const float StrapSeconds = 1.5f;

        public LoosePart Carrying { get; private set; }
        /// <summary>True while this PC's player carries a part (the scroll wheel lifts it instead of zooming the camera).</summary>
        public static bool HoldingSomething;
        float lift;
        /// <summary>The cart you have by the handles, and the one you'd put this on if you let go now.</summary>
        Offroad.Crafting.Handcart pushing, aimCart;
        bool aimGrinder, aimStow;
        /// <summary>Holding something up to the rack or the parts shelf: E puts it away.</summary>
        public bool AtStow => aimStow && Carrying != null && !snapped;
        /// <summary>Looking at the rack (material) or the shelf (material or parts), close by.</summary>
        bool LooksToStow(OnFootPlayer me, Camera cam)
        {
            if (!Carrying.Stows || Offroad.Building.LiveBuild.Instance == null) return false;
            return At(Offroad.Building.LiveBuild.Shelf) || Carrying.IsMaterial && At(Offroad.Building.LiveBuild.Rack + Vector3.up * 1.1f);
            bool At(Vector3 p)
            {
                if (Vector3.Distance(p, me.transform.position + Vector3.up) > 2.6f + Carrying.Size * 0.4f) return false;
                Vector3 to = p - cam.transform.position;
                return Vector3.Dot(to, cam.transform.forward) > 0f && Vector3.Cross(cam.transform.forward, to).magnitude < 1.1f;
            }
        }
        /// <summary>Holding something up to the grinder: E throws it in.</summary>
        public bool AtGrinder => aimGrinder && Carrying != null;
        static bool Closed => GarageBuilder.Open || Offroad.Crafting.Workbench.IsOpen;
        /// <summary>On the hoist (or with a friend there) a heavy part lifts like a light one.</summary>
        bool hoisted;
        bool Heavy(float m) => m > 80f && !hoisted;
        float MaxLift() { float m = Carrying != null && Carrying.Spec != null ? Carrying.Spec.massKg : 30f; return Heavy(m) ? 0.7f : 0.9f; }
        // What you're looking at: a wreck point, or a loose part.
        Wreck aimWreck; int aimPoint = -1;
        LoosePart aimPart;
        bool working;
        CharacterController cc;

        public static void EnsureExists()
        {
            if (Instance != null) return;
            Instance = new GameObject("SalvageHands").AddComponent<SalvageHands>();
            Offroad.Building.LooseShow.EnsureExists();
            VehicleSwitcher.OnFootInteract = () => Instance != null && Instance.Interact();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            OnFootPlayer.SpeedScale = 1f;
        }

        static OnFootPlayer Me
        {
            get
            {
                var sw = VehicleSwitcher.Instance;
                return sw != null && sw.OnFoot && sw.player != null && sw.player.gameObject.activeInHierarchy ? sw.player : null;
            }
        }

        void Update()
        {
            var me = Me;
            NoteBuild(Closed ? null : me);
            if (me == null || Closed)
            {
                aimCart = null; aimGrinder = false; aimStow = false;
                if (Carrying != null) PutDown();
                if (Beaming) PutBeamAway(); else HideBuildGhosts();
                snapped = false; offPart = null; turning = 0f;
                aimWreck = null; aimPart = null; working = false; HoldingSomething = false;
                return;
            }
            if (Carrying != null && (Carrying == null || Carrying.Delivered || Carrying.HeldBy != LocalPlayer())) Carrying = null;
            pushing = Carrying != null && Carrying.TryGetComponent(out Offroad.Crafting.Handcart c) ? c : null;
            Aim(me);
            AimTools(me);
            AimCart(me);
            AimSpot(me);
            AimBuild(me);
            // Scroll wheel or d-pad up and down: lift what you carry higher (onto a bed or deck) or lower it.
            var liftInput = InputReader.Instance;
            hoisted = Carrying != null && pushing == null && LiftingHelp(me);
            if (Carrying != null && liftInput != null) lift = Mathf.Clamp(lift + Mathf.Clamp(liftInput.Zoom * 0.15f, -0.3f, 0.3f), -0.75f, MaxLift());
            if (Carrying != null && snapped && liftInput != null && liftInput.TurnPressed) Turns = (Turns + 1) % 8;   // turning it to fit the build
            HoldingSomething = Carrying != null || Beaming;
            if (Carrying != null && !snapped && !Carrying.DragOnly && pushing == null) PlaceUpdate(me, liftInput); else { HasSpot = false; HideMarker(); }

            var input = InputReader.Instance;
            var tool = FindTool();
            working = false;
            if (input == null || (tool != null && tool.Active)) return;
            if (FuelUpdate(me, input, Time.deltaTime)) return;
            bool press = input.Primary && !spotWas; spotWas = input.Primary;
            if (BuildUpdate(me, input, Time.deltaTime)) return;
            if (aimSpot != null && aimSpot.turn != null && input.TurnPressed && aimPart == null && aimWreck == null) aimSpot.turn();
            if (aimSpot != null && aimPart == null && aimWreck == null && aimSpot.Hold(input.Primary, press, Time.deltaTime)) { working = true; return; }
            if (ToolsUpdate(me, input) || Carrying != null) return;
            if (!input.Primary) { if (aimPart != null && aimPart.strapProgress < 1f) aimPart.strapProgress = 0f; return; }
            float dt = Time.deltaTime;
            if (aimWreck != null && aimPoint >= 0)
            {
                if (!Offroad.Tools.Hotbar.Has(Offroad.Tools.Tool.Wrench)) { if (press) Notice.Show("You can't shift that with your fingers. There's a toolbox in the garage"); return; }
                working = true;
                if (Offroad.Tools.Hotbar.Instance != null && Offroad.Tools.Hotbar.Instance.Current != Offroad.Tools.Tool.Wrench && Offroad.Tools.Hotbar.Has(Offroad.Tools.Tool.Wrench)) Offroad.Tools.Hotbar.Instance.Pick(Offroad.Tools.Tool.Wrench);
                var wrecked = aimWreck.points[aimPoint];
                var lp = aimWreck.Work(aimPoint, -1, dt, BoltTuning.Speed(Offroad.Crafting.Workbench.BestTool));
                if (lp != null && wrecked.title != null) Notice.Show(wrecked.after < 0 ? $"It's open: {lp.Spec?.name} ({VehiclePart.Describe(lp.condition)})" : $"{lp.Spec?.name}: E to pick it up.");
                else if (lp != null) Notice.Show($"{lp.Spec?.name} is off ({VehiclePart.Describe(lp.condition)}). E to pick it up.");
            }
            else if (aimPart != null && aimPart.HeldBy < 0)
            {
                var truck = aimPart.StrappedTo != null ? aimPart.StrappedTo : aimPart.VehicleUnder();
                if (truck == null) return;
                working = true;
                aimPart.strapProgress += dt / StrapSeconds;
                if (aimPart.strapProgress >= 1f)
                {
                    aimPart.strapProgress = 0f;
                    if (aimPart.StrappedTo != null) { aimPart.Unstrap(); Notice.Show("Straps off"); }
                    else { aimPart.Strap(truck); Notice.Show($"Strapped down on the {truck.displayName}"); }
                }
            }
        }

        /// <summary>What your person is doing, for the animation (and the other players).</summary>
        void LateUpdate()
        {
            var me = Me;
            if (me == null || me.Look == null) return;
            var input = InputReader.Instance;
            var tool = FindTool();
            bool digging = tool != null && tool.Active && input != null && (input.Primary || input.Secondary);
            me.Look.action = Carrying != null || Beaming ? PlayerLook.Action.Carry : working || digging || Offroad.Crafting.Workbench.IsMaking ? PlayerLook.Action.Work : PlayerLook.Action.None;
        }

        static TerrainTool FindTool() => toolCache != null ? toolCache : toolCache = FindAnyObjectByType<TerrainTool>();
        static TerrainTool toolCache;

        void FixedUpdate()
        {
            var me = Me;
            OnFootPlayer.Face = Vector3.zero;
            if (Carrying == null || me == null) { OnFootPlayer.SpeedScale = 1f; return; }
            if (pushing != null && pushing.Part == Carrying)
            {
                if (!pushing.Push(me, me.Wish, Time.fixedDeltaTime)) { PutDown(); Notice.Show("The cart caught on something"); }
                return;
            }
            var spec = Carrying.Spec;
            float mass = spec != null ? spec.massKg : 30f;
            OnFootPlayer.SpeedScale = Mathf.Clamp(1f - mass / 220f, 0.3f, 1f);
            if (Carrying.DragOnly)
            {
                // Lean into it: it comes along as fast as you can make it, and no faster.
                Vector3 to = me.transform.position + me.transform.forward * (0.7f + Carrying.Size * 0.6f) + Vector3.up * 0.45f;
                lastTarget = to;
                Carrying.Drag(to, DragPush);
                if (Vector3.Distance(Carrying.Centre, to) > 3.2f + Carrying.Size) PutDown();
                return;
            }
            bool heavy = Heavy(mass);
            Quaternion hold = HoldRotation(me);
            Vector3 target = CarryTarget(me, heavy, hold * Quaternion.Inverse(Carrying.CarryPose));
            lastTarget = target;
            Carrying.Carry(target, hold, Time.fixedDeltaTime);
            // Snagged on something and left behind: it is still in your hands, so it comes free and back to them
            // (a fence post doesn't take it off you). Only a long way off, like over a drop, do you let go.
            float behind = Vector3.Distance(Carrying.Centre, target);
            snagFor = behind > 1.2f ? snagFor + Time.fixedDeltaTime : 0f;
            if (behind > 6f) PutDown();
            else if (snagFor > 0.35f && !Carrying.Remote) { Carrying.Body.position += target - Carrying.Centre; Carrying.Body.linearVelocity = Vector3.zero; snagFor = 0f; }
        }

        Offroad.Yard.YardSpot aimSpot; bool spotWas; float snagFor;

        /// <summary>Something in the yard you can use, if nothing to pick up is nearer the middle of the view.</summary>
        void AimSpot(OnFootPlayer me)
        {
            var cam = Camera.main;
            var was = aimSpot;
            aimSpot = cam == null || Carrying != null || Beaming ? null : Offroad.Yard.YardSpots.Aim(me.transform.position + Vector3.up, new Ray(cam.transform.position, cam.transform.forward));
            if (was != null && was != aimSpot) was.progress = 0f;
        }

        /// <summary>The wreck point or loose part nearest where the camera looks, within reach of the player.</summary>
        void Aim(OnFootPlayer me)
        {
            aimWreck = null; aimPoint = -1; aimPart = null;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 body = me.transform.position + Vector3.up * 1f;
            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            float best = 0.9f;
            float Score(Vector3 p)
            {
                if (Vector3.Distance(p, body) > Reach) return float.MaxValue;
                Vector3 to = p - ray.origin;
                float along = Vector3.Dot(to, ray.direction);
                if (along < 0f) return float.MaxValue;
                // How far off the camera's line, plus a little for distance from you.
                return Vector3.Cross(ray.direction, to).magnitude + Vector3.Distance(p, body) * 0.15f;
            }
            foreach (var w in Wreck.All)
                for (int i = 0; i < w.points.Count; i++)
                {
                    if (!w.Ready(i)) continue;
                    float s = Score(w.WorldPoint(i));
                    if (s < best) { best = s; aimWreck = w; aimPoint = i; }
                }
            foreach (var lp in LoosePart.All)
            {
                if (lp == Carrying || lp.Delivered || (lp.HeldBy >= 0 && lp.HeldBy != LocalPlayer())) continue;
                float s = Score(lp.AimPoint) - lp.Size * 0.3f;
                if (s < best) { best = s; aimWreck = null; aimPoint = -1; aimPart = lp; }
            }
        }

        /// <summary>E on foot: put down what you carry, or pick up what you look at. True if E was used here.</summary>
        bool Interact()
        {
            if (Me == null) return false;
            if (Beaming) { PutBeamAway(); return true; }
            if (waiting) return true;
            if (Carrying != null) { LoadOrPutDown(); return true; }
            if (aimTool != null) { aimTool.Take(); aimTool = null; return true; }
            if (aimSpot != null && aimSpot.press != null && aimPart == null && aimWreck == null) { aimSpot.press(); return true; }
            if (aimThing != null) return true;
            if (aimWild != null && aimWild.piece == Offroad.Wilderness.WildPart.Piece.Trunk) { Notice.Show("Far too big to carry: cut it up with an axe, or drag it off with a winch"); return true; }
            if (aimPart == null)
            {
                if (aimWreck != null || VehicleSwitcher.Instance.InReach != null || !Offroad.Crafting.Workbench.Near(Me.transform.position)) return false;
                Offroad.Crafting.Workbench.Open();
                return true;
            }
            // Something lying beyond the vehicle you're standing at (a can you put down on its far side): E gets you in, not that.
            var at = VehicleSwitcher.Instance != null ? VehicleSwitcher.Instance.InReach : null;
            if (at != null && !at.isTrailer)
            {
                Vector3 body = Me.transform.position + Vector3.up;
                float toCar = Vector3.Distance(body, VehicleSwitcher.VehicleBounds(at).ClosestPoint(body));
                if (Vector3.Distance(body, aimPart.AimPoint) > toCar + 0.4f) return false;
            }
            var buried = aimPart.GetComponent<BuriedScrap>();
            if (buried != null && buried.DugOut) { buried.Free(LocalPlayer()); return true; }
            if (buried != null && buried.Stuck) { Notice.Show($"It's stuck in the ground: needs about {buried.Breakout / 1000f:0.0} kN of pull. Hook a winch to it, or dig round it (T)"); return true; }
            if (aimPart.StrappedTo != null) { Notice.Show($"It's strapped down: hold {Hold} to undo the straps"); return true; }
            if (aimPart.Remote && aimPart.HeldBy >= 0) return true;
            PickUp(aimPart);
            return true;
        }

        /// <summary>The cart you look at while carrying something, if it's close enough to lift it onto.</summary>
        void AimCart(OnFootPlayer me)
        {
            aimCart = null; aimGrinder = false; aimStow = false;
            var cam = Camera.main;
            if (cam == null || Carrying == null || pushing != null) return;
            if (LooksToStow(me, cam)) { aimStow = true; return; }
            var gr = Grinder.Instance;
            if (gr != null && Grinder.Takes(Carrying) && Vector3.Distance(gr.Hopper, me.transform.position + Vector3.up * 0.7f) < 2.5f + Carrying.Size * 0.5f)
            {
                Vector3 to = gr.Hopper - cam.transform.position;
                aimGrinder = Vector3.Dot(to, cam.transform.forward) > 0f && Vector3.Cross(cam.transform.forward, to).magnitude < 1.1f;
                if (aimGrinder) return;
            }
            float best = 0.95f;
            foreach (var c in Offroad.Crafting.Handcart.All)
            {
                if (c.Part == null || !c.Parked) continue;
                if (Vector3.Distance(c.TrayPoint, me.transform.position + Vector3.up * 0.7f) > 2.4f + Carrying.Size * 0.5f) continue;
                Vector3 to = c.TrayPoint - cam.transform.position;
                if (Vector3.Dot(to, cam.transform.forward) < 0f) continue;
                float off = Vector3.Cross(cam.transform.forward, to).magnitude;
                if (off < best) { best = off; aimCart = c; }
            }
        }

        /// <summary>Let go of what you carry: onto the cart you're looking at, or down where it is.</summary>
        void LoadOrPutDown()
        {
            var lp = Carrying; var cart = aimCart;
            if (AtStow) { HasSpot = false; PutDown(); lp.Deliver(); return; }
            if (AtGrinder) { HasSpot = false; PutDown(); Grinder.Instance.ThrowIn(lp); return; }
            if (cart == null || lp == null) { PutDown(); return; }
            string no = cart.WhyNot(lp);
            if (no != null) { Notice.Show(no); if (!grabbed) return; }
            HasSpot = false;
            PutDown();
            if (no == null && cart.Put(lp)) Notice.Show($"{lp.Spec?.name} is on the cart ({cart.Load:0} of {Offroad.Crafting.Handcart.MaxLoad:0} kg)");
        }

        public void PickUp(LoosePart lp)
        {
            Carrying = lp;
            lift = 0f;
            Turns = 0;
            lp.PickUp(LocalPlayer());
            Ignore(lp, true);
            float mass = lp.Spec != null ? lp.Spec.massKg : 30f;
            if (lp.TryGetComponent(out Offroad.Crafting.Handcart hc)) { Notice.Show($"Handcart: {hc.Load:0} of {Offroad.Crafting.Handcart.MaxLoad:0} kg. {Use} to let go"); return; }
            if (lp.DragOnly) { if (mass > 350f) Notice.Show($"{mass:0} kg. It isn't keen on moving. Try a winch"); return; }
            Notice.Show(mass > 80f ? $"Heavy: you can just about drag the {lp.Spec?.name}. {LiftHint} to raise or lower it, E to put it down." : $"Carrying the {lp.Spec?.name}. {LiftHint} to raise or lower it, E to put it down.");
        }

        public void PutDown()
        {
            var lp = Carrying;
            Carrying = null;
            OnFootPlayer.SpeedScale = 1f;
            if (lp == null) return;
            bool onSpot = HasSpot;
            HasSpot = false;
            HideMarker();
            Ignore(lp, false);
            lp.Drop();
            if (onSpot) SettleOnSpot(lp);
            else if (!lp.Remote && lp.Body != null) lp.Body.linearVelocity *= 0.3f;
        }

        void Ignore(LoosePart lp, bool on)
        {
            PassThrough(lp, null);
            var me = VehicleSwitcher.Instance != null ? VehicleSwitcher.Instance.player : null;
            if (me == null) return;
            cc ??= me.GetComponent<CharacterController>();
            if (cc == null) return;
            foreach (var c in lp.GetComponentsInChildren<Collider>()) if (c != null) Physics.IgnoreCollision(cc, c, on);
        }

        // ------------------------------------------------------------------ screen

        GUIStyle box, bold;

        void OnGUI()
        {
            if (Me == null || Closed) return;
            Ui.Begin();
            if (box == null)
            {
                box = new GUIStyle(GUI.skin.box) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true };
                box.normal.textColor = Color.white;
                bold = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
                bold.normal.textColor = Color.white;
            }
            var cam = Camera.main;
            if (AtABuild && Event.current.type == EventType.Repaint)
            {
                float mx = Ui.W * 0.5f, my = Ui.H * 0.5f;
                GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(new Rect(mx - 4f, my - 4f, 8f, 8f), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, 0.95f); GUI.DrawTexture(new Rect(mx - 2f, my - 2f, 4f, 4f), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            string text = null;
            float bar = -1f;
            string job = FuelText(out bar);
            if (job == null) job = BuildText(cam, out bar);
            if (job == null && Carrying == null) job = ToolText(out bar);
            if (job != null) { text = job; if (aimThing != null && aimThing.kind == Offroad.Wilderness.WildKind.Rock && cam != null) Dot(cam, aimThing.pos); }
            else if (pushing != null && Carrying != null) text = $"Handcart: {pushing.Load:0} of {Offroad.Crafting.Handcart.MaxLoad:0} kg\n{Use}  let go" + (LoosePart.InDropZone(pushing.transform.position) && pushing.Cargo.Count > 0 ? " and it unloads here" : "");
            else if (AtStow) text = $"{Carrying.Spec?.name}, {Carrying.Kg:0} kg\n" + (grabbed ? "Let go" : $"{Use}") + (Carrying.IsMaterial ? "  put it in your stock" : "  put it on the parts shelf");
            else if (AtGrinder) text = $"{Carrying.Spec?.name}, {Carrying.Kg:0} kg\n" + (grabbed ? "Let go" : $"{Use}") + $"  throw it in the grinder: {Offroad.Garage.Scrap.YieldText(Carrying.Spec, Carrying.condition, Grinder.Share)}";
            else if (Carrying != null && aimCart != null)
            {
                string no = aimCart.WhyNot(Carrying);
                text = $"{Carrying.Spec?.name}, {Carrying.Kg:0} kg\n" + (no ?? (grabbed ? "Let go" : $"{Use}") + $"  put it on the cart ({aimCart.Load:0} of {Offroad.Crafting.Handcart.MaxLoad:0} kg)");
            }
            else if (Carrying != null && Carrying.DragOnly) text = $"Dragging: {Carrying.Spec?.name}, {Carrying.Spec?.massKg:0} kg\nLet go to leave it here";
            else if (Carrying != null)
            {
                var truck = Carrying.VehicleUnder();
                string where = HasSpot ? "set it down on the green spot" : TooHigh ? "put it down (too high to lift it up there)" : "put it down";
                text = $"Carrying: {Carrying.Spec?.name}.   {Use} or {Hold.Replace("left click", "click")}  {where}" + (truck != null ? $" in the {truck.displayName}" : "") +
                       $"\nLook where it should go.   {LiftHint}  higher / lower.   {Turn}  turn it" +
                       (Carrying.GoesInAt(Carrying.Centre) ? "   (on the garage floor: it goes in your stock)" : "");
            }
            else if (aimWreck != null)
            {
                var pt = aimWreck.points[aimPoint];
                var spec = PartCatalog.Get(pt.partId);
                text = pt.title != null ? $"{pt.title}\nHold {Hold}: {pt.verb}" : $"{spec?.name}  ({VehiclePart.Describe(pt.condition)})\n" + (Offroad.Tools.Hotbar.Has(Offroad.Tools.Tool.Wrench) ? $"Hold {Hold}: unbolt it" : "Needs a wrench");
                bar = pt.progress;
                if (cam != null) Nuts(cam, aimWreck.WorldPoint(aimPoint), pt.progress);
            }
            else if (aimPart != null)
            {
                var spec = aimPart.Spec;
                var under = aimPart.StrappedTo != null ? aimPart.StrappedTo : aimPart.VehicleUnder();
                string what = aimPart.StrappedTo != null ? $"Strapped down.   Hold {Hold}: undo the straps"
                            : under != null ? $"{Use}  pick it up.   Hold {Hold}: strap it down to the {under.displayName}"
                            : aimPart.IsBundle ? $"{Use}  pick it up.   Put it on the rack in the garage to add it to your stock"
                            : Junk.Is(aimPart.partId) ? $"{Use}  pick it up.   " + (aimPart.partId == Junk.Planks ? $"On the rack in the garage it gives {Offroad.Garage.Scrap.YieldText(spec, aimPart.condition)}" : $"Grinder: {Offroad.Garage.Scrap.YieldText(spec, aimPart.condition, Grinder.Share)}")
                            : $"{Use}  pick it up.   Parts shelf in the garage: keep it.   Grinder: break it down for materials";
                if (aimPart.TryGetComponent(out Offroad.Crafting.Handcart cart)) what = $"{cart.Load:0} of {Offroad.Crafting.Handcart.MaxLoad:0} kg aboard.   {Use}  take the handles" + (under != null ? $".   Hold {Hold}: strap it down" : "") + (cart.Cargo.Count == 0 ? "\nCarry something to it to load it" : "");
                else if (aimPart.IsJobItem) what = Offroad.Town.CreekPull.AimText(aimPart);
                else if (aimPart.Keep) what = $"{Use}  pick it up.   Lay it under a stuck wheel";
                else if (aimPart.Cart != null) what = $"{Use}  take it off the cart";
                text = $"{spec?.name}  ({aimPart.Describe})\n{what}";
                var stuck = aimPart.GetComponent<BuriedScrap>();
                if (stuck != null && stuck.Stuck) text = $"{spec?.name}  ({aimPart.Describe})\n{stuck.Describe()}";
                if (aimPart.strapProgress > 0f) bar = aimPart.strapProgress;
                if (cam != null) Dot(cam, aimPart.AimPoint);
            }
            if (text == null && aimSpot != null) { text = aimSpot.text(); if (aimSpot.progress > 0f) bar = aimSpot.progress; if (cam != null) Dot(cam, aimSpot.at); }
            if (text == null && Carrying == null && Offroad.Crafting.Workbench.Near(Me.transform.position)) text = $"Workbench\n{Use}  make something";
            if (text == null) return;
            float w = 600f, h = Carrying != null ? 70f : 52f, x = (Ui.W - w) * 0.5f, y = AtABuild ? Ui.H * 0.79f : Ui.H * 0.62f;   // at a build, out of the way of what you're fitting
            GUI.Box(new Rect(x, y, w, h), text, box);
            if (bar >= 0f)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.2f);
                GUI.DrawTexture(new Rect(x + 40, y + h + 4, w - 80, 8), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 0.7f, 0.2f);
                GUI.DrawTexture(new Rect(x + 40, y + h + 4, (w - 80) * Mathf.Clamp01(bar), 8), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }

        static void Dot(Camera cam, Vector3 at)
        {
            Vector3 s = cam.WorldToScreenPoint(at);
            if (s.z <= 0f) return;
            GUI.color = new Color(0.4f, 0.9f, 1f, 0.9f);
            Vector2 c = Ui.At(s);
            GUI.DrawTexture(new Rect(c.x - 14f, c.y - 14f, 28f, 28f), GarageBuilder.GlowTexture);
            GUI.color = Color.white;
        }

        /// <summary>The nuts ringed round the point: each spins out and fades as it comes off.</summary>
        void Nuts(Camera cam, Vector3 at, float progress)
        {
            Vector3 s = cam.WorldToScreenPoint(at);
            if (s.z <= 0f) return;
            Vector2 c = Ui.At(s);
            int n = Mathf.Max(1, BoltTuning.NutsPerPart);
            for (int k = 0; k < n; k++)
            {
                float f = Mathf.Clamp01(progress * n - k);
                bool turning = working && f > 0f && f < 1f;
                Vector2 p = c + new Vector2(Mathf.Cos(k * Mathf.PI * 2f / n), Mathf.Sin(k * Mathf.PI * 2f / n)) * (16f + (1f - f) * 24f);
                float size = 14f + (turning ? 4f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 20f)) : 0f);
                GUI.color = new Color(Mathf.Lerp(1f, 0.6f, f), Mathf.Lerp(0.45f, 0.95f, f), 0.3f, Mathf.Lerp(0.25f, 1f, f));
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(turning ? -Time.unscaledTime * 720f : k * 15f, p * Ui.Scale);
                GUI.DrawTexture(new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size), GarageBuilder.NutTexture);
                GUI.matrix = m;
            }
            GUI.color = Color.white;
        }
    }
}
