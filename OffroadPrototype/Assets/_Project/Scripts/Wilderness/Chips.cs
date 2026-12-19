using System.Collections.Generic;
using Offroad.World;
using UnityEngine;

namespace Offroad.Wilderness
{
    /// <summary>A handful of chips, dirt or leaves thrown up and falling back. Small flat boxes, gone in a second or so.</summary>
    public class Chips : MonoBehaviour
    {
        public static readonly Color Wood = new Color(0.66f, 0.48f, 0.28f), Dirt = new Color(0.22f, 0.15f, 0.09f), Stone = new Color(0.45f, 0.44f, 0.42f), Leaf = new Color(0.2f, 0.34f, 0.12f);
        static readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();
        static Mesh cube;
        static int alive;
        Transform[] bits;
        Vector3[] vel, spin;
        float age;
        const float Life = 1.2f;

        public static void Burst(Vector3 at, Color colour, int count, float speed)
        {
            if (alive > 12 || Offroad.Audio.Sfx.Muted) return;   // plenty in the air already
            if (cube == null)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube = p.GetComponent<MeshFilter>().sharedMesh;
                p.SetActive(false);   // Burst is called from collisions, where nothing may be destroyed on the spot
                Destroy(p);
            }
            if (!mats.TryGetValue(colour, out var mat) || mat == null) mats[colour] = mat = Surfaces.Worn("Chips " + ColorUtility.ToHtmlStringRGB(colour), colour, 0.05f, 0f, Surfaces.Bump.Grime, 0.2f);
            var c = new GameObject("Chips").AddComponent<Chips>();
            c.transform.position = at;
            c.bits = new Transform[count]; c.vel = new Vector3[count]; c.spin = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                var g = new GameObject("Chip");
                g.transform.SetParent(c.transform, false);
                g.transform.localScale = new Vector3(1f, 0.35f, 0.7f) * Random.Range(0.02f, 0.07f);
                g.transform.localRotation = Random.rotation;
                g.AddComponent<MeshFilter>().sharedMesh = cube;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                c.bits[i] = g.transform;
                Vector3 d = Random.insideUnitSphere;
                d.y = Mathf.Abs(d.y) + 0.4f;
                c.vel[i] = d * (speed * Random.Range(0.4f, 1f));
                c.spin[i] = Random.insideUnitSphere * 720f;
            }
        }

        void OnEnable() => alive++;
        void OnDisable() => alive--;

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age > Life) { Destroy(gameObject); return; }
            for (int i = 0; i < bits.Length; i++)
            {
                vel[i].y -= 9.8f * dt;
                bits[i].position += vel[i] * dt;
                bits[i].Rotate(spin[i] * dt, Space.Self);
                if (age > Life * 0.7f) bits[i].localScale *= Mathf.Max(0f, 1f - 4f * dt);
            }
        }
    }
}
