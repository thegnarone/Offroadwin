using System;
using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    public enum PartKind { Frame, Axle, Wheel, Engine, Driveshaft, Seat, Plate, Winch, Hook, Skin }

    public static class PartIds
    {
        public const string MicroFrame = "frame.micro_ladder";
        public const string MicroFrontAxle = "axle.micro_front_struts";
        public const string MicroRearAxle = "axle.micro_rear_leaf";
        public const string MicroWheel = "wheel.steel_12";
        public const string MicroEngine = "engine.gas_660";
        public const string Driveshaft = "driveshaft";
        public const string MicroCab = "skin.micro_cab";
        public const string BenchSeat = "seat.bench";
        public const string MicroBed = "plate.micro_bed";
        public const string SmallWinch = "winch.small";
        public const string TowHook = "hook.tow";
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
        public float track = 1.3f;
        /// <summary>Wheel centre height (m above the ground) with the suspension fully compressed.</summary>
        public float mountY;
        public float travel, springRate, bumpDamping, reboundDamping;
        public float brakeTorque;
        public bool handbrake;
        public float antiRoll;
        /// <summary>Worn dampers: damping x (min + (1 - min) x condition). Bouncy, so you can see it.</summary>
        public float wornDampingMin = 0.45f;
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
        public Action<PartBuild> build;
    }

    /// <summary>Every part the game knows, by id.</summary>
    public static class PartCatalog
    {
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
                job = "The skeleton everything else bolts to.",
                massKg = 90f, massCenter = new Vector3(0f, MicroDims.FrameY, -0.25f), massSize = new Vector3(0.9f, 0.12f, 3.0f),
                build = PartShapes.MicroFrame,
            });
            Add(new PartSpec
            {
                id = PartIds.MicroFrontAxle, name = "Front struts and steering", kind = PartKind.Axle,
                job = "Holds the front wheels on struts, steers them, and drives them in 4x4.",
                massKg = 48f, massCenter = new Vector3(0f, 0.3f, 0f), massSize = new Vector3(1.2f, 0.3f, 0.3f),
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
                massKg = 62f, massCenter = new Vector3(0f, 0.28f, 0f), massSize = new Vector3(1.2f, 0.25f, 0.3f),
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
                id = PartIds.MicroWheel, name = "Steel wheel, 145R12 highway tyre", kind = PartKind.Wheel,
                job = "Rolls on the ground. The tyre decides grip and how deep it sinks.",
                massKg = 11f, massCenter = new Vector3(0f, 0.28f, 0f), massSize = new Vector3(0.15f, 0.55f, 0.55f),
                wheel = new WheelStats { tyreSize = TyreCatalog.MicroStockSize, tyreTread = 1, pressureKPa = 280f, spinInertia = 0.6f },
                build = PartShapes.Nothing,
            });
            Add(new PartSpec
            {
                id = PartIds.MicroEngine, name = "660 cc three-cylinder and 5-speed", kind = PartKind.Engine,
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
        }
    }
}
