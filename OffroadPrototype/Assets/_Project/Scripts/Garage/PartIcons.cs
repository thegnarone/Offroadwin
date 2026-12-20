using System.Collections.Generic;
using Offroad.Salvage;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// Little pictures of parts for the garage bin. Each part's look is put high above the map in the sunshine and
    /// photographed once with the game's own camera (so it's lit and exposed like the game), then kept.
    /// Pictures are taken a couple per frame from Warm(), outside the GUI pass; Get() returns null until ready.
    /// </summary>
    public static class PartIcons
    {
        const int Size = 128;
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();
        static readonly List<(string id, float dia)> wanted = new List<(string, float)>();

        static string Key(string id, float dia) => id + (dia > 0f ? "@" + dia.ToString("F3") : "");

        /// <summary>The picture, or null if it hasn't been taken yet (it is queued).</summary>
        public static Texture2D Get(string partId, float diameter = 0f)
        {
            if (partId == "saw.timber") { partId = PartIds.Tube; diameter = 0.12f; }
            string key = Key(partId, diameter);
            if (cache.TryGetValue(key, out var tex)) return tex;
            if (!wanted.Contains((partId, diameter))) wanted.Add((partId, diameter));
            return null;
        }

        /// <summary>Take up to `max` queued pictures now (call from LateUpdate).</summary>
        public static void Warm(Camera cam, int max = 2)
        {
            for (int i = 0; i < max && wanted.Count > 0 && cam != null; i++)
            {
                var (id, dia) = wanted[0];
                wanted.RemoveAt(0);
                cache[Key(id, dia)] = Render(cam, id, dia);
            }
        }

        static Texture2D Render(Camera cam, string partId, float diameter)
        {
            Vector3 stage = new Vector3(cam.transform.position.x, 700f, cam.transform.position.z);
            GameObject look;
            if (partId == PartIds.Tube)
            {
                look = new GameObject("Icon tube");
                foreach (var (a, b) in new[] { (new Vector3(-0.5f, 0f, -0.3f), new Vector3(0.5f, 0f, -0.3f)), (new Vector3(-0.5f, 0f, -0.3f), new Vector3(-0.2f, 0.45f, 0.2f)), (new Vector3(0.5f, 0f, -0.3f), new Vector3(0.2f, 0.45f, 0.2f)), (new Vector3(-0.2f, 0.45f, 0.2f), new Vector3(0.2f, 0.45f, 0.2f)) })
                {
                    var t = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.Destroy(t.GetComponent<Collider>());
                    t.transform.SetParent(look.transform, false);
                    Vector3 d = b - a;
                    float dia = Mathf.Max(diameter, 0.03f) * 1.8f;   // a bit fatter, so the sizes read in a small picture
                    t.transform.localPosition = (a + b) * 0.5f;
                    t.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
                    t.transform.localScale = new Vector3(dia, d.magnitude * 0.5f, dia);
                    t.GetComponent<MeshRenderer>().sharedMaterial = TubeSizes.IsWood(diameter) ? PartShapes.Sawn : TubeIconPaint;
                }
            }
            else look = PartLooks.Make(partId, 0.85f);
            if (look == null) return null;
            foreach (var c in look.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            look.transform.position = stage;
            Bounds bounds = default; bool any = false;
            foreach (var r in look.GetComponentsInChildren<Renderer>()) { if (!any) bounds = r.bounds; else bounds.Encapsulate(r.bounds); any = true; }
            if (!any) { Object.Destroy(look); return null; }

            // Borrow the game camera for one picture, then put it back exactly.
            var pos = cam.transform.position; var rot = cam.transform.rotation;
            bool ortho = cam.orthographic; float fov = cam.fieldOfView, near = cam.nearClipPlane, far = cam.farClipPlane;
            cam.orthographic = false; cam.fieldOfView = 24f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 60f;
            float radius = Mathf.Max(bounds.extents.magnitude, 0.08f);
            float dist = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.02f;
            Vector3 dir = new Vector3(0.8f, 0.6f, -0.95f).normalized;
            cam.transform.SetPositionAndRotation(bounds.center + dir * dist, Quaternion.LookRotation(-dir));
            var rt = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.orthographic = ortho; cam.fieldOfView = fov; cam.nearClipPlane = near; cam.farClipPlane = far;

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "Icon " + partId };
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            look.SetActive(false);
            Object.Destroy(look);
            return tex;
        }

        static Material tubeIcon;
        static Material TubeIconPaint => tubeIcon != null ? tubeIcon : tubeIcon = PartMaterials.Paint(new Color(0.78f, 0.16f, 0.1f));
    }
}
