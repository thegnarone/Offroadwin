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
        /// <summary>
        /// This piece's own number on this build, for as long as it's on it: what other pieces, joints and messages
        /// call it by. Never reused while the build lives (0 = not numbered yet: the blueprint does it, see Stamp).
        /// </summary>
        public int id;
        public string part;
        public Vector3 position;
        /// <summary>How it's turned from its usual way round (degrees about x, y, z). Beams ignore it: their ends say it.</summary>
        public Vector3 turn;
        /// <summary>0 = scrap, 1 = like new. Below 0 means "roll it when the vehicle is built" (salvage).</summary>
        public float condition = -1f;
        /// <summary>A drawn tube: its far end (position is the near end). Unused by other parts.</summary>
        public Vector3 end;
        /// <summary>A drawn tube: its outside diameter in metres (0 = the standard 42 mm).</summary>
        public float size;
        /// <summary>A drawn beam: what it's made of, "steel" or "timber" (blank in old saves: the size said).</summary>
        public string material;
        /// <summary>Welded on for good, rather than bolted or tacked.</summary>
        public bool welded;
        /// <summary>A bolt-on part: the piece it was bolted onto (its id; 0 = worked out from where it sits, as in old saves).</summary>
        public int on;
        public float Diameter => size > 0f ? size : TubeSizes.Standard;
        /// <summary>A drawn tube: its weight, from length, size and what it's made of.</summary>
        public float TubeKg => Length * TubeSizes.KgPerMetre(Diameter, IsWood);
        /// <summary>A drawn length of timber, not steel.</summary>
        public bool IsWood => IsTube && (string.IsNullOrEmpty(material) ? TubeSizes.IsWood(Diameter) : material == TubeSizes.Timber);
        /// <summary>A drawn beam: the stock it comes from and goes back to.</summary>
        public Offroad.Garage.MatKind Mat => IsWood ? Offroad.Garage.MatKind.Timber : Offroad.Garage.MatKind.Steel;
        public bool IsTube => part == PartIds.Tube;
        public float Length => (end - position).magnitude;

        public PartPlacement() { }
        public PartPlacement(string part, Vector3 position, float condition = -1f)
        {
            this.part = part;
            this.position = position;
            this.condition = condition;
        }
    }

    /// <summary>
    /// How two pieces of a build are held together. Bolt: bolted or clamped (parts always, and timber, which can't be
    /// welded). Tack: steel spot-welded just enough to hold while you try things, weak in a hard knock. Weld: welded all
    /// round, strong, and cutting it out wastes metal. Broken: it let go (a knock was too much): fix it to make it hold again.
    /// </summary>
    public enum JointKind { Bolt, Tack, Weld, Broken }

    /// <summary>Where two pieces meet (by their numbers), and how they're held.</summary>
    [Serializable]
    public class BuildJoint
    {
        public int a, b;
        public Vector3 at;
        public JointKind kind;
        /// <summary>What it was before it broke (a broken bolt takes a new bolt; a broken tack or weld, the welder).</summary>
        public JointKind was;
        public bool Holds => kind != JointKind.Broken;
        public bool Has(int id) => a == id || b == id;
        public int Other(int id) => a == id ? b : a;
    }

    /// <summary>
    /// A vehicle as a list of parts. Small and plain on purpose: it saves to a few hundred bytes of JSON,
    /// so it can be stored, shared with friends and sent to the other players when a machine spawns.
    /// The same blueprint and seed build the same vehicle on every PC.
    /// </summary>
    [Serializable]
    public class Blueprint
    {
        /// <summary>
        /// How blueprints are written now. 0: saves from before there was a number (no part ids, material by size).
        /// 2: every part numbered, beams say what they're made of. 3: drawn builds list their joints. Old ones are
        /// brought up to date as they load.
        /// </summary>
        public const int Current = 3;
        public int version;
        /// <summary>The number the next new part gets.</summary>
        public int nextId = 1;
        public string name = "Vehicle";
        public string displayName = "Vehicle";
        public Color paint = Color.white;
        /// <summary>Old trucks roll their parts' wear between these, when a placement doesn't fix it.</summary>
        public float wornMin = 0.45f, wornMax = 0.85f;
        public List<PartPlacement> parts = new List<PartPlacement>();
        /// <summary>Where the pieces of a drawn build meet, and how each is held (see Offroad.Building.Joinery). Empty for factory trucks.</summary>
        public List<BuildJoint> joints = new List<BuildJoint>();

        public Blueprint Add(string part, Vector3 position, float condition = -1f)
        {
            parts.Add(new PartPlacement(part, position, condition));
            return this;
        }

        /// <summary>
        /// Bring it up to date: number any part that has no number yet (or shares one, as a copied-in part can), and
        /// write down what each beam is made of. Done in list order, so every PC numbers the same blueprint the same.
        /// </summary>
        public Blueprint Stamp()
        {
            parts ??= new List<PartPlacement>();
            joints ??= new List<BuildJoint>();
            int top = 0;
            foreach (var p in parts) if (p != null && p.id > top) top = p.id;
            if (nextId <= top) nextId = top + 1;
            var seen = new HashSet<int>();
            foreach (var p in parts)
            {
                if (p == null) continue;
                if (p.id <= 0 || !seen.Add(p.id)) { p.id = nextId++; seen.Add(p.id); }
                if (p.IsTube && string.IsNullOrEmpty(p.material)) p.material = TubeSizes.IsWood(p.Diameter) ? TubeSizes.Timber : TubeSizes.Steel;
            }
            if (version < 3 && joints.Count == 0) Offroad.Building.Joinery.Rejoin(this);   // saved before joints were kept: work them out
            version = Current;
            return this;
        }

        /// <summary>The piece with this number, or null.</summary>
        public PartPlacement ById(int id) => id > 0 ? parts.Find(p => p.id == id) : null;

        public string ToJson() => JsonUtility.ToJson(Stamp());
        public static Blueprint FromJson(string json) => JsonUtility.FromJson<Blueprint>(json)?.Stamp();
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
            b.Add(PartIds.SpringsStock, new Vector3(0f, 0f, axleZ));
            b.Add(PartIds.SpringsStock, new Vector3(0f, 0f, -axleZ));
            return b;
        }

        /// <summary>
        /// The garage dolly stand: a frame on castors that a new build starts from. Swap its frame, axles and
        /// wheels for real ones and bolt on the rest. Parked inside the garage.
        /// </summary>
        public static Blueprint Stand(string name = "Stand 1", string displayName = "Build stand")
        {
            var b = new Blueprint { name = name, displayName = displayName, paint = new Color(0.78f, 0.16f, 0.1f), wornMin = 1f, wornMax = 1f };
            const float axleZ = MicroDims.Wheelbase * 0.5f, x = MicroDims.Track * 0.5f;
            b.Add(PartIds.DollyStand, Vector3.zero, 1f);
            b.Add(PartIds.DollyAxle, new Vector3(0f, 0f, axleZ), 1f);
            b.Add(PartIds.DollyAxle, new Vector3(0f, 0f, -axleZ), 1f);
            foreach (float z in new[] { axleZ, -axleZ })
                foreach (float s in new[] { -x, x })
                    b.Add(PartIds.DollyWheel, new Vector3(s, 0f, z), 1f);
            return b;
        }

        /// <summary>
        /// A small tandem-axle trailer: frame, two free-rolling axles, a plank deck and room for tools.
        /// No engine and no seat: it goes where a truck tows it, and does its job when parked.
        /// </summary>
        public static Blueprint Trailer(string name = "Trailer 1", string displayName = "Trailer", Color? paint = null)
        {
            var b = new Blueprint { name = name, displayName = displayName, paint = paint ?? new Color(0.3f, 0.3f, 0.3f), wornMin = 0.5f, wornMax = 0.8f };
            float z = TrailerDims.AxleZ, x = MicroDims.Track * 0.5f;
            b.Add(PartIds.TrailerFrame, Vector3.zero);
            b.Add(PartIds.TrailerAxle, new Vector3(0f, 0f, z));
            b.Add(PartIds.TrailerAxle, new Vector3(0f, 0f, -z));
            b.Add(PartIds.MicroWheel, new Vector3(-x, 0f, z));
            b.Add(PartIds.MicroWheel, new Vector3(x, 0f, z));
            b.Add(PartIds.MicroWheel, new Vector3(-x, 0f, -z));
            b.Add(PartIds.MicroWheel, new Vector3(x, 0f, -z));
            b.Add(PartIds.SpringsStock, new Vector3(0f, 0f, z));
            b.Add(PartIds.SpringsStock, new Vector3(0f, 0f, -z));
            b.Add(PartIds.TrailerDeck, Vector3.zero);
            return b;
        }
    }

    public static class TrailerDims
    {
        public const float AxleZ = 0.42f;
        public const float DeckTop = 0.63f;
    }

    /// <summary>
    /// A place in the garage where a part can go: what kind of part fits, where it bolts on, and where its
    /// glowing marker shows. A slot with several spots (a set of wheels) fills them all at once.
    /// </summary>
    public class BuildSlot
    {
        public string name;
        public PartKind kind;
        public Vector3[] spots;
        /// <summary>Can't be emptied, only swapped (a truck needs its wheels to stand on).</summary>
        public bool swapOnly;
        public Vector3 marker;

        public bool Holds(PartPlacement p)
        {
            var spec = PartCatalog.Get(p.part);
            if (spec == null || spec.kind != kind) return false;
            foreach (var s in spots) if ((s - p.position).sqrMagnitude < 0.01f) return true;
            return false;
        }
    }

    /// <summary>The slots each kind of frame offers in the garage (first, fixed-slot version of build mode).</summary>
    public static class BuildSlots
    {
        /// <summary>A build on the garage dolly stand, or what it became (a buggy frame).</summary>
        public static bool IsScratchBuild(Blueprint bp) => bp.parts.Exists(p => p.part == PartIds.DollyStand || p.part == PartIds.BuggyFrame);

        public static List<BuildSlot> For(Blueprint bp)
        {
            var list = new List<BuildSlot>();
            bool trailer = bp.parts.Exists(p => p.part == PartIds.TrailerFrame);
            float x = MicroDims.Track * 0.5f;
            float az = trailer ? TrailerDims.AxleZ : MicroDims.Wheelbase * 0.5f;
            list.Add(new BuildSlot
            {
                name = "Wheels (set of 4)", kind = PartKind.Wheel, swapOnly = true,
                spots = new[] { new Vector3(-x, 0f, az), new Vector3(x, 0f, az), new Vector3(-x, 0f, -az), new Vector3(x, 0f, -az) },
                marker = new Vector3(-x - 0.15f, 0.4f, az),
            });
            list.Add(new BuildSlot { name = "Front springs", kind = PartKind.Springs, spots = new[] { new Vector3(0f, 0f, az) }, marker = new Vector3(x - 0.1f, 0.62f, az) });
            list.Add(new BuildSlot { name = "Rear springs", kind = PartKind.Springs, spots = new[] { new Vector3(0f, 0f, -az) }, marker = new Vector3(x - 0.1f, 0.62f, -az) });
            if (trailer)
            {
                list.Add(new BuildSlot { name = "Deck, front", kind = PartKind.Tool, spots = new[] { new Vector3(0f, TrailerDims.DeckTop, 0.55f) }, marker = new Vector3(0f, TrailerDims.DeckTop + 0.2f, 0.55f) });
                list.Add(new BuildSlot { name = "Deck, rear", kind = PartKind.Tool, spots = new[] { new Vector3(0f, TrailerDims.DeckTop, -0.75f) }, marker = new Vector3(0f, TrailerDims.DeckTop + 0.2f, -0.75f) });
            }
            else if (IsScratchBuild(bp))
            {
                // A build from scratch on the dolly stand: everything comes off and goes on.
                list.Insert(0, new BuildSlot { name = "Frame", kind = PartKind.Frame, swapOnly = true, spots = new[] { Vector3.zero }, marker = new Vector3(-0.55f, 0.6f, 0.2f) });
                list.Add(new BuildSlot { name = "Front axle", kind = PartKind.Axle, swapOnly = true, spots = new[] { new Vector3(0f, 0f, az) }, marker = new Vector3(0f, 0.3f, az + 0.25f) });
                list.Add(new BuildSlot { name = "Rear axle", kind = PartKind.Axle, swapOnly = true, spots = new[] { new Vector3(0f, 0f, -az) }, marker = new Vector3(0f, 0.3f, -az - 0.25f) });
                list.Add(new BuildSlot { name = "Engine", kind = PartKind.Engine, spots = new[] { BuggyDims.Engine }, marker = BuggyDims.Engine + new Vector3(0.45f, 0.05f, 0f) });
                list.Add(new BuildSlot { name = "Driveshafts", kind = PartKind.Driveshaft, spots = new[] { Vector3.zero }, marker = new Vector3(0.2f, 0.32f, 0.1f) });
                list.Add(new BuildSlot { name = "Seat", kind = PartKind.Seat, spots = new[] { BuggyDims.Seat }, marker = BuggyDims.Seat + new Vector3(0f, 0.5f, 0f) });
            }
            else
            {
                list.Add(new BuildSlot { name = "Engine", kind = PartKind.Engine, spots = new[] { new Vector3(0f, 0.38f, 0.3f) }, marker = new Vector3(0.45f, 0.4f, 0.3f) });
                list.Add(new BuildSlot { name = "Bed", kind = PartKind.Tool, spots = new[] { new Vector3(0f, MicroDims.BedY + 0.03f, -1.0f) }, marker = new Vector3(0f, MicroDims.BedY + 0.25f, -1.0f) });
            }
            return list;
        }
    }


    /// <summary>Where things sit on the tube buggy (and the dolly stand it is built on).</summary>
    public static class BuggyDims
    {
        public static readonly Vector3 Engine = new Vector3(0f, 0.62f, -0.95f);
        public static readonly Vector3 Seat = new Vector3(0f, 0.45f, 0.1f);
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

namespace Offroad.Vehicle.Parts
{
    /// <summary>
    /// What you can draw with. Steel tube: light for braces, standard for most of it, heavy for rails. Sawn timber: square,
    /// cheap and easy to come by, but it creaks, cracks and snaps where steel only bends. The size alone says which it is.
    /// </summary>
    public static class TubeSizes
    {
        public const float Standard = 0.042f;
        public static readonly float[] All = { 0.032f, 0.042f, 0.06f, 0.08f, 0.12f };
        public static readonly string[] Names = { "Light 32 mm", "Standard 42 mm", "Heavy 60 mm", "Timber 80 mm", "Beam 120 mm" };
        public static readonly string[] Jobs = { "braces, light", "most of a frame", "strong rails, heavy", "cheap, snaps easily", "stout, still wood" };
        public const string Steel = "steel", Timber = "timber";
        public static bool IsWood(float d) => d > 0.07f;
        public static Offroad.Garage.MatKind MatOf(float d) => IsWood(d) ? Offroad.Garage.MatKind.Timber : Offroad.Garage.MatKind.Steel;
        /// <summary>Weight by the metre, which is also what it costs. Timber is a square, at 480 kg a cubic metre.</summary>
        public static float KgPerMetre(float d) => KgPerMetre(d, IsWood(d));
        public static float KgPerMetre(float d, bool wood) => wood ? d * d * 480f : PartCatalog.TubeKgPerMetre * d / Standard;
        /// <summary>Newtons in the middle that snap a sound timber of this size and length (bending strength about 60 MPa: good timber, and for a knock that is over quickly).</summary>
        public static float SnapsAt(float d, float length) => 4f * 60e6f * d * d * d / 6f / Mathf.Max(length, 0.3f);
        public static int IndexOf(float d) { int best = 1; for (int i = 0; i < All.Length; i++) if (Mathf.Abs(All[i] - d) < Mathf.Abs(All[best] - d)) best = i; return best; }
    }
}
