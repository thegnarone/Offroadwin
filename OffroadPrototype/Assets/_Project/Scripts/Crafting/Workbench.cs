using System;
using System.Collections.Generic;
using System.Linq;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Crafting
{
    /// <summary>One thing the workbench can make.</summary>
    public class Recipe
    {
        public string id, name, line, icon;
        public (MatKind mat, float kg)[] cost;
        public float seconds = 2.5f;
        /// <summary>You only need one, and you have it.</summary>
        public Func<bool> have;
        public Action make;
    }

    /// <summary>
    /// The bench in the corner of the garage. E at it opens one screen: tools on the left, things for out in the field
    /// in the middle with what you have in stock under them, parts for your builds on the right. Green is enough, red
    /// is how much you're short. Costs come out of your stock when the job is finished.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public class Workbench : MonoBehaviour
    {
        public static Workbench Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance.open;
        public static bool IsMaking => Instance != null && Instance.making != null;

        /// <summary>The bench top, on the map.</summary>
        public static Rect Bench { get { Vector3 s = SandboxTown.Shift; return new Rect(653f + s.x, 529.5f + s.z, 4f, 2f); } }
        static float G => SandboxTown.Ground;
        static Vector3 TownVice => new Vector3(656.3f, G + 1.02f, 529.85f);
        static Vector3 Vice => TownVice + SandboxTown.Shift;

        // ------------------------------------------------------------ bolting tools

        static bool ratchet, impact;
        public static bool Has(HandTool t) => t == HandTool.Wrench || Free || (t == HandTool.Ratchet ? ratchet : impact);
        public static HandTool BestTool => Has(HandTool.ImpactGun) ? HandTool.ImpactGun : Has(HandTool.Ratchet) ? HandTool.Ratchet : HandTool.Wrench;
        /// <summary>Which bolting tools you've made, a bit each (for saving).</summary>
        public static int HandBits { get => (ratchet ? 1 : 0) | (impact ? 2 : 0); set { ratchet = (value & 1) != 0; impact = (value & 2) != 0; } }

        /// <summary>The sandbox is for trying things: everything is free and the tools are already yours.</summary>
        public static bool Free => !VehicleSwitcher.ScratchStart;

        // ------------------------------------------------------------ what it makes

        static (MatKind, float)[] Cost(params (MatKind, float)[] c) => c;

        static Recipe ForTool(Tool t, string line, params (MatKind, float)[] cost) => new Recipe
        {
            id = "tool." + (int)t, icon = "tool." + (int)t, name = Hotbar.NameOf(t), line = line, cost = cost, have = () => Hotbar.Has(t), make = () => Hotbar.Give(t)
        };

        static Recipe ForBin(string part, string name, string line, float condition, params (MatKind, float)[] cost) => new Recipe
        {
            id = part, icon = part, name = name, line = line, cost = cost, seconds = 3.5f, make = () => { PartsBin.Put(part, condition); Notice.Show($"{name} made: it's on the shelf"); }
        };

        static Recipe ForFloor(string what, string name, string line, int count, float seconds, params (MatKind, float)[] cost) => new Recipe
        {
            id = what, icon = what, name = name, line = line, cost = cost, seconds = seconds, make = () =>
            {
                // On the garage floor, beside each other, wherever there is room.
                Vector3 at = SandboxTown.Home(662.3f, G + 0.12f, 521.5f);
                for (int i = 0; i < count; i++)
                {
                    for (int k = 0; k < 8 && Physics.CheckBox(at + Vector3.up * 0.45f, new Vector3(0.6f, 0.35f, 1f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore); k++) at.x += 1.3f;
                    Crafted.Make(what, at, Quaternion.Euler(0f, 180f, 0f));
                    at.x += 1.3f;
                }
                Notice.Show($"{name} made: on the garage floor");
            }
        };

        /// <summary>Logs in, squared timber out. A quarter goes to sawdust.</summary>
        public const float SawLogs = 40f, SawTimber = 30f;

        static List<Recipe> tools, field, builds, saw;
        public static List<Recipe> SawRecipes => saw ??= new List<Recipe>
        {
            new Recipe { id = "saw.timber", icon = "saw.timber", name = "Saw timber", line = $"{SawTimber:0} kg of beams to build with", cost = Cost((MatKind.Logs, SawLogs)), seconds = 3f, make = () => { MaterialStock.Add(MatKind.Timber, SawTimber); Notice.Show($"{SawTimber:0} kg of timber: draw with it on the stand"); } },
            ForBin(PartIds.PlankBed, "Plank bed", "Light, with boards all round", 1f, (MatKind.Timber, 22f), (MatKind.Steel, 2f)),
            ForFloor(Crafted.Ramp, "Plank ramps, a pair", "Drive up onto things", 2, 4f, (MatKind.Timber, 44f)),
            ForFloor(Crafted.Crib, "Cribbing, a pair", "Stack under a wheel to lift it", 2, 2.5f, (MatKind.Timber, 22f)),
            ForFloor(Crafted.Sled, "Log sled", "Load it, then winch it home", 1, 4f, (MatKind.Timber, 44f), (MatKind.Steel, 2f)),
        };
        static Recipe WoodWheels() => new Recipe { id = PartIds.WheelWood, icon = PartIds.WheelWood, name = "Wooden wheels x2", line = "Wobbly, slow, nearly free", cost = Cost((MatKind.Timber, 18f), (MatKind.Steel, 2f)), seconds = 4f, make = () => { PartsBin.Put(PartIds.WheelWood, 1f); PartsBin.Put(PartIds.WheelWood, 1f); Notice.Show("Two wooden wheels made: they are on the shelf"); } };

        static List<Recipe> makeshift;
        /// <summary>Everything a first machine needs, rough and cheap: worse than the real parts, but you can have them on day one.</summary>
        public static List<Recipe> MakeshiftRecipes => makeshift ??= new List<Recipe>
        {
            ForBin(PartIds.RodFrontAxle, "Rod axle, steering", "Goes at the front. No springs", 1f, (MatKind.Steel, 8f)),
            ForBin(PartIds.RodRearAxle, "Rod axle, chain drive", "Goes at the back. The engine turns it", 1f, (MatKind.Steel, 10f)),
            ForBin(PartIds.Fork, "Steering fork", "One wheel that steers: the front of a trike", 1f, (MatKind.Steel, 5f)),
            WoodWheels(),
            ForBin(PartIds.PlankSeat, "Plank seat", "A board to sit on", 1f, (MatKind.Timber, 4f)),
            new Recipe { id = PartIds.PumpEngine, icon = PartIds.PumpEngine, name = "Pump engine", line = "7 hp. Light enough to lift on alone", cost = Cost((MatKind.Steel, 14f), (MatKind.Copper, 2f)), seconds = 5f, make = () => { PartsBin.Put(PartIds.PumpEngine, 0.9f); Notice.Show("Pump engine made: it's on the shelf. Pull the cord and pray"); } },
            ForBin(PartIds.TankSmall, "Mower tank", "Holds a little petrol", 1f, (MatKind.Steel, 3f)),
        };
        public static List<Recipe> ToolRecipes => tools ??= new List<Recipe>
        {
            ForTool(Tool.Shovel, "Dig, and sack gravel and sand", (MatKind.Steel, 4f), (MatKind.Logs, 3f)),
            ForTool(Tool.Axe, "Fell trees, cut logs", (MatKind.Steel, 3f), (MatKind.Logs, 3f)),
            ForTool(Tool.Pickaxe, "Split boulders into stone", (MatKind.Steel, 6f), (MatKind.Logs, 4f)),
            ForTool(Tool.ComeAlong, "A hand winch: hook a stump, crank, and pull out what's stuck", (MatKind.Steel, 6f)),
            ForTool(Tool.Torch, "Cut scrap up where it lies", (MatKind.Steel, 10f), (MatKind.Copper, 6f), (MatKind.Rubber, 3f)),
            new Recipe { id = "hand.ratchet", icon = "hand.ratchet", name = "Ratchet", line = "Bolts come off twice as fast", cost = Cost((MatKind.Steel, 8f), (MatKind.Rubber, 1f)), have = () => Has(HandTool.Ratchet), make = () => { ratchet = true; Notice.Show("Ratchet made: bolts come off twice as fast"); } },
            new Recipe { id = "hand.impact", icon = "hand.impact", name = "Impact gun", line = "Five times as fast. Very loud", cost = Cost((MatKind.Steel, 10f), (MatKind.Aluminium, 4f), (MatKind.Copper, 5f)), seconds = 4f, have = () => Has(HandTool.ImpactGun), make = () => { impact = true; Notice.Show("Impact gun made: five times as fast as the wrench"); } },
        };
        public static List<Recipe> FieldRecipes => field ??= new List<Recipe>
        {
            new Recipe { id = Crafted.Cart, icon = Crafted.Cart, name = "Handcart", line = $"Push up to {Handcart.MaxLoad:0} kg home on foot", cost = Cost((MatKind.Steel, 15f), (MatKind.Logs, 25f), (MatKind.Rubber, 6f)), seconds = 4f, make = MakeCart },
            new Recipe { id = Crafted.Mat, icon = Crafted.Mat, name = "Grip mats, a pair", line = "Lay them under stuck wheels", cost = Cost((MatKind.Rubber, 20f)), make = MakeMats },
            ForFloor(Crafted.Can, "Jerry can", $"Carries {Crafted.CanLitres:0} litres of petrol", 1, 2.5f, (MatKind.Steel, 5f)),
        };
        public static List<Recipe> BuildRecipes => builds ??= new List<Recipe>
        {
            ForBin(PartIds.TowTongue, "Tow tongue", "Makes a build a trailer", 1f, (MatKind.Steel, 8f)),
            ForBin(PartIds.TankFlat, "Car tank", "Forty litres and a bit", 0.9f, (MatKind.Steel, 10f)),
            ForBin(PartIds.LogBed, "Log bed", "Something to carry loads on", 1f, (MatKind.Logs, 60f), (MatKind.Steel, 5f)),
            ForBin(PartIds.BucketSeat, "Bucket seat", "Every machine needs one", 0.8f, (MatKind.Steel, 8f), (MatKind.Rubber, 3f)),
            ForBin(PartIds.SmallWinch, "Small winch", "Pulls you out, or things in", 0.9f, (MatKind.Steel, 25f), (MatKind.Copper, 8f)),
            ForBin(PartIds.SpringsHeavy, "Heavy springs", "One axle. Stiffer, for loads", 0.9f, (MatKind.Steel, 22f), (MatKind.Rubber, 2f)),
        };
        public static IEnumerable<Recipe> AllRecipes => ToolRecipes.Concat(FieldRecipes).Concat(MakeshiftRecipes).Concat(BuildRecipes).Concat(SawRecipes);

        static void MakeCart()
        {
            // Beside the bench, facing the door, wherever there's room.
            Vector3 at = SandboxTown.Home(662.3f, G + 0.06f, 526.6f);
            for (int i = 0; i < 6 && Physics.CheckBox(at + Vector3.up * 0.7f, new Vector3(0.5f, 0.5f, 1f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore); i++) at.x += 1.25f;
            Crafted.Make(Crafted.Cart, at, Quaternion.Euler(0f, 180f, 0f));
            Notice.Show("Handcart made: it's by the bench. Load it up out there, park it in here and it unloads");
        }

        static void MakeMats()
        {
            for (int i = 0; i < 2; i++) Crafted.Make(Crafted.Mat, SandboxTown.Home(660.4f + i * 0.8f, G + 0.15f + i * 0.1f, 529.6f), Quaternion.identity);
            Notice.Show("Two grip mats made: they're on the floor by the bench");
        }

        /// <summary>What you're short of, or null if you can make it.</summary>
        public static string Short(Recipe r)
        {
            if (Free) return null;
            string s = null;
            foreach (var (m, kg) in r.cost)
                if (MaterialStock.Kg(m) + 0.01f < kg) s = (s == null ? "" : s + ", ") + $"{Mathf.Ceil(kg - MaterialStock.Kg(m)):0} kg {MaterialStock.Name(m).ToLowerInvariant()}";
            return s;
        }

        /// <summary>Pay and make it, now. False if you're short or already have it.</summary>
        public static bool Make(Recipe r)
        {
            if ((r.have != null && r.have()) || Short(r) != null) return false;
            if (!Free) foreach (var (m, kg) in r.cost) MaterialStock.Take(m, kg);
            r.make();
            return true;
        }

        // ------------------------------------------------------------ opening and closing

        bool open; int openedAt;
        Recipe making; float madeTime, knock; int knocks;
        int col, row;
        ChaseCamera chase;

        public static void EnsureExists()
        {
            if (Instance == null) Instance = new GameObject("Workbench").AddComponent<Workbench>();
            ratchet = impact = false;
            Instance.BuildLook();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public static bool Near(Vector3 p)
        {
            if (Instance == null) return false;
            float dx = Mathf.Max(Bench.xMin - p.x, 0f, p.x - Bench.xMax), dz = Mathf.Max(Bench.yMin - p.z, 0f, p.z - Bench.yMax);
            return dx * dx + dz * dz < 1.7f * 1.7f && Mathf.Abs(p.y - G) < 1.5f && SandboxTown.GarageFloor.Contains(new Vector2(p.x, p.z));
        }

        public static void Open()
        {
            var w = Instance;
            var sw = VehicleSwitcher.Instance;
            if (w == null || w.open || sw == null || sw.player == null || VehicleSwitcher.Busy) return;
            w.open = true; w.openedAt = Time.frameCount;
            VehicleSwitcher.Busy = true;
            w.chase = FindAnyObjectByType<ChaseCamera>();
            if (w.chase != null) w.chase.PanelOpen = true;
            sw.player.enabled = false;
        }

        public void Close()
        {
            if (!open) return;
            open = false; making = null; queue.Clear();
            if (!GarageBuilder.Open) VehicleSwitcher.Busy = false;
            if (chase != null) chase.PanelOpen = false;
            var sw = VehicleSwitcher.Instance;
            if (sw != null && sw.player != null) sw.player.enabled = true;
        }

        /// <summary>Start making it (if you can).</summary>
        public void Begin(Recipe r)
        {
            if (r.have != null && r.have()) return;
            string no = Short(r);
            if (no != null) { Offroad.Audio.Sfx.At("clunk", Vice, 0.3f, 1.3f); return; }
            // Busy: it goes in line and gets made next, so no click is ever lost.
            if (making != null) { if (queue.Count < 9 && (r.have == null || !queue.Contains(r))) queue.Add(r); return; }
            making = r; madeTime = 0f; knock = 0f; knocks = 0;
        }

        void Update()
        {
            if (!open) return;
            var input = InputReader.Instance;
            var sw = VehicleSwitcher.Instance;
            if (GarageBuilder.Open || sw == null || !sw.OnFoot) { Close(); return; }
            float dt = Time.deltaTime;
            if (input != null && Time.frameCount > openedAt + 1)
            {
                if (input.InteractPressed || input.PadCancelPressed) { Close(); return; }
                var cols = new[] { ToolRecipes, FieldRecipes, MakeshiftRecipes, BuildRecipes, SawRecipes };
                if (input.MenuLeftPressed) col = (col + 4) % 5;
                if (input.MenuRightPressed) col = (col + 1) % 5;
                if (input.MenuUpPressed) row--;
                if (input.MenuDownPressed) row++;
                row = Mathf.Clamp(row, 0, cols[col].Count - 1);
                if (input.MenuPickPressed) Begin(cols[col][row]);
            }
            if (making == null) return;
            // Hammering away: knocks and sparks at the vice until it's done.
            madeTime += dt; knock -= dt;
            if (knock <= 0f)
            {
                knock = ++knocks % 4 == 0 ? 0.55f : 0.27f;
                Offroad.Audio.Sfx.At("clink", Vice, 0.7f, UnityEngine.Random.Range(0.72f, 0.9f), 3f);
                JoinFx.Sparks(Vice + Vector3.up * 0.1f, Vector3.up, 5);
            }
            if (madeTime < making.seconds) return;
            var r = making; making = null;
            if (!Make(r)) { NextInLine(); return; }
            Offroad.Audio.Sfx.At("pickup", Vice, 0.8f, 1f, 4f);
            JoinFx.Sparks(Vice + Vector3.up * 0.1f, Vector3.up, 18);
            NextInLine();
        }

        /// <summary>Clicked while the bench was busy: made one after another.</summary>
        readonly List<Recipe> queue = new List<Recipe>();
        public int Queued => queue.Count;
        void NextInLine() { while (queue.Count > 0 && making == null) { var q = queue[0]; queue.RemoveAt(0); Begin(q); } }

        // ------------------------------------------------------------ the look of the bench

        void BuildLook()
        {
            if (transform.childCount > 0) return;
            var g = ItemMesh.Make("Workbench things", m =>
            {
                Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
                var steel = PartMaterials.Steel; var black = PartMaterials.Black; var blue = Surfaces.Worn("Vice blue", new Color(0.1f, 0.22f, 0.42f), 0.35f, 0.2f, Surfaces.Bump.Grime, 0.6f);
                var board = Surfaces.Worn("Pegboard", new Color(0.5f, 0.38f, 0.22f), 0.15f, 0f, Surfaces.Bump.Grime, 0.5f);
                var wood = Surfaces.Worn("Bench handle", new Color(0.55f, 0.36f, 0.18f), 0.25f, 0f, Surfaces.Bump.Grime, 0.4f);
                // The vice, at the front edge of the bench.
                Vector3 v = TownVice - Vector3.up * 0.02f;
                m.Cyl(v + V(0f, 0.02f, 0f), 0.2f, 0.04f, blue);
                m.Box(v + V(0f, 0.1f, 0.03f), V(0.14f, 0.16f, 0.16f), blue);
                m.Box(v + V(0f, 0.12f, -0.11f), V(0.14f, 0.12f, 0.06f), blue);
                m.Box(v + V(0f, 0.19f, -0.045f), V(0.17f, 0.03f, 0.015f), steel); m.Box(v + V(0f, 0.19f, -0.085f), V(0.17f, 0.03f, 0.015f), steel);
                m.Bar(v + V(0f, 0.1f, 0f), v + V(0f, 0.1f, -0.26f), 0.03f, steel);
                m.Bar(v + V(-0.1f, 0.1f, -0.25f), v + V(0.1f, 0.1f, -0.25f), 0.014f, steel);
                // Things left on the bench.
                m.Box(V(654.1f, G + 1.1f, 530.6f), V(0.55f, 0.2f, 0.26f), Surfaces.Worn("Toolbox", new Color(0.55f, 0.09f, 0.06f), 0.4f, 0.1f, Surfaces.Bump.Grime, 0.5f), V(0f, 12f, 0f));
                m.Bar(V(654f, G + 1.24f, 530.64f), V(654.25f, G + 1.24f, 530.57f), 0.02f, black);
                m.Cyl(V(655.1f, G + 1.07f, 530.9f), 0.12f, 0.14f, steel);
                m.Bar(V(655.3f, G + 1.02f, 530f), V(655.62f, G + 1.02f, 530.12f), 0.03f, wood); m.Box(V(655.64f, G + 1.03f, 530.13f), V(0.05f, 0.05f, 0.13f), black, V(0f, 20f, 0f));
                // The pegboard on the back wall: painted outlines for tools that aren't there yet are a job for later.
                m.Box(V(655f, G + 2f, 531.66f), V(3.4f, 1.15f, 0.03f), board);
                for (int i = 0; i < 6; i++) { float x = 653.7f + i * 0.24f, h = 0.2f + i * 0.045f; m.Bar(V(x, G + 2.4f, 531.62f), V(x, G + 2.4f - h, 531.62f), 0.022f, steel); m.Cyl(V(x, G + 2.4f, 531.62f), 0.055f, 0.02f, steel, V(90f, 0f, 0f)); }
                for (int i = 0; i < 4; i++) { float x = 655.4f + i * 0.2f; m.Bar(V(x, G + 2.3f, 531.62f), V(x, G + 2.16f, 531.62f), 0.035f, i % 2 == 0 ? blue : wood); m.Bar(V(x, G + 2.16f, 531.62f), V(x, G + 1.98f, 531.62f), 0.012f, steel); }
                m.Turned(V(656.35f, G + 2.05f, 531.6f), black, V(90f, 0f, 0f), new Vector2(0.13f, -0.02f), new Vector2(0.2f, -0.02f), new Vector2(0.2f, 0.02f), new Vector2(0.13f, 0.02f), new Vector2(0.13f, -0.02f));
                // A lamp on a cord.
                m.Bar(V(655.6f, G + 4.8f, 530.2f), V(655.6f, G + 2.75f, 530.2f), 0.012f, black);
                m.Turned(V(655.6f, G + 2.6f, 530.2f), blue, Vector3.zero, new Vector2(0.24f, 0f), new Vector2(0.06f, 0.14f), new Vector2(0.03f, 0.18f));
                m.Cyl(V(655.6f, G + 2.61f, 530.2f), 0.09f, 0.06f, PartMaterials.Lamp);
            });
            g.transform.SetParent(transform, false);
            g.transform.position = SandboxTown.Shift;   // drawn where it stands in town
            var lamp = new GameObject("Bench lamp").AddComponent<Light>();
            lamp.transform.SetParent(transform, false);
            lamp.transform.position = SandboxTown.Home(655.6f, G + 2.5f, 530.1f);
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.86f, 0.66f);
            lamp.range = 9f;
            lamp.shadows = LightShadows.None;
            lamp.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            lamp.intensity = 350000f;   // the camera is set for daylight, so a lamp needs daylight strength to show
            Offroad.World.LampWake.On(lamp);
        }

        // ------------------------------------------------------------ on the screen

        static readonly Color Ink = new Color(0.93f, 0.92f, 0.88f), Dim = new Color(0.66f, 0.68f, 0.68f), Amber = new Color(1f, 0.72f, 0.2f), Good = new Color(0.5f, 0.88f, 0.5f), Bad = new Color(1f, 0.5f, 0.42f);
        static readonly Color Panel = new Color(0.07f, 0.08f, 0.09f, 0.94f), Card = new Color(0.14f, 0.155f, 0.17f, 1f), CardHot = new Color(0.19f, 0.21f, 0.23f, 1f);
        GUIStyle title, head, name, line, chip, go;

        static void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
        static void Frame(Rect r, Color c, float w) { Fill(new Rect(r.x, r.y, r.width, w), c); Fill(new Rect(r.x, r.yMax - w, r.width, w), c); Fill(new Rect(r.x, r.y, w, r.height), c); Fill(new Rect(r.xMax - w, r.y, w, r.height), c); }
        static void Text(Rect r, string s, GUIStyle st, Color c) { st.clipping = TextClipping.Overflow; st.normal.textColor = c; st.hover.textColor = c; GUI.Label(r, s, st); }

        static readonly (MatKind mat, string from)[] Sources =
        {
            (MatKind.Steel, "wrecks, scrap heaps"), (MatKind.Logs, "fell a tree"), (MatKind.Timber, "planks, or saw logs"), (MatKind.Rubber, "tyres, grinder"),
            (MatKind.Copper, "wire, motors, engines"), (MatKind.Aluminium, "engines, grinder"),
        };

        void OnGUI()
        {
            if (!open) return;
            Ui.Begin();
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold };
                head = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
                name = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, wordWrap = false };
                line = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = false };
                chip = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
                go = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            }
            const float ch = 96f, gap = 10f, pad = 22f, top = 92f;
            const int Cols = 5;
            float cw = Mathf.Min(340f, (Ui.W - pad * 2f - gap * (Cols - 1) - 8f) / Cols);
            float w = cw * Cols + gap * (Cols - 1) + pad * 2f, h = top + 6f * (ch + gap) + pad;
            float x = (Ui.W - w) * 0.5f, y = Mathf.Max(8f, (Ui.H - h) * 0.45f);
            Fill(new Rect(0f, 0f, Ui.W, Ui.H), new Color(0f, 0f, 0f, 0.35f));
            Fill(new Rect(x, y, w, h), Panel);
            Fill(new Rect(x, y, w, 4f), Amber);
            Text(new Rect(x + pad, y + 14f, 400f, 36f), "WORKBENCH", title, Ink);
            Text(new Rect(x + w - 520f - pad, y + 22f, 520f, 22f), Free ? "Sandbox: everything is free" : "", new GUIStyle(line) { alignment = TextAnchor.UpperRight }, Dim);
            Column(0, x + pad, y, "TOOLS", ToolRecipes);
            Column(1, x + pad + cw + gap, y, "OUT IN THE FIELD", FieldRecipes);
            Needed();
            Column(2, x + pad + (cw + gap) * 2f, y, "MAKESHIFT PARTS", MakeshiftRecipes);
            Column(3, x + pad + (cw + gap) * 3f, y, "BETTER PARTS", BuildRecipes);
            Column(4, x + pad + (cw + gap) * 4f, y, "AT THE SAW", SawRecipes);

            // What you have, under the middle column, and where more comes from.
            float sx = x + pad + cw + gap, sy = y + top + FieldRecipes.Count * (ch + gap) + 10f;
            Text(new Rect(sx, sy, cw, 20f), "YOUR STOCK", head, Amber);
            sy += 24f;
            foreach (var (m, from) in Sources)
            {
                float kg = MaterialStock.Kg(m);
                Fill(new Rect(sx, sy, cw, 32f), Card);
                Fill(new Rect(sx, sy + 29f, cw * Mathf.Clamp01(kg / 100f), 3f), kg >= 1f ? Good : Dim);
                Text(new Rect(sx + 12f, sy + 5f, 110f, 22f), MaterialStock.Name(m), name, kg >= 0.5f ? Ink : Dim);
                Text(new Rect(sx + 104f, sy + 5f, 56f, 22f), $"{kg:0} kg", name, kg >= 0.5f ? Ink : Dim);
                Text(new Rect(sx + 162f, sy + 7f, cw - 166f, 20f), from, line, Dim);
                sy += 36f;
            }
            string e = InputReader.Button("E", "B", "A");
            Text(new Rect(sx, y + h - pad - 60f, cw, 22f), InputReader.Instance != null && InputReader.Instance.UsingPad ? "D-pad  choose      A  make it" : "Click a card to make it", line, Dim);
            var leave = new Rect(sx, y + h - pad - 34f, cw, 34f);
            Fill(leave, leave.Contains(Event.current.mousePosition) ? CardHot : Card);
            Text(leave, $"{e}   Leave the bench", go, Ink);
            if (Pressed(leave)) Close();

            void Column(int c, float cx, float py, string text, List<Recipe> list)
            {
                Text(new Rect(cx, py + top - 28f, cw, 22f), text, head, Amber);
                for (int i = 0; i < list.Count; i++)
                {
                    var r = new Rect(cx, py + top + i * (ch + gap), cw, ch);
                    if (DrawCard(r, list[i], InputReader.Instance != null && InputReader.Instance.UsingPad && col == c && row == i)) Begin(list[i]);
                }
            }
        }

        /// <summary>Kinds of part the build in the garage still needs and you have none of: their cards say so.</summary>
        static readonly HashSet<PartKind> needed = new HashSet<PartKind>();
        static float neededAt = -1f;
        static void Needed()
        {
            if (Time.unscaledTime - neededAt < 0.5f) return;
            neededAt = Time.unscaledTime; needed.Clear();
            var bp = Offroad.Building.BuildGuide.MainBuild();
            if (bp == null) return;
            foreach (var n in Offroad.Building.BuildGuide.Needs(bp))
                if (!n.done && n.kind != null && Offroad.Building.PartSources.OnShelf(n) == null) needed.Add(n.kind.Value);
        }
        static bool Wanted(Recipe r) { var s = PartCatalog.Get(r.id); return s != null && needed.Contains(s.kind); }

        /// <summary>A press on this card: acts on the press itself, so a click can't be matched up with the wrong card.</summary>
        static bool Pressed(Rect r)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !r.Contains(e.mousePosition)) return false;
            e.Use();
            return true;
        }

        bool DrawCard(Rect r, Recipe c, bool chosen)
        {
            bool have = c.have != null && c.have(), busy = making == c;
            string no = have ? null : Short(c);
            bool can = !have && no == null, hot = r.Contains(Event.current.mousePosition) && can;
            int inLine = queue.Count(x => x == c);
            Fill(r, hot ? CardHot : Card);
            Fill(new Rect(r.x, r.y, 4f, r.height), have ? Dim : can ? Good : new Color(1f, 1f, 1f, 0.12f));
            var pic = PartIcons.Get(c.icon);
            if (pic != null) { GUI.color = have || can ? Color.white : new Color(1f, 1f, 1f, 0.6f); GUI.DrawTexture(new Rect(r.x + 10f, r.y + 8f, 80f, 80f), pic); GUI.color = Color.white; }
            float tx = r.x + 100f, tw = r.width - 108f;
            Text(new Rect(tx, r.y + 6f, tw, 24f), c.name, name, have ? Dim : Ink);
            if (!Wanted(c)) Text(new Rect(tx, r.y + 29f, tw, 20f), c.line, line, Dim);
            if (busy)
            {
                var bar = new Rect(tx, r.y + 64f, tw - 8f, 14f);
                Fill(bar, new Color(0f, 0f, 0f, 0.5f));
                Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(madeTime / c.seconds), bar.height), Amber);
                if (inLine > 0) Text(new Rect(r.xMax - 100f, r.y + 6f, 92f, 22f), $"+{inLine} next", go, Amber);
                Frame(r, Amber, 2f);
                return false;
            }
            if (have) { Text(new Rect(tx, r.y + 58f, tw, 24f), "✓ You have one", line, Good); return false; }
            // What it takes: green when you have enough, red with how much you have when you don't.
            float px = tx, want = -6f, squeeze = 14f;
            string Tag(MatKind m, float kg, bool ok) => ok ? $"{MaterialStock.Name(m)} {kg:0}" : $"{MaterialStock.Name(m)} {MaterialStock.Kg(m):0}/{kg:0}";
            bool Enough(MatKind m, float kg) => Free || MaterialStock.Kg(m) + 0.01f >= kg;
            chip.fontSize = 13;
            foreach (var (m, kg) in c.cost) want += chip.CalcSize(new GUIContent(Tag(m, kg, Enough(m, kg)))).x + 20f;
            if (want > tw) { chip.fontSize = 11; want = -6f; foreach (var (m, kg) in c.cost) want += chip.CalcSize(new GUIContent(Tag(m, kg, Enough(m, kg)))).x + 20f; }
            if (want > tw) squeeze = Mathf.Max(0f, 14f - (want - tw) / c.cost.Length);   // three long ones: tighter tags, still on the card
            foreach (var (m, kg) in c.cost)
            {
                bool ok = Enough(m, kg);
                string s = Tag(m, kg, ok);
                float ww = chip.CalcSize(new GUIContent(s)).x + squeeze;
                var box = new Rect(px, r.y + 58f, ww, 24f);
                Fill(box, ok ? new Color(0.16f, 0.3f, 0.17f, 1f) : new Color(0.34f, 0.14f, 0.12f, 1f));
                Text(box, s, chip, ok ? Good : Bad);
                px += ww + 6f;
            }
            if (inLine > 0) Text(new Rect(r.xMax - 100f, r.y + 30f, 92f, 20f), $"+{inLine} in line", go, Amber);
            bool wanted = Wanted(c);
            if (wanted) { Fill(new Rect(r.x, r.y, 4f, r.height), Amber); Text(new Rect(tx, r.y + 29f, tw, 20f), "Your build needs one", line, Amber); }
            if (hot || (chosen && can)) { Frame(r, Amber, 2f); Text(new Rect(r.xMax - 92f, r.y + 6f, 84f, 22f), making != null ? "Make next" : "Make it", go, Amber); }
            else if (chosen) Frame(r, Dim, 2f);
            return can && Pressed(r);
        }
    }
}
