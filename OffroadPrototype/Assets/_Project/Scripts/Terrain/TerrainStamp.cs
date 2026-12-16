using UnityEngine;

namespace Offroad.Terrain
{
    public enum StampKind : byte
    {
        /// <summary>Tyre pressing a rut: each spot under the footprint sinks by Amount, until it has sunk Limit in total.</summary>
        Rut,
        /// <summary>Spinning tyre digging: lowers the footprint by Amount and throws the soil behind. Soil underneath is loose again.</summary>
        Spin,
        /// <summary>Shovel/blade digging a round area, Amount metres at the centre. Soil underneath becomes loose.</summary>
        Dig,
        /// <summary>Dumping soil on a round area, Amount metres at the centre. New soil is loose, painted with SoilLayer and becomes NewSoil.</summary>
        Fill,
        /// <summary>Paints a soil type without changing height (for player-built paths and pads later).</summary>
        Paint,
    }

    /// <summary>
    /// One change to the ground. Every terrain change in the game goes through a stamp, so a host can
    /// later send these few numbers to other players instead of whole heightmaps. Apply the same stamps
    /// in the same order and every PC ends up with the same ground.
    /// Positions are plain scene coordinates for this prototype (no floating origin yet).
    /// </summary>
    [System.Serializable]
    public struct TerrainStamp
    {
        public StampKind Kind;
        public Vector3 Center;
        /// <summary>Rut/Spin: tyre heading on the ground (x,z). Unused for round stamps.</summary>
        public Vector2 Forward;
        /// <summary>Rut/Spin: footprint length along Forward.</summary>
        public float Length;
        /// <summary>Rut/Spin: footprint width. Round stamps: radius.</summary>
        public float Width;
        /// <summary>Metres to lower (Rut, Spin, Dig) or raise (Fill) the ground this time.</summary>
        public float Amount;
        /// <summary>Rut: total sinkage this tyre load can cause. A spot already pressed that deep does not sink more.</summary>
        public float Limit;
        /// <summary>Share of removed soil pushed into side berms.</summary>
        public float SideFraction;
        /// <summary>Share of removed soil thrown behind, towards -Forward (Spin).</summary>
        public float BackFraction;
        /// <summary>Terrain layer to paint (-1 = no paint).</summary>
        public int SoilLayer;
        /// <summary>Paint strength 0..1 per application.</summary>
        public float PaintStrength;
        /// <summary>Fill/Paint: soil the ground becomes, as its index in the map's soil list plus one (0 = leave the soil as it is).</summary>
        public int NewSoil;
    }
}
