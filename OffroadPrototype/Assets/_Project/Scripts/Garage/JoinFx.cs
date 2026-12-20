using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// The little show when a part goes on: a shower of sparks that fly, fall and fade, and a short wobble
    /// of the part as it settles. Made from tiny glowing boxes, so it needs no particle materials.
    /// </summary>
    public class JoinFx : MonoBehaviour
    {
        static Material hot;
        Transform[] bits;
        Vector3[] vel;
        float age, life;
        Vector3 size = new Vector3(0.02f, 0.02f, 0.08f);

        /// <summary>Scraps of `look` thrown up out of something being torn to bits. They tumble and fall.</summary>
        public static void Chips(Vector3 at, Vector3 up, Material look, int count)
        {
            if (Offroad.Audio.Sfx.Muted || look == null) return;
            var go = new GameObject("Chips");
            go.transform.position = at;
            var fx = go.AddComponent<JoinFx>();
            fx.life = 0.95f; fx.tumble = true;
            fx.size = new Vector3(0.05f, 0.012f, 0.035f);
            fx.bits = new Transform[count]; fx.vel = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(b.GetComponent<Collider>());
                b.GetComponent<Renderer>().sharedMaterial = look;
                b.transform.SetParent(go.transform, false);
                b.transform.localScale = fx.size; b.transform.rotation = Random.rotation;
                Vector3 off = Random.insideUnitSphere * 1.3f; off.y = 0f;
                fx.vel[i] = up * Random.Range(2.4f, 4.2f) + off;
                fx.bits[i] = b.transform;
            }
        }
        bool tumble;

        static Material Hot
        {
            get
            {
                if (hot != null) return hot;
                var sh = Shader.Find("HDRP/Unlit");
                if (sh == null) sh = Shader.Find("Unlit/Color");
                hot = new Material(sh) { name = "Spark" };
                var c = new Color(1f, 0.75f, 0.3f);
                if (hot.HasProperty("_UnlitColor")) hot.SetColor("_UnlitColor", c);
                if (hot.HasProperty("_BaseColor")) hot.SetColor("_BaseColor", c);
                if (hot.HasProperty("_Color")) hot.SetColor("_Color", c);
                if (hot.HasProperty("_EmissionColor")) { hot.EnableKeyword("_EMISSION"); hot.SetColor("_EmissionColor", c * 4f); }
                return hot;
            }
        }

        /// <summary>Sparks at `at`, thrown mostly along `up`. `count` 12-20 for a join, fewer for a small tick.</summary>
        public static void Sparks(Vector3 at, Vector3 up, int count = 16, int seed = 0)
        {
            if (Offroad.Audio.Sfx.Muted) return;
            var go = new GameObject("Sparks");
            go.transform.position = at;
            var fx = go.AddComponent<JoinFx>();
            fx.life = 0.55f;
            fx.bits = new Transform[count];
            fx.vel = new Vector3[count];
            var rng = new System.Random(seed != 0 ? seed : Time.frameCount);
            for (int i = 0; i < count; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(b.GetComponent<Collider>());
                var r = b.GetComponent<Renderer>();
                r.sharedMaterial = Hot;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                b.transform.SetParent(go.transform, false);
                b.transform.localScale = new Vector3(0.02f, 0.02f, 0.08f);
                Vector3 dir = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);
                dir = (dir.normalized + up.normalized * 1.2f).normalized;
                fx.vel[i] = dir * (1.2f + (float)rng.NextDouble() * 2.2f);
                fx.bits[i] = b.transform;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age >= life) { Destroy(gameObject); return; }
            float k = 1f - age / life;
            for (int i = 0; i < bits.Length; i++)
            {
                vel[i] += Physics.gravity * dt;
                var t = bits[i];
                t.position += vel[i] * dt;
                if (tumble) t.Rotate(new Vector3(620f, 310f, 150f) * dt, Space.Self);
                else if (vel[i].sqrMagnitude > 0.0001f) t.rotation = Quaternion.LookRotation(vel[i]);
                t.localScale = size * (tumble ? Mathf.Clamp01(k * 4f) : k);
            }
        }
    }

    /// <summary>A part bobs down and back a few times, as if it just landed on its bolts.</summary>
    public class Wobble : MonoBehaviour
    {
        Vector3 home;
        float age;
        const float Life = 0.45f;

        public static void On(Transform t)
        {
            if (t == null || t.GetComponent<Wobble>() != null) return;
            var w = t.gameObject.AddComponent<Wobble>();
            w.home = t.localPosition;
        }

        void LateUpdate()
        {
            age += Time.deltaTime;
            if (age >= Life) { transform.localPosition = home; Destroy(this); return; }
            float d = -0.015f * Mathf.Sin(age * 38f) * (1f - age / Life);
            transform.localPosition = home + Vector3.up * d;
        }

        void OnDestroy() { if (this != null && transform != null) transform.localPosition = home; }
    }
}
