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
    /// A part already on the build: click it for its card (what it is, how it's held on, swap it for another, move,
    /// turn, take off), or drag it to move it. And the two views that go with Strength: Connections (how every joint is
    /// held: tacked, bolted, welded, broken) and Balance (where the weight sits, and how much is on each end).
    /// </summary>
    public partial class GarageBuilder
    {
        /// <summary>The fitted part whose card is up (null: none).</summary>
        PartPlacement chosenPart;
        /// <summary>Pressed on a fitted part with beams in hand: a click picks it, a drag moves it.</summary>
        int pressPart = -1;
        bool jointsView, balanceView;
        Vector2 swapScroll;

        /// <summary>The fitted part whose card is showing (tests read it).</summary>
        public PartPlacement ChosenPart => chosenPart != null && bp != null && bp.parts.Contains(chosenPart) ? chosenPart : null;
        public bool ConnectionsView { get => jointsView; set => jointsView = value; }
        public bool BalanceView { get => balanceView; set => balanceView = value; }
        /// <summary>What the balance view says (tests read it).</summary>
        public string BalanceText { get { Balance(out float m, out Vector3 c); return m > 0f ? BalanceLine(m, c) : null; } }

        /// <summary>Pick a fitted part, as a click on it does (tests use it).</summary>
        public void ChoosePlaced(PartPlacement p) { chosenPart = p != null && !p.IsTube ? p : null; swapScroll = Vector2.zero; }

        const float CardW = 330f;
        Rect PartCardRect => new Rect(Screen.width - CardW - 8f, DTopBarH + 8f, CardW, Mathf.Min(560f, Screen.height - DTopBarH - DBottomH - 30f));
        bool OverCard(Vector2 m) => ChosenPart != null && !HidePanels && PartCardRect.Contains(m);

        /// <summary>Mouse down with beams in hand, over a fitted part and off any snap dot: it's a press on the part, not a new beam.</summary>
        bool PressOnPart(Event e)
        {
            pressPart = -1;
            if (dTool != DrawTool.Tube || hasStart || hoverSnapped || hoverIndex < 0 || hoverIndex >= bp.parts.Count || bp.parts[hoverIndex].IsTube) return false;
            pressPart = hoverIndex;
            return true;
        }

        /// <summary>Dragged far enough from a press on a part: pick it up and carry it with the mouse. Let go to put it down.</summary>
        bool DragPart(Event e)
        {
            if (pressPart < 0 || !dDragging || moving != null) return false;
            int i = pressPart; pressPart = -1;
            chosenPart = null;
            return StartMove(i);
        }

        /// <summary>Let go after a press on a part: no drag means it was a click, so its card comes up.</summary>
        bool ReleasePart()
        {
            if (pressPart < 0) return false;
            int i = pressPart; pressPart = -1;
            if (i < bp.parts.Count) ChoosePlaced(bp.parts[i]);
            return true;
        }

        GUIStyle cardHead, cardLine, cardSmall, dTileNameL, dTileLineL;

        void DrawPartCard()
        {
            var p = ChosenPart;
            if (p == null) { chosenPart = null; return; }
            var spec = PartCatalog.Get(p.part);
            if (spec == null) { chosenPart = null; return; }
            DrawerStyles();
            if (cardHead == null)
            {
                cardHead = new GUIStyle(dTitle) { fontSize = 20, wordWrap = true };
                cardLine = new GUIStyle(dLine) { fontSize = 13 };
                cardSmall = new GUIStyle(dLine) { fontSize = 12 };
                dTileNameL = new GUIStyle(dTileName) { alignment = TextAnchor.UpperLeft };
                dTileLineL = new GUIStyle(dTileLine) { alignment = TextAnchor.UpperLeft };
            }
            var e = Event.current;
            Vector2 mp = e.mousePosition;
            Rect r = PartCardRect;
            Box(r, DPanel, 10f);
            Box(new Rect(r.x, r.y + 10f, 5f, r.height - 20f), DWarn, 2f);
            float x = r.x + 16f, w = r.width - 30f, y = r.y + 12f;

            Rect close = new Rect(r.xMax - 40f, r.y + 10f, 30f, 30f);
            if (PressOn(close, mp)) { chosenPart = null; return; }
            Say(close, "×", dTab, DInk);

            var icon = PartIcons.Get(p.part);
            if (icon != null) GUI.DrawTexture(new Rect(x, y, 56f, 56f), icon, ScaleMode.ScaleToFit);
            Say(new Rect(x + 64f, y + 2f, w - 100f, 50f), spec.name, cardHead, DInk);
            y += 62f;
            if (!string.IsNullOrEmpty(spec.blurb)) { Say(new Rect(x, y, w, 36f), spec.blurb, cardLine, DDim); y += 38f; }
            Say(new Rect(x, y, w, 18f), $"{spec.massKg:0} kg,  {VehiclePart.Describe(p.condition)}", cardSmall, DDim); y += 22f;

            // How it's held on: its joints, by kind.
            var mine = bp.joints.Where(j => j.Has(p.id)).ToList();
            string held = mine.Count == 0 ? "Not joined to anything: it needs to touch a beam"
                : string.Join(",  ", mine.GroupBy(j => j.kind).Select(g => $"{g.Count()} {Called(g.Key)}"));
            Say(new Rect(x, y, w, 34f), "Held on by  " + held, cardSmall, mine.Any(j => j.kind == JointKind.Broken) || mine.Count == 0 ? DWarn : DInk); y += 36f;

            // Move, turn, take off.
            float bw = (w - 8f) / 3f;
            if (GUI.Button(new Rect(x, y, bw, 36f), new GUIContent("Move", "Or drag it"), button)) { int i = bp.parts.IndexOf(p); chosenPart = null; StartMove(i); return; }
            bool turns = BuildRules.RuleOf(spec)?.mount == Mount.OnBeam;
            GUI.enabled = turns;
            if (GUI.Button(new Rect(x + bw + 4f, y, bw, 36f), new GUIContent("Turn", "A quarter turn (F)"), button)) { TurnInPlace(bp.parts.IndexOf(p)); chosenPart = null; return; }
            GUI.enabled = true;
            if (GUI.Button(new Rect(x + (bw + 4f) * 2f, y, bw, 36f), new GUIContent("Take off", "Back in your parts list"), button)) { RemoveAt(bp.parts.IndexOf(p)); chosenPart = null; return; }
            y += 46f;

            // Swap it for another of the same kind: yours first, then ones the stand can make.
            var others = PartsWhere(s => s.kind == spec.kind && s.id != p.part).ToList();
            Say(new Rect(x, y, w, 22f), others.Count == 0 ? "Nothing to swap it for" : "Swap it for", dRowName, DInk); y += 26f;
            Rect view = new Rect(x - 2f, y, w + 4f, r.yMax - y - 10f);
            float tw = (w - TileGap) / 2f, th = 76f;
            float contentH = ((others.Count + 1) / 2) * (th + TileGap);
            swapScroll.y = Scroll(view, swapScroll.y, contentH, mp);
            for (int i = 0; i < others.Count; i++)
            {
                Rect t = new Rect(view.x + 2f + (i % 2) * (tw + TileGap), view.y + (i / 2) * (th + TileGap) - swapScroll.y, tw, th);
                if (t.yMax < view.y || t.y > view.yMax) continue;
                string id = others[i];
                var tile = PartTile(id);
                if (PressOn(t, mp, view.Contains(mp)))
                {
                    if (tile.bad) Notice.Show(PartSources.Lacks(id));
                    else if (PartsBin.Count(id) > 0 || PartSources.MakeOnTheSpot(id)) { ShiftTo(p, id, p.position, p.turn); chosenPart = null; return; }
                }
                bool hot = view.Contains(mp) && t.Contains(mp);
                Box(t, hot ? Color.white : DTag, 6f);
                if (tile.icon != null) { GUI.color = new Color(1f, 1f, 1f, tile.bad ? 0.45f : 1f); GUI.DrawTexture(new Rect(t.x + 4f, t.y + 6f, 44f, 44f), tile.icon, ScaleMode.ScaleToFit); GUI.color = Color.white; }
                Say(new Rect(t.x + 52f, t.y + 6f, t.width - 56f, 36f), tile.name, dTileNameL, DInk2);
                Say(new Rect(t.x + 6f, t.y + 52f, t.width - 10f, 22f), tile.line, dTileLineL, tile.bad ? new Color(0.72f, 0.2f, 0.12f) : tile.good ? new Color(0.12f, 0.48f, 0.27f) : new Color(0.36f, 0.39f, 0.38f));
            }
            ScrollBar(view, swapScroll.y, contentH);
        }

        static string Called(JointKind k) => k switch { JointKind.Bolt => "bolted", JointKind.Tack => "tacked", JointKind.Weld => "welded", _ => "broken" };

        // ------------------------------------------------------------------ the balance view

        GUIStyle balanceTag;

        void DrawBalance(Camera cam, Texture glowTex)
        {
            if (!balanceView || Event.current.type != EventType.Repaint) return;
            Balance(out float mass, out Vector3 com);
            if (mass <= 0f) return;
            balanceTag ??= new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            Vector2 c = Screen2(cam, com), floor = Screen2(cam, new Vector3(com.x, 0f, com.z));
            GUI.color = new Color(1f, 0.85f, 0.2f, 0.9f);
            for (int i = 0; i <= 12; i++) { Vector2 q = Vector2.Lerp(c, floor, i / 12f); GUI.DrawTexture(new Rect(q.x - 2f, q.y - 2f, 4f, 4f), Texture2D.whiteTexture); }
            float pulse = 14f + 2f * Mathf.Sin(Time.unscaledTime * 3f);
            GUI.DrawTexture(new Rect(c.x - pulse, c.y - pulse, pulse * 2f, pulse * 2f), glowTex);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(c.x - 4f, c.y - 4f, 8f, 8f), Texture2D.whiteTexture);
            Vector2 sz = new Vector2(300f, 48f);
            Rect tagR = new Rect(c.x - sz.x * 0.5f, c.y - pulse - sz.y - 6f, sz.x, sz.y);
            Box(tagR, DDeep, 6f);
            Edge(tagR, DWarn, 2f, 6f);
            balanceTag.normal.textColor = DInk;
            GUI.Label(tagR, BalanceLine(mass, com), balanceTag);
        }

        /// <summary>"240 kg, 62% on the back wheels, centre 0.42 m up": the balance in one plain line.</summary>
        string BalanceLine(float mass, Vector3 com)
        {
            var axles = BuildRules.Own(bp, PartKind.Axle).OrderByDescending(a => a.position.z).ToList();
            string split = "";
            if (axles.Count >= 2)
            {
                float front = axles[0].position.z, back = axles[axles.Count - 1].position.z, wb = front - back;
                if (wb > 0.1f)
                {
                    float onFront = Mathf.Clamp01((com.z - back) / wb);
                    split = onFront >= 0.5f ? $"{onFront * 100f:0}% on the front wheels" : $"{(1f - onFront) * 100f:0}% on the back wheels";
                }
            }
            string side = Mathf.Abs(com.x) > 0.05f ? $", leans {(com.x > 0f ? "right" : "left")} {Mathf.Abs(com.x) * 100f:0} cm" : "";
            return $"{mass:0} kg" + (split.Length > 0 ? ",  " + split : "") + side + $"\ncentre of weight {com.y:0.00} m up";
        }
    }
}
