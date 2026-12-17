using System;
using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    /// <summary>
    /// One part bolted onto a vehicle: which part, where its bolt point sits (metres, in the vehicle's
    /// own space: x right, y up from the ground, z forward, 0 = middle of the wheelbase), and how worn it is.
    /// </summary>
    [Serializable]
    public class PartPlacement
    {
        public string part;
        public Vector3 position;
        /// <summary>0 = scrap, 1 = like new. Below 0 means "roll it when the vehicle is built" (salvage).</summary>
        public float condition = -1f;

        public PartPlacement() { }
        public PartPlacement(string part, Vector3 position, float condition = -1f)
        {
            this.part = part;
            this.position = position;
            this.condition = condition;
        }
    }

    /// <summary>
    /// A vehicle as a list of parts. Small and plain on purpose: it saves to a few hundred bytes of JSON,
    /// so it can be stored, shared with friends and sent to the other players when a machine spawns.
    /// The same blueprint and seed build the same vehicle on every PC.
    /// </summary>
    [Serializable]
    public class Blueprint
    {
        public string name = "Vehicle";
        public string displayName = "Vehicle";
        public Color paint = Color.white;
        /// <summary>Old trucks roll their parts' wear between these, when a placement doesn't fix it.</summary>
        public float wornMin = 0.45f, wornMax = 0.85f;
        public List<PartPlacement> parts = new List<PartPlacement>();

        public Blueprint Add(string part, Vector3 position, float condition = -1f)
        {
            parts.Add(new PartPlacement(part, position, condition));
            return this;
        }

        public string ToJson() => JsonUtility.ToJson(this);
        public static Blueprint FromJson(string json) => JsonUtility.FromJson<Blueprint>(json);
        public Blueprint Copy() => FromJson(ToJson());
    }

    /// <summary>The vehicles the game knows how to build from scratch.</summary>
    public static class Blueprints
    {
        /// <summary>
        /// The starter: an old, bare-bones Japanese-style micro truck (cab over the front wheels, engine
        /// under the seat, flat bed with drop sides, part-time 4x4). Fictional, with numbers typical of the class.
        /// </summary>
        public static Blueprint MicroTruck(string name = "Micro 1", string displayName = "Micro truck", Color? paint = null)
        {
            var b = new Blueprint { name = name, displayName = displayName, paint = paint ?? new Color(0.86f, 0.85f, 0.8f) };
            const float axleZ = MicroDims.Wheelbase * 0.5f;
            b.Add(PartIds.MicroFrame, Vector3.zero);
            b.Add(PartIds.MicroFrontAxle, new Vector3(0f, 0f, axleZ));
            b.Add(PartIds.MicroRearAxle, new Vector3(0f, 0f, -axleZ));
            b.Add(PartIds.MicroWheel, new Vector3(-MicroDims.Track * 0.5f, 0f, axleZ));
            b.Add(PartIds.MicroWheel, new Vector3(MicroDims.Track * 0.5f, 0f, axleZ));
            b.Add(PartIds.MicroWheel, new Vector3(-MicroDims.Track * 0.5f, 0f, -axleZ));
            b.Add(PartIds.MicroWheel, new Vector3(MicroDims.Track * 0.5f, 0f, -axleZ));
            b.Add(PartIds.MicroEngine, new Vector3(0f, 0.38f, 0.3f));
            b.Add(PartIds.Driveshaft, Vector3.zero);
            b.Add(PartIds.MicroCab, Vector3.zero);
            b.Add(PartIds.BenchSeat, new Vector3(0f, 0.78f, 0.88f));
            b.Add(PartIds.MicroBed, new Vector3(0f, 0f, -0.82f));
            b.Add(PartIds.SmallWinch, new Vector3(0f, 0.45f, 1.66f));
            b.Add(PartIds.TowHook, new Vector3(0f, 0.42f, -1.87f));
            return b;
        }
    }

    /// <summary>Sizes of the micro truck, shared by its parts so they line up.</summary>
    public static class MicroDims
    {
        public const float Wheelbase = 1.9f;
        public const float Track = 1.3f;
        public const float Width = 1.4f;
        public const float FrontZ = 1.6f, RearZ = -1.84f;
        public const float FrameY = 0.46f;
        public const float FloorY = 0.56f;
        public const float BedY = 0.66f;
    }
}
