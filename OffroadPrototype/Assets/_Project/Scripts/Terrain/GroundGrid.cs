using Offroad.Soil;
using UnityEngine;

namespace Offroad.Terrain
{
    /// <summary>
    /// The live state of one patch of ground, separate from Unity's Terrain so it can be tested on its own:
    /// heights in metres, how much each spot has been packed down, where firm base soil starts,
    /// which soil is where (its own map, not the paint), and the paint weights that only decide the look.
    /// Applies stamps and remembers which area changed so the Unity terrain can be updated in one go.
    /// </summary>
    public class GroundGrid
    {
        public readonly int Res;          // height samples per side
        public readonly float Cell;       // metres between height samples
        public readonly Vector2 Origin;   // world x,z of sample (0,0)
        public readonly float[] Height;   // metres, index y*Res+x (y runs along world z)
        public readonly float[] Packed;   // metres this spot has already been pressed down (soil "memory")
        public readonly float[] Hardpan;  // world height of the firm base under soft layers

        /// <summary>Paint (looks only): one byte per layer per texel, 0..255. Index (y*AlphaRes+x)*Layers+layer.</summary>
        public readonly int AlphaRes, Layers;
        public readonly float AlphaCell;
        public readonly byte[] Alpha;
        /// <summary>Per paint layer: which layer a rut turns it into (-1 = none).</summary>
        public readonly int[] RutRepaint;

        /// <summary>Soil map: one palette index per cell, same cells as the paint. Index y*AlphaRes+x.</summary>
        public readonly byte[] Soil;
        /// <summary>The soils the soil map points at: the soft top layer, and the firm base under it.</summary>
        public SoilParams[] SoilTop = { new SoilParams() }, SoilBase = { new SoilParams() };
        public float[] SoilDepth = { 0f };
        public string[] SoilNames = { "" };
        float[] soilWeights = new float[1];

        public RectInt DirtyHeights, DirtyAlpha;
        public bool HeightsDirty, AlphaDirty;

        /// <summary>Squares of this many samples a side: what a saved game writes when anything in them has changed.</summary>
        public const int Block = 32;
        public readonly bool[] TouchedHeights, TouchedPaint;
        readonly int hBlocks, pBlocks;
        public bool AnyTouched { get; private set; }

        public GroundGrid(int res, float size, Vector2 origin, int alphaRes, int layers)
        {
            Res = res; Cell = size / (res - 1); Origin = origin;
            Height = new float[res * res]; Packed = new float[res * res]; Hardpan = new float[res * res];
            AlphaRes = alphaRes; Layers = layers; AlphaCell = size / alphaRes;
            Alpha = new byte[alphaRes * alphaRes * layers];
            Soil = new byte[alphaRes * alphaRes];
            RutRepaint = new int[layers];
            hBlocks = (res + Block - 1) / Block; pBlocks = (alphaRes + Block - 1) / Block;
            TouchedHeights = new bool[hBlocks * hBlocks]; TouchedPaint = new bool[pBlocks * pBlocks];
            for (int i = 0; i < layers; i++) RutRepaint[i] = -1;
        }

        public float Size => Cell * (Res - 1);

        /// <summary>True if the point is on this patch (with an optional margin in metres).</summary>
        public bool Contains(float wx, float wz, float margin = 0f) =>
            wx >= Origin.x - margin && wz >= Origin.y - margin && wx <= Origin.x + Size + margin && wz <= Origin.y + Size + margin;

        /// <summary>Sets the soils the soil map's indices point at.</summary>
        public void SetPalette(SoilParams[] top, SoilParams[] baseSoil, float[] depth, string[] names)
        {
            SoilTop = top; SoilBase = baseSoil; SoilDepth = depth; SoilNames = names;
            soilWeights = new float[top.Length];
        }

        // ---------- Sampling ----------

        public float SampleHeight(float wx, float wz)
        {
            float fx = Mathf.Clamp((wx - Origin.x) / Cell, 0, Res - 1.001f);
            float fz = Mathf.Clamp((wz - Origin.y) / Cell, 0, Res - 1.001f);
            int x = (int)fx, z = (int)fz; float tx = fx - x, tz = fz - z;
            int i = z * Res + x;
            float a = Mathf.Lerp(Height[i], Height[i + 1], tx);
            float b = Mathf.Lerp(Height[i + Res], Height[i + Res + 1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        public int NearestIndex(float wx, float wz)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt((wx - Origin.x) / Cell), 0, Res - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt((wz - Origin.y) / Cell), 0, Res - 1);
            return z * Res + x;
        }

        /// <summary>Paint weights at a point (bilinear, 0..1), written into weights[0..Layers).</summary>
        public void SampleWeights(float wx, float wz, float[] weights)
        {
            Bilinear(wx, wz, out int x, out int z, out float tx, out float tz);
            for (int l = 0; l < Layers; l++)
            {
                float a = Mathf.Lerp(A(x, z, l), A(x + 1, z, l), tx);
                float b = Mathf.Lerp(A(x, z + 1, l), A(x + 1, z + 1, l), tx);
                weights[l] = Mathf.Lerp(a, b, tz) * (1f / 255f);
            }
        }

        float A(int x, int z, int l) => Alpha[(z * AlphaRes + x) * Layers + l];

        void Bilinear(float wx, float wz, out int x, out int z, out float tx, out float tz)
        {
            float fx = Mathf.Clamp((wx - Origin.x) / AlphaCell - 0.5f, 0, AlphaRes - 1.001f);
            float fz = Mathf.Clamp((wz - Origin.y) / AlphaCell - 0.5f, 0, AlphaRes - 1.001f);
            x = (int)fx; z = (int)fz; tx = fx - x; tz = fz - z;
        }

        /// <summary>
        /// The soil at a point, blended over the four nearest soil cells so borders between soils are soft.
        /// Gives the soft top soil, the firm base under it, the top layer's depth and the strongest soil's index.
        /// </summary>
        public void SampleSoil(float wx, float wz, out SoilParams top, out SoilParams baseSoil, out float depth, out int strongest)
        {
            Bilinear(wx, wz, out int x, out int z, out float tx, out float tz);
            int n = soilWeights.Length;
            for (int i = 0; i < n; i++) soilWeights[i] = 0f;
            soilWeights[Soil[z * AlphaRes + x]] += (1f - tx) * (1f - tz);
            soilWeights[Soil[z * AlphaRes + x + 1]] += tx * (1f - tz);
            soilWeights[Soil[(z + 1) * AlphaRes + x]] += (1f - tx) * tz;
            soilWeights[Soil[(z + 1) * AlphaRes + x + 1]] += tx * tz;
            strongest = 0;
            depth = 0f;
            for (int i = 0; i < n; i++)
            {
                if (soilWeights[i] > soilWeights[strongest]) strongest = i;
                depth += soilWeights[i] * SoilDepth[i];
            }
            top = SoilParams.Blend(SoilTop, soilWeights, n);
            baseSoil = SoilParams.Blend(SoilBase, soilWeights, n);
        }

        /// <summary>Depth of the soft layer at a point (blended), for setting up the firm base.</summary>
        public float SampleSoilDepth(float wx, float wz)
        {
            Bilinear(wx, wz, out int x, out int z, out float tx, out float tz);
            float a = Mathf.Lerp(SoilDepth[Soil[z * AlphaRes + x]], SoilDepth[Soil[z * AlphaRes + x + 1]], tx);
            float b = Mathf.Lerp(SoilDepth[Soil[(z + 1) * AlphaRes + x]], SoilDepth[Soil[(z + 1) * AlphaRes + x + 1]], tx);
            return Mathf.Lerp(a, b, tz);
        }

        // ---------- Stamps ----------

        public void Apply(in TerrainStamp s)
        {
            switch (s.Kind)
            {
                case StampKind.Rut: ApplyTyre(s, resetPacking: false, repaintRuts: true); break;
                case StampKind.Spin: ApplyTyre(s, resetPacking: true, repaintRuts: true); break;
                case StampKind.Dig: ApplyRound(s, -1f); break;
                case StampKind.Fill: ApplyRound(s, +1f); break;
                case StampKind.Paint:
                    PaintRound(s.Center, s.Width, s.SoilLayer, s.PaintStrength);
                    SetSoilRound(s.Center, s.Width, s.NewSoil - 1);
                    break;
            }
        }

        void ApplyTyre(in TerrainStamp s, bool resetPacking, bool repaintRuts)
        {
            Vector2 f = s.Forward.sqrMagnitude > 1e-6f ? s.Forward.normalized : Vector2.up;
            Vector2 r = new Vector2(f.y, -f.x);
            float halfL = s.Length * 0.5f, halfW = s.Width * 0.5f;
            float bermW = Mathf.Max(s.Width * 0.6f, Cell * 1.5f);
            float throwFrom = halfL + 0.25f, throwTo = halfL + 1.2f;
            float reach = Mathf.Max(halfL, throwTo) + halfW + bermW + Cell;
            Vector2 c = new Vector2(s.Center.x, s.Center.z);

            if (!GetRange(c, reach, out int x0, out int z0, out int x1, out int z1)) return;

            // Pass 1: cut the footprint down to the tyre's bottom (never through the hardpan).
            float removed = 0f; int sideCells = 0, backCells = 0;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                Vector2 p = new Vector2(Origin.x + x * Cell, Origin.y + z * Cell) - c;
                float a = Vector2.Dot(p, f), w = Vector2.Dot(p, r);
                float aw = Mathf.Abs(w);
                if (Mathf.Abs(a) <= halfL && aw <= halfW)
                {
                    int i = z * Res + x;
                    float d = resetPacking ? s.Amount : Mathf.Min(s.Amount, s.Limit - Packed[i]);
                    d = Mathf.Min(d, Height[i] - Hardpan[i]); // the firm base does not give
                    if (d <= 0f) continue;
                    Height[i] -= d;
                    removed += d;
                    // Spinning throws soil out but leaves what is under it as packed as it was, so a spinning
                    // tyre digs at the excavation rate instead of re-sinking a whole new rut every step.
                    if (!resetPacking) Packed[i] += d;
                    MarkHeight(x, z);
                }
                else if (Mathf.Abs(a) <= halfL && aw <= halfW + bermW) sideCells++;
                else if (s.BackFraction > 0f && -a >= throwFrom && -a <= throwTo && aw <= halfW * 1.5f) backCells++;
            }
            if (removed <= 0f) return;

            // Pass 2: put displaced soil into berms beside the rut and (when spinning) a heap behind.
            float sideAdd = sideCells > 0 ? removed * s.SideFraction / sideCells : 0f;
            float backAdd = backCells > 0 ? removed * s.BackFraction / backCells : 0f;
            if (sideAdd > 0f || backAdd > 0f)
            {
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = new Vector2(Origin.x + x * Cell, Origin.y + z * Cell) - c;
                    float a = Vector2.Dot(p, f), aw = Mathf.Abs(Vector2.Dot(p, r));
                    float add = 0f;
                    if (Mathf.Abs(a) <= halfL && aw > halfW && aw <= halfW + bermW) add = sideAdd;
                    else if (s.BackFraction > 0f && -a >= throwFrom && -a <= throwTo && aw <= halfW * 1.5f) add = backAdd;
                    if (add <= 0f) continue;
                    int i = z * Res + x;
                    Height[i] += add;
                    Packed[i] = Mathf.Max(0f, Packed[i] - add); // heaped soil is loose
                    MarkHeight(x, z);
                }
            }

            if (repaintRuts) RepaintRect(c, f, r, halfL, halfW);
        }

        void ApplyRound(in TerrainStamp s, float sign)
        {
            Vector2 c = new Vector2(s.Center.x, s.Center.z);
            float radius = Mathf.Max(s.Width, Cell);
            if (GetRange(c, radius, out int x0, out int z0, out int x1, out int z1))
            {
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float d = Vector2.Distance(new Vector2(Origin.x + x * Cell, Origin.y + z * Cell), c) / radius;
                    if (d >= 1f) continue;
                    float fall = 0.5f + 0.5f * Mathf.Cos(d * Mathf.PI); // smooth dome
                    int i = z * Res + x;
                    Height[i] = Mathf.Max(0f, Height[i] + sign * s.Amount * fall);
                    Packed[i] = 0f; // dug or dumped soil is loose
                    if (sign > 0f) Hardpan[i] = Mathf.Min(Hardpan[i], Height[i] - 0.3f);
                    MarkHeight(x, z);
                }
            }
            if (s.SoilLayer >= 0) PaintRound(s.Center, radius, s.SoilLayer, s.PaintStrength);
            if (sign > 0f) SetSoilRound(s.Center, radius * 0.8f, s.NewSoil - 1);
        }

        /// <summary>Turns the soil inside a circle into another soil (dumped gravel, a laid path).</summary>
        void SetSoilRound(Vector3 center, float radius, int soil)
        {
            if (soil < 0 || soil >= SoilTop.Length) return;
            Vector2 c = new Vector2(center.x, center.z);
            if (!GetAlphaRange(c, radius, out int x0, out int z0, out int x1, out int z1)) return;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                Vector2 p = new Vector2(Origin.x + (x + 0.5f) * AlphaCell, Origin.y + (z + 0.5f) * AlphaCell);
                if (Vector2.Distance(p, c) >= radius) continue;
                Soil[z * AlphaRes + x] = (byte)soil;
                AnyTouched = TouchedPaint[z / Block * pBlocks + x / Block] = true;
            }
        }

        void PaintRound(Vector3 center, float radius, int layer, float strength)
        {
            if (layer < 0 || layer >= Layers) return;
            Vector2 c = new Vector2(center.x, center.z);
            if (!GetAlphaRange(c, radius, out int x0, out int z0, out int x1, out int z1)) return;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                Vector2 p = new Vector2(Origin.x + (x + 0.5f) * AlphaCell, Origin.y + (z + 0.5f) * AlphaCell);
                float d = Vector2.Distance(p, c) / radius;
                if (d >= 1f) continue;
                ShiftWeight(x, z, -1, layer, strength * (1f - d * d));
            }
        }

        void RepaintRect(Vector2 c, Vector2 f, Vector2 r, float halfL, float halfW)
        {
            if (!GetAlphaRange(c, halfL + halfW, out int x0, out int z0, out int x1, out int z1)) return;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                Vector2 p = new Vector2(Origin.x + (x + 0.5f) * AlphaCell, Origin.y + (z + 0.5f) * AlphaCell) - c;
                if (Mathf.Abs(Vector2.Dot(p, f)) > halfL || Mathf.Abs(Vector2.Dot(p, r)) > halfW) continue;
                for (int l = 0; l < Layers; l++)
                    if (RutRepaint[l] >= 0) ShiftWeight(x, z, l, RutRepaint[l], 0.15f);
            }
        }

        /// <summary>Moves paint weight towards layer `to` (from one layer, or from all others when from = -1).</summary>
        void ShiftWeight(int x, int z, int from, int to, float amount)
        {
            int baseIdx = (z * AlphaRes + x) * Layers;
            if (from >= 0)
            {
                int have = Alpha[baseIdx + from];
                if (have == 0) return;
                int move = Mathf.Clamp(Mathf.CeilToInt(have * Mathf.Clamp01(amount)), 1, have);
                Alpha[baseIdx + from] = (byte)(have - move);
                Alpha[baseIdx + to] = (byte)Mathf.Min(255, Alpha[baseIdx + to] + move);
            }
            else
            {
                float t = Mathf.Clamp01(amount);
                if (t <= 0f) return;
                for (int l = 0; l < Layers; l++)
                {
                    float target = l == to ? 255f : 0f, v = Alpha[baseIdx + l];
                    float nv = v + (target - v) * t;
                    Alpha[baseIdx + l] = (byte)Mathf.Clamp(target > v ? Mathf.CeilToInt(nv) : Mathf.FloorToInt(nv), 0, 255);
                }
            }
            MarkAlpha(x, z);
        }

        // ---------- Ranges and dirty tracking ----------

        bool GetRange(Vector2 c, float reach, out int x0, out int z0, out int x1, out int z1)
        {
            x0 = Mathf.Max(0, Mathf.FloorToInt((c.x - reach - Origin.x) / Cell));
            x1 = Mathf.Min(Res - 1, Mathf.CeilToInt((c.x + reach - Origin.x) / Cell));
            z0 = Mathf.Max(0, Mathf.FloorToInt((c.y - reach - Origin.y) / Cell));
            z1 = Mathf.Min(Res - 1, Mathf.CeilToInt((c.y + reach - Origin.y) / Cell));
            return x0 <= x1 && z0 <= z1;
        }

        bool GetAlphaRange(Vector2 c, float reach, out int x0, out int z0, out int x1, out int z1)
        {
            x0 = Mathf.Max(0, Mathf.FloorToInt((c.x - reach - Origin.x) / AlphaCell));
            x1 = Mathf.Min(AlphaRes - 1, Mathf.FloorToInt((c.x + reach - Origin.x) / AlphaCell));
            z0 = Mathf.Max(0, Mathf.FloorToInt((c.y - reach - Origin.y) / AlphaCell));
            z1 = Mathf.Min(AlphaRes - 1, Mathf.FloorToInt((c.y + reach - Origin.y) / AlphaCell));
            return x0 <= x1 && z0 <= z1;
        }

        void MarkHeight(int x, int z) { AnyTouched = TouchedHeights[z / Block * hBlocks + x / Block] = true; Grow(ref DirtyHeights, ref HeightsDirty, x, z); }
        void MarkAlpha(int x, int z) { AnyTouched = TouchedPaint[z / Block * pBlocks + x / Block] = true; Grow(ref DirtyAlpha, ref AlphaDirty, x, z); }

        /// <summary>The samples in a square: from x0, z0 up to but not including x1, z1.</summary>
        public void HeightBlock(int b, out int x0, out int z0, out int x1, out int z1) => Square(b, hBlocks, Res, out x0, out z0, out x1, out z1);
        public void PaintBlock(int b, out int x0, out int z0, out int x1, out int z1) => Square(b, pBlocks, AlphaRes, out x0, out z0, out x1, out z1);
        static void Square(int b, int across, int res, out int x0, out int z0, out int x1, out int z1)
        {
            x0 = b % across * Block; z0 = b / across * Block;
            x1 = Mathf.Min(res, x0 + Block); z1 = Mathf.Min(res, z0 + Block);
        }

        /// <summary>The whole square was just written (a loaded game).</summary>
        public void TouchHeights(int b) { HeightBlock(b, out int x0, out int z0, out int x1, out int z1); MarkHeight(x0, z0); MarkHeight(x1 - 1, z1 - 1); }
        public void TouchPaint(int b) { PaintBlock(b, out int x0, out int z0, out int x1, out int z1); MarkAlpha(x0, z0); MarkAlpha(x1 - 1, z1 - 1); }

        static void Grow(ref RectInt rect, ref bool dirty, int x, int z)
        {
            if (!dirty) { rect = new RectInt(x, z, 1, 1); dirty = true; return; }
            int xMin = Mathf.Min(rect.xMin, x), zMin = Mathf.Min(rect.yMin, z);
            int xMax = Mathf.Max(rect.xMax, x + 1), zMax = Mathf.Max(rect.yMax, z + 1);
            rect = new RectInt(xMin, zMin, xMax - xMin, zMax - zMin);
        }

        public void ClearDirty()
        {
            HeightsDirty = false; AlphaDirty = false; AnyTouched = false;
            System.Array.Clear(TouchedHeights, 0, TouchedHeights.Length); System.Array.Clear(TouchedPaint, 0, TouchedPaint.Length);
        }
    }
}
