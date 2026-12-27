using System.Collections.Generic;
using System.Linq;
using Offroad.Building;
using Offroad.Crafting;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// The parts list down the left of the build screen. Four tabs (Vehicle, Trailer, Machine, All) and a search box
    /// over everything. The first three open with "Needed to work": a tick, a name and one line on what each thing does,
    /// in no required order. Click a line and the parts that tick it open under it. Extras come after. Tabs never limit
    /// what goes on: any part goes on any build.
    ///
    /// Every tile says where it stands: "Have 2" (in your bin), its cost (it's made on the spot from your materials when
    /// it goes on), or what's missing. Click a tile and it's in your hand until you pick something else or run out: the
    /// screen never swaps it for you.
    /// </summary>
    public partial class GarageBuilder
    {
        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        public static readonly BuildTab[] ListTabs = { BuildTab.Vehicle, BuildTab.Trailer, BuildTab.Machine, BuildTab.All };

        BuildTab listTab = BuildTab.Vehicle;
        string search = "";
        /// <summary>The checklist line opened by hand (with checkChosen; otherwise the first one not done is open).</summary>
        string openCheck;
        bool checkChosen;
        PickupTruck drawerFor;
        /// <summary>You picked what's in your hand: the screen leaves it alone until you run out.</summary>
        bool youChose;
        Vector2 listScroll;

        /// <summary>The tab showing (tests read it).</summary>
        public string OpenTabName => listTab.ToString();
        /// <summary>The part in hand, or null for beams and the take-off tool (tests read it).</summary>
        public string PartInHand => PartTool ? dPart : null;
        /// <summary>Times the list has drawn itself (tests check it runs).</summary>
        public int DrawerPasses { get; private set; }
        /// <summary>Typing in the search box: keys are letters, not shortcuts.</summary>
        public static bool Typing { get; private set; }

        /// <summary>Where each tab, line and tile was last drawn, on the screen (tests click them).</summary>
        readonly Dictionary<string, Rect> drawerRects = new Dictionary<string, Rect>();
        public Rect? DrawerRect(string key) => drawerRects.TryGetValue(key, out var r) ? r : (Rect?)null;

        /// <summary>Beam choices: one of timber and one of steel, or every size with the workshop tools.</summary>
        IEnumerable<int> BeamSizes() => workshop ? Enumerable.Range(0, TubeSizes.All.Length) : new[] { WoodSize, SteelSize };

        /// <summary>Can what's in your hand still be used? Out of beams' material, or the last of a part gone (and none to make), is no.</summary>
        bool HandStillGood()
        {
            if (dTool == DrawTool.Tube) return MaterialStock.Kg(TubeSizes.MatOf(TubeSizes.All[tubeSize])) >= 0.5f;
            if (dTool == DrawTool.Erase || dTool == DrawTool.Stretch) return true;
            return dPart != null && (PartsBin.Count(dPart) > 0 || PartSources.Lacks(dPart) == null);
        }

        /// <summary>Every frame the screen is up: a new stand starts fresh; what you hold only changes when it runs out.</summary>
        void DrawerFollow()
        {
            if (bp == null) return;
            if (drawerFor != onLift)
            {
                drawerFor = onLift; youChose = false; openCheck = null; checkChosen = false; search = ""; listScroll = Vector2.zero;
                listTab = BuildChecks.Guess(bp);
                // Beams in hand, of whatever you have more of.
                bool wood = MaterialStock.Kg(MatKind.Timber) >= MaterialStock.Kg(MatKind.Steel);
                tubeSize = wood ? WoodSize : SteelSize;
                SetDrawTool(DrawTool.Tube);
                mirror = true; level = 0;
            }
            if (!HandStillGood())
            {
                // Out of what the beams are made of: the other material, if there is some. Out of a part you picked: your hand
                // is empty and it says so. It never swaps in something you didn't click.
                if (dTool == DrawTool.Tube)
                {
                    int other = TubeSizes.IsWood(TubeSizes.All[tubeSize]) ? SteelSize : WoodSize;
                    if (MaterialStock.Kg(TubeSizes.MatOf(TubeSizes.All[other])) >= 0.5f) tubeSize = other;
                }
                else if (dPart != null) { Notice.Show($"That was your last {PartCatalog.Get(dPart)?.name.ToLowerInvariant() ?? "one"}. Pick the next part from the list"); dPart = null; }
            }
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

        /// <summary>Tests with no screen: do what pressing a tab ("tab:Trailer"), a line ("check:wheels"), a tile ("part:id", "beam:1") or searching ("search:seat") does.</summary>
        public void PressWithoutScreen(string key)
        {
            if (key.StartsWith("tab:")) { ShowTab(key.Substring(4)); return; }
            if (key.StartsWith("search:")) { search = key.Substring(7); return; }
            if (key.StartsWith("check:")) { openCheck = key.Substring(6); checkChosen = true; return; }
            if (key.StartsWith("beam:")) { ChooseBeam(int.Parse(key.Substring(5))); return; }
            if (key.StartsWith("part:")) ChoosePart(key.Substring(5));
        }

        /// <summary>Show a tab without changing what's in your hand.</summary>
        public void ShowTab(string name)
        {
            if (!System.Enum.TryParse(name, out BuildTab t)) return;
            listTab = t; openCheck = null; checkChosen = false; listScroll = Vector2.zero;
        }

        /// <summary>Search the list (tests and the box both use it).</summary>
        public void Search(string text) => search = text ?? "";

        void ChooseBeam(int size)
        {
            youChose = true;
            tubeSize = Mathf.Clamp(size, 0, TubeSizes.All.Length - 1);
            SetDrawTool(DrawTool.Tube);
        }

        /// <summary>Pick a part: in your hand if you have one or can make one; otherwise it says what's missing.</summary>
        void ChoosePart(string id)
        {
            var s = PartCatalog.Get(id);
            if (s == null) return;
            string lacks = PartSources.Lacks(id);
            if (lacks != null) { Notice.Show(lacks); return; }
            youChose = true;
            SetDrawTool(ToolFor(s.kind), id);
        }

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

        // ------------------------------------------------------------------ what the list holds

        /// <summary>One thing the list draws: a heading, a checklist line, a note or a tile.</summary>
        class Item
        {
            public enum Kind { Heading, Check, Tile, Note }
            public Kind kind;
            public Rect r;   // in the list's own space
            public string key, name, line, note;
            public Texture icon;
            public BuildCheck check;
            public bool open, picked, bad, good;
            public System.Action press;
        }

        Item BeamTile(int size)
        {
            bool isWood = TubeSizes.IsWood(TubeSizes.All[size]);
            float have = MaterialStock.Kg(isWood ? MatKind.Timber : MatKind.Steel);
            return new Item
            {
                kind = Item.Kind.Tile, key = "beam:" + size, name = workshop ? TubeSizes.Names[size] : isWood ? "Wood beams" : "Steel tube",
                line = have < 0.5f ? (isWood ? "No timber" : "No steel") : $"{have:0} kg in stock", bad = have < 0.5f, good = have >= 0.5f,
                icon = PartIcons.Get(PartIds.Tube, TubeSizes.All[size]), picked = dTool == DrawTool.Tube && tubeSize == size,
                press = () => { if (have < 0.5f) Notice.Show(PartSources.Source(isWood ? MatKind.Timber : MatKind.Steel)); else ChooseBeam(size); },
            };
        }

        Item PartTile(string id)
        {
            var spec = PartCatalog.Get(id);
            int have = PartsBin.Count(id);
            var r = PartSources.RecipeFor(id);
            bool lacks = PartSources.Lacks(id) != null;
            string line = have > 0 ? $"Have {have}" : !lacks ? (r != null ? PartSources.Cost(r) : "") : r == null ? "Salvage one" : "Short: " + Workbench.Short(r);
            return new Item
            {
                kind = Item.Kind.Tile, key = "part:" + id, name = spec.name, line = line, good = have > 0, bad = lacks,
                icon = PartIcons.Get(id), picked = PartTool && dPart == id, press = () => ChoosePart(id),
            };
        }

        List<string> offered;
        float offeredAt = -1f;
        /// <summary>The parts on offer (yours, then what can be made), worked out a few times a second.</summary>
        List<string> Offered()
        {
            if (offered == null || Time.unscaledTime - offeredAt > 0.3f || Time.unscaledTime < offeredAt) { offeredAt = Time.unscaledTime; offered = PartSources.Offered(); }
            return offered;
        }

        /// <summary>Parts on offer that pass `ok`: ones you have first, then ones you can make, then the rest.</summary>
        IEnumerable<string> PartsWhere(System.Func<PartSpec, bool> ok) => Offered().Where(i => { var s = PartCatalog.Get(i); return s != null && ok(s); })
            .OrderBy(i => PartsBin.Count(i) > 0 ? 0 : PartSources.Lacks(i) == null ? 1 : 2);

        static string KindHeading(PartKind k) => k switch
        {
            PartKind.Axle => "Axles", PartKind.Wheel => "Wheels", PartKind.Springs => "Springs", PartKind.Seat => "Seats", PartKind.Engine => "Engines",
            PartKind.Tank => "Fuel tanks", PartKind.Winch => "Winches", PartKind.Plate => "Beds", PartKind.Tool => "Anchor posts", PartKind.Hook => "Hitches",
            _ => k.ToString(),
        };

        const float TileH = 116f, TileGap = 6f, RowH = 54f;

        /// <summary>Lay the list out for this frame: what's in it and where, top to bottom, `w` wide.</summary>
        List<Item> LayOut(float w)
        {
            var items = new List<Item>();
            float y = 4f;
            void Heading(string text, string note = null) { y += 6f; items.Add(new Item { kind = Item.Kind.Heading, r = new Rect(0f, y, w, 26f), name = text, note = note }); y += 30f; }
            void Note(string text, bool bad = false) { items.Add(new Item { kind = Item.Kind.Note, r = new Rect(6f, y, w - 12f, 40f), name = text, bad = bad }); y += 44f; }
            void Tiles(IEnumerable<Item> tiles, float inset = 0f)
            {
                int k = 0; float tw = (w - inset - TileGap * 2f) / 3f;
                foreach (var t in tiles)
                {
                    t.r = new Rect(inset + (k % 3) * (tw + TileGap), y + (k / 3) * (TileH + TileGap), tw, TileH);
                    items.Add(t); k++;
                }
                if (k > 0) y += ((k + 2) / 3) * (TileH + TileGap);
            }

            string q = search.Trim().ToLowerInvariant();
            if (q.Length > 0)
            {
                Heading("Search");
                var hits = new List<Item>();
                foreach (int i in BeamSizes()) { var t = BeamTile(i); if (t.name.ToLowerInvariant().Contains(q) || "beam frame tube timber wood steel".Contains(q)) hits.Add(t); }
                foreach (var id in Offered())
                {
                    var s = PartCatalog.Get(id);
                    if (s != null && (s.name.ToLowerInvariant().Contains(q) || KindHeading(s.kind).ToLowerInvariant().Contains(q))) hits.Add(PartTile(id));
                }
                if (hits.Count == 0) Note($"Nothing called \"{search.Trim()}\"");
                Tiles(hits);
                return items;
            }

            if (listTab == BuildTab.All)
            {
                Heading("Frame");
                Tiles(BeamSizes().Select(BeamTile));
                foreach (var k in MountRules.Kinds)
                {
                    var ids = PartsWhere(s => s.kind == k).ToList();
                    if (ids.Count == 0) continue;
                    Heading(KindHeading(k));
                    Tiles(ids.Select(PartTile));
                }
                return items;
            }

            var checks = BuildChecks.For(bp, listTab);
            Heading("Needed to work", $"{checks.Count(c => c.done)} of {checks.Count}");
            string open = checkChosen ? openCheck : checks.FirstOrDefault(c => !c.done)?.id;
            foreach (var c in checks)
            {
                bool isOpen = c.id == open;
                string cid = c.id;
                items.Add(new Item
                {
                    kind = Item.Kind.Check, r = new Rect(0f, y, w, RowH), key = "check:" + c.id, check = c, open = isOpen,
                    press = () => { bool was = (checkChosen ? openCheck : open) == cid; checkChosen = true; openCheck = was ? null : cid; },
                });
                y += RowH + 4f;
                if (!isOpen) continue;
                if (c.frame) Tiles(BeamSizes().Select(BeamTile), 10f);
                else if (!c.id.StartsWith("attach "))
                {
                    var ids = PartsWhere(c.takes).ToList();
                    if (ids.Count == 0) Note("None to hand, and none the stand can make. Salvage one from a wreck", true);
                    Tiles(ids.Select(PartTile), 10f);
                }
                y += 4f;
            }
            if (checks.All(c => c.done)) Note($"It works as {(listTab == BuildTab.Vehicle ? "a vehicle" : listTab == BuildTab.Trailer ? "a trailer" : "a machine")}. Test drive it, or keep adding");
            var extras = BuildChecks.Extras(listTab).SelectMany(k => PartsWhere(s => s.kind == k)).Distinct().ToList();
            if (extras.Count > 0)
            {
                Heading("Extras");
                Tiles(extras.Select(PartTile));
            }
            return items;
        }

        // ------------------------------------------------------------------ drawing it

        static void Box(Rect r, Color c, float radius = 6f) { if (Event.current.type == EventType.Repaint) GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, radius); }
        static void Edge(Rect r, Color c, float w, float radius = 6f) { if (Event.current.type == EventType.Repaint) GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, w, radius); }

        GUIStyle dTab, dTitle, dTitleR, dLine, dLineMid, dTileName, dTileLine, dHand, dSearch, dRowName, dRowNameR, dRowLine, dTick;
        void DrawerStyles()
        {
            if (dTab != null) return;
            GUIStyle L(int size, FontStyle f = FontStyle.Normal, TextAnchor a = TextAnchor.UpperLeft, bool wrap = false) =>
                new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = f, alignment = a, wordWrap = wrap, clipping = TextClipping.Clip, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0) };
            dTab = L(16, FontStyle.Bold, TextAnchor.MiddleCenter);
            dTitle = L(19, FontStyle.Bold, TextAnchor.MiddleLeft);
            dTitleR = L(14, FontStyle.Bold, TextAnchor.MiddleRight);
            dLine = L(13, FontStyle.Normal, TextAnchor.UpperLeft, true);
            dLineMid = L(15, FontStyle.Normal, TextAnchor.MiddleLeft);
            dTileName = L(13, FontStyle.Bold, TextAnchor.UpperCenter, true);
            dTileLine = L(11, FontStyle.Bold, TextAnchor.UpperCenter, true);
            dHand = L(14, FontStyle.Bold);
            dRowName = L(15, FontStyle.Bold, TextAnchor.UpperLeft);
            dRowNameR = L(15, FontStyle.Bold, TextAnchor.UpperRight);
            dRowLine = L(12, FontStyle.Normal, TextAnchor.UpperLeft, true);
            dTick = L(15, FontStyle.Bold, TextAnchor.MiddleCenter);
            dSearch = new GUIStyle(GUI.skin.textField) { fontSize = 16, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 40, 4, 4) };
            foreach (var st in new[] { dSearch.normal, dSearch.focused, dSearch.hover, dSearch.active }) { st.textColor = DInk2; st.background = Texture2D.whiteTexture; }
        }
        static void Say(Rect r, string s, GUIStyle st, Color c) { st.normal.textColor = c; GUI.Label(r, s, st); }

        // The stand's colours: deep teal panels, a cream tag for what you're on, yellow for the stand itself.
        static readonly Color DPanel = new Color(0.09f, 0.26f, 0.29f, 0.96f), DDeep = new Color(0.06f, 0.18f, 0.21f, 1f), DHot = new Color(0.12f, 0.33f, 0.36f, 1f),
            DTag = Hex(0xF7EEDB), DInk = new Color(0.97f, 0.97f, 0.95f), DInk2 = Hex(0x1D2A2C), DDim = new Color(0.78f, 0.85f, 0.84f),
            DGood = Hex(0x48C878), DWarn = Hex(0xF7BD27);

        /// <summary>A press on this rect, this event: picks on the press itself, so a click can never land on the wrong thing.</summary>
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
            var e = Event.current;
            Vector2 mp = e.mousePosition;
            Rect panelR = new Rect(8f, 8f, DBinW, Screen.height - 16f);
            Box(panelR, DPanel, 10f);
            Box(new Rect(panelR.xMax - 5f, panelR.y + 10f, 5f, panelR.height - 20f), DWarn, 2f);
            float inner = DBinW - 25f, tx = panelR.x + 10f;

            // The tabs.
            float tw = (inner - 3f * 4f) / 4f;
            for (int i = 0; i < ListTabs.Length; i++)
            {
                var t = ListTabs[i];
                Rect r = new Rect(tx + i * (tw + 4f), panelR.y + 10f, tw, 40f);
                bool on = t == listTab;
                if (PressOn(r, mp)) { ShowTab(t.ToString()); search = ""; GUI.FocusControl(null); }
                Box(r, on ? DTag : r.Contains(mp) ? DHot : DDeep, 5f);
                bool works = t != BuildTab.All && BuildChecks.Works(bp, t);
                Say(r, t.ToString() + (works ? " ✓" : ""), dTab, on ? DInk2 : DInk);
                if (e.type == EventType.Repaint) drawerRects["tab:" + t] = r;
            }

            // Search every part.
            Rect sr = new Rect(tx, panelR.y + 56f, inner, 36f);
            Rect clear = new Rect(sr.xMax - 34f, sr.y + 3f, 30f, 30f);
            if (search.Length > 0 && PressOn(clear, mp)) { search = ""; GUI.FocusControl(null); }
            GUI.SetNextControlName("PartSearch");
            search = GUI.TextField(sr, search, 40, dSearch);
            Typing = GUI.GetNameOfFocusedControl() == "PartSearch";
            if (search.Length == 0 && !Typing) Say(new Rect(sr.x + 13f, sr.y, sr.width, sr.height), "Search every part", dLineMid, new Color(0.4f, 0.43f, 0.42f));
            if (search.Length > 0) Say(clear, "×", dTab, DInk2);
            if (Typing && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.Return)) { GUI.FocusControl(null); e.Use(); }
            if (e.type == EventType.MouseDown && !sr.Contains(mp) && Typing) GUI.FocusControl(null);
            if (e.type == EventType.Repaint) drawerRects["search"] = sr;

            // The list.
            Rect view = new Rect(tx - 2f, panelR.y + 100f, inner + 4f, panelR.yMax - 112f - (panelR.y + 100f));
            bool inView = view.Contains(mp);
            var items = LayOut(view.width - 10f);
            float contentH = items.Count == 0 ? 10f : items.Max(i => i.r.yMax) + 8f;
            listScroll.y = Scroll(view, listScroll.y, contentH, mp);
            Rect OnScreen(Rect r) => new Rect(view.x + 2f + r.x, view.y + r.y - listScroll.y, r.width, r.height);
            // Presses first, before anything is drawn or clipped: a press is just "which rect holds the mouse".
            foreach (var it in items) if (it.press != null && PressOn(OnScreen(it.r), mp, inView)) { it.press(); break; }
            GUI.BeginClip(view);
            foreach (var it in items)
            {
                Rect r = new Rect(2f + it.r.x, it.r.y - listScroll.y, it.r.width, it.r.height);
                if (r.yMax < 0f || r.y > view.height) continue;
                Rect rS = OnScreen(it.r);
                bool hot = inView && rS.Contains(mp);
                if (e.type == EventType.Repaint && it.key != null) drawerRects[it.key] = rS;
                switch (it.kind)
                {
                    case Item.Kind.Heading:
                        Say(r, it.name, dTitle, DInk);
                        if (it.note != null) Say(new Rect(r.x, r.y, r.width - 8f, r.height), it.note, dTitleR, DDim);
                        break;
                    case Item.Kind.Note:
                        Box(r, DDeep, 6f);
                        Say(new Rect(r.x + 10f, r.y + 5f, r.width - 20f, r.height - 8f), it.name, dLine, it.bad ? DWarn : DDim);
                        break;
                    case Item.Kind.Check:
                    {
                        var c = it.check;
                        Box(r, hot ? DHot : DDeep, 6f);
                        if (it.open && !c.done) Edge(r, DWarn, 2f, 6f);
                        Rect tick = new Rect(r.x + 10f, r.y + 14f, 26f, 26f);
                        if (c.done) { Box(tick, DGood, 13f); Say(tick, "✓", dTick, DInk2); }
                        else Edge(tick, it.open ? DWarn : new Color(0.62f, 0.72f, 0.72f), 2f, 13f);
                        Say(new Rect(r.x + 46f, r.y + 7f, r.width - 130f, 20f), c.label, dRowName, DInk);
                        if (c.count != null) Say(new Rect(r.xMax - 88f, r.y + 7f, 78f, 20f), c.count, dRowNameR, c.done ? DGood : DWarn);
                        bool sayHow = !c.done && it.open && c.how != null;
                        Say(new Rect(r.x + 46f, r.y + 28f, r.width - 54f, 24f), sayHow ? c.how : c.what, dRowLine, sayHow ? DWarn : DDim);
                        break;
                    }
                    case Item.Kind.Tile:
                    {
                        Box(r, it.picked ? DWarn : hot ? Color.white : DTag, 6f);
                        if (hot && !it.picked) Edge(r, DWarn, 2f, 6f);
                        if (it.icon != null) { GUI.color = new Color(1f, 1f, 1f, it.bad ? 0.45f : 1f); GUI.DrawTexture(new Rect(r.center.x - 27f, r.y + 4f, 54f, 50f), it.icon, ScaleMode.ScaleToFit); GUI.color = Color.white; }
                        Say(new Rect(r.x + 4f, r.y + 56f, r.width - 8f, 30f), it.name, dTileName, DInk2);
                        Say(new Rect(r.x + 4f, r.y + 86f, r.width - 8f, 30f), it.line, dTileLine,
                            it.picked ? DInk2 : it.bad ? new Color(0.72f, 0.2f, 0.12f) : it.good ? new Color(0.12f, 0.48f, 0.27f) : new Color(0.36f, 0.39f, 0.38f));
                        break;
                    }
                }
            }
            GUI.EndClip();
            ScrollBar(view, listScroll.y, contentH);

            // What's in your hand, and the take-off and stretch tools, along the bottom.
            Rect hand = new Rect(tx, panelR.yMax - 104f, inner, 40f);
            Box(hand, DDeep, 8f);
            string holding = dTool == DrawTool.Tube ? (TubeSizes.IsWood(TubeSizes.All[tubeSize]) ? "Wood beams: drag dot to dot" : "Steel tube: drag dot to dot")
                           : dTool == DrawTool.Erase ? "Taking off: click a part or beam"
                           : dTool == DrawTool.Stretch ? "Stretching: drag a beam end"
                           : dPart != null ? (PartCatalog.Get(dPart)?.name ?? dPart) + (PartsBin.Count(dPart) > 0 ? $"  (have {PartsBin.Count(dPart)})" : "  (made as it goes on)") : "Nothing: pick from the list";
            Say(new Rect(hand.x + 12f, hand.y + 11f, hand.width - 20f, 20f), "IN HAND   " + holding, dHand, DInk);

            float bw = workshop ? (inner - 4f) * 0.5f : inner;
            if (GUI.Button(new Rect(tx, Screen.height - 60f, bw, 40f), new GUIContent("Take off", "Click a part or beam to take it off (right-click does it any time)"), dTool == DrawTool.Erase ? chosen : button)) { youChose = true; SetDrawTool(DrawTool.Erase); }
            if (workshop && GUI.Button(new Rect(tx + 4f + bw, Screen.height - 60f, bw, 40f), new GUIContent("R  Stretch", "Drag a beam end to make it longer or shorter, or move a joint (Shift+drag does it too)"), dTool == DrawTool.Stretch ? chosen : button)) { youChose = true; SetDrawTool(DrawTool.Stretch); }
        }
    }
}
