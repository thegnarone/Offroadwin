using UnityEngine;

namespace Offroad.Soil
{
    /// <summary>
    /// One kind of ground (firm dirt, deep mud...). Each terrain paint layer points at one of these.
    /// The numbers follow Bekker's terramechanics model, the standard engineering model for
    /// wheels on soft ground. Edit them in the Inspector while driving to tune the feel.
    /// </summary>
    [CreateAssetMenu(menuName = "Offroad/Soil Type", fileName = "NewSoil")]
    public class SoilType : ScriptableObject
    {
        [Header("How far the ground gives under load (Bekker pressure-sinkage)")]
        [Tooltip("Sinkage exponent n. Low values (0.1-0.2) = soft clay that keeps giving.")]
        public float n = 0.2f;
        [Tooltip("Cohesive modulus kc, kN/m^(n+1).")]
        public float kc = 16.43f;
        [Tooltip("Frictional modulus k-phi, kN/m^(n+2). Bigger = stiffer ground.")]
        public float kphi = 1724.69f;

        [Header("How much grip the ground can give (Mohr-Coulomb shear)")]
        [Tooltip("Cohesion c in kPa. Sticky clay is high, dry sand is near zero.")]
        public float cohesionKPa = 68.95f;
        [Tooltip("Internal friction angle in degrees.")]
        public float frictionAngleDeg = 20f;
        [Tooltip("Shear deformation modulus K in metres. Bigger = the tyre must spin more before grip builds.")]
        public float shearModulusK = 0.025f;
        [Tooltip("Extra grip from tyre lugs biting into the soil (1 = none).")]
        public float treadBite = 1.4f;

        [Header("Tyre on this surface")]
        [Tooltip("Rubber-on-surface friction limit. Caps grip on hard ground.")]
        public float tyreFriction = 0.8f;
        [Tooltip("Tyre's own rolling resistance coefficient (flexing rubber).")]
        public float tyreRollingResistance = 0.02f;
        [Tooltip("How much this soil clogs tyre treads (0 = never, 1 = wet clay). Mud tyres shrug it off, road tyres go slick.")]
        [Range(0, 1)] public float stickiness = 0.2f;

        [Tooltip("Rubber grip curve: slip where grip peaks (0.12 on most ground; ice is gentler, about 0.25).")]
        public float peakSlip = 0.12f;
        [Tooltip("Share of peak grip kept while sliding (0.8 on most ground; higher = long, steerable slides).")]
        [Range(0.3f, 1f)] public float slideGrip = 0.8f;
        [Tooltip("Extra rubber grip on ground that has been packed by earlier tyres (snow: the second truck has it easier).")]
        public float packedGrip = 0f;

        [Header("Wet and rough")]
        [Tooltip("Drag in wet soil that grows with speed, as a share of the tyre's load per m/s. You can't just fly across a bog.")]
        public float speedDrag = 0f;
        [Tooltip("Ripples felt by the wheel (washboard), height in metres. 0 = smooth.")]
        public float rippleHeight = 0f;
        [Tooltip("Distance between ripple tops, metres.")]
        public float rippleLength = 0.7f;

        [Header("Layer and deformation")]
        [Tooltip("How deep this layer is before you reach firm base soil, metres.")]
        public float layerDepth = 0.3f;
        [Tooltip("Share of the soil pushed out sideways into berms instead of compressed (wet mud ~0.6).")]
        [Range(0, 1)] public float displacedFraction = 0.1f;
        [Tooltip("How fast a spinning tyre digs itself down, metres per metre of slip. 0 = never digs.")]
        public float excavationRate = 0f;
        [Tooltip("Scales the resistance of soil piling up in front of a sunken tyre.")]
        public float bulldozeFactor = 0f;

        [Header("Under it and how it looks")]
        [Tooltip("Firm ground under the soft layer. Empty = the map's default base. Point hard surfaces (pavement, rock) at themselves.")]
        public SoilType baseSoil;
        [Tooltip("Terrain paint layer this soil is drawn with on maps that keep soil in its own map.")]
        public int textureLayer = 1;
        [Tooltip("One line on how it drives, for the HUD and dev menu.")]
        public string feel = "";

        [Header("Ruts on this layer repaint it as")]
        [Tooltip("Terrain layer index a rut turns this ground into (-1 = leave as is). Grass turns to dirt.")]
        public int rutRepaintLayer = -1;

        public SoilParams ToParams() => new SoilParams
        {
            n = n,
            kc = kc,
            kphi = kphi,
            cohesion = cohesionKPa,
            frictionAngle = frictionAngleDeg * Mathf.Deg2Rad,
            shearK = shearModulusK,
            treadBite = treadBite,
            tyreFriction = tyreFriction,
            tyreRolling = tyreRollingResistance,
            displaced = displacedFraction,
            excavation = excavationRate,
            bulldoze = bulldozeFactor,
            sticky = stickiness,
            peakSlip = peakSlip,
            slideGrip = slideGrip,
            packedGrip = packedGrip,
            speedDrag = speedDrag,
            rippleHeight = rippleHeight,
            rippleLength = rippleLength,
        };
    }
}
