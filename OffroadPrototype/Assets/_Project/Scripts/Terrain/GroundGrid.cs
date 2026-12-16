using UnityEngine;

namespace Offroad.Terrain
{
    /// <summary>
    /// The live state of the ground, separate from Unity's Terrain so it can be tested on its own:
    /// heights in metres, how much each spot has been packed down, where firm base soil starts,
    /// and the paint weights that say which soil is where. Applies stamps and remembers which
    /// area changed so the Unity terrain can be updated in one go.
    /// </summary>
    public class GroundGrid
    {
        public readonly int Res;          // height samples per side
        public readonly float Cell;       // metres between height samples
        public readonly Vector2 Origin;   // world x,z of sample (0,0)
        public readonly float[] Height;   // metres, index y*Res+x (y runs along world z)
        public readonly float[] Packed;   // metres this spot has already been pressed down (soil "memory")
        public readonly float[] Hardpan;  // world height of the firm base under soft layers

        public readonly int AlphaRes, Layers;
        public readonly float AlphaCell;
        public readonly float[] Alpha;    // index (y*AlphaRes+x)*Layers+layer
        /// <summary>Per layer: which layer a rut turns it into (-1 = none).</summary>
        public readonly int[] RutRepaint;

        public RectInt DirtyHeights, DirtyAlpha;
        public bool HeightsDirty, AlphaDirty;

        public GroundGrid(int res, float size, Vector2 origin, int alphaRes, int layers)
        {
            Res = res; Cell = size / (res - 1); Origin = origin;
            Height = new float[res * res]; Packed = new float[res * res]; Hardpan = new float[res * res];
            AlphaRes = alphaRes; Layers = layers; AlphaCell = size / alphaRes;
            Alpha = new float[alphaRes * alphaRes * layers];
            RutRepaint = new int[layers];
            for (int i = 0; i < layers; i++) RutRepaint[i] = -1;
        }

        public float Size => Cell * (Res - 1);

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

        /// <summary>Paint weights at a point (bilinear), written into weights[0..Layers).</summary>
        public void SampleWeights(float wx, float wz, float[] weights)
        {
            float fx = Mathf.Clamp((wx - Origin.x) / AlphaCell - 0.5f, 0, AlphaRes - 1.001f);
            float fz = Mathf.Clamp((wz - Origin.y) / AlphaCell - 0.5f, 0, AlphaRes - 1.001f);
            int x = (int)fx, z = (int)fz; float tx = fx - x, tz = fz - z;
            for (int l = 0; l < Layers; l++)
            {
                float a = Mathf.Lerp(A(x, z, l), A(x + 1, z, l), tx);
                float b = Mathf.Lerp(A(x, z + 1, l), A(x + 1, z + 1, l), tx);
                weights[l] = Mathf.Lerp(a, b, tz);
            }
        }

        float A(int x, int z, int l) => Alpha[(z * AlphaRes + x) * Layers + l];

        // ---------- Stamps ----------

        public void Apply(in TerrainStamp s)
        {
            switch (s.Kind)
            {
                case StampKind.Rut: ApplyTyre(s, resetPacking: false, repaintRuts: true); break;
                case StampKind.Spin: ApplyTyre(s, resetPacking: true, repaintRuts: true); break;
                case StampKind.Dig: ApplyRound(s, -1f); break;
                case StampKind.Fill: ApplyRound(s, +1f); break;
                case StampKind.Paint: PaintRound(s.Center, s.Width, s.SoilLayer, s.PaintStrength); break;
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

            GetRange(c, reach, out int x0, out int z0, out int x1, out int z1);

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
            GetRange(c, radius, out int x0, out int z0, out int x1, out int z1);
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
            if (s.SoilLayer >= 0) PaintRound(s.Center, radius, s.SoilLayer, s.PaintStrength);
        }

        void PaintRound(Vector3 center, float radius, int layer, float strength)
        {
            if (layer < 0 || layer >= Layers) return;
            Vector2 c = new Vector2(center.x, center.z);
            int x0 = Mathf.Max(0, (int)((c.x - radius - Origin.x) / AlphaCell));
            int x1 = Mathf.Min(AlphaRes - 1, (int)((c.x + radius - Origin.x) / AlphaCell));
            int z0 = Mathf.Max(0, (int)((c.y - radius - Origin.y) / AlphaCell));
            int z1 = Mathf.Min(AlphaRes - 1, (int)((c.y + radius - Origin.y) / AlphaCell));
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
            float reach = halfL + halfW;
            int x0 = Mathf.Max(0, (int)((c.x - reach - Origin.x) / AlphaCell));
            int x1 = Mathf.Min(AlphaRes - 1, (int)((c.x + reach - Origin.x) / AlphaCell));
            int z0 = Mathf.Max(0, (int)((c.y - reach - Origin.y) / AlphaCell));
            int z1 = Mathf.Min(AlphaRes - 1, (int)((c.y + reach - Origin.y) / AlphaCell));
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
                float move = Alpha[baseIdx + from] * Mathf.Clamp01(amount);
                if (move <= 1e-4f) return;
                Alpha[baseIdx + from] -= move;
                Alpha[baseIdx + to] += move;
            }
            else
            {
                float t = Mathf.Clamp01(amount);
                for (int l = 0; l < Layers; l++)
                    Alpha[baseIdx + l] = Mathf.Lerp(Alpha[baseIdx + l], l == to ? 1f : 0f, t);
            }
            MarkAlpha(x, z);
        }

        // ---------- Dirty tracking ----------

        void GetRange(Vector2 c, float reach, out int x0, out int z0, out int x1, out int z1)
        {
            x0 = Mathf.Max(0, Mathf.FloorToInt((c.x - reach - Origin.x) / Cell));
            x1 = Mathf.Min(Res - 1, Mathf.CeilToInt((c.x + reach - Origin.x) / Cell));
            z0 = Mathf.Max(0, Mathf.FloorToInt((c.y - reach - Origin.y) / Cell));
            z1 = Mathf.Min(Res - 1, Mathf.CeilToInt((c.y + reach - Origin.y) / Cell));
        }

        void MarkHeight(int x, int z) => Grow(ref DirtyHeights, ref HeightsDirty, x, z);
        void MarkAlpha(int x, int z) => Grow(ref DirtyAlpha, ref AlphaDirty, x, z);

        static void Grow(ref RectInt rect, ref bool dirty, int x, int z)
        {
            if (!dirty) { rect = new RectInt(x, z, 1, 1); dirty = true; return; }
            int xMin = Mathf.Min(rect.xMin, x), zMin = Mathf.Min(rect.yMin, z);
            int xMax = Mathf.Max(rect.xMax, x + 1), zMax = Mathf.Max(rect.yMax, z + 1);
            rect = new RectInt(xMin, zMin, xMax - xMin, zMax - zMin);
        }

        public void ClearDirty() { HeightsDirty = false; AlphaDirty = false; }
    }
}
