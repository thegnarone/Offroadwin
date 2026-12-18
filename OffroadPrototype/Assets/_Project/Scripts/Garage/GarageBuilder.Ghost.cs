using System.Collections.Generic;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// The see-through preview of the part you're placing. Away from the vehicle it floats under the pointer
    /// in pale blue; near a spot that takes it, it jumps into place and turns green if it fits, or red with a
    /// short reason why not. It's seen through the body, so a part that goes inside (an engine under the
    /// seat) still shows where it will sit.
    /// </summary>
    public partial class GarageBuilder
    {
        enum GhostLook { Free, Fits, Blocked }

        GameObject ghost;
        string ghostKey;
        readonly List<Renderer> ghostRenderers = new List<Renderer>();
        GhostLook ghostLook;
        static Material ghostFree, ghostFits, ghostBlocked;

        /// <summary>Whether the part being placed fits the spot under the pointer, and why not (tests read these).</summary>
        public bool GhostShown => ghost != null && ghost.activeSelf;
        public bool GhostFits => GhostShown && ghostLook == GhostLook.Fits;
        public bool GhostSnapped => GhostShown && ghostLook != GhostLook.Free;
        public string GhostReason { get; private set; }
        /// <summary>The spot the ghost snapped to (null while it floats). Tests can set the pointer's spot directly.</summary>
        public BuildSlot HoverSlot { get => hoverSlot; set { hoverSlot = value; hoverPinned = value != null; } }
        bool hoverPinned;

        /// <summary>
        /// Can `partId` go in `slot` right now? `reason` says why not (short, for the red tag), or what it
        /// will do (for the green one).
        /// </summary>
        public bool CanDrop(string partId, BuildSlot slot, out string reason)
        {
            var spec = PartCatalog.Get(partId);
            if (spec == null || slot == null) { reason = "Nowhere to put it"; return false; }
            if (spec.kind != slot.kind) { reason = $"{spec.name} doesn't go here"; return false; }
            var old = bp.parts.FindAll(slot.Holds);
            if (old.Count > 0 && old.TrueForAll(p => p.part == partId)) { reason = "That's already on"; return false; }
            if (old.Exists(p => Progress(p) > 0f))
            {
                reason = slot.swapOnly ? $"Unbolt all of the {slot.name.ToLowerInvariant()} first" : $"Unbolt the {PartCatalog.Get(old[0].part)?.name ?? "old one"} first";
                return false;
            }
            int need = slot.spots.Length, have = PartsBin.Count(partId);
            if (have < need) { reason = $"Need {need} of those, you have {have}"; return false; }
            reason = old.Count > 0 ? $"Fits: swaps out the {PartCatalog.Get(old[0].part)?.name ?? "old one"}" : "Fits";
            return true;
        }

        void UpdateGhost(Camera cam)
        {
            string id = open && onLift != null && cam != null ? Placing : null;
            var spec = id != null ? PartCatalog.Get(id) : null;
            if (spec == null) { HideGhost(); GhostReason = null; return; }

            var slot = hoverSlot != null && hoverSlot.kind == spec.kind ? hoverSlot : null;
            if (slot == null && OverPanels(mouse)) { HideGhost(); GhostReason = null; return; }
            string key = id + "|" + (slot != null ? slot.name : "free");
            if (key != ghostKey || ghost == null) BuildGhost(spec, slot, key);
            ghost.SetActive(true);

            if (slot != null)
            {
                ghost.transform.SetPositionAndRotation(onLift.transform.position, onLift.transform.rotation);
                bool fits = CanDrop(id, slot, out string why);
                GhostReason = why;
                SetGhostLook(fits ? GhostLook.Fits : GhostLook.Blocked);
            }
            else
            {
                // Floating under the pointer, about as far away as the middle of the vehicle.
                Ray ray = cam.ScreenPointToRay(new Vector3(mouse.x, Screen.height - mouse.y, 0f));
                ghost.transform.SetPositionAndRotation(ray.GetPoint(dist * 0.85f), onLift.transform.rotation);
                GhostReason = null;
                SetGhostLook(GhostLook.Free);
            }
        }

        void HideGhost()
        {
            if (ghost != null && ghost.activeSelf) ghost.SetActive(false);
        }

        void DestroyGhost()
        {
            if (ghost != null) Destroy(ghost);
            ghost = null; ghostKey = null;
            ghostRenderers.Clear();
        }

        void BuildGhost(PartSpec spec, BuildSlot slot, string key)
        {
            DestroyGhost();
            ghostKey = key;
            ghost = new GameObject("Build ghost");
            var spots = slot != null ? slot.spots : new[] { Vector3.zero };
            foreach (var spot in spots)
            {
                var part = new GameObject("Ghost: " + spec.name).transform;
                part.SetParent(ghost.transform, false);
                part.localPosition = spot;
                if (spec.kind == PartKind.Wheel) GhostWheel(part, spec, slot != null ? spot : (Vector3?)null);
                else if (spec.kind == PartKind.Springs) GhostSprings(part);
                else
                {
                    try
                    {
                        var b = new PartBuild { root = ghost.transform, part = part, spec = spec, placement = new PartPlacement(spec.id, spot, 1f), condition = 1f, Paint = PartMaterials.Paint(bp.paint) };
                        spec.build?.Invoke(b);
                    }
                    catch (System.Exception e) { Debug.LogWarning($"[Garage] ghost of {spec.name}: {e.Message}"); }
                    if (part.GetComponentInChildren<Renderer>() == null)
                        VehicleFactory.Prim(part, "Box", PrimitiveType.Cube, spec.massCenter, spec.massSize, null, Vector3.zero);
                }
            }
            foreach (var c in ghost.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            foreach (var mb in ghost.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
            ghostRenderers.Clear();
            ghostRenderers.AddRange(ghost.GetComponentsInChildren<Renderer>(true));
            foreach (var r in ghostRenderers)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            ghostLook = (GhostLook)(-1);
        }

        /// <summary>A tyre and rim, where the vehicle's own wheel sits (or under the pointer).</summary>
        void GhostWheel(Transform part, PartSpec spec, Vector3? spot)
        {
            var size = TyreCatalog.Sizes[Mathf.Clamp(spec.wheel?.tyreSize ?? 0, 0, TyreCatalog.Sizes.Length - 1)];
            Vector3 centre = Vector3.zero;
            if (spot.HasValue)
            {
                centre = Vector3.up * size.Radius;
                foreach (var rw in onLift.GetComponentsInChildren<RaycastWheel>(true))
                {
                    if (rw.visual == null) continue;
                    Vector3 local = onLift.transform.InverseTransformPoint(rw.visual.position);
                    if (Mathf.Abs(local.x - spot.Value.x) < 0.3f && Mathf.Abs(local.z - spot.Value.z) < 0.3f)
                    {
                        centre = local - spot.Value;
                        centre.y += size.Radius - rw.radius;   // a bigger tyre sits taller
                        break;
                    }
                }
            }
            float r = size.Radius, w = size.Width;
            VehicleFactory.Prim(part, "Tyre", PrimitiveType.Cylinder, centre, new Vector3(r * 2f, w * 0.5f, r * 2f), null, new Vector3(0, 0, 90f));
            VehicleFactory.Prim(part, "Rim", PrimitiveType.Cylinder, centre, new Vector3(r * 1.25f, w * 0.5f + 0.01f, r * 1.25f), null, new Vector3(0, 0, 90f));
        }

        /// <summary>A coil spring by each wheel of the axle.</summary>
        static void GhostSprings(Transform part)
        {
            float x = MicroDims.Track * 0.5f - 0.12f;
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 4; i++)
                    VehicleFactory.Prim(part, "Coil", PrimitiveType.Cylinder, new Vector3(s * x, 0.3f + i * 0.06f, 0f), new Vector3(0.14f, 0.012f, 0.14f), null, Vector3.zero);
        }

        void SetGhostLook(GhostLook look)
        {
            if (look == ghostLook) return;
            ghostLook = look;
            var m = GhostMaterial(look);
            foreach (var r in ghostRenderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
            }
        }

        static Material GhostMaterial(GhostLook look)
        {
            if (ghostFree == null)
            {
                ghostFree = MakeGhost(new Color(0.45f, 0.85f, 1f, 0.35f));
                ghostFits = MakeGhost(new Color(0.3f, 1f, 0.4f, 0.55f));
                ghostBlocked = MakeGhost(new Color(1f, 0.22f, 0.18f, 0.5f));
            }
            return look == GhostLook.Fits ? ghostFits : look == GhostLook.Blocked ? ghostBlocked : ghostFree;
        }

        static Material MakeGhost(Color c)
        {
            var asset = Resources.Load<Material>("GarageGhost");
            Material m;
            if (asset != null) m = new Material(asset);
            else
            {
                // Only if the saved material is missing: a solid glowing look, still easy to read.
                var sh = Shader.Find("HDRP/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                m = new Material(sh);
            }
            m.name = "Ghost";
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", new Color(c.r, c.g, c.b) * GhostGlow);
            // Drawn over the body, so a part that sits inside still shows.
            foreach (var z in new[] { "_ZTestTransparent", "_ZTestDepthEqualForOpaque" })
                if (m.HasProperty(z)) m.SetFloat(z, (float)UnityEngine.Rendering.CompareFunction.Always);
            return m;
        }

        /// <summary>How brightly ghosts glow (HDRP emissive units).</summary>
        public static float GhostGlow = 1500f;
    }
}
