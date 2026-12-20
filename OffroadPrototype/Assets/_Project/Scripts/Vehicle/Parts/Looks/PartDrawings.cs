using Offroad.Salvage;
using UnityEngine;

namespace Offroad.Vehicle.Parts.Looks
{
    /// <summary>
    /// The drawings behind the bolt-on parts' looks (tanks, beds, seats, winch, frames), in each part's own space.
    /// Only what you see: PartShapes keeps every collider, bolt point and weight exactly as before.
    /// </summary>
    public static class PartDrawings
    {
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static Vector2 P(float r, float y) => new Vector2(r, y);
        static readonly Vector3 AlongX = new Vector3(0f, 0f, -90f), AlongZ = new Vector3(90f, 0f, 0f);

        // ------------------------------------------------------------------ fuel tanks

        /// <summary>An oil drum lying along z on two timber saddles, strapped down, with its bungs and a filler welded on top.</summary>
        public static void DrumTank(ItemMesh m, Vector3 s, Vector3 c, Material paint)
        {
            float R = Mathf.Min(s.x, s.y) * 0.5f, h = s.z * 0.5f;
            float hoop = s.z * 0.17f;
            m.Lathe(c, paint, AlongZ, 28, false,
                P(0f, -h + 0.004f), P(R * 0.96f, -h + 0.004f), P(R * 1.01f, -h), P(R * 1.025f, -h + 0.012f), P(R * 0.995f, -h + 0.024f),
                P(R, -hoop - 0.022f), P(R * 1.028f, -hoop - 0.008f), P(R * 1.028f, -hoop + 0.008f), P(R, -hoop + 0.022f),
                P(R, hoop - 0.022f), P(R * 1.028f, hoop - 0.008f), P(R * 1.028f, hoop + 0.008f), P(R, hoop + 0.022f),
                P(R * 0.995f, h - 0.024f), P(R * 1.025f, h - 0.012f), P(R * 1.01f, h), P(R * 0.96f, h - 0.004f), P(0f, h - 0.004f));
            // Bungs in the end, a filler neck and cap on top, an outlet and hose at the bottom of the back end.
            m.HexHead(c + V(R * 0.55f, R * 0.1f, h - 0.004f), Vector3.forward, 0.06f, PartMaterials.Zinc);
            m.HexHead(c + V(-R * 0.6f, R * 0.1f, h - 0.004f), Vector3.forward, 0.03f, PartMaterials.Zinc);
            m.MCyl(c + V(0f, R + 0.02f, s.z * 0.3f), 0.065f, 0.05f, PartMaterials.Weld);
            m.DomeHead(c + V(0f, R + 0.045f, s.z * 0.3f), Vector3.up, 0.085f, 0.035f, PartMaterials.Black);
            m.MBar(c + V(0f, -R * 0.75f, -h - 0.002f), c + V(0f, -R * 0.75f, -h - 0.04f), 0.025f, PartMaterials.Zinc, 8);
            m.MBar(c + V(0f, -R * 0.75f, -h - 0.04f), c + V(0.06f, -R * 0.9f, -h - 0.1f), 0.02f, PartMaterials.Rubber, 8);
            // Saddles and straps.
            foreach (float z in new[] { -0.3f, 0.3f })
            {
                float zz = z * s.z;
                m.Board(V(0f, 0.04f, zz), V(s.x * 0.85f, 0.08f, 0.07f), PartMaterials.Timber, PartMaterials.EndGrain, default, 11 + (int)(z * 10f));
                m.Ring(V(c.x, c.y, zz), Vector3.forward, R + 0.006f, 0.007f, PartMaterials.Strap, 0f, 0, 3f);
                for (int k = -1; k <= 1; k += 2) m.Bolt(V(k * (R + 0.02f), 0.08f, zz), Vector3.up, 0.018f, PartMaterials.Zinc, 20f * k);
            }
        }

        /// <summary>A pressed steel tank: rounded edges, a welded flange round its middle, swage ribs, two straps, filler, sender and outlet.</summary>
        public static void BoxTank(ItemMesh m, Vector3 s, Vector3 c, Material paint)
        {
            float hy = s.y * 0.47f;
            m.Slab(c, Vector3.zero, s.x, s.y * 0.94f, s.z, Mathf.Min(s.x, s.y) * 0.2f, 0f, 1, paint, paint);
            m.MBox(c, V(s.x + 0.014f, 0.008f, s.z + 0.014f), paint);
            foreach (float z in new[] { -0.22f, 0.22f }) m.MBox(c + V(0f, hy, z * s.z), V(s.x * 0.7f, 0.008f, 0.022f), paint);
            foreach (float x in new[] { -0.3f, 0.3f })
            {
                Vector3 a = c + V(x * s.x, 0f, 0f);
                m.MBox(a + V(0f, hy + 0.003f, 0f), V(0.03f, 0.004f, s.z * 0.86f), PartMaterials.Strap);
                for (int e = -1; e <= 1; e += 2)
                {
                    m.MBox(a + V(0f, 0f, e * (s.z * 0.5f + 0.002f)), V(0.03f, s.y * 0.75f, 0.004f), PartMaterials.Strap, V(e * 18f, 0f, 0f));
                    m.Bolt(a + V(0f, -hy + 0.01f, e * (s.z * 0.5f + 0.004f)), V(0f, 0f, e), 0.014f, PartMaterials.Zinc);
                }
            }
            // Filler neck leaning out, its cap; the gauge sender plate and its screws; an outlet with a hose.
            Vector3 neck = c + V(s.x * 0.12f, hy + 0.02f, s.z * 0.3f);
            m.MCyl(neck, 0.04f, 0.05f, paint, V(-20f, 0f, 0f));
            m.HexHead(neck + V(0f, 0.022f, 0.008f), Quaternion.Euler(-20f, 0f, 0f) * Vector3.up, 0.06f, PartMaterials.Black);
            Vector3 sender = c + V(-s.x * 0.2f, hy + 0.002f, -s.z * 0.15f);
            m.Disk(sender, Vector3.up, 0.07f, 0.006f, PartMaterials.Zinc);
            for (int i = 0; i < 5; i++) m.DomeHead(sender + Quaternion.Euler(0f, i * 72f, 0f) * V(0.028f, 0.006f, 0f), Vector3.up, 0.008f, 0.004f, PartMaterials.Zinc);
            m.MBar(c + V(s.x * 0.3f, -hy * 0.6f, -s.z * 0.5f), c + V(s.x * 0.3f, -hy * 0.6f, -s.z * 0.5f - 0.03f), 0.015f, PartMaterials.Zinc, 8);
            m.MBar(c + V(s.x * 0.3f, -hy * 0.6f, -s.z * 0.5f - 0.03f), c + V(s.x * 0.36f, -hy * 0.9f, -s.z * 0.5f - 0.09f), 0.014f, PartMaterials.Rubber, 8);
        }

        // ------------------------------------------------------------------ beds

        /// <summary>Sawn planks on two bearers, low boards all round with steel corner angles, and coach bolts.</summary>
        public static void PlankBed(ItemMesh m)
        {
            var g = PartMaterials.Timber; var e = PartMaterials.EndGrain;
            for (int s = -1; s <= 1; s += 2) m.Timber(V(0f, 0.035f, s * 0.42f), V(0f, 90f, 0f), 0.07f, 0.07f, 1.1f, 40 + s, g, e);
            for (int i = 0; i < 7; i++)
            {
                float w = 0.146f + LookKit.Rand(7, i) * 0.008f, x = -0.48f + i * 0.16f, z = (i * 29 % 5 - 2) * 0.006f;
                m.Board(V(x, 0.085f + LookKit.Rand(8, i) * 0.003f, z), V(w, 0.03f, 1.24f - LookKit.Rand(9, i) * 0.02f), g, e, V(0f, (LookKit.Rand(10, i) - 0.5f) * 0.6f, 0f), 60 + i);
                for (int s = -1; s <= 1; s += 2) m.DomeHead(V(x, 0.1f, s * 0.42f + z * 0.3f), Vector3.up, 0.02f, 0.007f, PartMaterials.Strap);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                m.Board(V(s * 0.555f, 0.17f, 0f), V(0.03f, 0.14f, 1.26f), g, e, default, 80 + s);
                m.Board(V(0f, 0.17f, s * 0.625f), V(1.1f, 0.14f, 0.03f), g, e, default, 90 + s);
                for (int k = -1; k <= 1; k += 2)
                {
                    // An angle bracket on the outside of each corner, bolted through both boards.
                    Vector3 corner = V(s * 0.572f, 0.17f, k * 0.642f);
                    m.MBox(corner + V(0f, 0f, -k * 0.045f), V(0.005f, 0.1f, 0.08f), PartMaterials.Strap);
                    m.MBox(corner + V(-s * 0.045f, 0f, 0f), V(0.08f, 0.1f, 0.005f), PartMaterials.Strap);
                    for (int j = -1; j <= 1; j += 2)
                    {
                        m.DomeHead(corner + V(0.002f * s, j * 0.03f, -k * 0.05f), V(s, 0f, 0f), 0.016f, 0.006f, PartMaterials.Zinc);
                        m.DomeHead(corner + V(-s * 0.05f, j * 0.03f, 0.002f * k), V(0f, 0f, k), 0.016f, 0.006f, PartMaterials.Zinc);
                    }
                }
            }
        }

        /// <summary>Logs side by side on two log bearers, staked at the corners, side logs lashed to the stakes, iron dogs pinning the ends.</summary>
        public static void LogBed(ItemMesh m, Material wood, Material bark)
        {
            var end = PartMaterials.EndGrain;
            for (int s = -1; s <= 1; s += 2) m.Log(V(-0.54f, 0.035f, s * 0.4f), V(0.54f, 0.035f, s * 0.4f), 0.07f, bark, end, 3 + s);
            for (int i = 0; i < 8; i++)
            {
                float x = -0.455f + i * 0.13f, half = 0.6f + (i * 37 % 5) * 0.008f, sl = (i * 13 % 3 - 1) * 0.015f;
                m.Log(V(x, 0.1f, -half + sl), V(x, 0.1f, half + sl), 0.125f, bark, end, 20 + i);
                if (i % 2 == 0 && i < 7)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        // An iron dog: a staple across two logs near the end.
                        float z = s * (half - 0.08f);
                        m.MBar(V(x, 0.165f, z), V(x + 0.13f, 0.165f, z), 0.012f, PartMaterials.Strap, 6);
                        m.MBar(V(x, 0.165f, z), V(x, 0.14f, z), 0.012f, PartMaterials.Strap, 6);
                        m.MBar(V(x + 0.13f, 0.165f, z), V(x + 0.13f, 0.14f, z), 0.012f, PartMaterials.Strap, 6);
                    }
            }
            for (int s = -1; s <= 1; s += 2)
            {
                m.Log(V(s * 0.52f, 0.2f, -0.6f), V(s * 0.52f, 0.2f, 0.6f), 0.1f, bark, end, 40 + s);
                for (int e = -1; e <= 1; e += 2)
                {
                    m.Log(V(s * 0.46f, 0.14f, e * 0.52f), V(s * 0.465f, 0.34f, e * 0.52f), 0.055f, wood, end, 50 + s * 3 + e);
                    // Lashing: turns of rope round stake and side log together.
                    for (int k = 0; k < 3; k++)
                        m.Ring(V(s * 0.49f, 0.22f, e * (0.52f - 0.018f * k)), Vector3.forward, 0.055f, 0.012f, PartMaterials.Hemp, 0.15f, 70 + k);
                }
            }
        }

        /// <summary>Five deck planks with gaps between, coach bolts where they cross the frame below.</summary>
        public static void TrailerDeck(ItemMesh m)
        {
            for (int i = 0; i < 5; i++)
            {
                float x = -0.44f + i * 0.22f;
                m.Board(V(x, 0.6f, -0.05f), V(0.205f, 0.05f, 2.5f - LookKit.Rand(3, i) * 0.03f), PartMaterials.Timber, PartMaterials.EndGrain, V(0f, (LookKit.Rand(4, i) - 0.5f) * 0.3f, 0f), 100 + i);
                foreach (float z in new[] { 1.1f, 0.5f, -0.6f, -1.2f })
                    for (int k = -1; k <= 1; k += 2) m.DomeHead(V(x + k * 0.06f, 0.625f, z), Vector3.up, 0.022f, 0.008f, PartMaterials.Strap);
            }
        }

        /// <summary>
        /// The micro truck's steel bed: a ribbed deck, sides with a rolled top rail and stake pockets, a tailgate with
        /// latches and its lamps, rust coming through low down, and a ladder guard of round bar behind the cab.
        /// </summary>
        public static void MicroBed(ItemMesh m, float W, float L, float y)
        {
            var paint = LookKit.PaintSlot; float x = W * 0.5f;
            m.MBox(V(0f, y, 0f), V(W, 0.04f, L), PartMaterials.Metal);
            for (int i = 0; i < 7; i++) m.MBox(V(-W * 0.4f + i * W * 0.8f / 6f, y + 0.024f, 0f), V(0.03f, 0.01f, L - 0.08f), PartMaterials.Metal);
            m.MBox(V(0f, y - 0.06f, 0f), V(0.9f, 0.08f, L - 0.1f), PartMaterials.Black);
            for (int s = -1; s <= 1; s += 2)
            {
                m.MBox(V(s * x, y + 0.16f, 0f), V(0.04f, 0.28f, L), paint);
                m.MBar(V(s * x, y + 0.3f, -L * 0.5f), V(s * x, y + 0.3f, L * 0.5f), 0.045f, paint, 10);
                m.MBox(V(s * x, y + 0.12f, 0f), V(0.046f, 0.02f, L - 0.06f), paint);   // pressed swage line
                foreach (float z in new[] { -0.7f, 0f, 0.7f }) m.MBox(V(s * (x - 0.03f), y + 0.28f, z), V(0.05f, 0.04f, 0.06f), PartMaterials.Black);
                // Rust bubbling through along the bottom.
                for (int k = 0; k < 2; k++)
                    m.MBox(V(s * (x + 0.001f), y + 0.035f, -0.6f + k * 0.9f + LookKit.Rand(6, k) * 0.2f), V(0.043f, 0.025f, 0.25f + LookKit.Rand(8, k) * 0.2f), PartMaterials.Rust);
                // Tail lamp: a black bezel and its lens.
                m.MBox(V(s * (x - 0.14f), y - 0.1f, -L * 0.5f - 0.008f), V(0.2f, 0.12f, 0.02f), PartMaterials.Black);
                m.MBox(V(s * (x - 0.14f), y - 0.1f, -L * 0.5f - 0.018f), V(0.17f, 0.09f, 0.01f), PartMaterials.Tail);
                // Tailgate latch and its chain.
                m.MBox(V(s * (x - 0.03f), y + 0.25f, -L * 0.5f + 0.01f), V(0.05f, 0.04f, 0.04f), PartMaterials.Zinc);
                m.MBar(V(s * (x - 0.02f), y + 0.25f, -L * 0.5f + 0.04f), V(s * (x - 0.02f), y + 0.12f, -L * 0.5f - 0.01f), 0.01f, PartMaterials.Zinc, 6);
            }
            m.MBox(V(0f, y + 0.16f, -L * 0.5f + 0.02f), V(W, 0.28f, 0.04f), paint);
            for (int k = -1; k <= 1; k += 2) m.MBox(V(k * W * 0.22f, y + 0.16f, -L * 0.5f - 0.002f), V(W * 0.32f, 0.16f, 0.04f), paint);
            // Guard: round bars.
            float gz = L * 0.5f + 0.06f;
            m.MBar(V(-x + 0.03f, 1.62f, gz), V(x - 0.03f, 1.62f, gz), 0.042f, PartMaterials.Black, 10);
            for (int s = -1; s <= 1; s += 2) m.MBar(V(s * (x - 0.03f), y + 0.02f, gz), V(s * (x - 0.03f), 1.64f, gz), 0.042f, PartMaterials.Black, 10);
            for (int i = 0; i < 5; i++)
            {
                float gx = -0.44f + i * 0.22f;
                m.MBar(V(gx, 0.86f, gz), V(gx, 1.62f, gz), 0.022f, PartMaterials.Black, 8);
                m.WeldBead(V(gx, 1.6f, gz), Vector3.up, 0.022f, PartMaterials.Weld, i);
            }
            m.MBar(V(-x + 0.03f, 0.88f, gz), V(x - 0.03f, 0.88f, gz), 0.03f, PartMaterials.Black, 8);
        }

        // ------------------------------------------------------------------ seats

        /// <summary>A pleated pad: a base with `n` rolls on top along `along` (its own z), seams between them.</summary>
        static void Pad(ItemMesh m, Vector3 pos, Quaternion turn, float w, float h, float len, int n, Material vinyl)
        {
            float baseH = h * 0.6f;
            m.Slab(pos + turn * V(0f, -h * 0.2f, 0f), turn.eulerAngles, w, baseH, len, baseH * 0.35f, 0f, 3, vinyl, vinyl);
            float pw = w * 0.86f / n, top = h * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float px = -w * 0.43f + pw * (i + 0.5f);
                m.Slab(pos + turn * V(px, top - pw * 0.28f, 0f), turn.eulerAngles, pw * 1.02f, pw * 0.56f, len * 0.92f, pw * 0.2f, 0f, 4, vinyl, vinyl);
                if (i > 0) m.MBox(pos + turn * V(px - pw * 0.5f, top - pw * 0.5f, 0f), V(0.006f, pw * 0.3f, len * 0.9f), PartMaterials.Seam, turn.eulerAngles);
            }
            // Piping round the edges of the pad.
            for (int s = -1; s <= 1; s += 2)
                m.MBar(pos + turn * V(s * w * 0.48f, top * 0.55f, -len * 0.46f), pos + turn * V(s * w * 0.48f, top * 0.55f, len * 0.46f), 0.012f, PartMaterials.Seam, 6);
        }

        /// <summary>A bucket seat: pleated cushion and back between high bolsters, on a black tube frame with slider runners. One split taped over.</summary>
        public static void BucketSeat(ItemMesh m)
        {
            var vinyl = PartMaterials.VinylRed; var frame = PartMaterials.Strap;
            // Runners, then the frame up to the shell.
            for (int s = -1; s <= 1; s += 2)
            {
                m.MBox(V(s * 0.15f, 0.012f, 0f), V(0.035f, 0.024f, 0.42f), frame);
                m.MBox(V(s * 0.15f, 0.03f, 0.01f), V(0.022f, 0.014f, 0.34f), PartMaterials.Zinc);
                for (int e = -1; e <= 1; e += 2) m.HexHead(V(s * 0.15f, 0.024f, e * 0.18f), Vector3.up, 0.016f, PartMaterials.Zinc);
                m.MBar(V(s * 0.15f, 0.035f, 0.15f), V(s * 0.17f, 0.085f, 0.17f), 0.022f, frame, 8);
                m.MBar(V(s * 0.15f, 0.035f, -0.15f), V(s * 0.17f, 0.085f, -0.17f), 0.022f, frame, 8);
            }
            m.MBar(V(-0.12f, 0.03f, 0.21f), V(0.12f, 0.03f, 0.21f), 0.014f, PartMaterials.Zinc, 6);   // slider bar
            // Shell under the cushion and behind the back.
            m.Slab(V(0f, 0.1f, 0.01f), Vector3.zero, 0.48f, 0.05f, 0.44f, 0.02f, 0f, 5, PartMaterials.Black, PartMaterials.Black);
            Quaternion back = Quaternion.Euler(-10f, 0f, 0f) * Quaternion.Euler(-90f, 0f, 0f);
            Vector3 bc = V(0f, 0.47f, -0.24f);
            m.Slab(bc + back * V(0f, -0.035f, 0f), back.eulerAngles, 0.48f, 0.04f, 0.64f, 0.02f, 0f, 6, PartMaterials.Black, PartMaterials.Black);
            // Cushion and back, pleated.
            Pad(m, V(0f, 0.155f, 0.02f), Quaternion.identity, 0.34f, 0.08f, 0.42f, 4, vinyl);
            Pad(m, bc + back * V(0f, 0.01f, 0f), back, 0.34f, 0.07f, 0.58f, 4, vinyl);
            // Bolsters each side of cushion and back, piped along their tops.
            for (int s = -1; s <= 1; s += 2)
            {
                Quaternion lean = Quaternion.Euler(0f, 0f, -s * 8f);
                m.Slab(V(s * 0.205f, 0.18f, 0.0f), lean.eulerAngles, 0.07f, 0.12f, 0.42f, 0.03f, 0f, 7, vinyl, vinyl);
                m.MBar(V(s * 0.21f, 0.242f, -0.19f), V(s * 0.21f, 0.242f, 0.2f), 0.012f, PartMaterials.Seam, 6);
                Quaternion bl = back * Quaternion.Euler(0f, -s * 8f, 0f);
                m.Slab(bc + back * V(s * 0.205f, 0.04f, 0f), bl.eulerAngles, 0.07f, 0.09f, 0.6f, 0.03f, 0f, 8, vinyl, vinyl);
            }
            // Head of the back rounded over, and grey tape over a split in the cushion.
            m.MBar(bc + back * V(-0.22f, 0.02f, 0.3f), bc + back * V(0.22f, 0.02f, 0.3f), 0.07f, vinyl, 10);
            m.MBox(V(0.06f, 0.198f, 0.08f), V(0.07f, 0.003f, 0.12f), PartMaterials.Tape, V(0f, 25f, 0f));
            m.MBox(V(0.04f, 0.199f, 0.1f), V(0.06f, 0.003f, 0.1f), PartMaterials.Tape, V(0f, -15f, 0f));
        }

        /// <summary>A bench: long pleated cushion and back in old brown vinyl, piped edges, a steel frame behind and under, one tear taped.</summary>
        public static void BenchSeat(ItemMesh m)
        {
            var vinyl = PartMaterials.Seat; var frame = PartMaterials.Strap;
            Pad(m, Vector3.zero, Quaternion.identity, 1.1f, 0.1f, 0.45f, 9, vinyl);
            Quaternion back = Quaternion.Euler(-8f, 0f, 0f) * Quaternion.Euler(-90f, 0f, 0f);
            Vector3 bc = V(0f, 0.3f, -0.25f);
            Pad(m, bc, back, 1.1f, 0.08f, 0.5f, 9, vinyl);
            m.MBar(bc + back * V(-0.54f, 0.0f, 0.25f), bc + back * V(0.54f, 0.0f, 0.25f), 0.075f, vinyl, 10);
            // Frame: a tube along the back and under the front edge, brackets down to the floor.
            m.MBar(bc + back * V(-0.5f, -0.06f, -0.1f), bc + back * V(0.5f, -0.06f, -0.1f), 0.025f, frame, 8);
            m.MBar(V(-0.5f, -0.06f, 0.18f), V(0.5f, -0.06f, 0.18f), 0.025f, frame, 8);
            for (int s = -1; s <= 1; s += 2)
            {
                m.MBox(V(s * 0.42f, -0.07f, -0.02f), V(0.03f, 0.03f, 0.44f), frame);
                m.MBox(V(s * 0.42f, -0.06f, -0.25f), V(0.06f, 0.06f, 0.005f), frame);
                m.HexHead(V(s * 0.42f, -0.06f, -0.253f), Vector3.back, 0.016f, PartMaterials.Zinc);
            }
            m.MBox(V(-0.3f, 0.052f, 0.05f), V(0.09f, 0.003f, 0.16f), PartMaterials.Tape, V(0f, 12f, 0f));
        }

        // ------------------------------------------------------------------ winch

        /// <summary>
        /// A small electric winch round the origin, drum along x: flanged drum wound with greasy wire rope, a gearbox
        /// end with its clutch lever, a finned motor with its terminals, tie bars, a foot plate, a roller fairlead and a hook.
        /// </summary>
        public static void Winch(ItemMesh m)
        {
            var dark = PartMaterials.Black; var iron = PartMaterials.Iron; var zinc = PartMaterials.Zinc;
            m.MCyl(Vector3.zero, 0.08f, 0.16f, iron, AlongX, 16);
            for (int s = -1; s <= 1; s += 2) m.Disk(V(s * 0.084f, 0f, 0f), V(s, 0f, 0f), 0.17f, 0.008f, dark);
            m.Coil(V(-0.078f, 0f, 0f), 0.048f, 0.011f, 13f, 0.156f, PartMaterials.Cable, V(0f, 0f, -90f));
            m.Coil(V(-0.078f, 0f, 0f), 0.059f, 0.011f, 12.5f, 0.15f, PartMaterials.Cable, V(0f, 0f, -90f));
            m.Coil(V(-0.03f, 0f, 0f), 0.07f, 0.011f, 5f, 0.07f, PartMaterials.Cable, V(0f, 0f, -90f));
            m.MBar(V(0.01f, -0.072f, 0.02f), V(0f, -0.005f, 0.09f), 0.011f, PartMaterials.Cable, 6);
            // Gearbox end.
            m.Slab(V(-0.125f, 0f, 0f), V(0f, 90f, 0f), 0.15f, 0.17f, 0.065f, 0.03f, 0f, 2, dark, dark);
            for (int i = 0; i < 4; i++) m.HexHead(V(-0.158f, 0.055f * (i < 2 ? 1f : -1f), 0.055f * (i % 2 == 0 ? 1f : -1f)), Vector3.left, 0.012f, zinc);
            m.MBar(V(-0.125f, 0.085f, -0.02f), V(-0.125f, 0.13f, -0.05f), 0.012f, zinc, 6);
            m.DomeHead(V(-0.125f, 0.13f, -0.05f), V(0f, 1f, -0.6f), 0.03f, 0.03f, PartMaterials.Shock);
            // Motor: finned can, end cap, terminals with red and black boots.
            m.Slab(V(0.115f, 0f, 0f), V(0f, 90f, 0f), 0.15f, 0.17f, 0.04f, 0.03f, 0f, 3, dark, dark);
            m.MCyl(V(0.205f, 0f, 0f), 0.12f, 0.14f, dark, AlongX, 18);
            for (int i = 0; i < 5; i++) m.Ring(V(0.15f + i * 0.026f, 0f, 0f), Vector3.right, 0.062f, 0.007f, dark, 0f, 0, 1f);
            m.DomeHead(V(0.275f, 0f, 0f), Vector3.right, 0.12f, 0.035f, dark);
            m.MCyl(V(0.25f, 0.068f, 0.02f), 0.018f, 0.02f, PartMaterials.Shock);
            m.MCyl(V(0.25f, 0.068f, -0.025f), 0.018f, 0.02f, dark);
            // Tie bars, foot plate and its bolts.
            for (int s = -1; s <= 1; s += 2) m.MBar(V(-0.095f, s * 0.06f, -0.06f), V(0.095f, s * 0.06f, -0.06f), 0.016f, zinc, 8);
            m.MBox(V(0.03f, -0.092f, -0.01f), V(0.42f, 0.01f, 0.13f), dark);
            for (int s = -1; s <= 1; s += 2) for (int e = -1; e <= 1; e += 2) m.HexHead(V(0.03f + s * 0.18f, -0.087f, -0.01f + e * 0.045f), Vector3.up, 0.016f, zinc);
            // Roller fairlead: a frame and four rollers round the rope's way out.
            float fz = 0.09f;
            m.MBox(V(0f, 0.058f, fz), V(0.17f, 0.018f, 0.025f), dark); m.MBox(V(0f, -0.058f, fz), V(0.17f, 0.018f, 0.025f), dark);
            for (int s = -1; s <= 1; s += 2) m.MBox(V(s * 0.078f, 0f, fz), V(0.018f, 0.1f, 0.025f), dark);
            for (int s = -1; s <= 1; s += 2)
            {
                m.MCyl(V(0f, s * 0.035f, fz), 0.024f, 0.13f, zinc, AlongX, 10);
                m.MCyl(V(s * 0.052f, 0f, fz), 0.024f, 0.06f, zinc, default, 10);
            }
            // The hook end: a thimble eye, then a hook with its latch.
            m.Ring(V(0f, 0f, 0.125f), Vector3.right, 0.016f, 0.009f, PartMaterials.Spring, 0f, 0, 1f);
            m.MBar(V(0f, -0.016f, 0.14f), V(0f, -0.05f, 0.15f), 0.016f, PartMaterials.Spring, 8);
            m.Ring(V(0f, -0.075f, 0.165f), Vector3.right, 0.024f, 0.013f, PartMaterials.Spring, 0f, 0, 1f);
        }

        // ------------------------------------------------------------------ frames

        /// <summary>A round tube from a to c with weld beads at both ends (a home-made tube frame).</summary>
        public static void WeldedTube(ItemMesh m, Vector3 a, Vector3 c, float dia, Material mat, int seed)
        {
            Vector3 d = (c - a).normalized;
            m.MBar(a, c, dia, mat, 12);
            m.WeldBead(a + d * dia * 0.1f, d, dia, PartMaterials.Weld, seed);
            m.WeldBead(c - d * dia * 0.1f, d, dia, PartMaterials.Weld, seed + 1);
        }

        /// <summary>A pressed steel C-channel rail along z (open side facing inward, toward -side), centred on `c`.</summary>
        public static void Channel(ItemMesh m, Vector3 c, float side, float w, float h, float len, Material mat)
        {
            const float t = 0.007f;
            m.MBox(c + V(side * (w * 0.5f - t * 0.5f), 0f, 0f), V(t, h, len), mat);
            for (int k = -1; k <= 1; k += 2) m.MBox(c + V(0f, k * (h * 0.5f - t * 0.5f), 0f), V(w, t, len), mat);
        }

        /// <summary>The joint of a crossmember onto a rail: a gusset plate with four rivets.</summary>
        public static void Gusset(ItemMesh m, Vector3 at, float side, Material mat)
        {
            m.MBox(at, V(0.005f, 0.1f, 0.12f), mat);
            for (int i = 0; i < 4; i++) m.DomeHead(at + V(side * 0.0025f, (i < 2 ? 0.03f : -0.03f), (i % 2 == 0 ? 0.04f : -0.04f)), V(side, 0f, 0f), 0.014f, 0.006f, mat);
        }
    }
}
