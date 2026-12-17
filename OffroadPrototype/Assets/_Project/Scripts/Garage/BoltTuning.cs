namespace Offroad.Garage
{
    /// <summary>The hand tools you bolt parts on and off with. Only their speed differs for now.</summary>
    public enum HandTool { Wrench, Ratchet, ImpactGun }

    /// <summary>
    /// How long bolting takes. All in one place (and on the dev menu's World tab) so it is easy to tune
    /// after playing. Seconds per nut is for the starting wrench; better tools divide it.
    /// </summary>
    public static class BoltTuning
    {
        /// <summary>Seconds to fully loosen or tighten one nut with the plain wrench.</summary>
        public static float SecondsPerNut = 0.75f;
        public static float RatchetSpeed = 2f;
        public static float ImpactSpeed = 5f;
        /// <summary>Nuts per part. A micro truck wheel has 4 lug nuts.</summary>
        public static int NutsPerPart = 4;

        public static float Speed(HandTool t) => t == HandTool.Ratchet ? RatchetSpeed : t == HandTool.ImpactGun ? ImpactSpeed : 1f;

        public static string Name(HandTool t) => t == HandTool.Ratchet ? "Ratchet" : t == HandTool.ImpactGun ? "Impact gun" : "Wrench";
    }
}
