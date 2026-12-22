using System;
using System.Collections.Generic;
using System.IO;
using Offroad.Net;
using Offroad.Player;
using Offroad.Soil;
using Offroad.Terrain;
using Offroad.Vehicle;
using Offroad.World;
using UnityEngine;

namespace Offroad.UI
{
    /// <summary>
    /// In-game tuning panel (F2, the ` key, or Start on a controller). Every number on it changes the
    /// game live while you drive. "Save" writes the truck, tyre and world numbers to
    /// OffroadPrototype/Tweaks/devmenu.json, and they load again every time you press Play.
    /// Soil changes edit the soil files themselves, so they stay without saving.
    /// To add a new slider, add one line in BuildTweaks().
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class DevMenu : MonoBehaviour
    {
        /// <summary>Tests turn this off so your saved tweaks never change their results.</summary>
        public static bool LoadSavedOnStart = true;

        public PickupTruck truck;
        public TerrainTool tool;
        public ChaseCamera chaseCamera;

        public bool Open { get; private set; }

        class Tweak
        {
            public string tab, key, label, format;
            public float min, max;
            public bool whole, persist = true;
            public string[] options;           // set = draw as buttons, value is the chosen index
            public Func<bool> visible;
            public Func<float> get;
            public Action<float> set;
            public float defaultValue;
        }

        [Serializable]
        class SavedTweaks
        {
            public List<string> keys = new List<string>();
            public List<float> values = new List<float>();
        }

        static readonly string[] Tabs = { "Places", "You", "Co-op", "Tyres", "Truck", "Engine", "Suspension", "Soils", "World" };
        readonly List<Tweak> tweaks = new List<Tweak>();
        int tab;
        int padPick;
        string joinAddress = "127.0.0.1";
        Vector2 scroll;
        Rect window = new Rect(0, 0, 470, 640);
        string status = "";
        float statusTime;
        GUIStyle small;

        static string SavePath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Tweaks", "devmenu.json"));

        void Start()
        {
            if (truck == null && VehicleSwitcher.Instance != null) truck = VehicleSwitcher.Instance.Current;
            if (truck == null) truck = FindAnyObjectByType<PickupTruck>();
            if (tool == null) tool = FindAnyObjectByType<TerrainTool>();
            if (chaseCamera == null) chaseCamera = FindAnyObjectByType<ChaseCamera>();
            window.x = Ui.W - window.width - 12;
            window.y = 12;
            BuildTweaks();
            foreach (var t in tweaks) t.defaultValue = t.get();
            if (LoadSavedOnStart) LoadSaved(quiet: true);
        }

        void OnDestroy() => Time.timeScale = 1f;

        /// <summary>Adds the menu to any scene with a truck, so old scenes get it without being rebuilt.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => AutoInstall();

        static void AutoInstall()
        {
            if (FindAnyObjectByType<DevMenu>() != null || FindAnyObjectByType<PickupTruck>() == null) return;
            new GameObject("DevMenu").AddComponent<DevMenu>();
        }

        void Update()
        {
            var input = InputReader.Instance;
            if (input != null && input.DevMenuPressed) Open = !Open;
            if (Open && input != null) PadNavigation(input);
            if (chaseCamera != null) chaseCamera.MenuOpen = Open;
            if (tool != null) tool.Blocked = Open;

            // Follow the truck you are driving (on foot, keep showing the last one).
            var sw = VehicleSwitcher.Instance;
            if (sw != null && sw.Current != null && sw.Current != truck)
            {
                truck = sw.Current;
                tweaks.Clear();
                BuildTweaks();
                foreach (var t in tweaks) t.defaultValue = t.get();
            }
        }

        // ------------------------------------------------------------------ the list of everything tunable

        void BuildTweaks()
        {
            var t = truck;
            if (t == null) return;

            // ---- Tyres ----
            Options("Tyres", "tyres.size", "Size", Names(TyreCatalog.Sizes), () => t.tyreSize, v => { t.tyreSize = (int)v; t.ApplyTyres(); });
            Options("Tyres", "tyres.tread", "Tread", Names(t.Treads), () => t.tyreTread, v => { t.tyreTread = (int)v; t.ApplyTyres(); });
            Add("Tyres", "tyres.psi", "Pressure (psi)", 8f, 45f, "0", () => t.tyrePressureKPa / 6.895f,
                v => { t.tyrePressureKPa = v * 6.895f; t.ApplyTyres(); });
            for (int i = 0; i < t.Treads.Length; i++)
            {
                var tr = t.Treads[i];
                int index = i;
                string k = "tread." + tr.name + ".";
                Func<bool> shown = () => t.tyreTread == index;
                Add("Tyres", k + "dry", "  Grip on hard ground", 0.5f, 1.5f, "0.00", () => tr.dryGrip, v => tr.dryGrip = v).visible = shown;
                Add("Tyres", k + "bite", "  Bite in soft ground", 0.3f, 2f, "0.00", () => tr.softBite, v => tr.softBite = v).visible = shown;
                Add("Tyres", k + "clean", "  Mud cleaning (1 = never clogs)", 0.2f, 1f, "0.00", () => tr.mudClean, v => tr.mudClean = v).visible = shown;
                Add("Tyres", k + "roll", "  Rolling drag", 0.5f, 2f, "0.00", () => tr.rolling, v => tr.rolling = v).visible = shown;
                Add("Tyres", k + "corner", "  Cornering stiffness", 4f, 14f, "0.0", () => tr.cornering, v => tr.cornering = v).visible = shown;
            }

            // ---- Truck ----
            Add("Truck", "body.mass", "Mass (kg)", 400f, 4500f, "0", () => t.mass, v => { t.mass = v; t.ApplyBody(); });
            Add("Truck", "body.comY", "Centre of mass height (m)", 0.4f, 1.3f, "0.00", () => t.centerOfMass.y,
                v => { t.centerOfMass.y = v; t.ApplyBody(); });
            Add("Truck", "body.comZ", "Centre of mass forward (m)", -0.6f, 0.9f, "0.00", () => t.centerOfMass.z,
                v => { t.centerOfMass.z = v; t.ApplyBody(); });
            Add("Truck", "body.drag", "Air drag area", 0.5f, 3f, "0.00", () => t.dragArea, v => t.dragArea = v);
            Add("Truck", "steer.max", "Max steering angle", 20f, 45f, "0", () => t.maxSteerAngle, v => t.maxSteerAngle = v);
            Add("Truck", "steer.speed", "Steering speed (deg/s)", 40f, 300f, "0", () => t.steerSpeed, v => t.steerSpeed = v);
            Add("Truck", "steer.fast", "Steering left at 100 km/h", 0.1f, 1f, "0.00", () => t.highSpeedSteer, v => t.highSpeedSteer = v);
            Add("Truck", "brake.front", "Front brake torque", 1000f, 8000f, "0", () => t.frontLeft.maxBrakeTorque,
                v => t.frontLeft.maxBrakeTorque = t.frontRight.maxBrakeTorque = v);
            Add("Truck", "brake.rear", "Rear brake torque", 500f, 6000f, "0", () => t.rearLeft.maxBrakeTorque,
                v => t.rearLeft.maxBrakeTorque = t.rearRight.maxBrakeTorque = v);
            Add("Truck", "brake.share", "Brake balance (front share)", 0.4f, 0.8f, "0.00", () => t.brakeFrontShare, v => t.brakeFrontShare = v);
            Add("Truck", "brake.hand", "Handbrake torque", 0f, 8000f, "0", () => t.handbrakeTorque, v => t.handbrakeTorque = v);

            // ---- Engine and gearbox ----
            Add("Engine", "eng.scale", "Engine torque x", 0.3f, 3f, "0.00", () => t.engineTorqueScale, v => t.engineTorqueScale = v);
            Add("Engine", "eng.redline", "Redline (rpm)", 4000f, 8000f, "0", () => t.redlineRpm, v => t.redlineRpm = v);
            Add("Engine", "eng.stall", "Converter stall (rpm)", 1200f, 3500f, "0", () => t.stallRpm, v => t.stallRpm = v);
            Add("Engine", "eng.mult", "Converter torque boost", 1f, 3f, "0.00", () => t.stallTorqueRatio, v => t.stallTorqueRatio = v);
            Add("Engine", "eng.brake", "Engine braking", 0f, 250f, "0", () => t.engineBraking, v => t.engineBraking = v);
            Add("Engine", "gear.final", "Axle ratio", 3f, 5.5f, "0.00", () => t.finalDrive, v => t.finalDrive = v);
            Add("Engine", "gear.low", "Low range ratio", 1.5f, 5f, "0.00", () => t.lowRangeRatio, v => t.lowRangeRatio = v);
            Add("Engine", "gear.eff", "Driveline efficiency", 0.6f, 1f, "0.00", () => t.drivelineEfficiency, v => t.drivelineEfficiency = v);
            Add("Engine", "gear.shift", "Shift time (s)", 0.05f, 1f, "0.00", () => t.shiftTime, v => t.shiftTime = v);
            Add("Engine", "gear.hold", "Min time in a gear (s)", 0f, 2f, "0.00", () => t.minTimeInGear, v => t.minTimeInGear = v);
            Add("Engine", "gear.lowTop", "Top gear in 4L", 1f, 10f, "0", () => t.maxGearInLow, v => t.maxGearInLow = (int)v).whole = true;

            // ---- Suspension ----
            AxlePair("front", "Front", t.frontLeft, t.frontRight);
            AxlePair("rear", "Rear", t.rearLeft, t.rearRight);
            Add("Suspension", "arb.front", "Front anti-roll bar", 0f, 80000f, "0", () => t.frontAntiRoll, v => t.frontAntiRoll = v);
            Add("Suspension", "arb.rear", "Rear anti-roll bar", 0f, 80000f, "0", () => t.rearAntiRoll, v => t.rearAntiRoll = v);
            Add("Suspension", "susp.soak", "Soak up hard hits (0 = trampoline)", 0f, 1f, "0.00", () => RaycastWheel.SoakUp, v => RaycastWheel.SoakUp = v);
            Add("Engine", "fuel.needed", "Vehicles need fuel (0 = no, 1 = yes)", 0f, 1f, "0", () => FuelSystem.Needed ? 1f : 0f, v => FuelSystem.Needed = v > 0.5f);
            Add("Engine", "fuel.thirst", "Fuel burn x real life", 0f, 20f, "0.0", () => FuelSystem.Thirst, v => FuelSystem.Thirst = v);
            Add("Suspension", "wood.tough", "Timber toughness x", 0.2f, 5f, "0.0", () => Offroad.Vehicle.Parts.WoodStress.Toughness, v => Offroad.Vehicle.Parts.WoodStress.Toughness = v);
            Add("Suspension", "tack.hold", "Tacked joints hold x", 0.2f, 5f, "0.0", () => Offroad.Vehicle.Parts.TackStress.Hold, v => Offroad.Vehicle.Parts.TackStress.Hold = v);
            Add("Suspension", "susp.damp", "Shock absorbers x (lower = bouncier)", 0.4f, 2.5f, "0.00", () => RaycastWheel.DampingScale, v => RaycastWheel.DampingScale = v);
            Add("Suspension", "susp.settle", "Settle after a reset (s)", 0f, 3f, "0.0", () => PickupTruck.SettleSeconds, v => PickupTruck.SettleSeconds = v);
            Add("Suspension", "susp.still", "Extra damping when stopped x", 1f, 3f, "0.00", () => PickupTruck.StillDamping, v => PickupTruck.StillDamping = v);

            // ---- Soils (edit the soil assets directly) ----
            Add("Soils", "feel.sink", "Momentum: seconds the soil takes to give way", 0f, 0.5f, "0.00", () => RaycastWheel.SinkTime, v => RaycastWheel.SinkTime = v);
            Add("Soils", "feel.drag", "Soil drag x (all soils)", 0.1f, 1.5f, "0.00", () => RaycastWheel.SoilDragScale, v => RaycastWheel.SoilDragScale = v);
            Add("World", "sound.volume", "Sound volume", 0f, 1f, "0.00", () => Offroad.Audio.Sfx.Volume, v => Offroad.Audio.Sfx.Volume = v);
            Add("Soils", "feel.overlay", "Softness overlay (0 off, 1 on)", 0f, 1f, "0", () => SoftnessOverlay.On ? 1f : 0f, v => SoftnessOverlay.On = v > 0.5f).whole = true;
            Add("Soils", "feel.rumble", "Controller rumble (0 off, 1 on)", 0f, 1f, "0", () => InputReader.RumbleOn ? 1f : 0f, v => InputReader.RumbleOn = v > 0.5f).whole = true;
            foreach (var soil in DeformableTerrain.AllSoils()) SoilTweaks(soil);

            // ---- World ----
            Add("World", "world.timescale", "Game speed (slow motion < 1)", 0.1f, 1f, "0.00", () => Time.timeScale, v => Time.timeScale = v).persist = false;
            if (tool != null)
            {
                Add("World", "tool.rate", "Shovel speed (m/s)", 0.1f, 3f, "0.00", () => tool.rate, v => tool.rate = v);
                Add("World", "tool.radius", "Shovel size (m)", tool.minRadius, tool.maxRadius, "0.0", () => tool.radius, v => tool.radius = v);
                Add("World", "garage.nut", "Garage: seconds per nut (wrench)", 0.1f, 3f, "0.00", () => Offroad.Garage.BoltTuning.SecondsPerNut, v => Offroad.Garage.BoltTuning.SecondsPerNut = v);
                Add("World", "garage.ratchet", "Garage: ratchet speed (x wrench)", 1f, 6f, "0.0", () => Offroad.Garage.BoltTuning.RatchetSpeed, v => Offroad.Garage.BoltTuning.RatchetSpeed = v);
                Add("World", "garage.impact", "Garage: impact gun speed (x wrench)", 1f, 15f, "0.0", () => Offroad.Garage.BoltTuning.ImpactSpeed, v => Offroad.Garage.BoltTuning.ImpactSpeed = v);
            }
            if (chaseCamera != null)
                Add("World", "cam.dist", "Camera distance", chaseCamera.minDistance, chaseCamera.maxDistance, "0.0",
                    () => chaseCamera.distance, v => chaseCamera.distance = v);
            var who = VehicleSwitcher.Instance != null ? VehicleSwitcher.Instance.player : null;
            if (who != null)
            {
                Add("World", "foot.walk2", "Walk speed (m/s)", 1f, 10f, "0.0", () => who.walkSpeed, v => who.walkSpeed = v);
                Add("World", "foot.run2", "Run speed (m/s)", 2f, 20f, "0.0", () => who.sprintSpeed, v => who.sprintSpeed = v);
                Add("World", "foot.jump", "Jump height (m)", 0.2f, 4f, "0.0", () => who.jumpHeight, v => who.jumpHeight = v);
                Add("World", "foot.reach", "Get-in distance (m)", 0.5f, 5f, "0.0", () => VehicleSwitcher.Instance.reach, v => VehicleSwitcher.Instance.reach = v);
            }
        }

        void AxlePair(string key, string name, RaycastWheel l, RaycastWheel r)
        {
            string k = "susp." + key + ".";
            Add("Suspension", k + "spring", name + " spring (N/m)", 10000f, 120000f, "0", () => l.springRate, v => l.springRate = r.springRate = v);
            Add("Suspension", k + "bump", name + " bump damping", 500f, 15000f, "0", () => l.bumpDamping, v => l.bumpDamping = r.bumpDamping = v);
            Add("Suspension", k + "rebound", name + " rebound damping", 500f, 20000f, "0", () => l.reboundDamping, v => l.reboundDamping = r.reboundDamping = v);
            Add("Suspension", k + "travel", name + " travel (m)", 0.1f, 0.6f, "0.00", () => l.travel, v => l.travel = r.travel = v);
        }

        void SoilTweaks(SoilType s)
        {
            string k = "soil." + s.name + ".";
            void S(string f, string label, float min, float max, string fmt, Func<float> get, Action<float> set)
            {
                var tw = Add("Soils", k + f, s.name + ": " + label, min, max, fmt, get, v => { set(v); foreach (var g in DeformableTerrain.All) g.RefreshSoils(); });
                tw.persist = false;
                tw.visible = () => soilsShowAll || UnderWheels(s.name);
            }
            S("kphi", "stiffness k-phi", 50f, 6000f, "0", () => s.kphi, v => s.kphi = v);
            S("kc", "stiffness kc", 0f, 100f, "0.0", () => s.kc, v => s.kc = v);
            S("n", "sinkage exponent n", 0.05f, 1.2f, "0.00", () => s.n, v => s.n = v);
            S("c", "cohesion (kPa)", 0f, 100f, "0.0", () => s.cohesionKPa, v => s.cohesionKPa = v);
            S("phi", "friction angle", 0f, 45f, "0", () => s.frictionAngleDeg, v => s.frictionAngleDeg = v);
            S("bite", "tread bite", 0.5f, 3f, "0.00", () => s.treadBite, v => s.treadBite = v);
            S("mu", "rubber grip", 0.2f, 1.2f, "0.00", () => s.tyreFriction, v => s.tyreFriction = v);
            S("roll", "rolling drag", 0f, 0.1f, "0.000", () => s.tyreRollingResistance, v => s.tyreRollingResistance = v);
            S("sticky", "stickiness", 0f, 1f, "0.00", () => s.stickiness, v => s.stickiness = v);
            S("dig", "spin digging", 0f, 0.03f, "0.000", () => s.excavationRate, v => s.excavationRate = v);
            S("dozer", "bulldozing drag", 0f, 1.5f, "0.00", () => s.bulldozeFactor, v => s.bulldozeFactor = v);
            S("side", "soil pushed aside", 0f, 1f, "0.00", () => s.displacedFraction, v => s.displacedFraction = v);
            S("peak", "slip at peak grip", 0.05f, 0.5f, "0.00", () => s.peakSlip, v => s.peakSlip = v);
            S("slide", "grip kept sliding", 0.3f, 1f, "0.00", () => s.slideGrip, v => s.slideGrip = v);
            S("packgrip", "extra grip once packed", 0f, 0.6f, "0.00", () => s.packedGrip, v => s.packedGrip = v);
            S("speeddrag", "wet drag per m/s", 0f, 0.2f, "0.000", () => s.speedDrag, v => s.speedDrag = v);
            S("ripple", "ripple height (m)", 0f, 0.12f, "0.000", () => s.rippleHeight, v => s.rippleHeight = v);
            S("ripplelen", "ripple spacing (m)", 0.3f, 2f, "0.00", () => s.rippleLength, v => s.rippleLength = v);
        }

        Tweak Add(string tabName, string key, string label, float min, float max, string format, Func<float> get, Action<float> set)
        {
            // Truck settings are saved per kind of truck, so the micro truck never loads the pickup's engine.
            if (truck != null && (tabName == "Tyres" || tabName == "Truck" || tabName == "Engine" || tabName == "Suspension")) key = truck.tuningKey + key;
            var tw = new Tweak { tab = tabName, key = key, label = label, min = min, max = max, format = format, get = get, set = set };
            tweaks.Add(tw);
            return tw;
        }

        void Options(string tabName, string key, string label, string[] options, Func<float> get, Action<float> set)
        {
            var tw = Add(tabName, key, label, 0, options.Length - 1, "0", get, set);
            tw.options = options;
            tw.whole = true;
        }

        static string[] Names(TyreSize[] list) { var r = new string[list.Length]; for (int i = 0; i < r.Length; i++) r[i] = list[i].name; return r; }
        static string[] Names(TyreTread[] list) { var r = new string[list.Length]; for (int i = 0; i < r.Length; i++) r[i] = list[i].name; return r; }

        // ------------------------------------------------------------------ drawing

        void OnGUI()
        {
            if (!Open || truck == null) return;
            Ui.Begin();
            window.x = Mathf.Clamp(window.x, 0f, Mathf.Max(0f, Ui.W - 80f));
            small ??= new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 12 };
            window = GUI.Window(4242, window, DrawWindow, $"Dev menu: {truck.displayName}  (F2 to close)");
        }

        void DrawWindow(int id)
        {
            tab = GUILayout.Toolbar(tab, Tabs);
            GUILayout.Space(4);
            scroll = GUILayout.BeginScrollView(scroll);

            if (Tabs[tab] == "Places") PlacesTab();
            if (Tabs[tab] == "You") YouTab();
            if (Tabs[tab] == "Co-op") CoopTab();
            if (Tabs[tab] == "Tyres") TyreInfo();
            if (Tabs[tab] == "Soils") SoilsHeader();

            foreach (var t in tweaks)
            {
                if (t.tab != Tabs[tab] || (t.visible != null && !t.visible())) continue;
                float value = t.get();
                if (t.options != null)
                {
                    GUILayout.Label(t.label);
                    int pick = GUILayout.SelectionGrid(Mathf.RoundToInt(value), t.options, 3);
                    if (pick != Mathf.RoundToInt(value)) t.set(pick);
                    GUILayout.Space(4);
                    continue;
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label(t.label, GUILayout.Width(240));
                GUILayout.Label(value.ToString(t.format), GUILayout.Width(60));
                if (GUILayout.Button("reset", GUILayout.Width(48))) { t.set(t.defaultValue); value = t.defaultValue; }
                GUILayout.EndHorizontal();
                float next = GUILayout.HorizontalSlider(value, t.min, t.max);
                if (t.whole) next = Mathf.Round(next);
                if (!Mathf.Approximately(next, value)) t.set(next);
                GUILayout.Space(2);
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save")) Save();
            if (GUILayout.Button("Load saved")) LoadSaved(quiet: false);
            if (GUILayout.Button("Reset all")) ResetAll();
            if (GUILayout.Button("Recover truck")) truck.Recover();
            GUILayout.EndHorizontal();
            if (Time.unscaledTime - statusTime < 4f) GUILayout.Label(status, small);
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }

        static bool soilsShowAll;

        /// <summary>Is this soil under any of the truck's wheels right now?</summary>
        bool UnderWheels(string soilName)
        {
            if (truck == null || truck.Wheels == null) return false;
            foreach (var w in truck.Wheels)
                if (w.Grounded && w.Surface != null && w.Surface.StartsWith(soilName)) return true;
            return false;
        }

        void SoilsHeader()
        {
            GUILayout.Label("Soil changes edit the soil files directly and stay after you stop playing. F1 shows what each tyre feels.", small);
            string under = "";
            if (truck != null && truck.Wheels != null)
                foreach (var w in truck.Wheels)
                {
                    string n = w.Grounded ? (w.Surface ?? "-").Replace(" (in water)", "") : "air";
                    if (!under.Contains(n)) under += (under.Length > 0 ? ", " : "") + n;
                }
            GUILayout.BeginHorizontal();
            GUILayout.Label("Under your wheels: " + (under.Length > 0 ? under : "-"));
            soilsShowAll = GUILayout.Toggle(soilsShowAll, " show every soil", GUILayout.Width(130));
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
        }

        void YouTab()
        {
            var o = Outfits.Get(Outfits.Mine);
            GUILayout.Label($"You are {o.name}: {o.blurb}", small);
            GUILayout.Space(6f);
            if (GUILayout.Button("Pick someone else", GUILayout.Width(220f), GUILayout.Height(34f))) { Open = false; CharacterPicker.Open(); }
            GUILayout.Label("Works on foot. In co-op the others see who you pick.", small);
            GUILayout.Space(10f);
            GUILayout.Label("Just build: fill your stock (only on this PC, each player presses it for themselves).", small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+1000 kg of every material", GUILayout.Width(220f), GUILayout.Height(34f))) { GiveMaterials(); Say("1000 kg of every material added: steel, timber, logs, rubber, copper, aluminium and the rest."); }
            if (GUILayout.Button("+4 of every part", GUILayout.Width(220f), GUILayout.Height(34f))) { Say($"{GiveParts()} kinds of part added to the bin, four of each."); }
            GUILayout.EndHorizontal();
        }

        void PlacesTab()
        {
            var list = MapPoints.Teleports;
            if (list.Count == 0) GUILayout.Label("This map has no teleport spots.", small);
            string group = null;
            int col = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p.group != group)
                {
                    if (col > 0) GUILayout.EndHorizontal();
                    col = 0;
                    group = p.group;
                    GUILayout.Space(4);
                    GUILayout.Label(group);
                }
                if (col == 0) GUILayout.BeginHorizontal();
                bool picked = padNav && i == padPick;
                if (picked) GUI.backgroundColor = new Color(1f, 0.8f, 0.2f);
                if (GUILayout.Button(p.name, GUILayout.Width(140))) GoTo(p);
                GUI.backgroundColor = Color.white;
                if (picked && Event.current.type == EventType.Repaint) KeepInView(GUILayoutUtility.GetLastRect());
                if (++col == 3) { GUILayout.EndHorizontal(); col = 0; }
            }
            if (col > 0) GUILayout.EndHorizontal();
            GUILayout.Space(8);
            GUILayout.Label("Ruts, digging and dumped soil stay until you reset them.", small);
            if (GUILayout.Button("Reset all ground (takes a few seconds)"))
            {
                if (CoopSession.Instance == null) DeformableTerrain.ResetAll();
                else if (!CoopSession.Instance.ResetGroundEverywhere()) return;
                Say("Ground reset to how the map was built.");
            }
        }

        // ------------------------------------------------------------------ controller

        bool padNav;

        /// <summary>With a controller: LB/RB switch tabs; on Places, the d-pad picks a spot and the bottom button goes there.</summary>
        void PadNavigation(InputReader input)
        {
            if (!input.UsingPad) { padNav = false; return; }
            padNav = true;
            if (input.MenuPrevTabPressed) tab = (tab + Tabs.Length - 1) % Tabs.Length;
            if (input.MenuNextTabPressed) tab = (tab + 1) % Tabs.Length;
            if (Tabs[tab] != "Places") return;
            int count = MapPoints.Teleports.Count;
            if (count == 0) return;
            if (input.MenuRightPressed) padPick++;
            if (input.MenuLeftPressed) padPick--;
            if (input.MenuDownPressed) padPick += 3;
            if (input.MenuUpPressed) padPick -= 3;
            padPick = Mathf.Clamp(padPick, 0, count - 1);
            if (input.MenuPickPressed) GoTo(MapPoints.Teleports[padPick]);
        }

        void KeepInView(Rect r)
        {
            float view = window.height - 130f;
            if (r.y < scroll.y) scroll.y = r.y - 24f;
            else if (r.yMax > scroll.y + view) scroll.y = r.yMax - view + 24f;
        }

        void CoopTab()
        {
            var input = InputReader.Instance;
            if (input != null)
                GUILayout.Label($"Controller: {input.PadName}" + (InputReader.DeviceChoice != "" ? $"\nThis window listens to: {InputReader.DeviceChoice} only" : ""), small);
            GUILayout.Space(6);
            var c = CoopSession.Instance;
            if (c == null) { GUILayout.Label("Co-op isn't set up in this scene.", small); return; }
            GUILayout.Label("Status: " + c.Status);
            GUILayout.Space(4);
            if (c.Mode == CoopSession.Role.Off)
            {
                if (GUILayout.Button("Host a game (this PC only)")) c.Host(false);
                if (GUILayout.Button("Host a game other PCs on my network can join")) c.Host(true);
                GUILayout.Label("Windows may ask whether to let the game through the firewall for the second one. Allow it on private networks.", small);
                GUILayout.Space(6);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Host's address", GUILayout.Width(110));
                joinAddress = GUILayout.TextField(joinAddress, GUILayout.Width(150));
                if (GUILayout.Button("Join", GUILayout.Width(80))) c.Join(joinAddress.Trim());
                GUILayout.EndHorizontal();
                GUILayout.Label("127.0.0.1 means a game hosted on this same PC.", small);
            }
            else if (GUILayout.Button(c.Mode == CoopSession.Role.Host ? "Stop hosting" : "Leave the game")) c.Leave();
            GUILayout.Space(8);
            GUILayout.Label("Quickest test: double-click \"Play co-op.bat\" in the Offroad folder. It opens two windows side by side, " +
                            "the left one hosting on keyboard and mouse, the right one joined and driven with a controller.", small);
        }

        void GoTo(MapPoints.Teleport p)
        {
            var sw = VehicleSwitcher.Instance;
            if (sw != null && sw.OnFoot && sw.player != null)
            {
                Vector3 at = p.position;
                at.y = DeformableTerrain.HeightAt(at, at.y) + 0.1f;
                sw.player.Teleport(at, p.yaw);
            }
            else if (truck != null) truck.TeleportTo(p.position, p.yaw);
            Say("Teleported to " + p.group + ": " + p.name);
        }

        void TyreInfo()
        {
            var size = truck.CurrentSize;
            var tread = truck.CurrentTread;
            float revsPerKm = 1000f / (2f * Mathf.PI * size.Radius);
            GUILayout.Label($"{size.name}:  {size.diameterIn:0.0}\" tall, {size.widthIn:0.0}\" wide, {size.massKg:0} kg each, {revsPerKm:0} turns per km. " +
                            $"Bigger tyres lift the truck and gear it taller; wider ones sink less.", small);
            GUILayout.Label($"{tread.name}: {tread.description}", small);
            GUILayout.Label("Low pressure = longer footprint for soft ground, but more drag and vaguer steering.", small);
            GUILayout.Space(4);
        }

        // ------------------------------------------------------------------ saving

        void Save()
        {
            var data = new SavedTweaks();
            foreach (var t in tweaks)
            {
                if (!t.persist) continue;
                data.keys.Add(t.key);
                data.values.Add(t.get());
            }
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
            File.WriteAllText(SavePath, JsonUtility.ToJson(data, true));
            Say("Saved. These load every time you press Play.");
        }

        void LoadSaved(bool quiet)
        {
            if (!File.Exists(SavePath)) { if (!quiet) Say("Nothing saved yet."); return; }
            var data = JsonUtility.FromJson<SavedTweaks>(File.ReadAllText(SavePath));
            if (data == null) return;
            var lookup = new Dictionary<string, float>();
            for (int i = 0; i < data.keys.Count && i < data.values.Count; i++) lookup[data.keys[i]] = data.values[i];
            foreach (var t in tweaks)
                if (t.persist && lookup.TryGetValue(t.key, out float v)) t.set(v);
            Say("Loaded saved tweaks.");
        }

        /// <summary>A dev shortcut for trying builds: 1000 kg of every material into this PC's stock.</summary>
        public static void GiveMaterials()
        {
            foreach (Offroad.Garage.MatKind m in Enum.GetValues(typeof(Offroad.Garage.MatKind))) Offroad.Garage.MaterialStock.Add(m, 1000f);
        }

        /// <summary>Four of every part that goes on a build, like new, into this PC's bin. Returns how many kinds.</summary>
        public static int GiveParts()
        {
            int n = 0;
            foreach (var s in Offroad.Vehicle.Parts.PartCatalog.All)
            {
                if (s.kind == Offroad.Vehicle.Parts.PartKind.Tube || Offroad.Vehicle.Parts.PartIds.IsDolly(s.id) || Offroad.Building.MountRules.For(s.kind) == null) continue;
                Offroad.Garage.PartsBin.Put(s.id, 1f, 4); n++;
            }
            return n;
        }

        void ResetAll()
        {
            foreach (var t in tweaks) t.set(t.defaultValue);
            Say("Back to the values the game started with. Press Save to keep them.");
        }

        void Say(string text) { status = text; statusTime = Time.unscaledTime; Debug.Log("[DevMenu] " + text); }
    }
}
