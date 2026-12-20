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

        /// <summary>The raised rim round the edge. Off when the sandbox sits inside the valley as its proving ground.</summary>
        public static bool Rim = true;

        /// <summary>Soils, by their index in the map's soil list.</summary>
        public enum S : byte { Pavement, Hardpack, Gravel, Washboard, Grass, LooseDirt, Sand, Mud, Clay, Rock, Snow, Ice, FirmDirt, BogMud, BogClay }
        public const int SoilCount = 15;

        /// <summary>Paint layers, in the terrain's layer order.</summary>
        public enum T : byte { Grass, Dirt, Mud, Gravel, Pavement, Sand, Rock, Snow }
        public const int TextureCount = 8;

        /// <summary>Paint layer each soil is drawn with.</summary>
        public static readonly T[] SoilTexture =
        {
            T.Pavement, T.Dirt, T.Gravel, T.Dirt, T.Grass, T.Dirt, T.Sand, T.Mud, T.Mud, T.Rock, T.Snow, T.Snow, T.Dirt, T.Mud, T.Mud,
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
            float edge = Mathf.Min(Mathf.Min(x, z), Mathf.Min(Size - x, Size - z));
            if (!Rim) micro *= Smooth(0f, 20f, edge); // smooth where it meets the valley's coarser ground
            float h = Base + roll + micro;
            soil = S.Grass;

            // Raised rim around the edge keeps trucks on the map.
            if (Rim && edge < 32f) { float t = 1f - edge / 32f; h += 9f * t * t; }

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
            SkidpadZone(x, z, ref h, ref soil);
            ArticulationZone(x, z, ref h, ref soil);
            DigZone(x, z, ref h, ref soil);
            WetZone(x, z, ref h, ref soil);
            FordZone(x, z, ref h, ref soil);
            JumpZone(x, z, ref h, ref soil);
            ColdZone(x, z, ref h, ref soil);
            TownZone(x, z, ref h, ref soil);
            YardZone(x, z, ref h, ref soil);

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

        // ------------------------------------------------------------ drop 2 zones

        // Skidpad: 100 m circle, north half pavement, south half hardpack.
        public const float SkidX = 170f, SkidZ = 500f, SkidR = 50f;

        static void SkidpadZone(float x, float z, ref float h, ref S soil)
        {
            float dx = x - SkidX, dz = z - SkidZ;
            if (dx * dx + dz * dz > (SkidR + 6f) * (SkidR + 6f)) return;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            h = Mathf.Lerp(h, Base, 1f - Smooth(SkidR, SkidR + 6f, d));
            if (d <= SkidR) soil = z >= SkidZ ? S.Pavement : S.Hardpack;
        }

        // Articulation course: three lanes running north. Axle twisters, ditches, and step-ups
        // (the step-ups are solid blocks placed by SandboxWorld, on flat hardpack here).
        public const float ArtZ0 = 265f, ArtZ1 = 405f;
        public const float TwistX = 125f, DitchX = 190f, StepX = 255f, ArtLaneHalf = 12f;
        public static readonly float[] StepHeights = { 0.3f, 0.6f, 0.9f };
        public static float StepZ(int i) => 295f + 40f * i;
        public const float StepLength = 8f, StepHalfWidth = 10f;
        public const float DitchDiagonalZ = 300f, DitchStraightZ = 345f, DitchSecondStraightZ = 385f;

        static void ArticulationZone(float x, float z, ref float h, ref S soil)
        {
            if (x < 95f || x > 285f || z < ArtZ0 - 10f || z > ArtZ1 + 10f) return;
            h = Base;
            soil = S.Hardpack;
            if (z < ArtZ0 || z > ArtZ1) return;

            // Axle twisters: half-metre mounds under one wheel track, then the other, every 3 m.
            if (Mathf.Abs(x - TwistX) < 4f && z > 272f && z < 398f)
            {
                int k = Mathf.RoundToInt((z - 275f) / 3f);
                float mz = 275f + 3f * k;
                float mx = TwistX + ((k & 1) == 0 ? -0.9f : 0.9f);
                float d = Mathf.Sqrt((x - mx) * (x - mx) + (z - mz) * (z - mz));
                if (d < 1.6f) h += 0.5f * (0.5f + 0.5f * Mathf.Cos(d / 1.6f * Mathf.PI));
            }

            // Ditches: 1 m deep, 4 m wide. Two straight across the lane, one at 45 degrees.
            float lat = Mathf.Abs(x - DitchX);
            if (lat < ArtLaneHalf)
            {
                float fade = 1f - Smooth(ArtLaneHalf - 3f, ArtLaneHalf, lat);
                float d1 = Mathf.Abs(z - DitchStraightZ);
                float d2 = Mathf.Abs((x - DitchX) - (z - DitchDiagonalZ)) * 0.7071f;
                float d3 = Mathf.Abs(z - DitchSecondStraightZ);
                float d = Mathf.Min(d1, Mathf.Min(d2, d3));
                if (d < 2f) { h -= 1f * (0.5f + 0.5f * Mathf.Cos(d / 2f * Mathf.PI)) * fade; soil = S.LooseDirt; }
            }
        }

        // Dig pit and recovery hole.
        public const float PitX = 350f, PitZ = 360f, PitHalf = 15f, PitDepth = 2f;
        public const float HoleX = 410f, HoleZ = 310f;
        public static readonly float[] AnchorDistances = { 15f, 30f, 45f };

        static void DigZone(float x, float z, ref float h, ref S soil)
        {
            if (x < 310f || x > 450f || z < 280f || z > 420f) return;
            h = Base;
            // Pit: 30 x 30 m, 2 m deep, 25 degree walls you can drive down.
            float edge = Mathf.Min(PitHalf - Mathf.Abs(x - PitX), PitHalf - Mathf.Abs(z - PitZ));
            if (edge > -2f)
            {
                soil = S.LooseDirt;
                if (edge > 0f) h -= Mathf.Min(PitDepth, edge * 0.466f);
            }
            // Recovery hole: a sticky pocket a pickup sinks into, winch anchors to the north.
            float ex = (x - HoleX) / 2.6f, ez = (z - HoleZ) / 4.5f;
            float e = Mathf.Sqrt(ex * ex + ez * ez);
            if (e < 1.3f)
            {
                soil = S.BogClay;
                if (e < 1f) h -= 0.45f * (0.5f + 0.5f * Mathf.Cos(e * Mathf.PI));
            }
        }

        // Wet zone: mud bog (0.6 m soft layer), deep clay (0.9 m), and the gravel fix-it.
        public const float BogX0 = 590f, BogX1 = 650f, BogZ0 = 330f, BogZ1 = 370f;
        public const float ClayX0 = 720f, ClayX1 = 760f, ClayZ0 = 355f, ClayZ1 = 385f;
        public const float PileX = 585f, PileZ = 248f, PileR = 7.5f, PileH = 4f;
        public const float PatchX0 = 615f, PatchX1 = 645f, PatchZ0 = 238f, PatchZ1 = 258f;

        static void WetZone(float x, float z, ref float h, ref S soil)
        {
            if (x < 560f || x > 790f || z < 215f || z > 420f) return;
            h = Base;
            SoftPatch(x, z, BogX0, BogZ0, BogX1, BogZ1, 0.15f, S.BogMud, ref h, ref soil);
            SoftPatch(x, z, ClayX0, ClayZ0, ClayX1, ClayZ1, 0.15f, S.BogClay, ref h, ref soil);
            SoftPatch(x, z, PatchX0, PatchZ0, PatchX1, PatchZ1, 0.1f, S.Mud, ref h, ref soil);
            // Gravel pile, 15 m across and 4 m high, to haul and dump onto the mud patch next to it.
            float d = Mathf.Sqrt((x - PileX) * (x - PileX) + (z - PileZ) * (z - PileZ));
            if (d < PileR + 1f)
            {
                soil = S.Gravel;
                if (d < PileR) h += Mathf.Min(PileH, (PileR - d) * 0.6f);
            }
        }

        static void SoftPatch(float x, float z, float x0, float z0, float x1, float z1, float dip, S s, ref float h, ref S soil)
        {
            float inside = Mathf.Min(Mathf.Min(x - x0, x1 - x), Mathf.Min(z - z0, z1 - z));
            if (inside < -1f) return;
            soil = s;
            h -= dip * Smooth(0f, 4f, inside);
        }

        // Water ford: a channel running east-west, three marked crossing lanes of different depths.
        public const float FordX0 = 580f, FordX1 = 900f, FordZ0 = 140f, FordZ1 = 190f;
        public const float WaterSurface = 9.4f, FordDeepFloor = 7f;
        public static readonly float[] FordLaneX = { 680f, 740f, 800f };
        public static readonly float[] FordLaneDepth = { 0.3f, 0.7f, 1.2f };
        public const float FordLaneHalf = 4f;
        static readonly float Tan12 = Mathf.Tan(12f * Mathf.Deg2Rad), Tan30 = Mathf.Tan(30f * Mathf.Deg2Rad);

        static void FordZone(float x, float z, ref float h, ref S soil)
        {
            if (x < FordX0 - 10f || x > FordX1 + 10f || z < FordZ0 - 40f || z > FordZ1 + 10f) return;
            h = Base;
            float e = Mathf.Min(Mathf.Min(z - FordZ0, FordZ1 - z), Mathf.Min(x - FordX0, FordX1 - x));
            if (e <= 0f) return;
            float bank = Base - e * Tan12;
            float g = Mathf.Max(FordDeepFloor, bank);
            for (int i = 0; i < FordLaneX.Length; i++)
            {
                float lat = Mathf.Abs(x - FordLaneX[i]);
                float lane = Mathf.Max(WaterSurface - FordLaneDepth[i], bank) - Mathf.Max(0f, lat - FordLaneHalf) * Tan30;
                g = Mathf.Max(g, lane);
            }
            h = g;
            if (g < Base - 0.05f) soil = S.Gravel;
        }

        // Jump park: four lanes running north from a 60 m run-up. Kickers are solid wedges placed by
        // SandboxWorld; the fourth lane is a tabletop with a downhill landing, made of ground.
        public static readonly float[] JumpLaneX = { 600f, 670f, 740f, 820f };
        public static readonly float[] KickerHeights = { 1f, 2f, 4f };
        public static readonly float[] KickerAngles = { 18f, 22f, 26f };
        public const float JumpZ0 = 600f, KickerZ = 660f, JumpZ1 = 895f, JumpLaneHalf = 8f, KickerHalfWidth = 3f;
        public const float TableUp = 25f, TableHeight = 3f, TableTop = 15f, TableDown = 14f;

        static void JumpZone(float x, float z, ref float h, ref S soil)
        {
            if (x < 560f || x > 900f || z < JumpZ0 - 10f || z > JumpZ1 + 5f) return;
            h = Base;
            for (int i = 0; i < JumpLaneX.Length; i++)
                if (Mathf.Abs(x - JumpLaneX[i]) <= JumpLaneHalf && z >= JumpZ0 && z <= JumpZ1) soil = S.Hardpack;

            // Tabletop: up at 25 degrees, 15 m flat, then a 14 degree landing down.
            float lat = Mathf.Abs(x - JumpLaneX[3]);
            if (lat > 12f) return;
            float up = TableHeight / Mathf.Tan(TableUp * Mathf.Deg2Rad), down = TableHeight / Mathf.Tan(TableDown * Mathf.Deg2Rad);
            float z0 = KickerZ, z1 = z0 + up, z2 = z1 + TableTop, z3 = z2 + down;
            float t = 0f;
            if (z > z0 && z < z1) t = (z - z0) / up;
            else if (z >= z1 && z <= z2) t = 1f;
            else if (z > z2 && z < z3) t = 1f - (z - z2) / down;
            float top = Base + TableHeight * t - Mathf.Max(0f, lat - 6f) * Tan30 * 1.7f;
            if (top > h) h = top;
        }


        // ------------------------------------------------------------ town

        // A small crossroads town on the east road: the east road is its main street, a side street
        // crosses it north to south. Garage north-west, parts shop north-east, fuel station south-west,
        // diner south-east. All flat pavement, so a weak truck gets around easily.
        public const float TownX = 700f, TownZ = 500f, StreetHalf = 5f, TownHalf = 62f;

        /// <summary>Paved yards in front of and under the buildings: x0, z0, x1, z1.</summary>
        public static readonly Rect[] TownYards =
        {
            Rect.MinMaxRect(648f, 505f, 692f, 534f),   // garage
            Rect.MinMaxRect(708f, 505f, 748f, 528f),   // parts shop
            Rect.MinMaxRect(650f, 458f, 692f, 495f),   // fuel station
            Rect.MinMaxRect(708f, 468f, 752f, 495f),   // diner
        };

        static void TownZone(float x, float z, ref float h, ref S soil)
        {
            if (Mathf.Abs(x - TownX) > TownHalf || Mathf.Abs(z - TownZ) > TownHalf) return;
            h = Base;
            bool main = Mathf.Abs(z - TownZ) <= StreetHalf;
            bool side = Mathf.Abs(x - TownX) <= StreetHalf && Mathf.Abs(z - TownZ) <= TownHalf - 2f;
            if (main || side) { soil = S.Pavement; return; }
            foreach (var r in TownYards) if (r.Contains(new Vector2(x, z))) { soil = S.Pavement; return; }
            if (soil == S.Hardpack) soil = S.Grass;
        }

        // ------------------------------------------------------------ the junkyard

        // The run-down yard you start with in the game: flat, trodden dirt with weeds, on the north side of the road just
        // east of town. SandboxYard puts the buildings and the junk on it.
        public const float YardX0 = 796f, YardX1 = 876f, YardZ0 = 508f, YardZ1 = 574f;
        public static bool InYard(float x, float z, float room = 0f) => x > YardX0 - room && x < YardX1 + room && z > YardZ0 - room && z < YardZ1 + room;

        static void YardZone(float x, float z, ref float h, ref S soil)
        {
            // The way in from the road, and out of the back gate.
            if (z >= 503f && z <= YardZ0 && x > 804f + Noise(z, 3f, 78) && x < 812.5f + Noise(z, 7f, 79)) { soil = S.Hardpack; return; }
            if (!InYard(x, z)) return;
            // Concrete under the buildings.
            if (x > 801.8f && x < 818.2f && z > 531.2f && z < 548.2f) { h = Base; soil = S.Pavement; return; }
            if (x > 834f && x < 843f && z > 543.6f && z < 552.5f) { h = Base; soil = S.Pavement; return; }
            // Wheel tracks from gate to garage to back gate; weeds in the corners nobody walks; dirt everywhere else.
            float track = Mathf.Min(x > 800f && x < 816f && z < 532f ? Mathf.Abs(x - 808f) - 3.5f : 99f, Far(x, z, 808f, 526f, 850f, 526f) - 3f);
            track = Mathf.Min(track, Far(x, z, 850f, 526f, 878f, 554f) - 3f);
            float weeds = Noise(x / 11f, z / 11f, 71) + 0.6f * Noise(x / 3.5f, z / 3.5f, 73), edge = Mathf.Min(Mathf.Min(x - YardX0, YardX1 - x), Mathf.Min(z - YardZ0, YardZ1 - z));
            if (track + weeds * 1.5f < 0f) soil = S.Hardpack;
            else soil = weeds + 0.35f * (1f - Smooth(0f, 9f, edge)) > 0.16f ? S.Grass : S.LooseDirt;
        }

        /// <summary>How far a spot is from a line between two others.</summary>
        static float Far(float x, float z, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az, t = Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / (dx * dx + dz * dz));
            float px = ax + dx * t - x, pz = az + dz * t - z;
            return Mathf.Sqrt(px * px + pz * pz);
        }

        // Cold corner: a snow field with an 8 degree climb, and a flat ice pad.
        public const float SnowX0 = 100f, SnowX1 = 280f, SnowZ0 = 110f, SnowZ1 = 220f, SnowClimbZ0 = 160f, SnowClimbZ1 = 200f;
        public const float IceX0 = 310f, IceX1 = 430f, IceZ0 = 110f, IceZ1 = 220f;
        static readonly float Tan8 = Mathf.Tan(8f * Mathf.Deg2Rad), Tan20 = Mathf.Tan(20f * Mathf.Deg2Rad);

        static void ColdZone(float x, float z, ref float h, ref S soil)
        {
            if (x < 90f || x > 450f || z < 90f || z > 240f) return;
            h = Base;
            if (x >= IceX0 && x <= IceX1 && z >= IceZ0 && z <= IceZ1) { soil = S.Ice; return; }
            // Snow field: flat, then 8 degrees up to a flat top, with 20 degree sides back down.
            float rise = Mathf.Clamp(z - SnowClimbZ0, 0f, SnowClimbZ1 - SnowClimbZ0) * Tan8;
            float outside = Mathf.Max(Mathf.Max(SnowX0 - x, x - SnowX1), Mathf.Max(SnowZ0 - z, z - SnowZ1));
            float g = Base + rise - Mathf.Max(0f, outside) * Tan20;
            if (g > h) h = g;
            if (outside <= 0f) soil = S.Snow;
        }

        /// <summary>1 out in the open, 0 at the zones, so zones and roads around them sit on flat ground.</summary>
        static float Flatten(float x, float z)
        {
            float f = 1f;
            f *= 1f - RectMask(x, z, HubMin, HubMin, HubMax, HubMax, 60f);
            f *= 1f - RectMask(x, z, 220f, 425f, StripEast, 575f, 40f);
            f *= 1f - RectMask(x, z, 60f, 590f, 420f, 830f, 40f);
            f *= 1f - RectMask(x, z, 110f, 440f, 230f, 560f, 30f);   // skidpad
            f *= 1f - RectMask(x, z, 90f, 250f, 450f, 420f, 30f);    // articulation, dig pit
            f *= 1f - RectMask(x, z, 560f, 215f, 790f, 420f, 30f);   // wet zone, gravel fix-it
            f *= 1f - RectMask(x, z, 570f, 100f, 910f, 200f, 30f);   // ford
            f *= 1f - RectMask(x, z, 560f, 590f, 900f, 900f, 30f);   // jump park
            f *= 1f - RectMask(x, z, 90f, 90f, 450f, 240f, 30f);     // cold corner
            f *= 1f - RectMask(x, z, TownX - TownHalf, TownZ - TownHalf, TownX + TownHalf, TownZ + TownHalf, 30f); // town
            f *= 1f - RectMask(x, z, YardX0 - 1f, YardZ0 - 5f, YardX1 + 1f, YardZ1 + 1f, 22f); // junkyard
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
