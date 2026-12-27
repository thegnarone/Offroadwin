using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Town
{
    /// <summary>
    /// The first job in town, a "creek pull": Ray took Doreen's old station wagon fishing and slid it nose first into
    /// the creek south of town. Get it out onto dry ground and Doreen pays $60; drag it round to the diner lot and she
    /// makes it $100. The goal is all it states. A come-along from the wagon's tow hook to the old post on the bank
    /// does it, so does a winch, and digging round it makes it come easier.
    ///
    /// The wagon is a loose part stuck in the creek bed (the same rules as buried scrap), made the same way on every PC,
    /// so co-op moves it like any other salvage. Each player's own PC pays them when they talk to Doreen.
    /// What's saved is just which steps are done (<see cref="Saved"/>); the wagon is saved where it lies like any part.
    /// </summary>
    public static class CreekPull
    {
        public const int WagonId = 975001;
        public const string WagonPart = "job.wagon";
        public const float Pay = 60f, Bonus = 40f, WagonKg = 750f;

        /// <summary>Where the wagon sits, nose down the north bank of the ford, between the shallow and middle lanes.</summary>
        public static readonly Vector2 StuckAt = new Vector2(713f, 185.4f);
        /// <summary>The old post at the top of the bank, in strap reach of the wagon's tow hook.</summary>
        public static readonly Vector2 PostAt = new Vector2(713.4f, 196.6f);
        /// <summary>Where Ray stands with his rod.</summary>
        public static readonly Vector3 RaySpot = new Vector3(705.6f, 0f, 189.8f);
        /// <summary>The diner's car park: the wagon left here earns the extra.</summary>
        public static readonly Rect DinerLot = Rect.MinMaxRect(706f, 483f, 752f, 497f);

        const int TakenBit = 1, PaidBit = 2, BonusBit = 4;
        /// <summary>Which steps are done, for the save file.</summary>
        public static int Saved { get; set; }
        public static bool Taken => (Saved & TakenBit) != 0;
        public static bool Paid => (Saved & PaidBit) != 0;
        public static bool BonusPaid => (Saved & BonusBit) != 0;
        public static void Reset() => Saved = 0;

        static LoosePart wagon;
        public static LoosePart Wagon
        {
            get
            {
                if (wagon != null && !wagon.Delivered) return wagon;
                wagon = LoosePart.All.Find(p => p != null && p.id == WagonId && !p.Delivered);
                return wagon;
            }
        }

        /// <summary>Out of the creek, free, on dry ground.</summary>
        public static bool Out
        {
            get
            {
                var w = Wagon;
                if (w == null || w.Stuck) return false;
                Vector3 c = w.Centre;
                // Dry: the ground under it is well above the water, and it isn't sitting in the water either.
                return ScrapPiles.HeightAt(c) > SandboxLayout.WaterSurface + 0.45f;
            }
        }

        public static bool AtDiner { get { var w = Wagon; return w != null && !w.Stuck && DinerLot.Contains(new Vector2(w.Centre.x, w.Centre.z)); } }

        // ------------------------------------------------------------------ the place

        /// <summary>The post on the bank, Ray's gear and a sign: built with the town, the same on every PC.</summary>
        public static void BuildScene(Transform town)
        {
            var g = new GameObject("Creek pull").transform;
            g.SetParent(town, false);
            float H(float x, float z) => SandboxLayout.Height(x, z);
            var wood = Surfaces.Worn("Creek post", new Color(0.36f, 0.3f, 0.23f), 0.1f, 0f, Surfaces.Bump.Bark, 0.4f);
            var chain = Surfaces.Worn("Creek chain", new Color(0.32f, 0.24f, 0.18f), 0.3f, 0.5f, Surfaces.Bump.Grime, 0.4f);
            // The post: a stout old snubbing post with a bit of chain round it. A winch anchor like the ones on the hill.
            var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = "Old snubbing post";
            post.transform.SetParent(g, false);
            post.transform.position = new Vector3(PostAt.x, H(PostAt.x, PostAt.y) + 0.65f, PostAt.y);
            post.transform.localScale = new Vector3(0.4f, 0.75f, 0.4f);
            post.GetComponent<MeshRenderer>().sharedMaterial = wood;
            post.AddComponent<WinchAnchor>().tiePoint = new Vector3(0f, 0.55f, 0f);
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(ring.GetComponent<Collider>());
            ring.name = "Chain";
            ring.transform.SetParent(post.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            ring.transform.localScale = new Vector3(1.12f, 0.06f, 1.12f);
            ring.GetComponent<MeshRenderer>().sharedMaterial = chain;

            // Ray's things on the bank: a cooler, a bucket, a folding stool he isn't using.
            float rx = RaySpot.x, rz = RaySpot.z;
            Prim(g, PrimitiveType.Cube, "Cooler", new Vector3(rx - 1.1f, H(rx - 1.1f, rz + 0.6f) + 0.22f, rz + 0.6f), new Vector3(0.6f, 0.42f, 0.38f), Surfaces.Worn("Cooler", new Color(0.2f, 0.45f, 0.7f), 0.3f), 8f, true);
            Prim(g, PrimitiveType.Cube, "Cooler lid", new Vector3(rx - 1.1f, H(rx - 1.1f, rz + 0.6f) + 0.45f, rz + 0.6f), new Vector3(0.62f, 0.06f, 0.4f), Surfaces.Worn("Cooler lid", new Color(0.9f, 0.9f, 0.88f), 0.3f), 8f, false);
            Prim(g, PrimitiveType.Cylinder, "Bait bucket", new Vector3(rx + 0.8f, H(rx + 0.8f, rz + 0.3f) + 0.18f, rz + 0.3f), new Vector3(0.3f, 0.18f, 0.3f), Surfaces.Worn("Bucket", new Color(0.85f, 0.75f, 0.2f), 0.3f), 0f, false);
            // A sign somebody put up after the last time.
            float sx = 719f, sz = 194.5f;
            Prim(g, PrimitiveType.Cube, "Sign post", new Vector3(sx, H(sx, sz) + 0.75f, sz), new Vector3(0.08f, 1.5f, 0.08f), wood, 0f, false);
            SandboxTown.Sign(g, "NO PARKING", new Vector3(sx, H(sx, sz) + 1.35f, sz - 0.05f), 1.4f, S180: true, ink: new Color(0.95f, 0.93f, 0.85f), board: new Color(0.6f, 0.12f, 0.1f));
            SandboxTown.Sign(g, "NO PARKING", new Vector3(sx, H(sx, sz) + 1.35f, sz + 0.05f), 1.4f, S180: false, ink: new Color(0.95f, 0.93f, 0.85f), board: new Color(0.6f, 0.12f, 0.1f));
        }

        static Transform Prim(Transform g, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material m, float yaw, bool collide)
        {
            var o = GameObject.CreatePrimitive(type);
            o.name = name;
            if (!collide) Object.Destroy(o.GetComponent<Collider>());
            o.transform.SetParent(g, false);
            o.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            o.transform.localScale = scale;
            o.GetComponent<MeshRenderer>().sharedMaterial = m;
            return o.transform;
        }

        /// <summary>The wagon, stuck in the creek. Made with the other salvage, once, the same on every PC.</summary>
        public static void EnsureWagon()
        {
            foreach (var p in LoosePart.All) if (p != null && p.id == WagonId) return;
            Vector3 ground = ScrapPiles.Ground(StuckAt);
            if (float.IsNaN(ground.y)) return;   // not a map with the creek
            var look = WagonLook.Make();
            // Nose down the bank into the water, lying along the slope, a little rolled, sunk into the gravel.
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, ScrapPiles.Normal(ground)) * Quaternion.Euler(0f, 180f, 4f);
            Vector3 at = ground - rot * Vector3.up * 0.18f;
            var lp = LoosePart.Spawn(WagonPart, 0.5f, look, at, rot, WagonId);
            lp.own = new PartSpec { id = WagonPart, name = "Doreen's wagon", kind = PartKind.Junk, massKg = WagonKg, made = new[] { (MatKind.Steel, 1f) } };
            lp.label = "Doreen's wagon";
            lp.owner = 0;
            lp.Body.mass = WagonKg;
            lp.Body.centerOfMass = new Vector3(0f, 0.55f, 0.2f);
            var b = lp.gameObject.AddComponent<BuriedScrap>();
            b.grip = 40000f; b.height = 1.5f; b.byHand = false; b.stuckIn = "the creek bed";
            b.freedSay = "Doreen's wagon came loose from the creek bed! Now get it up onto dry ground";
            lp.Stuck = true;
            lp.Body.isKinematic = true;
            // The tow hook under the back bumper: where straps and winch ropes go on.
            var hook = new GameObject("Anchor: tow hook");
            hook.transform.SetParent(lp.transform, false);
            var an = hook.AddComponent<WinchAnchor>();
            an.tiePoint = new Vector3(0f, 0.42f, -2.5f);
            an.loose = true;
            lp.SetTied();
        }

        // ------------------------------------------------------------------ talking

        static string Money(float d) => Wallet.Text(d);

        public static string TalkToDoreen()
        {
            if (!Paid && Out)
            {
                bool both = AtDiner;
                Saved |= TakenBit | PaidBit | (both ? BonusBit : 0);
                float pay = Pay + (both ? Bonus : 0f);
                Wallet.Add(pay);
                Debug.Log($"[Job] creek pull paid {pay:0}, wagon at the diner: {both}");
                Offroad.Audio.Sfx.At("pickup", TownFolk.Head(TownFolk.Find("Doreen")), 0.6f, 1.1f);
                if (both) return $"You brought it all the way here? Well I never. Here's {Money(pay)}, and a slice of pie on the house next time. Ray's paying for the pie.";
                return $"It's out? Bless you. Here's {Money(Pay)}. If you drag it round to the lot here I'll find another {Money(Bonus)}, I can't look at it down there.";
            }
            if (Paid && !BonusPaid && AtDiner)
            {
                Saved |= BonusBit;
                Wallet.Add(Bonus);
                Debug.Log($"[Job] creek pull bonus paid {Bonus:0}");
                return $"There it is, home where it belongs. {Money(Bonus)}, as promised. Smells like a river, but it's mine.";
            }
            if (Paid) return BonusPaid ? "Ray's banned from the creek. And from driving. And from the pie." : "Thank you again, honey. Ray's not allowed near water for a month.";
            if (!Taken)
            {
                Saved |= TakenBit;
                Debug.Log("[Job] creek pull taken");
                return $"You're the one who bought the old yard? Then you've got tools. Ray took my wagon fishing and slid it nose first into the creek south of town. Get it out onto dry ground and it's {Money(Pay)}. Bring it round to the diner and I'll make it {Money(Pay + Bonus)}.";
            }
            var w = Wagon;
            if (w != null && !w.Stuck) return "It's loose? Good. Now up the bank with it, onto dry ground, before Ray tries to help.";
            return "It's down at the creek, south of town, past the gravel pile. There's an old post on the bank you can tie off to. Ray's down there. Don't let him help.";
        }

        public static string TalkToRay()
        {
            if (Paid) return BonusPaid ? "She bought you pie? She's never bought ME pie." : "You got it out! Don't tell Doreen I was \"just checking the depth\".";
            if (Out) return "Look at that, dry as a bone. Mostly. Go tell Doreen before I do, she likes you better.";
            var w = Wagon;
            if (w != null && !w.Stuck) return "It moved! Keep going, up the bank. I'd help but I've got a bite. I haven't, but I might.";
            if (Taken) return "Hook a strap on the tow hook at the back and tie off to that post. Then crank. That's what I'd do if I hadn't hurt my wrist. Fishing.";
            return "Don't look at me. Don't look at the wagon either. Doreen at the diner's looking for whoever gets it out.";
        }

        /// <summary>What it says when you look at the wagon (once it's loose; stuck, the buried-scrap words show).</summary>
        public static string AimText(LoosePart lp)
        {
            if (Out) return Paid ? (BonusPaid ? "Doreen's again, and welcome to it" : $"Drag it to the diner lot for Doreen's extra {Money(Bonus)}") : "Out of the creek! Go and tell Doreen at the diner";
            return "Loose, but still in the creek: drag it up the bank onto dry ground (a come-along to the post, or a winch)";
        }

        /// <summary>The job board outside the town hall.</summary>
        public static string BoardText()
        {
            string job = Paid ? "WAGON IN THE CREEK: done, thank you! (D.)"
                       : Taken ? "WAGON IN THE CREEK: you're on it. South of town. Doreen pays on dry ground"
                       : $"WAGON IN THE CREEK, south of town. Doreen at the diner pays {Money(Pay)}, more if you bring it back";
            return "JOB BOARD\n" + job + "\nLOST: one left rear wheel, last seen going downhill. Reward: the rest of the truck\nFOR SALE: lots on the back lanes. Enquire within. Nobody is within";
        }

        // ------------------------------------------------------------------ where to go

        /// <summary>The card's words and where its marker goes, while the job is on; null when there's nothing to show.</summary>
        public static string CardText(out Vector3? where, out string mark)
        {
            where = null; mark = null;
            if (!Taken || Paid) return null;
            var w = Wagon;
            if (Out)
            {
                var d = TownFolk.Find("Doreen");
                where = d != null ? TownFolk.Head(d) : (Vector3?)null; mark = "Doreen";
                return $"Out of the creek! Tell Doreen at the diner for {Money(Pay)}. Drag the wagon round to her car park first and it's {Money(Pay + Bonus)}";
            }
            where = w != null ? w.Centre + Vector3.up * 1.2f : (Vector3?)null; mark = "Doreen's wagon";
            if (w != null && w.Stuck) return "Get Doreen's wagon out of the creek south of town and onto dry ground. It's stuck in the creek bed: a come-along from its tow hook to the old post on the bank, or a winch. Digging round it helps";
            return "It's loose. Now up the bank onto dry ground: keep cranking, or pull it with a winch";
        }
        }

    /// <summary>
    /// Doreen's wagon: a long, boxy old station wagon in faded green with wood panel sides, built from boxes like the
    /// rest of the scrap. Origin on the ground under its middle, nose to +z. Box colliders for the body and the cabin.
    /// </summary>
    public static class WagonLook
    {
        static Material paint, panel, chrome, glass, tyre, rust, lamp, red;
        static PhysicsMaterial rolls;

        public static GameObject Make()
        {
            paint ??= Surfaces.Worn("Wagon paint", new Color(0.36f, 0.45f, 0.33f), 0.45f, 0.3f, Surfaces.Bump.Grime, 0.5f);
            panel ??= Surfaces.Worn("Wagon wood panel", new Color(0.52f, 0.33f, 0.18f), 0.35f, 0f, Surfaces.Bump.Bark, 0.25f);
            chrome ??= Surfaces.Worn("Wagon chrome", new Color(0.7f, 0.7f, 0.68f), 0.7f, 0.9f, Surfaces.Bump.Grime, 0.3f);
            glass ??= Surfaces.Worn("Wagon glass", new Color(0.12f, 0.16f, 0.18f), 0.85f, 0.2f, Surfaces.Bump.Grime, 0.1f);
            tyre ??= Surfaces.Worn("Wagon tyre", new Color(0.07f, 0.07f, 0.07f), 0.15f, 0f, Surfaces.Bump.Grime, 0.5f);
            rust ??= Surfaces.Worn("Wagon rust", new Color(0.4f, 0.2f, 0.1f), 0.1f, 0.3f, Surfaces.Bump.Grime, 0.8f);
            lamp ??= Surfaces.Worn("Wagon lamp", new Color(0.95f, 0.92f, 0.8f), 0.8f, 0f, Surfaces.Bump.Grime, 0.1f);
            red ??= Surfaces.Worn("Wagon tail lamp", new Color(0.7f, 0.08f, 0.06f), 0.7f, 0f, Surfaces.Bump.Grime, 0.1f);
            var g = ItemMesh.Make("Doreen's wagon", m =>
            {
                const float W = 1.84f, L = 4.9f;
                // The lower body, with a rusty sill and wood panel down each side.
                m.Box(new Vector3(0f, 0.6f, 0f), new Vector3(W, 0.56f, L), paint);
                m.Box(new Vector3(0f, 0.3f, 0f), new Vector3(W - 0.06f, 0.08f, L - 0.9f), rust);
                for (int s = -1; s <= 1; s += 2)
                {
                    m.Box(new Vector3(s * (W * 0.5f + 0.005f), 0.62f, -0.35f), new Vector3(0.02f, 0.34f, 3.3f), panel);
                    m.Box(new Vector3(s * (W * 0.5f + 0.012f), 0.81f, -0.35f), new Vector3(0.02f, 0.03f, 3.32f), chrome);
                }
                // The cabin and its long roof, all the way back.
                float cz = -0.45f, cl = 3.1f;
                m.Box(new Vector3(0f, 1.15f, cz), new Vector3(W - 0.12f, 0.5f, cl), glass);
                m.Box(new Vector3(0f, 1.42f, cz - 0.05f), new Vector3(W - 0.1f, 0.06f, cl + 0.05f), paint);
                for (int i = 0; i < 4; i++)   // pillars between the windows
                {
                    float z = cz - cl * 0.5f + 0.06f + i * (cl - 0.12f) / 3f;
                    m.Box(new Vector3(0f, 1.15f, z), new Vector3(W - 0.1f, 0.5f, 0.1f), paint);
                }
                m.Box(new Vector3(0f, 1.47f, cz - 0.3f), new Vector3(1.1f, 0.04f, 2f), chrome);   // roof rack rails
                // Bumpers, grille, lamps.
                m.Box(new Vector3(0f, 0.38f, L * 0.5f + 0.06f), new Vector3(W + 0.04f, 0.14f, 0.14f), chrome);
                m.Box(new Vector3(0f, 0.38f, -L * 0.5f - 0.06f), new Vector3(W + 0.04f, 0.14f, 0.14f), chrome);
                m.Box(new Vector3(0f, 0.66f, L * 0.5f + 0.01f), new Vector3(1.1f, 0.26f, 0.03f), chrome);
                for (int s = -1; s <= 1; s += 2)
                {
                    m.Cyl(new Vector3(s * 0.7f, 0.68f, L * 0.5f + 0.01f), 0.2f, 0.04f, lamp, new Vector3(90f, 0f, 0f));
                    m.Box(new Vector3(s * 0.75f, 0.7f, -L * 0.5f - 0.005f), new Vector3(0.2f, 0.12f, 0.03f), red);
                }
                // The tow hook under the back bumper.
                m.Box(new Vector3(0f, 0.36f, -L * 0.5f - 0.17f), new Vector3(0.12f, 0.08f, 0.22f), rust);
                // Wheels, a bit sunk under the wheel arches.
                for (int s = -1; s <= 1; s += 2)
                    for (int e = -1; e <= 1; e += 2)
                    {
                        m.Tyre(new Vector3(s * 0.8f, 0.34f, e * 1.5f), 0.34f, 0.22f, 0.12f, 0, 0f, tyre);
                        m.Cyl(new Vector3(s * 0.89f, 0.34f, e * 1.5f), 0.26f, 0.02f, chrome, new Vector3(0f, 0f, 90f));
                    }
            });
            var body = g.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 0.58f, 0f); body.size = new Vector3(1.84f, 0.62f, 5.0f);
            var cab = g.AddComponent<BoxCollider>();
            cab.center = new Vector3(0f, 1.14f, -0.47f); cab.size = new Vector3(1.72f, 0.58f, 3.15f);
            var wheels = g.AddComponent<BoxCollider>();
            wheels.center = new Vector3(0f, 0.3f, 0f); wheels.size = new Vector3(1.8f, 0.6f, 3.7f);
            // On its wheels it rolls: once it's free it drags easily, like a car with the brake off, not a box in the mud.
            rolls ??= new PhysicsMaterial("Rolls on its wheels") { dynamicFriction = 0.12f, staticFriction = 0.2f, frictionCombine = PhysicsMaterialCombine.Minimum, bounciness = 0f };
            body.sharedMaterial = cab.sharedMaterial = wheels.sharedMaterial = rolls;
            return g;
        }
    }
}
