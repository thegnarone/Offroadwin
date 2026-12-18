using UnityEngine;

namespace Offroad.Soil
{
    /// <summary>Plain numbers for one soil, so several soils can be blended where paint layers overlap.</summary>
    public struct SoilParams
    {
        public float n, kc, kphi;          // Bekker pressure-sinkage (kN, metres)
        public float cohesion;             // kPa
        public float frictionAngle;        // radians
        public float shearK;               // metres
        public float treadBite;
        public float tyreFriction, tyreRolling;
        public float displaced, excavation, bulldoze;
        public float sticky;               // 0..1, how much it clogs tyre treads
        public float peakSlip, slideGrip, packedGrip;   // rubber curve, and grip gained on packed ruts
        public float speedDrag;            // wet drag per m/s, as a share of load
        public float rippleHeight, rippleLength;        // washboard felt by the wheel (m)

        public static SoilParams Blend(SoilParams[] items, float[] weights, int count)
        {
            var r = new SoilParams();
            float total = 0f;
            for (int i = 0; i < count; i++) total += weights[i];
            if (total <= 0f) return items[0];
            for (int i = 0; i < count; i++)
            {
                float w = weights[i] / total;
                if (w <= 0f) continue;
                var s = items[i];
                r.n += s.n * w; r.kc += s.kc * w; r.kphi += s.kphi * w;
                r.cohesion += s.cohesion * w; r.frictionAngle += s.frictionAngle * w; r.shearK += s.shearK * w;
                r.treadBite += s.treadBite * w; r.tyreFriction += s.tyreFriction * w; r.tyreRolling += s.tyreRolling * w;
                r.displaced += s.displaced * w; r.excavation += s.excavation * w; r.bulldoze += s.bulldoze * w;
                r.sticky += s.sticky * w;
                r.peakSlip += s.peakSlip * w; r.slideGrip += s.slideGrip * w; r.packedGrip += s.packedGrip * w;
                r.speedDrag += s.speedDrag * w; r.rippleHeight += s.rippleHeight * w; r.rippleLength += s.rippleLength * w;
            }
            return r;
        }

        public static SoilParams Lerp(SoilParams a, SoilParams b, float t)
        {
            t = Mathf.Clamp01(t);
            return new SoilParams
            {
                n = Mathf.Lerp(a.n, b.n, t), kc = Mathf.Lerp(a.kc, b.kc, t), kphi = Mathf.Lerp(a.kphi, b.kphi, t),
                cohesion = Mathf.Lerp(a.cohesion, b.cohesion, t), frictionAngle = Mathf.Lerp(a.frictionAngle, b.frictionAngle, t),
                shearK = Mathf.Lerp(a.shearK, b.shearK, t), treadBite = Mathf.Lerp(a.treadBite, b.treadBite, t),
                tyreFriction = Mathf.Lerp(a.tyreFriction, b.tyreFriction, t), tyreRolling = Mathf.Lerp(a.tyreRolling, b.tyreRolling, t),
                displaced = Mathf.Lerp(a.displaced, b.displaced, t), excavation = Mathf.Lerp(a.excavation, b.excavation, t),
                bulldoze = Mathf.Lerp(a.bulldoze, b.bulldoze, t),
                sticky = Mathf.Lerp(a.sticky, b.sticky, t),
                peakSlip = Mathf.Lerp(a.peakSlip, b.peakSlip, t), slideGrip = Mathf.Lerp(a.slideGrip, b.slideGrip, t),
                packedGrip = Mathf.Lerp(a.packedGrip, b.packedGrip, t), speedDrag = Mathf.Lerp(a.speedDrag, b.speedDrag, t),
                rippleHeight = Mathf.Lerp(a.rippleHeight, b.rippleHeight, t), rippleLength = Mathf.Lerp(a.rippleLength, b.rippleLength, t),
            };
        }
    }

    /// <summary>
    /// Terramechanics maths (Bekker / Janosi-Hanamoto, as in Wong's "Theory of Ground Vehicles").
    /// Pure functions with no Unity objects, so they can be unit-tested. Forces are in kN, lengths in metres.
    /// </summary>
    public static class SoilModel
    {
        const float SoilUnitWeight = 16f; // kN/m^3, typical wet soil

        /// <summary>
        /// How deep a tyre sinks (m) under load W (kN). Takes the smaller of two cases:
        /// soft ground, where the tyre acts like a rigid wheel and digs in, and firm ground,
        /// where the tyre flattens and presses at roughly its inflation pressure.
        /// </summary>
        public static float Sinkage(in SoilParams s, float loadKN, float radius, float width, float maxGroundPressureKPa)
        {
            if (loadKN <= 0f) return 0f;
            float bk = s.kc + width * s.kphi;                       // kN/m^(n+1)
            float rigid = Mathf.Pow(3f * loadKN / ((3f - s.n) * bk * Mathf.Sqrt(2f * radius)), 2f / (2f * s.n + 1f));
            float k = bk / width;                                   // kN/m^(n+2)
            float flexible = Mathf.Pow(maxGroundPressureKPa / k, 1f / s.n);
            return Mathf.Min(rigid, flexible);
        }

        /// <summary>Length of tyre in contact with the ground (m): the sunken arc, or the tyre's flat patch if longer.</summary>
        public static float ContactLength(float radius, float sinkage, float flatPatchLength)
        {
            float z = Mathf.Clamp(sinkage, 0f, radius);
            float arc = Mathf.Sqrt(Mathf.Max(0f, 2f * radius * z - z * z));
            return Mathf.Max(arc, flatPatchLength);
        }

        /// <summary>Resistance (kN) from pressing a new rut of depth z: the work of compacting soil.</summary>
        public static float CompactionResistance(in SoilParams s, float width, float z)
        {
            if (z <= 0f) return 0f;
            return (s.kc + width * s.kphi) * Mathf.Pow(z, s.n + 1f) / (s.n + 1f);
        }

        /// <summary>Resistance (kN) from soil heaped in front of a sunken tyre (simplified passive earth pressure).</summary>
        public static float BulldozeResistance(in SoilParams s, float width, float z)
        {
            if (z <= 0f || s.bulldoze <= 0f) return 0f;
            return s.bulldoze * width * (2f * s.cohesion * z + 0.75f * SoilUnitWeight * z * z);
        }

        /// <summary>Most shear force (kN) the soil under the contact patch can hold before it fails.</summary>
        public static float ShearStrength(in SoilParams s, float contactArea, float loadKN)
            => (contactArea * s.cohesion + loadKN * Mathf.Tan(s.frictionAngle)) * s.treadBite;

        /// <summary>
        /// Share (0..1) of the soil's shear strength reached at a given slip (Janosi-Hanamoto).
        /// Soil needs the tyre to slip before it pushes back fully; soft soil needs more slip.
        /// </summary>
        public static float SlipFactor(float slip, float contactLength, float shearK)
        {
            float x = Mathf.Abs(slip) * contactLength / Mathf.Max(shearK, 1e-4f);
            if (x < 1e-4f) return 0f;
            return 1f - (1f - Mathf.Exp(-x)) / x;
        }

        /// <summary>Rubber friction curve: full grip up to the peak slip (about 12%), then easing down to `slide` of peak when sliding flat out.</summary>
        public static float TyreSlipCurve(float slip, float peak = 0.12f, float slide = 0.8f)
        {
            if (peak <= 0f) peak = 0.12f;
            if (slide <= 0f) slide = 0.8f;
            slip = Mathf.Abs(slip);
            if (slip <= peak) return 1f;
            return Mathf.Lerp(1f, slide, (slip - peak) / Mathf.Max(1f - peak, 0.01f));
        }

        /// <summary>
        /// Momentum: soil takes a moment to give way. Share (0..1) of the full sinkage a tyre reaches when it
        /// sits on each bit of ground for `dwell` seconds. A fast truck skims; a slow or stopped one sinks in.
        /// </summary>
        public static float SinkShare(float dwell, float sinkTime)
        {
            if (sinkTime <= 0f) return 1f;
            return 1f - Mathf.Exp(-dwell / sinkTime);
        }

        /// <summary>Washboard: extra height (m) of the ripples at a spot, running across the world's north-south axis like the sandbox's washboard road.</summary>
        public static float Ripple(in SoilParams s, float z)
        {
            if (s.rippleHeight <= 0f || s.rippleLength <= 0.05f) return 0f;
            return s.rippleHeight * (0.5f + 0.5f * Mathf.Sin(z * (2f * Mathf.PI / s.rippleLength)));
        }
    }
}
