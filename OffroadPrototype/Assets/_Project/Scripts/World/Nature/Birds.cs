using Offroad.Audio;
using Offroad.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace Offroad.World
{
    /// <summary>
    /// Birds round you: a few soaring in circles high up, and flocks feeding on the ground that burst up and fly off
    /// when you come close. Only for looks, so each PC in co-op has its own.
    /// </summary>
    public class Birds : MonoBehaviour
    {
        const int Soaring = 5, Flocks = 3, PerFlock = 9;

        class Flock
        {
            public Vector3 home;
            public bool placed, up;
            public float since;
            public readonly Vector3[] at = new Vector3[PerFlock], dir = new Vector3[PerFlock];
            public readonly float[] delay = new float[PerFlock], yaw = new float[PerFlock];
        }

        readonly Flock[] flocks = new Flock[Flocks];
        readonly Matrix4x4[] bodies = new Matrix4x4[Soaring + Flocks * PerFlock], wings = new Matrix4x4[(Soaring + Flocks * PerFlock) * 2];
        readonly NatureView.Part[] body = new NatureView.Part[1], wing = new NatureView.Part[1];
        readonly Vector4[] circle = new Vector4[Soaring];   // centre x, z, radius, phase
        int count;
        Transform eye;

        /// <summary>How many flocks have been startled so far (for tests).</summary>
        public static int Startled { get; private set; }

        void Awake()
        {
            NatureMeshes.Bird(out var b, out var w);
            var mat = NatureView.Mat("Feathers");
            body[0] = new NatureView.Part(b, mat); wing[0] = new NatureView.Part(w, mat);
            for (int i = 0; i < Flocks; i++) flocks[i] = new Flock();
            for (int i = 0; i < Soaring; i++) circle[i] = new Vector4(Random.Range(-250f, 250f), Random.Range(-250f, 250f), Random.Range(25f, 60f), Random.Range(0f, 6.28f));
        }

        void LateUpdate()
        {
            if (eye == null) { var c = Camera.main; if (c == null) return; eye = c.transform; }
            Vector3 me = eye.position;
            float dt = Time.deltaTime, time = Time.time;
            count = 0;

            for (int i = 0; i < Soaring; i++)
            {
                ref Vector4 c = ref circle[i];
                // Keep within sight: one left behind joins you from the other side.
                if (c.x - me.x > 420f) c.x -= 800f; else if (me.x - c.x > 420f) c.x += 800f;
                if (c.y - me.z > 420f) c.y -= 800f; else if (me.z - c.y > 420f) c.y += 800f;
                float a = c.w + time * 9f / c.z;
                var p = new Vector3(c.x + Mathf.Cos(a) * c.z, me.y + 55f + i * 9f + Mathf.Sin(time * 0.2f + i) * 6f, c.y + Mathf.Sin(a) * c.z);
                float flap = Mathf.Sin(time * 0.35f + i * 1.7f) > 0.75f ? Mathf.Sin(time * 9f) * 22f : 7f;
                Put(p, Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a))) * Quaternion.Euler(0f, 0f, 16f), 0.95f, flap, false);
            }

            for (int i = 0; i < Flocks; i++)
            {
                var f = flocks[i];
                float far = new Vector2(f.home.x - me.x, f.home.z - me.z).magnitude;
                if (!f.placed || far > 190f || (f.up && f.since > 14f)) { Settle(f, me); if (!f.placed) continue; far = 999f; }
                if (!f.up && far < 24f)
                {
                    f.up = true; f.since = 0f; Startled++;
                    Sfx.At("bird", f.home + Vector3.up * 2f, 0.4f, 0.8f, 8f);
                }
                if (f.up) f.since += dt;
                for (int k = 0; k < PerFlock; k++)
                {
                    bool flying = f.up && f.since > f.delay[k];
                    if (flying)
                    {
                        f.dir[k] += new Vector3(Mathf.Sin(time * 1.3f + k) * 0.5f, 0f, Mathf.Cos(time * 1.1f + k * 2f) * 0.5f) * dt;
                        float climb = Mathf.Lerp(5f, 1.2f, (f.since - f.delay[k]) / 5f);
                        f.at[k] += (f.dir[k].normalized * 9f + Vector3.up * climb) * dt;
                        Put(f.at[k], Quaternion.LookRotation(f.dir[k] + Vector3.up * 0.2f), 0.42f, Mathf.Sin(time * 24f + k * 2f) * 50f, false);
                    }
                    else
                    {
                        float peck = Mathf.Sin(time * 3f + k * 2.3f) > 0.55f ? 38f : -8f;
                        Put(f.at[k], Quaternion.Euler(peck, f.yaw[k] + Mathf.Sin(time * 0.4f + k) * 40f, 0f), 0.42f, 0f, true);
                    }
                }
            }
            NatureView.Draw(body, bodies, count, ShadowCastingMode.Off);
            NatureView.Draw(wing, wings, count * 2, ShadowCastingMode.Off);
        }

        void Put(Vector3 p, Quaternion r, float size, float flap, bool folded)
        {
            bodies[count] = Matrix4x4.TRS(p, r, Vector3.one * size);
            for (int s = 0; s < 2; s++)
            {
                float k = s == 0 ? 1f : -1f;
                Quaternion w = folded ? Quaternion.Euler(0f, k * 78f, k * -12f) : Quaternion.Euler(0f, 0f, k * flap);
                wings[count * 2 + s] = Matrix4x4.TRS(p + r * new Vector3(k * 0.07f, 0.06f, 0.05f) * size, r * w, new Vector3(k, 1f, 1f) * (folded ? size * 0.5f : size));
            }
            count++;
        }

        /// <summary>Puts a flock down on open dry ground somewhere ahead or beside you.</summary>
        static void Settle(Flock f, Vector3 me)
        {
            f.placed = false;
            for (int tries = 0; tries < 4; tries++)
            {
                float a = Random.Range(0f, 6.283f), d = Random.Range(60f, 150f);
                var p = new Vector3(me.x + Mathf.Cos(a) * d, 0f, me.z + Mathf.Sin(a) * d);
                p.y = DeformableTerrain.HeightAt(p, float.NaN);
                if (float.IsNaN(p.y) || Water.Depth(p) > 0f || Mathf.Abs(DeformableTerrain.HeightAt(p + Vector3.right * 3f, p.y) - p.y) > 1.5f) continue;
                f.home = p; f.placed = true; f.up = false; f.since = 0f;
                float off = Random.Range(0f, 6.283f);
                for (int k = 0; k < PerFlock; k++)
                {
                    Vector2 o = Random.insideUnitCircle * 4f;
                    var q = new Vector3(p.x + o.x, 0f, p.z + o.y);
                    q.y = DeformableTerrain.HeightAt(q, p.y) + 0.09f;
                    f.at[k] = q; f.yaw[k] = Random.Range(0f, 360f); f.delay[k] = Random.Range(0f, 0.7f);
                    float b = off + Random.Range(-0.5f, 0.5f);
                    f.dir[k] = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                }
                return;
            }
        }
    }
}
