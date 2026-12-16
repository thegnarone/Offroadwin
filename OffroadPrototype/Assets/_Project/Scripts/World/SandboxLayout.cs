using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// The dev sandbox, described as maths: for any spot on the 1 km map, how high the ground is and which
    /// soil it is. Pure functions with no Unity objects, safe to run on many threads, and the same answer
    /// every time. Layout follows the "Dev sandbox plan" doc: metres, (0,0) at the south-west corner,
    /// x runs east, z runs north, flat ground at 10 m.
    /// </summary>
    public static class SandboxLayout
    {
        public const float Size = 1000f, TileSize = 500f, Base = 10f, MaxHeight = 60f;
        public const int TileHeightRes = 4097, TileAlphaRes = 2048;

        /// <summary>Soils, by their index in the map's soil list.</summary>
        public enum S : byte { Pavement, Hardpack, Gravel, Washboard, Grass, LooseDirt, Sand, Mud, Clay, Rock, Snow, Ice, FirmDirt }
        public const int SoilCount = 13;

        /// <summary>Paint layers, in the terrain's layer order.</summary>
        public enum T : byte { Grass, Dirt, Mud, Gravel, Pavement, Sand, Rock, Snow }
        public const int TextureCount = 8;

        /// <summary>Paint layer each soil is drawn with.</summary>
        public static readonly T[] SoilTexture =
        {
            T.Pavement, T.Dirt, T.Gravel, T.Dirt, T.Grass, T.Dirt, T.Sand, T.Mud, T.Mud, T.Rock, T.Snow, T.Snow, T.Dirt,
        };

        // ------------------------------------------------------------ zones

        // Hub
        public const float HubMin = 455f, HubMax = 545f;

        // Outer loop: a rounded square, centre line 60 m in from the edge, 12 m wide.
        public const float LoopHalf = 440f, LoopCorner = 40f, RoadHalf = 6f;
        public const float WashboardWave = 0.9f, WashboardDepth = 0.05f;

        // Soil test strips, west of the hub: 35 m flat run-up, then a 5 degree climb west.
        public const float StripEast = 455f, StripFlatEnd = 420f, StripWest = 300f, StripSlopeDeg = 5f;
        public const float StripNorthCentre = 545f, StripSpacing = 10f, StripHalf = 4f;
        public static readonly S[] Strips = { S.Pavement, S.Gravel, S.Hardpack, S.Grass, S.LooseDirt, S.Sand, S.Mud, S.Clay, S.Snow, S.Ice };
        public static float StripCentre(int i) => StripNorthCentre - i * StripSpacing;

        // Hill climb: a 120 m square flat top, 20 m up, with ramps on its south (dirt) and east (rock) faces.
        public const float HillX0 = 190f, HillX1 = 310f, HillZ0 = 690f, HillZ1 = 810f, HillTop = 30f, RampHalf = 6f;
        public static readonly float[] RampAngles = { 15f, 25f, 35f, 45f };
        public static float SouthRampX(int k) => 205f + 30f * k;
        public static float EastRampZ(int k) => 705f + 30f * k;
        public static float RampLength(int k) => (HillTop - Base) / Mathf.Tan(RampAngles[k] * Mathf.Deg2Rad);
        public const float DriveDownZ = 790f, DriveDownDeg = 10f;

        static readonly float Tan60 = Mathf.Tan(60f * Mathf.Deg2Rad);
        static readonly float[] RampTan =
        {
            Mathf.Tan(15f * Mathf.Deg2Rad), Mathf.Tan(25f * Mathf.Deg2Rad), Mathf.Tan(35f * Mathf.Deg2Rad), Mathf.Tan(45f * Mathf.Deg2Rad),
        };
        static readonly float StripTan = Mathf.Tan(StripSlopeDeg * Mathf.Deg2Rad);
        static readonly float DriveDownTan = Mathf.Tan(DriveDownDeg * Mathf.Deg2Rad);

        // Gravel bypass beside the mud section of the loop's west side.
        static readonly Vector2[] Bypass = { new Vector2(60, 790), new Vector2(80, 760), new Vector2(80, 520), new Vector2(60, 490) };

        // ------------------------------------------------------------ the ground

        /// <summary>Height (m) and soil at a spot.</summary>
        public static void Sample(float x, float z, out float height, out S soil)
        {
            // Gentle rolling land, flattened around the zones so they all sit at 10 m.
            float flat = Flatten(x, z);
            float roll = Rolling(x, z) * flat;
            float micro = (Noise(x / 7f, z / 7f, 5) * 0.16f + Noise(x / 2.3f, z / 2.3f, 9) * 0.05f) * flat;
            float h = Base + roll + micro;
            soil = S.Grass;

            // Raised rim around the edge keeps trucks on the map.
            float edge = Mathf.Min(Mathf.Min(x, z), Mathf.Min(Size - x, Size - z));
            if (edge < 32f) { float t = 1f - edge / 32f; h += 9f * t * t; }

            // Hub: flat pavement.
            if (x >= HubMin - 6f && x <= HubMax + 6f && z >= HubMin - 6f && z <= HubMax + 6f)
            {
                float d = Mathf.Max(Mathf.Max(HubMin - x, x - HubMax), Mathf.Max(HubMin - z, z - HubMax));
                float m = 1f - Smooth(0f, 6f, d);
                h = Mathf.Lerp(h, Base, m);
                if (d <= 0f) soil = S.Pavement;
            }

            // Spoke roads: hardpack, following the gentle roll but not the small bumps.
            Road(x, z, new Vector2(500, HubMax), new Vector2(500, 934), 4f, Base + roll, S.Hardpack, ref h, ref soil);
            Road(x, z, new Vector2(500, HubMin), new Vector2(500, 66), 4f, Base + roll, S.Hardpack, ref h, ref soil);
            Road(x, z, new Vector2(HubMax, 500), new Vector2(934, 500), 4f, Base + roll, S.Hardpack, ref h, ref soil);

            // Gravel bypass around the mud.
            for (int i = 0; i < Bypass.Length - 1; i++)
                Road(x, z, Bypass[i], Bypass[i + 1], 4f, Base + roll, S.Gravel, ref h, ref soil);

            Loop(x, z, roll, ref h, ref soil);
            StripsZone(x, z, ref h, ref soil);
            HillZone(x, z, ref h, ref soil);

            height = h;
        }

        public static float Height(float x, float z) { Sample(x, z, out float h, out _); return h; }

        /// <summary>Which part of the loop a spot is on.</summary>
        public enum LoopSection { None, Pavement, Gravel, Washboard, Hardpack, Dunes, LooseDirt, Mud, TwoTrack }

        public static LoopSection SectionAt(float x, float z)
        {
            if (z < 100f) return LoopSection.Pavement;
            if (x > 900f) return z < 500f ? LoopSection.Gravel : LoopSection.Washboard;
            if (z > 900f) return x >= 500f ? LoopSection.Hardpack : LoopSection.Dunes;
            if (x < 100f) return z > 740f ? LoopSection.LooseDirt : z > 540f ? LoopSection.Mud : LoopSection.TwoTrack;
            return LoopSection.None;
        }

        static void Loop(float x, float z, float roll, ref float h, ref S soil)
        {
            float sd = RoundBox(x - 500f, z - 500f, LoopHalf, LoopCorner);
            float d = Mathf.Abs(sd);
            if (d > RoadHalf + 4f) return;
            float m = 1f - Smooth(RoadHalf, RoadHalf + 4f, d);   // 1 on the road, fading over the shoulder
            float inner = 1f - Smooth(RoadHalf - 1f, RoadHalf, d); // 1 away from the road's edges
            float road = Base + roll;
            var sec = SectionAt(x, z);
            S s = S.Hardpack;
            switch (sec)
            {
                case LoopSection.Pavement: s = S.Pavement; break;
                case LoopSection.Gravel: s = S.Gravel; break;
                case LoopSection.Washboard:
                    s = S.Washboard;
                    road += WashboardDepth * Mathf.Sin(z * (2f * Mathf.PI / WashboardWave)) * inner * Smooth(500f, 520f, z);
                    break;
                case LoopSection.Hardpack: s = S.Hardpack; break;
                case LoopSection.Dunes:
                {
                    s = S.Sand;
                    float amp = (1f + 0.8f * (Noise(x / 60f, 3.7f, 21) + 0.5f)) * Smooth(110f, 140f, x) * (1f - Smooth(460f, 490f, x));
                    road += amp * 0.5f * (1f - Mathf.Cos(x * (2f * Mathf.PI / 30f)));
                    break;
                }
                case LoopSection.LooseDirt: s = S.LooseDirt; break;
                case LoopSection.Mud:
                    s = S.Mud;
                    road -= 0.25f * inner * Smooth(540f, 552f, z) * (1f - Smooth(728f, 740f, z));
                    break;
                case LoopSection.TwoTrack:
                {
                    s = S.Grass;
                    float lat = Mathf.Abs(x - 60f);
                    float wheel = Mathf.Abs(lat - 0.86f);
                    if (z > 100f && wheel < 0.35f)
                    {
                        road -= 0.06f * (1f - Smooth(0.2f, 0.35f, wheel));
                        if (wheel < 0.28f) s = S.LooseDirt;
                    }
                    break;
                }
            }
            h = Mathf.Lerp(h, road, m);
            if (d <= RoadHalf) soil = s;
        }

        static void Road(float x, float z, Vector2 a, Vector2 b, float half, float height, S s, ref float h, ref S soil)
        {
            // Quick reject on the bounding box.
            float pad = half + 3f;
            if (x < Mathf.Min(a.x, b.x) - pad || x > Mathf.Max(a.x, b.x) + pad || z < Mathf.Min(a.y, b.y) - pad || z > Mathf.Max(a.y, b.y) + pad) return;
            float d = SegmentDistance(x, z, a, b);
            if (d > half + 3f) return;
            h = Mathf.Lerp(h, height, 1f - Smooth(half, half + 3f, d));
            if (d <= half) soil = s;
        }

        static void StripsZone(float x, float z, ref float h, ref S soil)
        {
            const float z0 = 447f, z1 = 553f;
            if (x < 220f || x > StripEast + 1f || z < z0 - 25f || z > z1 + 25f) return;
            // Surface along the strips: flat run-up, then the climb, then a 20 degree drop back down at the far end.
            float top = Base + Mathf.Max(0f, StripFlatEnd - Mathf.Max(StripWest, x)) * StripTan;
            if (x < StripWest - 10f) top -= (StripWest - 10f - x) * 0.176f; // 10 m flat top, then a gentle 10 degree way down
            // Sides drop away at 30 degrees.
            float side = Mathf.Max(z0 - z, z - z1);
            if (side > 0f) top -= side * 0.577f;
            bool onStrips = x >= StripWest && side <= 0f;
            if (!onStrips)
            {
                if (top > h) { h = top; soil = S.Grass; }
                return;
            }
            h = top;

            // Berms between the strips: 2 m wide, half a metre high.
            float rel = (StripNorthCentre + StripSpacing * 0.5f - z) / StripSpacing; // 0 at the north berm
            float frac = rel - Mathf.Floor(rel);
            float fromBerm = Mathf.Min(frac, 1f - frac) * StripSpacing;
            if (fromBerm < 1f)
            {
                h += 0.5f * (0.5f + 0.5f * Mathf.Cos(fromBerm * Mathf.PI));
                soil = S.Grass;
                return;
            }
            int i = Mathf.Clamp((int)Mathf.Floor(rel), 0, Strips.Length - 1);
            soil = Strips[i];
        }

        static void HillZone(float x, float z, ref float h, ref S soil)
        {
            if (x < 60f || x > 420f || z < 590f || z > 830f) return;
            // Body: a steep-sided block (60 degrees) around the flat top.
            float dx = Mathf.Max(0f, Mathf.Max(HillX0 - x, x - HillX1));
            float dz = Mathf.Max(0f, Mathf.Max(HillZ0 - z, z - HillZ1));
            float out0 = Mathf.Sqrt(dx * dx + dz * dz);
            float best = HillTop - out0 * Tan60;
            S bestSoil = out0 <= 0f ? S.Hardpack : S.Rock;

            for (int k = 0; k < 4; k++)
            {
                // South face: dirt ramps.
                float along = HillZ0 - z, lat = Mathf.Abs(x - SouthRampX(k));
                if (along >= 0f)
                {
                    float r = HillTop - along * RampTan[k] - Mathf.Max(0f, lat - RampHalf) * Tan60;
                    if (r > best) { best = r; bestSoil = lat <= RampHalf + 0.5f ? S.Hardpack : S.Rock; }
                }
                // East face: rock ramps.
                along = x - HillX1; lat = Mathf.Abs(z - EastRampZ(k));
                if (along >= 0f)
                {
                    float r = HillTop - along * RampTan[k] - Mathf.Max(0f, lat - RampHalf) * Tan60;
                    if (r > best) { best = r; bestSoil = S.Rock; }
                }
            }
            // West face: a gentle 10 degree way down.
            {
                float along = HillX0 - x, lat = Mathf.Abs(z - DriveDownZ);
                if (along >= 0f)
                {
                    float r = HillTop - along * DriveDownTan - Mathf.Max(0f, lat - RampHalf) * Tan60;
                    if (r > best) { best = r; bestSoil = lat <= RampHalf + 0.5f ? S.Hardpack : S.Rock; }
                }
            }
            if (best > h + 0.05f) { h = best; soil = bestSoil; }
            else if (best > h - 0.3f && bestSoil == S.Rock) soil = S.Rock; // toe of the slope
        }

        /// <summary>1 out in the open, 0 at the zones, so zones and roads around them sit on flat ground.</summary>
        static float Flatten(float x, float z)
        {
            float f = 1f;
            f *= 1f - RectMask(x, z, HubMin, HubMin, HubMax, HubMax, 60f);
            f *= 1f - RectMask(x, z, 220f, 425f, StripEast, 575f, 40f);
            f *= 1f - RectMask(x, z, 60f, 590f, 420f, 830f, 40f);
            return f;
        }

        static float RectMask(float x, float z, float x0, float z0, float x1, float z1, float feather)
        {
            float d = Mathf.Max(Mathf.Max(x0 - x, x - x1), Mathf.Max(z0 - z, z - z1));
            return 1f - Smooth(0f, feather, d);
        }

        static float Rolling(float x, float z) => Noise(x / 220f, z / 220f, 1) * 3f + Noise(x / 90f, z / 90f, 2) * 1.2f;

        // ------------------------------------------------------------ helpers

        static float RoundBox(float px, float pz, float half, float r)
        {
            float qx = Mathf.Abs(px) - half + r, qz = Mathf.Abs(pz) - half + r;
            float ox = Mathf.Max(qx, 0f), oz = Mathf.Max(qz, 0f);
            return Mathf.Sqrt(ox * ox + oz * oz) + Mathf.Min(Mathf.Max(qx, qz), 0f) - r;
        }

        static float SegmentDistance(float x, float z, Vector2 a, Vector2 b)
        {
            float abx = b.x - a.x, abz = b.y - a.y;
            float t = Mathf.Clamp01(((x - a.x) * abx + (z - a.y) * abz) / (abx * abx + abz * abz));
            float cx = a.x + abx * t - x, cz = a.y + abz * t - z;
            return Mathf.Sqrt(cx * cx + cz * cz);
        }

        /// <summary>GLSL-style smoothstep: 0 below e0, 1 above e1.</summary>
        public static float Smooth(float e0, float e1, float v) { float t = Mathf.Clamp01((v - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }

        /// <summary>Smooth value noise, roughly -0.5..0.5.</summary>
        public static float Noise(float x, float y, int seed)
        {
            int x0 = (int)Mathf.Floor(x), y0 = (int)Mathf.Floor(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(x0, y0, seed), b = Hash(x0 + 1, y0, seed), c = Hash(x0, y0 + 1, seed), d = Hash(x0 + 1, y0 + 1, seed);
            return (a + (b - a) * fx) + ((c + (d - c) * fx) - (a + (b - a) * fx)) * fy - 0.5f;
        }

        public static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }
}
