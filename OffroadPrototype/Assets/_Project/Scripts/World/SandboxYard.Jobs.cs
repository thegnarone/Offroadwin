using Offroad.Salvage;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>What the yard's jobs put up: the boards that offer them, the mended roof, the second bay.</summary>
    public static partial class SandboxYard
    {
        /// <summary>A plank on a stake with a scrap of paper nailed to it: something could be done here.</summary>
        public static GameObject JobBoard(Transform parent, Vector3 foot, float yaw)
        {
            var g = ItemMesh.Make("Yard: job board", m =>
            {
                var k = new YardKit(m, 3u);
                k.Timber(V(0f, -0.1f, 0f), V(0.02f, 1.55f, 0f), 0.06f, 0.05f, YardKit.Beam);
                m.Box(V(0f, 1.32f, -0.04f), V(0.62f, 0.44f, 0.025f), YardKit.NewWood, V(0f, 0f, 3f));
                m.Box(V(0f, 1.32f, -0.056f), V(0.46f, 0.33f, 0.004f), YardKit.Trim, V(0f, 0f, -2f));
                for (int i = 0; i < 4; i++) m.Box(V(-0.03f + 0.02f * i, 1.42f - i * 0.06f, -0.06f), V(0.34f - 0.05f * (i % 3), 0.014f, 0.003f), YardKit.Dark, V(0f, 0f, -2f));
                m.Cyl(V(0f, 1.465f, -0.062f), 0.022f, 0.012f, YardKit.Rust(1), V(90f, 0f, 0f));
            });
            g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(foot, Quaternion.Euler(0f, yaw, 0f));
            return g;
        }

        /// <summary>A tin shade on a cord with a lamp in it (`at` above the yard's ground).</summary>
        public static Light GarageLamp(Transform parent, Vector3 at)
        {
            var g = ItemMesh.Make("Yard: lamp shade", m =>
            {
                m.Turned(Vector3.zero, YardKit.Rust(3), Vector3.zero, new Vector2(0.26f, 0f), new Vector2(0.07f, 0.15f), new Vector2(0.03f, 0.2f));
                m.Cyl(V(0f, 0.02f, 0f), 0.09f, 0.07f, Offroad.Vehicle.Parts.PartMaterials.Lamp);
                m.Bar(V(0f, 0.2f, 0f), V(0f, 1.5f, 0f), 0.012f, YardKit.Dark);
            });
            g.transform.SetParent(parent, false);
            g.transform.position = at + Vector3.up * G;
            return Lamp(parent, at + Vector3.down * 0.08f, 1700000f, 14f, new Color(1f, 0.85f, 0.62f));
        }

        static GameObject Add(Transform parent, string name, uint seed, System.Action<YardKit> draw)
        {
            var g = ItemMesh.Make("Yard: " + name, m => draw(new YardKit(m, seed)));
            g.transform.SetParent(parent, false);
            g.transform.position = Vector3.up * G;
            ItemMesh.HideFarAway(g, 0.004f);
            return g;
        }

        /// <summary>New sheets where the holes were (they don't match, and won't for years), and a new bit of ridge.</summary>
        public static GameObject RoofMended(Transform parent) => Add(parent, "roof mended", 51u, k =>
        {
            k.SheetRoof(WestEave0, WestEave1, WestUp, (i, row) => !WestGap(i, row), YardKit.Fresh, 0.1f);
            k.SheetRoof(EastEave0, EastEave1, EastUp, (i, row) => !EastGap(i, row), YardKit.Fresh, 0.1f);
            foreach (float s in new[] { -1f, 1f }) k.m.Box(V(Mid + s * 0.2f, Ridge + 0.06f, GZ0 - 0.5f + 3.5f * 17f / 6f), V(0.46f, 0.012f, 2.95f), YardKit.Fresh, V(0f, 0f, -s * 16f));
            k.Timber(V(806.5f, RoofAt(806.5f) - 0.13f, 538.2f), V(806.5f, RoofAt(806.5f) - 0.13f, 541.8f), 0.07f, 0.07f, YardKit.NewWood);
        });

        /// <summary>A lean-to against the garage's east wall: new timber, tin that was new somewhere else, open to the front.</summary>
        public static GameObject SecondBayUp(Transform parent)
        {
            const float A = 818.15f, B = 826.9f, N = 533.6f, S = 547.4f, High = 3.62f, Low = 2.95f;
            float Top(float x) => Mathf.Lerp(High, Low, (x - A) / (B - A));
            var g = Add(parent, "second bay", 52u, k =>
            {
                Material wood = YardKit.NewWood;
                k.Block(A, B + 0.1f, N - 0.2f, S, -0.1f, 0.02f, YardKit.Concrete);
                foreach (float z in new[] { N + 0.1f, 538.2f, 542.8f, S - 0.1f })
                {
                    k.Timber(V(B - 0.1f, 0f, z), V(B - 0.1f, Low - 0.1f, z), 0.16f, 0.16f, wood); k.Timber(V(A + 0.12f, 0f, z), V(A + 0.12f, High - 0.1f, z), 0.14f, 0.14f, wood);
                    k.Timber(V(A, High - 0.1f, z), V(B + 0.25f, Top(B + 0.25f) - 0.1f, z), 0.09f, 0.18f, wood);
                    k.Timber(V(B - 0.1f, Low - 0.75f, z), V(B - 0.75f, Top(B - 0.75f) - 0.18f, z), 0.07f, 0.09f, wood);
                }
                foreach (float f in new[] { 0.05f, 0.35f, 0.65f, 0.97f }) { float x = Mathf.Lerp(A, B, f); k.Timber(V(x, Top(x) + 0.015f, N - 0.3f), V(x, Top(x) + 0.015f, S + 0.3f), 0.07f, 0.06f, wood); }
                foreach (float y in new[] { 0.5f, 1.9f }) { k.Timber(V(B - 0.02f, y, N), V(B - 0.02f, y, S), 0.05f, 0.09f, wood); k.Timber(V(A, y, S - 0.02f), V(B, y, S - 0.02f), 0.05f, 0.09f, wood); }
                k.SheetWall(new Vector2(B + 0.03f, N), new Vector2(B + 0.03f, S), Vector2.right, 0.02f, _ => Low - 0.02f, null, 0.2f);
                k.SheetWall(new Vector2(A, S + 0.03f), new Vector2(B, S + 0.03f), Vector2.up, 0.02f, s => Top(A + s) - 0.02f, null, 0.2f);
                k.SheetRoof(V(B + 0.4f, Top(B + 0.4f) + 0.06f, N - 0.4f), V(B + 0.4f, Top(B + 0.4f) + 0.06f, S + 0.4f), V(A - B - 0.4f, High - Top(B + 0.4f), 0f), null, YardKit.Fresh, 0.1f);
                k.Timber(V(A, High - 0.06f, N - 0.34f), V(B + 0.4f, Top(B + 0.4f) - 0.06f, N - 0.34f), 0.03f, 0.18f, wood);
            });
            var was = solid;
            solid = g.transform;
            void Wall(float x0, float x1, float z0, float z1, float y1) { var c = Solid(x0, x1, z0, z1, 0f, y1); c.center -= Vector3.up * G; }
            Wall(B - 0.15f, B + 0.08f, N, S, Low); Wall(A, B, S - 0.1f, S + 0.1f, Low);
            solid = was;
            var lamp = GarageLamp(g.transform, V(822.5f, 2.95f, 540.5f));
            lamp.intensity = 1100000f;
            LampWake.On(lamp);
            return g;
        }
    }
}
