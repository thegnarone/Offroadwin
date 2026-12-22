using System;
using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    public enum PartKind { Frame, Axle, Wheel, Engine, Driveshaft, Seat, Plate, Winch, Hook, Skin, Springs, Tool, Material, Tube, Junk, Tank }
    /// <summary>A fuel tank. What it holds comes from its inside, never a number typed in, so tanks of any size work out the same way.</summary>
    public class TankStats
    {
        /// <summary>Outside size (m), and the middle of it from the bolt point.</summary>
        public Vector3 size, middle;
        /// <summary>Lying or standing round, rather than a box.</summary>
        public bool round;
        public const float Wall = 0.0015f;
        public Vector3 Inside => size - Vector3.one * (Wall * 2f);
        public float Litres { get { var i = Inside; return i.x * i.y * i.z * 1000f * (round ? Mathf.PI / 4f : 1f) * 0.95f; } }   // a little air at the top
    }

    public static class PartIds
    {
        public const string MicroFrame = "frame.micro_ladder";
        public const string MicroFrontAxle = "axle.micro_front_struts";
        public const string MicroRearAxle = "axle.micro_rear_leaf";
        public const string MicroWheel = "wheel.steel_12";
        public const string MicroEngine = "engine.gas_660";
        public const string Driveshaft = "driveshaft";
        /// <summary>A length of steel tube drawn in the garage (its two ends are in the placement).</summary>
        public const string Tube = "tube.steel";
        public const string MicroCab = "skin.micro_cab";
        public const string BenchSeat = "seat.bench";
        public const string MicroBed = "plate.micro_bed";
        public const string SmallWinch = "winch.small";
        public const string TowHook = "hook.tow";

        // Swappable in the garage (first build-mode test).
        public const string SpringsStock = "springs.stock";
        public const string SpringsLift = "springs.soft_lift";
        public const string SpringsHeavy = "springs.heavy_duty";
        public const string WheelAllTerrain = "wheel.steel_13_at";
        public const string WheelMud = "wheel.steel_12_mud";
        public const string EngineRattler = "engine.gas_1000_rattler";
        public const string Counterweight = "tool.counterweight";
        public const string AnchorPost = "tool.anchor_post";

        // The small trailer: a frame you tow somewhere and use.
        public const string TrailerFrame = "frame.trailer_small";
        public const string TrailerAxle = "axle.trailer";
        public const string TrailerDeck = "plate.trailer_deck";
        /// <summary>Made at the workbench: a load bed for your own builds.</summary>
        public const string LogBed = "plate.log_bed";
        public const string PlankBed = "plate.plank_bed";
        public const string TankSmall = "tank.small", TankFlat = "tank.flat", TankDrum = "tank.drum";
        public const string WheelWood = "wheel.wood";
        // Makeshift parts: made at the bench from the start, weaker than the real thing.
        public const string RodFrontAxle = "axle.rod_front", RodRearAxle = "axle.rod_rear", PlankSeat = "seat.plank", PumpEngine = "engine.pump";
        public const string Fork = "axle.fork";
        /// <summary>The front end of a trailer: an A-frame with a coupler that drops onto a tow hook.</summary>
        public const string TowTongue = "hook.tongue";

        // Salvaged from the dead full-size pickup in the field.
        public const string WheelPickup = "wheel.pickup_31";
        public const string EnginePickup = "engine.gas_2000_pickup";

        // Scrap from the piles and the ground: what the first home-made vehicle (a buggy) is built from.
        public const string BuggyFrame = "frame.buggy_tube";
        public const string BucketSeat = "seat.bucket";

        // Garage equipment: the stand a new build starts on. Never goes in the parts bin.
        public const string DollyStand = "dolly.stand";
        public const string DollyAxle = "dolly.axle";
        public const string DollyWheel = "dolly.wheel";
        public static bool IsDolly(string id) => id != null && id.StartsWith("dolly.");

    }

    /// <summary>An engine and the gearbox bolted to it.</summary>
    public class EngineStats
    {
        public float[] torqueRpm, torqueNm;
        public float idleRpm, redlineRpm, stallRpm, stallTorqueRatio, engineBraking;
        public float[] gearRatios;
        public float reverseRatio, finalDrive, lowRangeRatio, drivelineEfficiency = 0.85f;
        /// <summary>How much of its power a worn engine still makes: torque x (min + (1 - min) x condition).</summary>
        public float wornPowerMin = 0.6f;
    }

    public enum SuspensionType { Struts, LeafLiveAxle }

    /// <summary>An axle: two wheel hubs, springs and dampers, brakes.</summary>
    public class AxleStats
    {
        public SuspensionType type;
        public bool steering, driven = true;
        /// <summary>One wheel in the middle (a steering fork: the front of a trike), not one at each end.</summary>
        public bool single;
        public float track = 1.3f;
        /// <summary>Wheel centre height (m above the ground) with the suspension fully compressed.</summary>
        public float mountY;
        public float travel, springRate, bumpDamping, reboundDamping;
        public float brakeTorque;
        public bool handbrake;
        public float antiRoll;
        /// <summary>Worn dampers: damping x (min + (1 - min) x condition). Bouncy, so you can see it.</summary>
        public float wornDampingMin = 0.6f;
        public AxleStats Copy() => (AxleStats)MemberwiseClone();
    }

    /// <summary>
    /// A pair of springs and shocks for one axle. They change the axle's own numbers: stiffness, how far
    /// the wheels can move, and ride height. An axle with no springs sits down on its bump stops.
    /// </summary>
    public class SpringStats
    {
        public float rateScale = 1f, travelScale = 1f, dampingScale = 1f;
        /// <summary>Extra ride height, metres.</summary>
        public float lift;
    }

    /// <summary>A wheel and tyre.</summary>
    public class WheelStats
    {
        public int tyreSize, tyreTread;
        public float pressureKPa;
        public float spinInertia;
    }

    /// <summary>
    /// What one kind of part is: its job, weight and (for the parts that do something) its numbers.
    /// Build() makes the part's shapes, colliders and links when a vehicle is assembled.
    /// </summary>
    public class PartSpec
    {
        public string id;
        public string name;
        public PartKind kind;
        /// <summary>One plain sentence: the part's one job.</summary>
        public string job;
        public float massKg;
        /// <summary>Where its weight sits and roughly how big it is, relative to its bolt point (for balance and inertia).</summary>
        public Vector3 massCenter, massSize = new Vector3(0.3f, 0.3f, 0.3f);
        public EngineStats engine;
        public AxleStats axle;
        public WheelStats wheel;
        public SpringStats springs;
        public TankStats tank;
        /// <summary>Short words for the parts bin: the trade-off at a glance.</summary>
        public string blurb = "";
        /// <summary>What it is made of, as shares of its weight (scrap items; parts go by their kind, see Garage.Scrap).</summary>
        public (Offroad.Garage.MatKind mat, float share)[] made;
        public Action<PartBuild> build;
    }

    /// <summary>Every part the game knows, by id.</summary>
    public static class PartCatalog
    {
        /// <summary>Weight of drawn steel tube (about 42 mm, 2.6 mm wall), kg per metre: also the steel it costs.</summary>
        public const float TubeKgPerMetre = 2.6f;
        static Dictionary<string, PartSpec> specs;

        public static PartSpec Get(string id)
        {
            if (specs == null) Fill();
            return specs.TryGetValue(id, out var s) ? s : null;
        }

        public static IEnumerable<PartSpec> All { get { if (specs == null) Fill(); return specs.Values; } }

        static void Add(PartSpec s) => specs[s.id] = s;

        static void Fill()
        {
            specs = new Dictionary<string, PartSpec>();
            const float W = MicroDims.Width;

            Add(new PartSpec
            {
                id = PartIds.MicroFrame, name = "Micro ladder frame", kind = PartKind.Frame,
                tank = new TankStats { size = new Vector3(0.5f, 0.2f, 0.4f), middle = new Vector3(-0.15f, 0.36f, -0.95f) },   // the one between its rails
                job = "The skeleton everything else bolts to.",
                massKg = 90f, massCenter = new Vector3(0f, MicroDims.FrameY, -0.25f), massSize = new Vector3(0.9f, 0.12f, 3.0f),
                build = PartShapes.MicroFrame,
            });
            Add(new PartSpec
            {
                id = PartIds.MicroFrontAxle, name = "Front struts and steering", kind = PartKind.Axle,
                job = "Holds the front wheels on struts, steers them, and drives them in 4x4.",
                massKg = 40f, massCenter = new Vector3(0f, 0.3f, 0f), massSize = new Vector3(1.2f, 0.3f, 0.3f),
                axle = new AxleStats
                {
                    type = SuspensionType.Struts, steering = true, driven = true, track = MicroDims.Track,
                    mountY = 0.345f, travel = 0.17f, springRate = 21000f, bumpDamping = 1400f, reboundDamping = 2300f,
                    brakeTorque = 1300f, antiRoll = 7000f,
                },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.MicroRearAxle, name = "Rear axle on leaf springs", kind = PartKind.Axle,
                job = "A solid axle that drives the rear wheels, hung on leaf springs.",
                massKg = 54f, massCenter = new Vector3(0f, 0.28f, 0f), massSize = new Vector3(1.2f, 0.25f, 0.3f),
                axle = new AxleStats
                {
                    type = SuspensionType.LeafLiveAxle, steering = false, driven = true, track = MicroDims.Track,
                    mountY = 0.37f, travel = 0.17f, springRate = 24000f, bumpDamping = 1500f, reboundDamping = 2500f,
                    brakeTorque = 850f, handbrake = true, antiRoll = 0f,
                },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.MicroWheel, name = "Steel wheel, 145R12 highway tyre", kind = PartKind.Wheel, blurb = "Stock. Fine on roads, slides about in mud.",
                job = "Rolls on the ground. The tyre decides grip and how deep it sinks.",
                massKg = 11f, massCenter = new Vector3(0f, 0.28f, 0f), massSize = new Vector3(0.15f, 0.55f, 0.55f),
                wheel = new WheelStats { tyreSize = TyreCatalog.MicroStockSize, tyreTread = 1, pressureKPa = 280f, spinInertia = 0.6f },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.MicroEngine, name = "660 cc 3-cylinder", blurb = "The stock engine: about 45 hp, light and revvy, weak at pulling.", kind = PartKind.Engine,
                job = "Makes the power. Small, light and revvy, weak at pulling.",
                massKg = 95f, massCenter = new Vector3(0f, 0f, -0.1f), massSize = new Vector3(0.45f, 0.4f, 0.8f),
                engine = new EngineStats
                {
                    // About 45 hp: typical of an old 660 cc micro truck engine.
                    torqueRpm = new[] { 900f, 2000f, 3000f, 3600f, 4500f, 5500f, 6500f },
                    torqueNm = new[] { 40f, 52f, 58f, 60f, 57f, 51f, 42f },
                    idleRpm = 900f, redlineRpm = 6300f, stallRpm = 2100f, stallTorqueRatio = 1.9f, engineBraking = 28f,
                    gearRatios = new[] { 3.65f, 2.2f, 1.43f, 1.0f, 0.85f },
                    reverseRatio = 3.8f, finalDrive = 5.13f, lowRangeRatio = 2.1f,
                },
                build = PartShapes.MicroEngine,
            });
            Add(new PartSpec
            {
                id = PartIds.Driveshaft, name = "Driveshafts", kind = PartKind.Driveshaft,
                job = "Carries the engine's power to the axles.",
                massKg = 14f, massCenter = new Vector3(0f, 0.32f, -0.3f), massSize = new Vector3(0.1f, 0.1f, 1.5f),
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.MicroCab, name = "Micro cab shell", kind = PartKind.Skin,
                job = "Keeps the rain off. Looks only.",
                massKg = 160f, massCenter = new Vector3(0f, 1.15f, 0.95f), massSize = new Vector3(W, 1.15f, 1.25f),
                build = PartShapes.MicroCab,
            });
            Add(new PartSpec
            {
                id = PartIds.BenchSeat, name = "Bench seat", kind = PartKind.Seat,
                job = "Where the driver sits.",
                // The driver's weight rides on the seat.
                massKg = 95f, massCenter = new Vector3(0.2f, 0.2f, 0f), massSize = new Vector3(1.1f, 0.6f, 0.5f),
                build = PartShapes.BenchSeat,
            });
            Add(new PartSpec
            {
                id = PartIds.MicroBed, name = "Flat bed with drop sides", kind = PartKind.Plate,
                job = "Carries loads.",
                massKg = 105f, massCenter = new Vector3(0f, MicroDims.BedY + 0.05f, 0f), massSize = new Vector3(W, 0.3f, 2.0f),
                build = PartShapes.MicroBed,
            });
            Add(new PartSpec
            {
                id = PartIds.SmallWinch, name = "Small winch", kind = PartKind.Winch,
                job = "Pulls a rope in or lets it out.",
                massKg = 22f, massCenter = Vector3.zero, massSize = new Vector3(0.4f, 0.2f, 0.2f),
                build = PartShapes.SmallWinch,
            });
            Add(new PartSpec
            {
                id = PartIds.TowHook, name = "Tow hook", kind = PartKind.Hook,
                job = "Something to tie a rope or tow bar to.",
                massKg = 5f, massCenter = Vector3.zero, massSize = new Vector3(0.2f, 0.1f, 0.2f),
                build = PartShapes.TowHook,
            });
            FillSwaps();
            FillTrailer();
            FillScrapBuild();
            foreach (var junk in Offroad.Salvage.Junk.Specs()) Add(junk);
        }

        /// <summary>Parts that swap into the micro truck's slots in the garage. Each one trades something away.</summary>
        static void FillSwaps()
        {
            Add(new PartSpec
            {
                id = PartIds.SpringsStock, name = "Stock springs and shocks", kind = PartKind.Springs,
                job = "Hold the truck up and soak up bumps.",
                blurb = "Factory ride. Nothing special.",
                massKg = 8f, massCenter = new Vector3(0f, 0.3f, 0f), massSize = new Vector3(1.0f, 0.2f, 0.3f),
                springs = new SpringStats(),
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.SpringsLift, name = "Soft lift springs", kind = PartKind.Springs,
                job = "Hold the truck up and soak up bumps.",
                blurb = "+6 cm higher, more wheel travel. Softer: leans and wallows.",
                massKg = 9f, massCenter = new Vector3(0f, 0.3f, 0f), massSize = new Vector3(1.0f, 0.2f, 0.3f),
                springs = new SpringStats { rateScale = 0.72f, travelScale = 1.4f, dampingScale = 0.85f, lift = 0.06f },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.SpringsHeavy, name = "Heavy-duty springs", kind = PartKind.Springs,
                job = "Hold the truck up and soak up bumps.",
                blurb = "Carries weight without sagging. Stiff and bouncy when empty, less travel.",
                massKg = 12f, massCenter = new Vector3(0f, 0.3f, 0f), massSize = new Vector3(1.0f, 0.2f, 0.3f),
                springs = new SpringStats { rateScale = 1.7f, travelScale = 0.85f, dampingScale = 1.35f, lift = 0.02f },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.WheelAllTerrain, name = "Steel wheel, 165R13 all-terrain", kind = PartKind.Wheel,
                job = "Rolls on the ground. The tyre decides grip and how deep it sinks.",
                blurb = "A bit taller and wider. Good everywhere, great nowhere.",
                massKg = 13f, massCenter = new Vector3(0f, 0.29f, 0f), massSize = new Vector3(0.17f, 0.6f, 0.6f),
                wheel = new WheelStats { tyreSize = TyreCatalog.MicroStockSize + 1, tyreTread = 2, pressureKPa = 240f, spinInertia = 0.7f },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.WheelMud, name = "Steel wheel, 25 x 8 mud tyre", kind = PartKind.Wheel,
                job = "Rolls on the ground. The tyre decides grip and how deep it sinks.",
                blurb = "Big lugs, more height, floats on mud. Heavy to spin, slow on hard ground.",
                massKg = 16f, massCenter = new Vector3(0f, 0.32f, 0f), massSize = new Vector3(0.2f, 0.64f, 0.64f),
                wheel = new WheelStats { tyreSize = TyreCatalog.MicroStockSize + 2, tyreTread = 4, pressureKPa = 200f, spinInertia = 0.9f },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.EngineRattler, name = "1.0 L 4-cyl \"Rattler\"", kind = PartKind.Engine,
                job = "Makes the power. Small, light and revvy, weak at pulling.",
                blurb = "About a third more pull than the 660. Heavier, and drinks more (later).",
                massKg = 128f, massCenter = new Vector3(0f, 0f, -0.1f), massSize = new Vector3(0.5f, 0.45f, 0.85f),
                engine = new EngineStats
                {
                    torqueRpm = new[] { 900f, 2000f, 3000f, 3600f, 4500f, 5500f, 6300f },
                    torqueNm = new[] { 55f, 72f, 80f, 82f, 78f, 68f, 55f },
                    idleRpm = 850f, redlineRpm = 6000f, stallRpm = 2200f, stallTorqueRatio = 1.9f, engineBraking = 34f,
                    gearRatios = new[] { 3.65f, 2.2f, 1.43f, 1.0f, 0.85f },
                    reverseRatio = 3.8f, finalDrive = 5.13f, lowRangeRatio = 2.1f,
                },
                build = PartShapes.RattlerEngine,
            });
            Add(new PartSpec
            {
                id = PartIds.WheelPickup, name = "Pickup wheel, 31 x 10.5", kind = PartKind.Wheel,
                job = "Rolls on the ground. The tyre decides grip and how deep it sinks.",
                blurb = "Off a full-size pickup. Huge on a micro: tall and floaty, heavy to spin, rubs the arches.",
                massKg = 38f, massCenter = new Vector3(0f, 0.4f, 0f), massSize = new Vector3(0.27f, 0.8f, 0.8f),
                wheel = new WheelStats { tyreSize = 0, tyreTread = 2, pressureKPa = 220f, spinInertia = 2.2f },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.EnginePickup, name = "2.0 L 4-cyl (pickup)", kind = PartKind.Engine,
                job = "Makes the power. A tired old pickup four: real pull down low, heavy.",
                blurb = "About 75 hp when it was new. Heavy for a micro, but it pulls.",
                massKg = 165f, massCenter = new Vector3(0f, 0.05f, -0.1f), massSize = new Vector3(0.6f, 0.55f, 0.9f),
                engine = new EngineStats
                {
                    torqueRpm = new[] { 800f, 1800f, 2600f, 3200f, 4000f, 4800f, 5400f },
                    torqueNm = new[] { 95f, 125f, 138f, 140f, 132f, 115f, 95f },
                    idleRpm = 750f, redlineRpm = 5200f, stallRpm = 1800f, stallTorqueRatio = 1.9f, engineBraking = 40f,
                    gearRatios = new[] { 3.65f, 2.2f, 1.43f, 1.0f, 0.85f },
                    reverseRatio = 3.8f, finalDrive = 5.13f, lowRangeRatio = 2.1f,
                },
                build = PartShapes.RattlerEngine,
            });
            Add(new PartSpec
            {
                id = PartIds.Counterweight, name = "Concrete counterweight", kind = PartKind.Tool,
                job = "Just weight: holds the back down, or keeps a rig from tipping.",
                blurb = "120 kg block. More grip on the axle under it, slower everywhere.",
                massKg = 120f, massCenter = new Vector3(0f, 0.2f, 0f), massSize = new Vector3(0.6f, 0.4f, 0.5f),
                build = PartShapes.Counterweight,
            });
            Add(new PartSpec
            {
                id = PartIds.AnchorPost, name = "Earth anchor post", kind = PartKind.Tool,
                job = "Drives a spike into the ground so the rig holds still: a winch point anywhere.",
                blurb = "Park it, plant it (E on foot), hook your winch to the post top.",
                massKg = 45f, massCenter = new Vector3(0f, 0.4f, 0f), massSize = new Vector3(0.3f, 1.0f, 0.3f),
                build = PartShapes.AnchorPost,
            });
        }

        /// <summary>The buggy you build from scrap, and the garage dolly stand it starts on.</summary>
        static void FillScrapBuild()
        {
            Add(new PartSpec
            {
                id = PartIds.Tube, name = "Steel tube", kind = PartKind.Tube,
                job = "Drawn in the garage: rails, crossmembers, hoops. Joins wherever it meets another tube.",
                blurb = "Paid for from your steel, by the metre.",
                massKg = TubeKgPerMetre, build = PartShapes.DrawnTube,
            });
            Add(new PartSpec
            {
                id = PartIds.BuggyFrame, name = "Tube buggy frame", kind = PartKind.Frame,
                job = "A welded tube frame with a roll hoop: the start of a home-made buggy.",
                blurb = "Bolt axles, wheels, an engine, driveshafts and a seat to it.",
                massKg = 75f, massCenter = new Vector3(0f, 0.55f, -0.1f), massSize = new Vector3(1.0f, 0.5f, 2.8f),
                build = PartShapes.BuggyFrame,
            });
            Add(new PartSpec
            {
                id = PartIds.BucketSeat, name = "Bucket seat", kind = PartKind.Seat,
                job = "Somewhere to sit and drive from.",
                massKg = 14f, massCenter = new Vector3(0f, 0.2f, 0f), massSize = new Vector3(0.5f, 0.6f, 0.5f),
                build = PartShapes.BucketSeat,
            });
            Add(new PartSpec
            {
                id = PartIds.DollyStand, name = "Garage dolly stand", kind = PartKind.Frame,
                job = "Holds a build up while you put it together. Swap it for a real frame.",
                massKg = 40f, massCenter = new Vector3(0f, 0.3f, 0f), massSize = new Vector3(1.0f, 0.1f, 2.6f),
                build = PartShapes.DollyStand,
            });
            Add(new PartSpec
            {
                id = PartIds.DollyAxle, name = "Dolly axle", kind = PartKind.Axle,
                job = "Garage dolly: rolls the stand about. Swap it for a real axle.",
                massKg = 15f, massCenter = new Vector3(0f, 0.25f, 0f), massSize = new Vector3(1.2f, 0.1f, 0.2f),
                axle = new AxleStats
                {
                    type = SuspensionType.LeafLiveAxle, steering = false, driven = false, track = MicroDims.Track,
                    mountY = 0.36f, travel = 0.05f, springRate = 40000f, bumpDamping = 2500f, reboundDamping = 3500f,
                    brakeTorque = 600f, handbrake = true, antiRoll = 0f,
                },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.DollyWheel, name = "Dolly wheels", kind = PartKind.Wheel,
                job = "Garage dolly wheels. Swap them for real ones.",
                massKg = 6f, massCenter = new Vector3(0f, 0.28f, 0f), massSize = new Vector3(0.15f, 0.55f, 0.55f),
                wheel = new WheelStats { tyreSize = TyreCatalog.MicroStockSize, tyreTread = 1, pressureKPa = 280f, spinInertia = 0.4f },
                build = PartShapes.Nothing,
            });
        }

        /// <summary>A small unpowered tandem-axle trailer: tow it somewhere, then use what is bolted on it.</summary>
        static void FillTrailer()
        {
            Add(new PartSpec
            {
                id = PartIds.TrailerFrame, name = "Small trailer frame with tongue", kind = PartKind.Frame,
                job = "The skeleton of a trailer, with a coupler that drops onto a tow hook.",
                massKg = 70f, massCenter = new Vector3(0f, MicroDims.FrameY, 0.1f), massSize = new Vector3(1.0f, 0.12f, 3.2f),
                build = PartShapes.TrailerFrame,
            });
            Add(new PartSpec
            {
                id = PartIds.TrailerAxle, name = "Trailer axle on leaf springs", kind = PartKind.Axle,
                job = "Two free-rolling wheels on leaf springs. Brakes only when parked.",
                massKg = 35f, massCenter = new Vector3(0f, 0.28f, 0f), massSize = new Vector3(1.2f, 0.2f, 0.25f),
                axle = new AxleStats
                {
                    type = SuspensionType.LeafLiveAxle, steering = false, driven = false, track = MicroDims.Track,
                    mountY = 0.37f, travel = 0.15f, springRate = 20000f, bumpDamping = 1200f, reboundDamping = 2000f,
                    brakeTorque = 500f, handbrake = true, antiRoll = 0f,
                },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.LogBed, name = "Log bed", kind = PartKind.Plate,
                job = "Carries loads: set things on it and strap them down.", blurb = "Heavy, simple, carries anything",
                massKg = 48f, massCenter = new Vector3(0f, 0.08f, 0f), massSize = new Vector3(1.1f, 0.15f, 1.2f),
                made = new[] { (Offroad.Garage.MatKind.Logs, 0.92f), (Offroad.Garage.MatKind.Steel, 0.08f) },
                build = PartShapes.LogBed,
            });
            void AddTank(string id, string name, string blurb, float kg, Vector3 size, bool round)
            {
                var mid = new Vector3(0f, size.y * 0.5f, 0f);
                Add(new PartSpec
                {
                    id = id, name = name, kind = PartKind.Tank, blurb = blurb,
                    job = "Holds the petrol. Bigger goes further and weighs more when it is full.",
                    massKg = kg, massCenter = mid, massSize = size,
                    tank = new TankStats { size = size, middle = mid, round = round }, build = PartShapes.FuelTank,
                });
            }
            AddTank(PartIds.TankSmall, "Mower tank", "Tiny and light. Short trips", 1.6f, new Vector3(0.3f, 0.18f, 0.2f), false);
            AddTank(PartIds.TankFlat, "Car tank", "A day out", 7f, new Vector3(0.6f, 0.2f, 0.38f), false);
            AddTank(PartIds.TankDrum, "Oil drum tank", "Goes for ever. Very heavy full", 17f, new Vector3(0.58f, 0.58f, 0.88f), true);
            Add(new PartSpec
            {
                id = PartIds.PlankBed, name = "Plank bed", kind = PartKind.Plate,
                job = "Carries light loads: set things on it and strap them down.", blurb = "Light and cheap, with boards to keep things in",
                massKg = 24f, massCenter = new Vector3(0f, 0.09f, 0f), massSize = new Vector3(1.1f, 0.15f, 1.25f),
                build = PartShapes.PlankBed,
            });
            Add(new PartSpec
            {
                id = PartIds.WheelWood, name = "Wooden wheel", kind = PartKind.Wheel,
                job = "Rolls, more or less. Not quite round, not quick, and slippery on rock.",
                blurb = "Free from a tree. Wobbles, grips badly, slow.",
                massKg = 10f, massCenter = new Vector3(0f, 0.28f, 0f), massSize = new Vector3(0.12f, 0.56f, 0.56f),
                wheel = new WheelStats { tyreSize = TyreCatalog.WoodSize, tyreTread = TyreCatalog.WoodTread, pressureKPa = 300f, spinInertia = 0.45f },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.TowTongue, name = "Tow tongue", kind = PartKind.Hook, blurb = "Makes it a trailer: back a truck up to it and hitch on.",
                job = "An A-frame and coupler on the front: anything with wheels and one of these can be towed.",
                massKg = 12f, massCenter = new Vector3(0f, 0f, 0.35f), massSize = new Vector3(0.7f, 0.1f, 0.8f),
                build = PartShapes.TowTongue,
            });
            // ---- Makeshift parts: what you can knock up at the bench on day one ----
            Add(new PartSpec
            {
                id = PartIds.RodFrontAxle, name = "Rod axle, steering", kind = PartKind.Axle, blurb = "Makeshift. Steers, no springs: every bump comes through.",
                job = "A steel rod with two stub hubs that swing to steer. No springs, weak brakes.",
                massKg = 18f, massCenter = new Vector3(0f, 0.28f, 0f), massSize = new Vector3(1.2f, 0.1f, 0.15f),
                axle = new AxleStats
                {
                    type = SuspensionType.LeafLiveAxle, steering = true, driven = false, track = MicroDims.Track,
                    mountY = 0.36f, travel = 0.05f, springRate = 42000f, bumpDamping = 2600f, reboundDamping = 3600f,
                    brakeTorque = 450f, antiRoll = 0f, wornDampingMin = 0.8f,
                },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.RodRearAxle, name = "Rod axle, chain drive", kind = PartKind.Axle, blurb = "Makeshift. The engine drives it by chain. No springs.",
                job = "A steel rod turned by a chain from the engine. No springs, a handbrake that just about holds.",
                massKg = 22f, massCenter = new Vector3(0f, 0.28f, 0f), massSize = new Vector3(1.2f, 0.12f, 0.2f),
                axle = new AxleStats
                {
                    type = SuspensionType.LeafLiveAxle, steering = false, driven = true, track = MicroDims.Track,
                    mountY = 0.36f, travel = 0.05f, springRate = 42000f, bumpDamping = 2600f, reboundDamping = 3600f,
                    brakeTorque = 450f, handbrake = true, antiRoll = 0f, wornDampingMin = 0.8f,
                },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.Fork, name = "Steering fork", kind = PartKind.Axle, blurb = "Makeshift. One wheel in the middle that steers: the front of a trike.",
                job = "A bent steel fork that holds one wheel under a beam and swings to steer. No springs.",
                massKg = 9f, massCenter = new Vector3(0f, 0.3f, 0f), massSize = new Vector3(0.25f, 0.4f, 0.15f),
                axle = new AxleStats
                {
                    type = SuspensionType.LeafLiveAxle, steering = true, driven = false, single = true, track = 0f,
                    mountY = 0.36f, travel = 0.05f, springRate = 42000f, bumpDamping = 2600f, reboundDamping = 3600f,
                    brakeTorque = 300f, antiRoll = 0f, wornDampingMin = 0.8f,
                },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.PlankSeat, name = "Plank seat", kind = PartKind.Seat, blurb = "Makeshift. A board to sit on. Hard on the back.",
                job = "Somewhere to sit and drive from. Just about.",
                massKg = 5f, massCenter = new Vector3(0f, 0.15f, 0f), massSize = new Vector3(0.5f, 0.35f, 0.4f),
                build = PartShapes.PlankSeat,
            });
            Add(new PartSpec
            {
                id = PartIds.PumpEngine, name = "Pump engine", blurb = "Makeshift. About 7 hp off a water pump. Light enough to lift on alone, slow.", kind = PartKind.Engine,
                job = "Makes a little power. One cylinder, pull start, light enough to carry.",
                massKg = 28f, massCenter = new Vector3(0f, 0.15f, 0f), massSize = new Vector3(0.4f, 0.4f, 0.4f),
                engine = new EngineStats
                {
                    // A one-cylinder pump or generator engine, about 7 hp, with a crude gearbox and a chain down to the axle.
                    torqueRpm = new[] { 1200f, 2000f, 2800f, 3400f, 3800f },
                    torqueNm = new[] { 14f, 17f, 18f, 16.5f, 14f },
                    idleRpm = 1200f, redlineRpm = 3700f, stallRpm = 1800f, stallTorqueRatio = 1.9f, engineBraking = 6f,
                    gearRatios = new[] { 3.2f, 1.9f, 1.2f },
                    reverseRatio = 3.4f, finalDrive = 8f, lowRangeRatio = 2.1f, wornPowerMin = 0.7f,
                },
                build = PartShapes.PumpEngine,
            });
            Add(new PartSpec
            {
                id = PartIds.TrailerDeck, name = "Plank deck", kind = PartKind.Plate,
                job = "Something to stand things on.",
                massKg = 40f, massCenter = new Vector3(0f, 0.62f, 0f), massSize = new Vector3(1.3f, 0.06f, 2.3f),
                build = PartShapes.TrailerDeck,
            });
        }
    }
}
