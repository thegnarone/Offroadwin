using System.Collections.Generic;
using System.Linq;
using Offroad.Player;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Building
{
    /// <summary>
    /// Makes a loose piece impossible to miss: anything on a build that isn't joined to the rest glows red and says
    /// "Not attached" over it, while you're on foot nearby. Just a look: nothing here changes the build, so it's the
    /// same on every PC (each works it out from the build it already has).
    /// </summary>
    public class LooseShow : MonoBehaviour
    {
        static LooseShow instance;
        public static void EnsureExists()
        {
            if (instance != null) return;
            instance = new GameObject("Loose parts show").AddComponent<LooseShow>();
        }

        /// <summary>Loose pieces being shown now (their part objects), for the label and for tests.</summary>
        public static IReadOnlyList<VehiclePart> Showing => instance != null ? instance.shown : (IReadOnlyList<VehiclePart>)System.Array.Empty<VehiclePart>();

        const float Near = 18f;
        static readonly Color Red = new Color(1f, 0.18f, 0.12f);
        readonly List<VehiclePart> shown = new List<VehiclePart>();
        MaterialPropertyBlock block;
        GUIStyle tag;
        float next;

        void Update()
        {
            if (Time.time < next) { Pulse(); return; }
            next = Time.time + 0.25f;
            var sw = VehicleSwitcher.Instance;
            Vector3? me = sw != null && sw.OnFoot && sw.player != null ? sw.player.transform.position : (Vector3?)null;
            var want = new List<VehiclePart>();
            if (me.HasValue)
                foreach (var t in LiveBuild.Builds)
                {
                    if (t == null || (t.transform.position - me.Value).sqrMagnitude > Near * Near || !t.TryGetComponent(out VehicleAssembly asm)) continue;
                    var bp = asm.Peek;
                    if (bp == null || !bp.parts.Any(p => p.IsTube)) continue;
                    var loose = new HashSet<int>(Joinery.Loose(bp).Select(p => bp.parts.IndexOf(p)));
                    foreach (var vp in asm.parts) if (vp != null && loose.Contains(vp.index)) want.Add(vp);
                }
            foreach (var vp in shown) if (vp != null && !want.Contains(vp)) Tint(vp, false);
            shown.Clear(); shown.AddRange(want);
            Pulse();
        }

        /// <summary>A slow throb, so it reads as "look here" and not as red paint.</summary>
        void Pulse()
        {
            float k = 0.55f + 0.45f * Mathf.Sin(Time.time * 4f);
            foreach (var vp in shown) if (vp != null) Tint(vp, true, k);
        }

        void Tint(VehiclePart vp, bool on, float k = 1f)
        {
            block ??= new MaterialPropertyBlock();
            foreach (var r in vp.GetComponentsInChildren<Renderer>())
            {
                if (!on) { r.SetPropertyBlock(null); continue; }
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", Color.Lerp(Color.white, Red, k));
                block.SetColor("_EmissiveColor", Red * (0.6f * k));
                r.SetPropertyBlock(block);
            }
        }

        void OnGUI()
        {
            var cam = Camera.main;
            if (cam == null || shown.Count == 0) return;
            tag ??= new GUIStyle(GUI.skin.box) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 0.85f, 0.8f) } };
            foreach (var vp in shown)
            {
                if (vp == null) continue;
                var rs = vp.GetComponentsInChildren<Renderer>();
                Vector3 c = rs.Length > 0 ? rs.Aggregate(rs[0].bounds, (b, r) => { b.Encapsulate(r.bounds); return b; }).center : vp.transform.position;
                Vector3 s = cam.WorldToScreenPoint(c + Vector3.up * 0.35f);
                if (s.z <= 0f) continue;
                var spec = PartCatalog.Get(vp.partId);
                string text = vp.partId == PartIds.Tube ? "Beam not joined" : $"{spec?.name ?? "Part"}: not attached";
                float w = tag.CalcSize(new GUIContent(text)).x + 16f;
                GUI.color = new Color(0.75f, 0.1f, 0.06f, 0.92f);
                GUI.Box(new Rect(s.x - w * 0.5f, Screen.height - s.y - 14f, w, 26f), text, tag);
                GUI.color = Color.white;
            }
        }
    }
}
