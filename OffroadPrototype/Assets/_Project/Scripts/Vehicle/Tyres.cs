using System;

namespace Offroad.Vehicle
{
    /// <summary>
    /// A tread pattern: how the rubber and the lugs deal with each kind of ground.
    /// Each number multiplies what the soil itself allows, so 1 = the all-terrain baseline.
    /// </summary>
    [Serializable]
    public class TyreTread
    {
        public string name;
        public string description;
        /// <summary>Rubber grip on hard and firm ground (pavement, rock, packed dirt).</summary>
        public float dryGrip = 1f;
        /// <summary>How well the lugs bite into soft soil and shear it.</summary>
        public float softBite = 1f;
        /// <summary>How well the tread throws sticky mud out of its gaps. 1 = stays clean, low = packs up and goes slick.</summary>
        public float mudClean = 0.8f;
        /// <summary>Rolling resistance from the tread squirming and the heavier carcass.</summary>
        public float rolling = 1f;
        /// <summary>Sideways grip per radian of slip angle, as a multiple of load. Tall soft lugs feel vaguer.</summary>
        public float cornering = 8.5f;

        public TyreTread Copy() => (TyreTread)MemberwiseClone();
    }

    /// <summary>A tyre size, written the way tyre shops do (diameter x width, inches).</summary>
    [Serializable]
    public class TyreSize
    {
        public string name;
        public float diameterIn;
        public float widthIn;
        /// <summary>Tyre plus wheel, kg. Heavier wheels take more effort to spin up.</summary>
        public float massKg;

        public float Radius => diameterIn * 0.0254f * 0.5f;
        public float Width => widthIn * 0.0254f;
    }

    /// <summary>
    /// The tyres the truck can wear. Tread numbers are game tuning, picked so each tyre has a clear
    /// job: sport tyres grip best on hard ground and are hopeless in mud, mud tyres are the reverse.
    /// </summary>
    public static class TyreCatalog
    {
        public static readonly TyreTread[] Treads =
        {
            new TyreTread { name = "Sport", description = "Soft street rubber, shallow grooves. Best on hard ground and corners, packs up with mud at once.",
                            dryGrip = 1.1f, softBite = 0.55f, mudClean = 0.55f, rolling = 0.8f, cornering = 11f },
            new TyreTread { name = "Highway", description = "Factory road tyre. Quiet and efficient, little bite off-road.",
                            dryGrip = 1.0f, softBite = 0.75f, mudClean = 0.55f, rolling = 0.75f, cornering = 9.5f },
            new TyreTread { name = "All-terrain", description = "The do-everything tyre. Decent everywhere, best nowhere.",
                            dryGrip = 0.96f, softBite = 1.0f, mudClean = 0.8f, rolling = 1.0f, cornering = 8.5f },
            new TyreTread { name = "Dirt / trail", description = "Bigger blocks for loose dirt and gravel. Strong on dirt, fair in mud.",
                            dryGrip = 0.92f, softBite = 1.18f, mudClean = 0.88f, rolling = 1.1f, cornering = 8f },
            new TyreTread { name = "Mud-terrain", description = "Huge open lugs that bite deep and fling mud out. Squirmy and slow on hard ground.",
                            dryGrip = 0.9f, softBite = 1.4f, mudClean = 1.0f, rolling = 1.25f, cornering = 7f },
            new TyreTread { name = "Bare wood", description = "A slice of tree. It rolls.",
                            dryGrip = 0.62f, softBite = 0.5f, mudClean = 0.5f, rolling = 2.6f, cornering = 5f },
        };

        public static readonly TyreSize[] Sizes =
        {
            new TyreSize { name = "31 x 10.5",         diameterIn = 31f,  widthIn = 10.5f, massKg = 34f },
            new TyreSize { name = "32 x 10.8 (stock)", diameterIn = 32.1f, widthIn = 10.8f, massKg = 39f },
            new TyreSize { name = "33 x 12.5",         diameterIn = 33f,  widthIn = 12.5f, massKg = 45f },
            new TyreSize { name = "35 x 12.5",         diameterIn = 35f,  widthIn = 12.5f, massKg = 52f },
            new TyreSize { name = "37 x 12.5",         diameterIn = 37f,  widthIn = 12.5f, massKg = 60f },
            new TyreSize { name = "40 x 13.5",         diameterIn = 40f,  widthIn = 13.5f, massKg = 72f },
            // Micro truck sizes.
            new TyreSize { name = "145R12 (micro stock)", diameterIn = 21.7f, widthIn = 5.7f, massKg = 11f },
            new TyreSize { name = "165R13 (micro)",       diameterIn = 23.2f, widthIn = 6.5f, massKg = 13f },
            new TyreSize { name = "25 x 8 R12 (micro)",   diameterIn = 25f,   widthIn = 8f,   massKg = 16f },
            new TyreSize { name = "22 x 5 (wooden)",      diameterIn = 22f,   widthIn = 5f,   massKg = 10f },
        };

        public const int StockSize = 1;
        public const int StockTread = 2;
        public const int MicroStockSize = 6;
        public const int WoodSize = 9, WoodTread = 5;
    }
}
