using System.Collections.Generic;
using System.Linq;
using Offroad.UI;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// Stretching tubes: grab a tube end (a joint, if several tubes meet there) and drag it. Every tube that ends at
    /// that joint follows, so you can lengthen a rail, shorten a brace or lean a roll hoop without redrawing it.
    /// Snapping still works (other joints, the grid, 15 degree angles; Ctrl for free), mirror moves the twin joint,
    /// and the steel is paid or refunded for the change in length.
    /// </summary>
    public partial class GarageBuilder
    {
        bool stretching;                 // a joint is being dragged now
        Vector3 stretchFrom, stretchTo;   // where the joint was, and where it would go
        string stretchWhy;               // why it can't go there (null if it can)
        readonly List<GameObject> stretchGhosts = new List<GameObject>();

        /// <summary>
        /// One colour per job on the build screen, so nothing blends: the grid stays quiet, the build keeps its paint,
        /// white dots are spots to snap to, cyan marks where the part you hold can go, green means yes, red means no,
        /// amber is the tube you are drawing from, orange squares are ends you can stretch.
        /// </summary>
        static class Pal
        {
            public static readonly Color GridMinor = new Color(0.20f, 0.25f, 0.29f), GridMajor = new Color(0.33f, 0.40f, 0.45f), GridFaint = new Color(0.24f, 0.29f, 0.33f);
            public static readonly Color Centre = new Color(0.62f, 0.46f, 0.18f);
            public static readonly Color Snap = new Color(0.92f, 0.96f, 1f, 0.85f), Target = new Color(0.35f, 0.85f, 1f, 0.9f);
            public static readonly Color Good = new Color(0.35f, 0.95f, 0.5f, 0.95f), Bad = new Color(1f, 0.35f, 0.3f, 0.9f);
            public static readonly Color Start = new Color(1f, 0.78f, 0.3f, 0.95f), Handle = new Color(1f, 0.58f, 0.12f, 1f), HandleFill = new Color(0.12f, 0.12f, 0.14f, 1f);
            public static readonly Color Hover = new Color(1f, 1f, 1f, 0.35f), Flash = new Color(1f, 0.85f, 0.4f, 1f);
        }

        bool StretchActive => dTool == DrawTool.Stretch || (Event.current != null && Event.current.shift && dTool == DrawTool.Tube && !hasStart);

        /// <summary>Every tube end in the build (not middles: those aren't joints you can move).</summary>
        IEnumerable<Vector3> TubeEnds()
        {
            foreach (var p in bp.parts) if (p.IsTube) { yield return p.position; yield return p.end; }
        }

        bool NearestEnd(Camera cam, Vector2 m, out Vector3 end)
        {
            end = default; float best = SnapPx * 1.4f; bool found = false;
            foreach (var s in TubeEnds())
            {
                float d = Vector2.Distance(Screen2(cam, s), m);
                if (d < best) { best = d; end = s; found = true; }
            }
            return found;
        }

        static bool Same(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-4f;

        /// <summary>The tubes as they'd be with the joint at `from` moved to `to` (and its mirror twin, with mirror on).</summary>
        List<(int index, Vector3 a, Vector3 b)> Stretched(Vector3 from, Vector3 to)
        {
            var moved = new List<(int, Vector3, Vector3)>();
            bool twin = mirror && !Same(Mirror(from), from);
            for (int i = 0; i < bp.parts.Count; i++)
            {
                var p = bp.parts[i];
                if (!p.IsTube) continue;
                Vector3 a = p.position, b = p.end;
                bool hit = false;
                if (Same(a, from)) { a = to; hit = true; } else if (twin && Same(a, Mirror(from))) { a = Mirror(to); hit = true; }
                if (Same(b, from)) { b = to; hit = true; } else if (twin && Same(b, Mirror(from))) { b = Mirror(to); hit = true; }
                if (hit) moved.Add((i, a, b));
            }
            return moved;
        }

        bool StretchOk(Vector3 from, Vector3 to, out string why, out float steelChange)
        {
            steelChange = 0f; why = null; woodChange = 0f;
            if (Same(from, to)) { why = ""; return false; }
            foreach (var (i, a, b) in Stretched(from, to))
            {
                var p = bp.parts[i];
                float len = (b - a).magnitude;
                if (len < MinTube) { why = "Too short: a tube needs at least 10 cm"; return false; }
                if (len > MaxTube) { why = $"Too long: {MaxTube:0.0} m at most in one piece"; return false; }
                if (p.IsWood) woodChange += (len - p.Length) * TubeSizes.KgPerMetre(p.Diameter);
                else steelChange += (len - p.Length) * TubeSizes.KgPerMetre(p.Diameter);
            }
            if (steelChange > MaterialStock.Kg(MatKind.Steel)) { why = $"Not enough steel: needs {steelChange:0.0} kg more"; return false; }
            if (woodChange > MaterialStock.Kg(MatKind.Timber)) { why = $"Not enough timber: needs {woodChange:0.0} kg more"; return false; }
            return true;
        }
        float woodChange;   // from the last StretchOk

        /// <summary>Move the joint at `from` to `to`: every tube ending there follows. False (and a notice) if it can't.</summary>
        public bool MoveJoint(Vector3 from, Vector3 to)
        {
            if (!StretchOk(from, to, out var why, out float steel)) { if (!string.IsNullOrEmpty(why)) Notice.Show(why); return false; }
            var moved = Stretched(from, to);
            if (moved.Count == 0) return false;
            Remember("stretch");
            float before = moved.Sum(m => bp.parts[m.index].Length);
            foreach (var (i, a, b) in moved) { bp.parts[i].position = a; bp.parts[i].end = b; }
            if (woodChange > 0f) MaterialStock.Take(MatKind.Timber, woodChange); else MaterialStock.Add(MatKind.Timber, -woodChange);
            if (steel > 0f) MaterialStock.Take(MatKind.Steel, steel); else MaterialStock.Add(MatKind.Steel, -steel);
            float after = moved.Sum(m => bp.parts[m.index].Length);
            string say = moved.Count == 1 || (mirror && moved.Count == 2)
                ? $"Tube {(after > before ? "lengthened" : "shortened")} to {(moved[0].b - moved[0].a).magnitude:0.00} m"
                : $"Joint moved: {moved.Count} tubes follow";
            var joins = new List<Vector3> { to };
            if (mirror && !Same(Mirror(from), from)) joins.Add(Mirror(to));
            return Commit(say + (steel >= 0.05f ? $", {steel:0.0} kg more steel" : steel <= -0.05f ? $", {-steel:0.0} kg steel back" : ""), joins);
        }

        /// <summary>Where the dragged joint would land for this mouse position: snapped like drawing is.</summary>
        Vector3 StretchTarget(Camera cam, Vector2 m, bool free)
        {
            // Other joints and middles first (not the ones being moved).
            var moving = Stretched(stretchFrom, stretchFrom).Select(x => x.index).ToList();
            if (!free)
            {
                float best = SnapPx; Vector3 spot = default; bool found = false;
                for (int i = 0; i < bp.parts.Count; i++)
                {
                    var p = bp.parts[i];
                    if (!p.IsTube || moving.Contains(i)) continue;
                    foreach (var s in new[] { p.position, p.end, (p.position + p.end) * 0.5f })
                    {
                        float d = Vector2.Distance(Screen2(cam, s), m);
                        if (d < best) { best = d; spot = s; found = true; }
                    }
                }
                if (found) return spot;
            }
            if (!MouseOnPlaneThrough(cam, m, stretchFrom, out var raw)) return stretchTo;
            if (free) return raw;
            // Angle-snap along the tube being stretched (when there's just one), else the grid.
            var tubes = Stretched(stretchFrom, stretchFrom).Where(x => Same(x.a, stretchFrom) || Same(x.b, stretchFrom)).ToList();
            if (tubes.Count == 1)
            {
                Vector3 other = Same(tubes[0].a, stretchFrom) ? tubes[0].b : tubes[0].a;
                return AngleSnap(other, raw);
            }
            return GridSnap(raw);
        }

        /// <summary>The mouse on the drawing plane, but through the joint itself (its height in top view, its side in side view).</summary>
        bool MouseOnPlaneThrough(Camera cam, Vector2 m, Vector3 through, out Vector3 local)
        {
            local = through;
            var ray = cam.ScreenPointToRay(new Vector3(m.x, Screen.height - m.y, 0f));
            Vector3 o = ToLocal(ray.origin), d = onLift.transform.InverseTransformDirection(ray.direction);
            if (view == DrawView.Side)
            {
                if (Mathf.Abs(d.x) < 1e-4f) return false;
                float t = (through.x - o.x) / d.x; if (t <= 0f) return false;
                local = o + d * t; local.x = through.x;
            }
            else
            {
                if (Mathf.Abs(d.y) < 1e-4f) return false;
                float t = (through.y - o.y) / d.y; if (t <= 0f) return false;
                local = o + d * t; local.y = through.y;
            }
            local.x = Mathf.Clamp(local.x, -GridHalfX, GridHalfX);
            local.z = Mathf.Clamp(local.z, GridBack, GridFront);
            local.y = Mathf.Clamp(local.y, 0.1f, GridTop);
            return true;
        }

        /// <summary>Mouse handling while stretching. True if it used the event.</summary>
        bool StretchMouse(Event e, Camera cam, bool overUi)
        {
            if (e.button != 0) return false;
            if (e.type == EventType.MouseDown && !overUi && StretchActive && NearestEnd(cam, e.mousePosition, out var end))
            {
                stretching = true; stretchFrom = stretchTo = end; stretchWhy = "";
                e.Use(); return true;
            }
            if (!stretching) return false;
            if (e.type == EventType.MouseDrag)
            {
                stretchTo = StretchTarget(cam, e.mousePosition, e.control || e.command);
                StretchOk(stretchFrom, stretchTo, out stretchWhy, out _);
                e.Use(); return true;
            }
            if (e.type == EventType.MouseUp)
            {
                stretching = false;
                if (!Same(stretchFrom, stretchTo)) MoveJoint(stretchFrom, stretchTo);
                e.Use(); return true;
            }
            return false;
        }

        /// <summary>Handles on every tube end while the stretch tool is out, and a live label while dragging.</summary>
        void StretchMarks(Camera cam, Vector2 m)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!(StretchActive || stretching)) return;
            bool hasHover = NearestEnd(cam, m, out var hover);
            foreach (var s in TubeEnds().Distinct())
            {
                Vector2 p = Screen2(cam, s);
                bool hot = stretching ? Same(s, stretchFrom) : hasHover && Same(s, hover);
                float r = hot ? 9f : 6f;
                GUI.color = Pal.Handle;
                GUI.DrawTexture(new Rect(p.x - r - 2f, p.y - r - 2f, (r + 2f) * 2f, (r + 2f) * 2f), Texture2D.whiteTexture);
                GUI.color = hot ? Pal.Good : Pal.HandleFill;
                GUI.DrawTexture(new Rect(p.x - r, p.y - r, r * 2f, r * 2f), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            if (!stretching || Same(stretchFrom, stretchTo)) return;
            Vector2 at = Screen2(cam, stretchTo);
            string text;
            bool good = StretchOk(stretchFrom, stretchTo, out var why, out float steel);
            if (!good) text = why;
            else
            {
                var tubes = Stretched(stretchFrom, stretchTo);
                var first = tubes[0];
                float was = bp.parts[first.index].Length, now = (first.b - first.a).magnitude;
                text = $"{now:0.00} m  (was {was:0.00})" + (tubes.Count > (mirror ? 2 : 1) ? $"   {tubes.Count} tubes follow" : "")
                     + (steel >= 0.05f ? $"   +{steel:0.0} kg steel" : steel <= -0.05f ? $"   {-steel:0.0} kg back" : "");
            }
            if (string.IsNullOrEmpty(text)) return;
            var style = good ? tagGood : tagBad;
            var size = style.CalcSize(new GUIContent(text));
            GUI.Box(new Rect(Mathf.Min(at.x + 18f, Screen.width - size.x - 16f), at.y + 14f, size.x + 12f, 24f), text, style);
        }

        void UpdateStretchGhosts()
        {
            var tubes = stretching && !Same(stretchFrom, stretchTo) ? Stretched(stretchFrom, stretchTo) : new List<(int, Vector3, Vector3)>();
            bool ok = tubes.Count > 0 && StretchOk(stretchFrom, stretchTo, out _, out _);
            var mat = MakeGhostCached(ok);
            for (int i = 0; i < Mathf.Max(tubes.Count, stretchGhosts.Count); i++)
            {
                if (i >= stretchGhosts.Count) stretchGhosts.Add(null);
                var g = stretchGhosts[i];
                if (i < tubes.Count) SetTubeGhost(ref g, true, tubes[i].Item2, tubes[i].Item3, mat);
                else if (g != null) g.SetActive(false);
                stretchGhosts[i] = g;
            }
        }

        void StretchCleanup()
        {
            stretching = false;
            foreach (var g in stretchGhosts) if (g != null) Destroy(g);
            stretchGhosts.Clear();
        }
    }
}
