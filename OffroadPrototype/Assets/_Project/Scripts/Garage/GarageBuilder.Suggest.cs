using System.Collections.Generic;
using System.Linq;
using Offroad.Building;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// The one suggested spot for the part in your hand: a brighter marker among all the places it fits, worked out
    /// from the frame you drew (never from a template). A steering axle near the front, a driven one near the back,
    /// wheels on a free axle end, a seat near the middle, an engine by the driven axle, a tank beside the engine.
    /// Only ever a suggestion: every other place that fits stays open, the mouse goes anywhere, and Shift ignores it.
    /// </summary>
    public partial class GarageBuilder
    {
        Vector3? suggested;
        string suggestedWhy;
        string suggestKey;

        /// <summary>The suggested spot for what's in your hand, or null (tests read it).</summary>
        public Vector3? Suggested { get { RefreshSuggestion(); return suggested; } }

        void RefreshSuggestion()
        {
            if (bp == null || !PartTool || dPart == null || moving != null || dStand != 0) { suggested = null; suggestKey = null; return; }
            string key = dPart + "|" + dTurns + "|" + bp.parts.Count + "|" + bp.parts.Sum(p => p.position.x * 3.1f + p.position.z * 7.3f + p.end.y * 1.7f);
            if (key == suggestKey) return;
            suggestKey = key;
            suggested = Suggest(dPart, out suggestedWhy);
        }

        Vector3? Suggest(string id, out string why)
        {
            why = null;
            var spec = PartCatalog.Get(id);
            var rule = BuildRules.RuleOf(spec);
            var tubes = bp.parts.Where(p => p.IsTube).ToList();
            if (spec == null || rule == null || tubes.Count == 0) return null;
            float zMin = tubes.Min(t => Mathf.Min(t.position.z, t.end.z)), zMax = tubes.Max(t => Mathf.Max(t.position.z, t.end.z));
            float len = zMax - zMin, zMid = (zMin + zMax) * 0.5f;
            var axles = BuildRules.Own(bp, PartKind.Axle).ToList();
            bool Fits(Vector3 at) => BuildRules.Fits(bp, id, at, rule.mount == Mount.OnBeam ? dTurns * 90f : 0f, Help, out _);

            switch (rule.mount)
            {
                case Mount.Rails:
                {
                    var ok = new List<float>();
                    for (float z = Mathf.Ceil(zMin / 0.05f) * 0.05f; z <= zMax + 0.001f; z += 0.05f) if (AxleFits(z, out _, out _) && Fits(new Vector3(0f, 0f, z))) ok.Add(z);
                    if (ok.Count == 0) return null;
                    bool steers = spec.axle?.steering ?? false, driven = spec.axle?.driven ?? false;
                    bool haveSteer = axles.Any(a => PartCatalog.Get(a.part)?.axle?.steering ?? false);
                    bool haveDrive = axles.Any(a => PartCatalog.Get(a.part)?.axle?.driven ?? false);
                    // Front for steering (unless something already steers), back for drive; otherwise as far from the axles already on as it goes.
                    bool front = steers && !haveSteer || !(driven && !haveDrive) && axles.Count > 0 && axles.Average(a => a.position.z) < zMid;
                    if (axles.Count > 0 && !(steers && !haveSteer) && !(driven && !haveDrive))
                    {
                        float best = ok.OrderByDescending(z => axles.Min(a => Mathf.Abs(a.position.z - z))).First();
                        why = "Suggested: away from the other axles";
                        return new Vector3(0f, RailY, best);
                    }
                    why = front ? (steers ? "Suggested: front, to steer" : "Suggested: front") : (driven ? "Suggested: back, for drive" : "Suggested: back");
                    return new Vector3(0f, RailY, front ? ok.Max() : ok.Min());
                }
                case Mount.Hub:
                {
                    var hubs = FreeHubs().Where(h => Fits(h)).ToList();
                    if (hubs.Count == 0) return null;
                    why = "Suggested: a free axle end";
                    return hubs.OrderByDescending(h => h.z).ThenBy(h => h.x).First();
                }
                case Mount.OnBeam:
                {
                    // A point to aim for, then the nearest place on a beam that fits.
                    Vector3 target;
                    var engine = BuildRules.Own(bp, PartKind.Engine).FirstOrDefault();
                    var seat = BuildRules.Own(bp, PartKind.Seat).FirstOrDefault();
                    var drive = axles.FirstOrDefault(a => PartCatalog.Get(a.part)?.axle?.driven ?? false);
                    switch (spec.kind)
                    {
                        case PartKind.Seat: target = seat != null ? seat.position + new Vector3(seat.position.x <= 0f ? 0.5f : -0.5f, 0f, 0f) : new Vector3(0f, 0f, zMid - len * 0.05f); why = seat != null ? "Suggested: beside the other seat" : "Suggested: the middle"; break;
                        case PartKind.Engine: target = drive != null ? new Vector3(0f, 0f, drive.position.z + 0.3f) : new Vector3(0f, 0f, zMin + len * 0.25f); why = drive != null ? "Suggested: by the driven axle" : "Suggested: towards the back"; break;
                        case PartKind.Tank: target = engine != null ? engine.position + new Vector3(engine.position.x <= 0f ? 0.4f : -0.4f, 0f, 0.1f) : new Vector3(0.3f, 0f, zMid); why = engine != null ? "Suggested: beside the engine" : "Suggested: near the middle"; break;
                        case PartKind.Plate: target = new Vector3(0f, 0f, zMin + len * 0.3f); why = "Suggested: over the back"; break;
                        case PartKind.Winch: target = new Vector3(0f, 0f, zMax); why = "Suggested: the front"; break;
                        case PartKind.Hook: target = new Vector3(0f, 0f, id == PartIds.TowTongue ? zMax : zMin); why = id == PartIds.TowTongue ? "Suggested: the front, to hook on" : "Suggested: the back"; break;
                        case PartKind.Tool: target = new Vector3(0f, 0f, zMin); why = "Suggested: the back"; break;
                        default: target = new Vector3(0f, 0f, zMid); why = "Suggested"; break;
                    }
                    Vector3? best = null; float bestD = float.MaxValue;
                    foreach (var t in tubes)
                        for (int i = 0; i <= 16; i++)
                        {
                            Vector3 q = Vector3.Lerp(t.position, t.end, i / 16f) + Vector3.up * t.Diameter * 0.5f;
                            if (Mathf.Abs(q.x) < 0.15f) q.x = 0f;
                            q.z = Mathf.Round(q.z / 0.05f) * 0.05f;
                            float d = (new Vector3(q.x, 0f, q.z) - new Vector3(target.x, 0f, target.z)).sqrMagnitude;
                            if (d >= bestD || !Fits(q)) continue;
                            bestD = d; best = q;
                        }
                    return best;
                }
            }
            return null;
        }

        /// <summary>The mouse near the suggested spot (and no Shift): it goes there. True when it did.</summary>
        bool SnapToSuggestion(Camera cam, Vector2 m)
        {
            RefreshSuggestion();
            if (suggested == null || (Event.current != null && Event.current.shift)) return false;
            Vector3 s = suggested.Value;
            Vector3 shown = HoldMount == Mount.Hub ? s + Vector3.up * 0.3f : s;
            if (Vector2.Distance(Screen2(cam, shown), m) > 30f) return false;
            hoverPt = s; hoverValid = true; hoverWhy = null;
            Ruled(HoldMount == Mount.Rails ? new Vector3(0f, 0f, s.z) : s);
            return true;
        }

        void DrawSuggestion(Camera cam, Texture glowTex)
        {
            RefreshSuggestion();
            if (suggested == null) return;
            Vector3 s = suggested.Value;
            Vector2 p = Screen2(cam, HoldMount == Mount.Hub ? s + Vector3.up * 0.3f : s);
            float pulse = 17f + 4f * Mathf.Sin(Time.unscaledTime * 4f);
            bool on = (hoverPt - s).sqrMagnitude < 1e-4f && hoverValid;
            GUI.color = on ? Pal.Good : new Color(1f, 0.93f, 0.45f, 0.95f);
            GUI.DrawTexture(new Rect(p.x - pulse, p.y - pulse, pulse * 2f, pulse * 2f), glowTex);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(p.x - 4f, p.y - 4f, 8f, 8f), Texture2D.whiteTexture);
            if (suggestedWhy != null && !on)
            {
                var st = rowSmall ?? GUI.skin.label;
                var size = st.CalcSize(new GUIContent(suggestedWhy));
                Rect r = new Rect(p.x - size.x * 0.5f - 6f, p.y - pulse - 26f, size.x + 12f, 22f);
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(r.x + 6f, r.y + 2f, size.x + 2f, 20f), suggestedWhy, st);
            }
        }
    }
}
