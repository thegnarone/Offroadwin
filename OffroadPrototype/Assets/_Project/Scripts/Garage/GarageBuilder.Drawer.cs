using System.Collections.Generic;
using System.Linq;
using Offroad.Building;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// The parts drawer down the left of the build screen. A rail of coloured tabs, one per kind of thing (frame,
    /// axles, wheels, seats, power, loads, tools, hitches), and the tab you're on as a grid of tiles: what you have
    /// in the bin, how many, and what each is for. Click a tile and it's in your hand until you pick something else
    /// or run out: the screen never swaps it for you. Until you pick, it follows the build and hands you what comes next.
    ///
    /// Built to grow: a new tab is one line in <see cref="Tabs"/>, a new kind of part goes on a tab by its kind, and
    /// a kind no tab claims still shows up on "Other". Tabs and tiles both scroll when there are more than fit.
    /// </summary>
    public partial class GarageBuilder
    {
        /// <summary>One tab of the drawer.</summary>
        public class DrawerTab
        {
            public string name, glyph, empty;
            public Color colour;
            public PartKind[] kinds = new PartKind[0];
            /// <summary>The frame tab: beams of timber or steel, not parts from the bin.</summary>
            public bool frame;
            public bool Holds(PartKind k) => kinds.Contains(k);
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>The tabs, top to bottom, roughly in the order a build goes together.</summary>
        public static readonly List<DrawerTab> Tabs = new List<DrawerTab>
        {
            new DrawerTab { name = "Frame", glyph = "FR", colour = Hex(0xE0A33A), frame = true },
            new DrawerTab { name = "Axles", glyph = "AX", colour = Hex(0x4FA3E0), kinds = new[] { PartKind.Axle, PartKind.Springs }, empty = "Salvage an axle, or make a rod axle or a steering fork at the workbench" },
            new DrawerTab { name = "Wheels", glyph = "WH", colour = Hex(0x8C9BAB), kinds = new[] { PartKind.Wheel }, empty = "Salvage wheels, or make wooden ones at the workbench" },
            new DrawerTab { name = "Seats", glyph = "ST", colour = Hex(0xB57EDC), kinds = new[] { PartKind.Seat }, empty = "Salvage a seat, or make a plank seat at the workbench" },
            new DrawerTab { name = "Power", glyph = "PW", colour = Hex(0xE2603F), kinds = new[] { PartKind.Engine, PartKind.Tank }, empty = "Salvage an engine, or make a pump engine at the workbench" },
            new DrawerTab { name = "Loads", glyph = "LD", colour = Hex(0x6BBF59), kinds = new[] { PartKind.Plate }, empty = "Beds carry loads: make a plank or log bed at the workbench" },
            new DrawerTab { name = "Tools", glyph = "TL", colour = Hex(0x3FC1B0), kinds = new[] { PartKind.Winch, PartKind.Tool }, empty = "Winches and anchor posts: salvage them, or make a winch at the workbench" },
            new DrawerTab { name = "Hitches", glyph = "HT", colour = Hex(0xD9C04A), kinds = new[] { PartKind.Hook }, empty = "A tow tongue makes a trailer: make one at the workbench" },
        };

        static List<DrawerTab> allTabs;
        /// <summary>The tabs, plus "Other" for any kind of part that goes on but no tab claims.</summary>
        public static List<DrawerTab> AllTabs
        {
            get
            {
                if (allTabs != null) return allTabs;
                allTabs = new List<DrawerTab>(Tabs);
                var spare = MountRules.Kinds.Where(k => k != PartKind.Tube && !Tabs.Any(t => t.Holds(k))).ToArray();
                if (spare.Length > 0) allTabs.Add(new DrawerTab { name = "Other", glyph = "··", colour = Hex(0x9A9A9A), kinds = spare, empty = "Nothing else in the bin" });
                return allTabs;
            }
        }

        public static DrawerTab TabOf(PartKind k) => AllTabs.FirstOrDefault(t => t.Holds(k)) ?? AllTabs[0];
        static DrawerTab TabOf(BuildNeed n) => n == null ? null : n.kind.HasValue ? TabOf(n.kind.Value) : AllTabs.First(t => t.frame);

        DrawerTab openTab;
        string lastNext;
        PickupTruck drawerFor;
        /// <summary>You picked what's in your hand: the screen leaves it alone until you run out.</summary>
        bool youChose;
        Vector2 railScroll, tileScroll;

        /// <summary>The tab showing (tests read it).</summary>
        public string OpenTabName => openTab?.name;
        /// <summary>The part in hand, or null for beams and the take-off tool (tests read it).</summary>
        public string PartInHand => PartTool ? dPart : null;
        /// <summary>Times the drawer has drawn itself (tests check it runs).</summary>
        public int DrawerPasses { get; private set; }

        /// <summary>Where each tab and tile was last drawn, on the screen (tests click them).</summary>
        readonly Dictionary<string, Rect> drawerRects = new Dictionary<string, Rect>();
        public Rect? DrawerRect(string key) => drawerRects.TryGetValue(key, out var r) ? r : (Rect?)null;

        // ------------------------------------------------------------------ what's on a tab

        enum TabState { Todo, Next, Done, Waiting, Optional }

        TabState StateOf(DrawerTab t, List<BuildNeed> needs, BuildNeed next)
        {
            var mine = needs.Where(n => TabOf(n) == t).ToList();
            if (next != null && TabOf(next) == t) return TabState.Next;
            if (mine.Count == 0) return t.frame ? TabState.Done : TabState.Optional;
            if (mine.All(n => n.done)) return TabState.Done;
            return Waits(t, needs) != null ? TabState.Waiting : TabState.Todo;
        }

        string Waits(DrawerTab t, List<BuildNeed> needs) => t.frame || t.kinds.Length == 0 ? null : BuildGuide.WaitsFor(bp, BuildGuide.Of(t.kinds[0]), needs);

        /// <summary>The parts in the bin for a tab, best first within each kind.</summary>
        readonly Dictionary<DrawerTab, Texture> tabIcons = new Dictionary<DrawerTab, Texture>();
        /// <summary>A picture of a typical part for each tab (a beam for the frame), in place of letters.</summary>
        Texture TabIcon(DrawerTab t)
        {
            if (tabIcons.TryGetValue(t, out var tex) && tex != null) return tex;
            if (t.frame) tex = PartIcons.Get(PartIds.Tube, TubeSizes.All[1]);
            else if (t.kinds != null && t.kinds.Length > 0)
            {
                var spec = PartCatalog.All.Where(s => s.kind == t.kinds[0]).OrderBy(s => s.massKg).FirstOrDefault();
                if (spec != null) tex = PartIcons.Get(spec.id);
            }
            if (tex != null) tabIcons[t] = tex;
            return tex;
        }

        static List<string> PartsOn(DrawerTab t) =>
            PartsBin.Ids().Where(i => { var s = PartCatalog.Get(i); return s != null && t.Holds(s.kind); })
                .OrderBy(i => System.Array.IndexOf(t.kinds, PartCatalog.Get(i).kind)).ToList();

        /// <summary>Beam choices: one of timber and one of steel, or every size with the workshop tools.</summary>
        IEnumerable<int> BeamSizes() => workshop ? Enumerable.Range(0, TubeSizes.All.Length) : new[] { WoodSize, SteelSize };

        /// <summary>Can what's in your hand still be used? Out of beams' material, or the last of a part gone, is no.</summary>
        bool HandStillGood()
        {
            if (dTool == DrawTool.Tube) return MaterialStock.Kg(TubeSizes.MatOf(TubeSizes.All[tubeSize])) >= 0.5f;
            if (dTool == DrawTool.Erase || dTool == DrawTool.Stretch) return true;
            return dPart != null && PartsBin.Count(dPart) > 0;
        }

        /// <summary>The part that suits a need best: a steering axle for the front, a driven one for the back.</summary>
        static string BestFor(BuildNeed need)
        {
            var ids = PartsBin.Ids().Where(i => PartCatalog.Get(i)?.kind == need.kind).ToList();
            if (ids.Count == 0) return null;
            if (need.kind == PartKind.Axle)
            {
                bool Steers(string i) => PartCatalog.Get(i)?.axle?.steering ?? false;
                bool Driven(string i) => PartCatalog.Get(i)?.axle?.driven ?? false;
                bool Single(string i) => PartCatalog.Get(i)?.axle?.single ?? false;
                if (need.id == "front axle") return ids.FirstOrDefault(i => Steers(i) && !Single(i)) ?? ids.FirstOrDefault(Steers) ?? ids[0];
                if (need.id == "rear axle" || need.id == "driven axle")
                    return (PartsBin.Count(PartIds.MicroRearAxle) > 0 ? PartIds.MicroRearAxle : null) ?? ids.FirstOrDefault(i => Driven(i) && !Steers(i)) ?? ids.FirstOrDefault(Driven) ?? ids.FirstOrDefault(i => !Single(i)) ?? ids[0];
            }
            return ids[0];
        }

        /// <summary>Get ready for the next thing the build needs: its tab, and the right thing in your hand.</summary>
        void Follow(BuildNeed need)
        {
            if (need == null) return;
            openTab = TabOf(need);
            tileScroll = Vector2.zero;
            if (openTab.frame)
            {
                bool wood = MaterialStock.Kg(MatKind.Timber) >= MaterialStock.Kg(MatKind.Steel) || !workshop && MaterialStock.Kg(MatKind.Steel) < 1f;
                if (!workshop || !TubeSizes.IsWood(TubeSizes.All[tubeSize]) == wood) tubeSize = wood ? WoodSize : SteelSize;
                SetDrawTool(DrawTool.Tube);
                if (!workshop) { mirror = true; level = 0; }
                if (view != DrawView.Top) DrawSetView(DrawView.Top);
                return;
            }
            string id = BestFor(need);
            if (id == null) return;   // nothing in the bin for it: the tab says where to get one
            SetDrawTool(ToolFor(need.kind.Value), id);
            if (view == DrawView.Side || view == DrawView.Top && need.kind != PartKind.Axle) DrawSetView(DrawView.Free);
        }

        /// <summary>Every frame the screen is up: follow the build until you pick something yourself; after that, only when what you hold runs out.</summary>
        void DrawerFollow()
        {
            if (bp == null) return;
            if (drawerFor != onLift) { drawerFor = onLift; youChose = false; lastNext = null; openTab = null; railScroll = tileScroll = Vector2.zero; }
            var next = BuildGuide.Next(bp);
            string nid = next?.id ?? "ready";
            if (!HandStillGood())
            {
                // Out of what the beams are made of: the other material, if there is some. Out of a part you picked: your hand
                // is empty and it says so. It never swaps in something you didn't click.
                if (dTool == DrawTool.Tube)
                {
                    int other = TubeSizes.IsWood(TubeSizes.All[tubeSize]) ? SteelSize : WoodSize;
                    if (MaterialStock.Kg(TubeSizes.MatOf(TubeSizes.All[other])) >= 0.5f) tubeSize = other;
                }
                else if (youChose && dPart != null) { Notice.Show($"That was your last {PartCatalog.Get(dPart)?.name.ToLowerInvariant() ?? "one"}. Pick the next part from the drawer"); dPart = null; }
            }
            if (nid != lastNext) { lastNext = nid; if (!youChose) Follow(next); }
            openTab ??= TabOf(next) ?? AllTabs[0];
        }

        /// <summary>
        /// Beams the screen picked for you (not ones you chose) come from what you have: short of timber for this one
        /// and holding enough steel, it's steel, and the other way round.
        /// </summary>
        void BeamFromStock(Vector3 a, Vector3 b)
        {
            if (youChose || dTool != DrawTool.Tube) return;
            bool Enough(int size) => MaterialStock.Kg(TubeSizes.MatOf(TubeSizes.All[size])) + 0.01f >= BuildRules.BeamKg(a, b, TubeSizes.All[size], mirror);
            if (Enough(tubeSize)) return;
            int other = TubeSizes.IsWood(TubeSizes.All[tubeSize]) ? SteelSize : WoodSize;
            if (Enough(other)) tubeSize = other;
        }

        /// <summary>Tests with no screen: do what pressing a tab ("tab:Seats") or tile ("part:id", "beam:1") does.</summary>
        public void PressWithoutScreen(string key)
        {
            if (key.StartsWith("tab:")) { ShowTab(key.Substring(4)); return; }
            if (key.StartsWith("beam:")) { Choose(AllTabs.First(t => t.frame), null, int.Parse(key.Substring(5))); return; }
            var s = PartCatalog.Get(key.Substring(5));
            if (s != null && PartsBin.Count(s.id) > 0) Choose(TabOf(s.kind), s.id);
        }

        /// <summary>Pick a tile: beams of one size (frame) or a part from the bin. It stays in your hand.</summary>
        public void Choose(DrawerTab tab, string part, int size = -1)
        {
            openTab = tab;
            youChose = true;
            if (tab.frame) { tubeSize = Mathf.Clamp(size, 0, TubeSizes.All.Length - 1); SetDrawTool(DrawTool.Tube); return; }
            var s = PartCatalog.Get(part);
            if (s != null) SetDrawTool(ToolFor(s.kind), part);
        }

        /// <summary>Show a tab without changing what's in your hand.</summary>
        public void ShowTab(string name) { var t = AllTabs.FirstOrDefault(x => x.name == name); if (t != null) { openTab = t; tileScroll = Vector2.zero; } }

        /// <summary>Tests: screen points to press with the left button, one a frame, through the real screen code.</summary>
        public static readonly Queue<Vector2> TestPresses = new Queue<Vector2>();
        void TestPress()
        {
            if (TestPresses.Count == 0 || Event.current.type != EventType.Repaint) return;
            var real = Event.current;
            var at = TestPresses.Dequeue();
            Debug.Log($"[BuildShot] press at {at}, real event {real.type}");
            Event.current = new Event { type = EventType.MouseDown, button = 0, mousePosition = at, clickCount = 1 };
            DrawModeGui();
            Event.current = new Event { type = EventType.MouseUp, button = 0, mousePosition = at, clickCount = 1 };
            DrawModeGui();
            Event.current = real;
        }

        // ------------------------------------------------------------------ drawing it

        static Texture2D white => Texture2D.whiteTexture;
        static void Box(Rect r, Color c, float radius = 6f) { if (Event.current.type == EventType.Repaint) GUI.DrawTexture(r, white, ScaleMode.StretchToFill, true, 0f, c, 0f, radius); }
        static void Edge(Rect r, Color c, float w, float radius = 6f) { if (Event.current.type == EventType.Repaint) GUI.DrawTexture(r, white, ScaleMode.StretchToFill, true, 0f, c, w, radius); }

        GUIStyle dGlyph, dTabName, dTitle, dLine, dTileName, dTileLine, dCount, dHand;
        void DrawerStyles()
        {
            if (dGlyph != null) return;
            GUIStyle L(int size, FontStyle f = FontStyle.Normal, TextAnchor a = TextAnchor.UpperLeft, bool wrap = false) =>
                new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = f, alignment = a, wordWrap = wrap, clipping = TextClipping.Clip, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0) };
            dGlyph = L(19, FontStyle.Bold, TextAnchor.MiddleCenter);
            dTabName = L(11, FontStyle.Bold, TextAnchor.MiddleCenter);
            dTitle = L(22, FontStyle.Bold);
            dLine = L(13, FontStyle.Normal, TextAnchor.UpperLeft, true);
            dTileName = L(13, FontStyle.Bold, TextAnchor.UpperCenter, true);
            dTileLine = L(11, FontStyle.Normal, TextAnchor.UpperCenter, true);
            dCount = L(12, FontStyle.Bold, TextAnchor.MiddleCenter);
            dHand = L(14, FontStyle.Bold);
        }
        static void Say(Rect r, string s, GUIStyle st, Color c) { st.normal.textColor = c; GUI.Label(r, s, st); }

        static readonly Color DPanel = new Color(0.055f, 0.065f, 0.075f, 0.93f), DRail = new Color(0.035f, 0.04f, 0.05f, 0.9f), DTile = new Color(0.13f, 0.145f, 0.16f, 1f),
            DTileHot = new Color(0.18f, 0.2f, 0.22f, 1f), DInk = new Color(0.94f, 0.94f, 0.92f), DDim = new Color(0.62f, 0.66f, 0.7f), DGood = new Color(0.45f, 0.86f, 0.5f), DWarn = new Color(1f, 0.68f, 0.28f);

        /// <summary>A press on this rect, this event: picks on the press itself, so a click can never land on the wrong thing.</summary>
        /// Rects and the mouse are both in screen points, worked out by hand, so nothing depends on how clipping moves the mouse.
        static bool PressOn(Rect r, Vector2 mp, bool reachable = true)
        {
            var e = Event.current;
            if (!reachable || e.type != EventType.MouseDown || e.button != 0 || !r.Contains(mp)) return false;
            e.Use();
            return true;
        }

        /// <summary>The wheel over a list scrolls it; kept inside what there is to see.</summary>
        static float Scroll(Rect view, float at, float contentH, Vector2 mp)
        {
            var e = Event.current;
            float most = Mathf.Max(0f, contentH - view.height);
            if (e.type == EventType.ScrollWheel && view.Contains(mp) && most > 0f) { at += e.delta.y * 24f; e.Use(); }
            return Mathf.Clamp(at, 0f, most);
        }

        /// <summary>A thin bar down the right edge when there is more than fits.</summary>
        static void ScrollBar(Rect view, float at, float contentH)
        {
            if (contentH <= view.height + 1f) return;
            float h = Mathf.Max(30f, view.height * view.height / contentH), y = view.y + (view.height - h) * at / (contentH - view.height);
            Box(new Rect(view.xMax - 5f, y, 3f, h), new Color(1f, 1f, 1f, 0.35f), 1.5f);
        }

        void DrawDrawer()
        {
            DrawerStyles();
            DrawerPasses++;
            DrawerFollow();
            var needs = BuildGuide.Needs(bp);
            var next = needs.FirstOrDefault(n => !n.done);

            var e = Event.current;
            Vector2 mp = e.mousePosition;
            Rect panelR = new Rect(8f, 8f, DBinW, Screen.height - 16f);
            Box(panelR, DPanel, 10f);
            const float railW = 76f, tabH = 66f, tabGap = 6f;
            Rect rail = new Rect(panelR.x + 6f, panelR.y + 6f, railW, panelR.height - 12f - 58f);
            Box(rail, DRail, 8f);

            // The tab rail.
            float railContent = AllTabs.Count * (tabH + tabGap);
            bool inRail = rail.Contains(mp);
            railScroll.y = Scroll(rail, railScroll.y, railContent + 4f, mp);
            // Presses first, before anything is drawn or clipped: a press is just "which rect holds the mouse".
            for (int i = 0; i < AllTabs.Count; i++)
                if (PressOn(new Rect(rail.x + 4f, rail.y + 4f - railScroll.y + i * (tabH + tabGap), railW - 8f, tabH), mp, inRail)) { openTab = AllTabs[i]; tileScroll = Vector2.zero; }
            GUI.BeginClip(rail);
            float ty = 4f - railScroll.y;
            foreach (var t in AllTabs)
            {
                var st = StateOf(t, needs, next);
                bool on = t == openTab;
                Rect tr = new Rect(4f, ty, railW - 8f, tabH);
                Rect trS = new Rect(rail.x + tr.x, rail.y + tr.y, tr.width, tr.height);
                bool hot = inRail && trS.Contains(mp);
                Box(tr, on ? new Color(t.colour.r, t.colour.g, t.colour.b, 0.3f) : hot ? DTileHot : DTile, 7f);
                Box(new Rect(tr.x, tr.y + 8f, 4f, tr.height - 16f), new Color(t.colour.r, t.colour.g, t.colour.b, on ? 1f : 0.55f), 2f);
                if (on) Edge(tr, t.colour, 2f, 7f);
                float fade = st == TabState.Waiting && !on ? 0.5f : 1f;
                var tabIcon = TabIcon(t);
                if (tabIcon != null) { GUI.color = new Color(1f, 1f, 1f, fade); GUI.DrawTexture(new Rect(tr.center.x - 17f, tr.y + 4f, 34f, 34f), tabIcon, ScaleMode.ScaleToFit); GUI.color = Color.white; }
                else Say(new Rect(tr.x, tr.y + 8f, tr.width, 28f), t.glyph, dGlyph, new Color(t.colour.r, t.colour.g, t.colour.b, fade));
                Say(new Rect(tr.x, tr.y + 38f, tr.width, 18f), t.name.ToUpperInvariant(), dTabName, new Color(DInk.r, DInk.g, DInk.b, 0.85f * fade));
                // A mark in the corner: done, next (pulsing), or waiting on something else.
                Rect dot = new Rect(tr.xMax - 15f, tr.y + 5f, 10f, 10f);
                if (st == TabState.Done) Box(dot, DGood, 5f);
                else if (st == TabState.Next) Box(dot, new Color(DWarn.r, DWarn.g, DWarn.b, 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 5f)), 5f);
                else if (st == TabState.Todo) Edge(dot, DWarn, 2f, 5f);
                if (e.type == EventType.Repaint) drawerRects["tab:" + t.name] = trS;
                ty += tabH + tabGap;
            }
            GUI.EndClip();
            ScrollBar(rail, railScroll.y, railContent + 4f);

            // The tab's own page: its name, how it stands, then its tiles.
            var tab = openTab;
            float cx = rail.xMax + 10f, cw = panelR.xMax - cx - 8f;
            Box(new Rect(cx, panelR.y + 8f, 40f, 4f), tab.colour, 2f);
            Say(new Rect(cx, panelR.y + 16f, cw, 28f), tab.name, dTitle, DInk);
            var tabNeeds = needs.Where(n => TabOf(n) == tab && !n.done).ToList();
            string waits = Waits(tab, needs);
            string status = waits != null ? waits
                          : tabNeeds.Count > 0 ? "Needs: " + string.Join(", ", tabNeeds.Select(n => n.label.ToLowerInvariant()))
                          : tab.frame ? (bp.parts.Any(p => p.IsTube) ? "Frame done. Add beams any time" : "Draw beams on the grid")
                          : needs.Any(n => TabOf(n) == tab) ? "Done" : "Optional: add any time";
            Say(new Rect(cx, panelR.y + 46f, cw, 36f), status, dLine, waits != null ? DWarn : tabNeeds.Count > 0 ? new Color(1f, 0.85f, 0.5f) : DDim);

            Rect view = new Rect(cx - 2f, panelR.y + 86f, cw + 4f, rail.yMax - panelR.y - 86f);
            bool inView = view.Contains(mp);
            const float gap = 8f;
            float tileW = (cw - gap - 10f) * 0.5f, tileH = 146f;
            var tiles = new List<(string key, string name, string line, Texture icon, int count, bool picked, System.Action pick, bool bad)>();
            if (tab.frame)
            {
                float steel = MaterialStock.Kg(MatKind.Steel), wood = MaterialStock.Kg(MatKind.Timber);
                foreach (int i in BeamSizes())
                {
                    bool isWood = TubeSizes.IsWood(TubeSizes.All[i]);
                    float have = isWood ? wood : steel;
                    int size = i;
                    tiles.Add(("beam:" + i, workshop ? TubeSizes.Names[i] : isWood ? "Timber beams" : "Steel beams",
                        workshop ? $"{TubeSizes.KgPerMetre(TubeSizes.All[i]):0.0} kg/m, {TubeSizes.Jobs[i]}" : isWood ? $"{wood:0} kg in store. Mend it anywhere" : $"{steel:0} kg in store. Stronger, weld it",
                        PartIcons.Get(PartIds.Tube, TubeSizes.All[i]), -1, dTool == DrawTool.Tube && tubeSize == i, () => Choose(tab, null, size), have < 0.5f));
                }
            }
            else
            {
                foreach (var id in PartsOn(tab))
                {
                    var spec = PartCatalog.Get(id);
                    string line = spec.axle != null ? (spec.axle.single ? "one wheel, " : "") + (spec.axle.steering ? "steers, " : "") + (spec.axle.driven ? "driven, " : "") + $"{spec.massKg:0} kg"
                                : spec.engine != null ? $"{SpecHp(spec.engine):0} hp, {spec.massKg:0} kg"
                                : spec.kind == PartKind.Tank ? $"{spec.tank.Litres:0} litres"
                                : $"{spec.massKg:0} kg, {VehiclePart.Describe(PartsBin.Best(id))}";
                    string pid = id;
                    tiles.Add(("part:" + id, spec.name, line, PartIcons.Get(id), PartsBin.Count(id), PartTool && dPart == id, () => Choose(tab, pid), false));
                }
            }
            int rows = (tiles.Count + 1) / 2;
            float contentH = Mathf.Max(rows * (tileH + gap), 10f) + (tiles.Count == 0 ? 90f : 0f);
            tileScroll.y = Scroll(view, tileScroll.y, contentH, mp);
            Rect TileAt(int k) => new Rect(view.x + 2f + (k % 2) * (tileW + gap), view.y + (k / 2) * (tileH + gap) - tileScroll.y, tileW, tileH);
            for (int k = 0; k < tiles.Count; k++) if (PressOn(TileAt(k), mp, inView)) tiles[k].pick();
            GUI.BeginClip(view);
            for (int k = 0; k < tiles.Count; k++)
            {
                var t = tiles[k];
                Rect r = new Rect(2f + (k % 2) * (tileW + gap), (k / 2) * (tileH + gap) - tileScroll.y, tileW, tileH);
                Rect rS = new Rect(view.x + r.x, view.y + r.y, r.width, r.height);
                bool hot = inView && rS.Contains(mp);
                float a = waits != null || t.bad ? 0.5f : 1f;
                Box(r, t.picked ? new Color(tab.colour.r * 0.35f, tab.colour.g * 0.35f, tab.colour.b * 0.35f, 1f) : hot ? DTileHot : DTile, 8f);
                if (t.picked) Edge(r, tab.colour, 2.5f, 8f); else if (hot) Edge(r, new Color(1f, 1f, 1f, 0.25f), 1f, 8f);
                if (t.icon != null) { GUI.color = new Color(1f, 1f, 1f, a); GUI.DrawTexture(new Rect(r.center.x - 32f, r.y + 8f, 64f, 64f), t.icon); GUI.color = Color.white; }
                if (t.count >= 0)
                {
                    Rect c = new Rect(r.xMax - 34f, r.y + 6f, 28f, 20f);
                    Box(c, new Color(0f, 0f, 0f, 0.55f), 10f);
                    Say(c, "x" + t.count, dCount, t.count > 0 ? DInk : DDim);
                }
                Say(new Rect(r.x + 6f, r.y + 74f, r.width - 12f, 34f), t.name, dTileName, new Color(DInk.r, DInk.g, DInk.b, a));
                Say(new Rect(r.x + 6f, r.y + 110f, r.width - 12f, 34f), t.line, dTileLine, t.bad ? new Color(1f, 0.45f, 0.4f) : DDim);
                if (e.type == EventType.Repaint) drawerRects[t.key] = rS;
            }
            if (tiles.Count == 0)
            {
                Rect m = new Rect(2f, -tileScroll.y, view.width - 20f, 84f);
                Box(m, DTile, 8f);
                var want = needs.FirstOrDefault(n => !n.done && n.kind.HasValue && tab.Holds(n.kind.Value));
                var make = want != null ? PartSources.RecipeFor(PartSources.Makeshift(want, bp)) : null;
                string say = make != null ? $"None in the bin. The workbench makes a rough one: {PartSources.Called(make.id)}. Or salvage a better one" : tab.empty ?? "None in the bin: salvage one";
                Say(new Rect(m.x + 10f, m.y + 10f, m.width - 20f, m.height - 20f), say, dLine, DDim);
            }
            GUI.EndClip();
            ScrollBar(view, tileScroll.y, contentH);

            // What's in your hand, and the take-off and stretch tools, along the bottom.
            Rect hand = new Rect(panelR.x + 6f, panelR.yMax - 104f, panelR.width - 12f, 40f);
            Box(hand, DRail, 8f);
            var handTab = dTool == DrawTool.Tube ? AllTabs.First(t => t.frame) : PartTool && dPart != null && PartCatalog.Get(dPart) != null ? TabOf(PartCatalog.Get(dPart).kind) : null;
            Box(new Rect(hand.x + 8f, hand.y + 10f, 20f, 20f), handTab != null ? handTab.colour : DDim, 4f);
            string holding = dTool == DrawTool.Tube ? (TubeSizes.IsWood(TubeSizes.All[tubeSize]) ? "Timber beams" : "Steel beams") + (workshop ? $" ({TubeSizes.Names[tubeSize]})" : "")
                           : dTool == DrawTool.Erase ? "Taking off: click a part or beam"
                           : dTool == DrawTool.Stretch ? "Stretching: drag a beam end"
                           : dPart != null ? $"{PartCatalog.Get(dPart)?.name ?? dPart}  (x{PartsBin.Count(dPart)})" : "Nothing";
            Say(new Rect(hand.x + 36f, hand.y + 11f, hand.width - 44f, 20f), "IN HAND   " + holding, dHand, DInk);

            float bw = workshop ? (panelR.width - 18f) * 0.5f : panelR.width - 12f;
            if (GUI.Button(new Rect(panelR.x + 6f, Screen.height - 60f, bw, 40f), new GUIContent("Take off", "Click a part or beam to take it off (right-click does it any time)"), dTool == DrawTool.Erase ? chosen : button)) { youChose = true; SetDrawTool(DrawTool.Erase); }
            if (workshop && GUI.Button(new Rect(panelR.x + 12f + bw, Screen.height - 60f, bw, 40f), new GUIContent("R  Stretch", "Drag a beam end to make it longer or shorter, or move a joint (Shift+drag does it too)"), dTool == DrawTool.Stretch ? chosen : button)) { youChose = true; SetDrawTool(DrawTool.Stretch); }
        }
    }
}
