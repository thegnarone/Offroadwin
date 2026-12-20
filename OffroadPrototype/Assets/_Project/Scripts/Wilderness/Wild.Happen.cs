using Offroad.Garage;
using Offroad.Salvage;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Wilderness
{
    // Making things happen: falling, coming out, being cut up. The same on every PC from the same WildEvent.
    public partial class Wild
    {
        public static int Id(WildThing t, int k) => IdBase + t.number * IdsEach + k;
        public const int MainId = 0, StumpId = 1, PiecesId = 2, BrushId = 12, SurpriseId = 20;

        static uint Roll(WildThing t, int k) => ScrapPiles.Hash((uint)(t.number * 7349 + k * 131 + 17));
        static float Roll01(WildThing t, int k) => (Roll(t, k) & 0xffff) / 65535f;

        /// <summary>Do this here, and tell the others.</summary>
        public LoosePart Do(WildEvent e)
        {
            e.Owner = (sbyte)SalvageHands.LocalPlayer();
            if (e.Rot.x == 0f && e.Rot.y == 0f && e.Rot.z == 0f && e.Rot.w == 0f) e.Rot = Quaternion.identity;
            var t = Get(e.Number);
            if (t == null || !Possible(t, (Act)e.What)) return null;
            var lp = Apply(e);
            Happened?.Invoke(e);
            return lp;
        }

        static bool Possible(WildThing t, Act what)
        {
            switch (what)
            {
                case Act.Fell: return t.kind == WildKind.Tree && !t.felled && !t.gone;
                case Act.Uproot: return !t.gone && t.kind != WildKind.Brush;
                case Act.Cut: return !t.cut && t.kind != WildKind.Brush && (t.kind != WildKind.Tree || t.felled || t.whole);
                case Act.Snap: return t.kind == WildKind.Log && !t.gone;
                default: return false;
            }
        }

        /// <summary>Make it happen on this PC. Returns the main loose thing it made.</summary>
        public LoosePart Apply(WildEvent e)
        {
            var t = Get(e.Number);
            if (t == null || !Possible(t, (Act)e.What)) return null;
            History.Add(e);
            switch ((Act)e.What)
            {
                case Act.Fell: return Fell(t, e);
                case Act.Uproot: return Uproot(t, e);
                case Act.Cut: return CutUp(t, e);
                default: Snap(t, e); return null;
            }
        }

        // ------------------------------------------------------------ what happens

        /// <summary>The very tree you were looking at tips off its stump: same trunk, same branches, hinged on the cut until it's well over.</summary>
        LoosePart Fell(WildThing t, WildEvent e)
        {
            Retire(t);
            t.felled = true;
            t.work = 0f;
            if (t.anchor != null) { t.anchor.tiePoint = TieLocal(t); t.anchor.name = "Anchor: stump"; }
            float k = t.K;
            Vector3 dir = Vector3.ProjectOnPlane(e.V, Vector3.up).normalized, axis = Vector3.Cross(Vector3.up, dir);
            t.stump = StumpLook(k, Quaternion.Inverse(t.rot) * dir);
            t.stump.transform.SetParent(transform, false);
            t.stump.transform.SetPositionAndRotation(new Vector3(t.pos.x, t.ground, t.pos.z), t.rot);
            ItemMesh.HideFarAway(t.stump, 0.006f);
            foreach (var c in t.stump.GetComponentsInChildren<Collider>()) byCollider[c] = t;

            Vector3 cut = new Vector3(t.pos.x, t.ground + 0.46f * k, t.pos.z);
            var lp = Loose(t, WildPart.Piece.Trunk, TreeLook(t), $"Felled {t.view.name.ToLowerInvariant()}", TrunkKg(t), MatKind.Logs, cut, Quaternion.AngleAxis(3f, axis) * t.rot, MainId, e.Owner);
            foreach (var a in lp.GetComponentsInChildren<Collider>()) foreach (var b in t.stump.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(a, b);
            if (!lp.Remote)
            {
                var wp = lp.GetComponent<WildPart>();
                wp.HingeOn(cut + dir * 0.2f * k, axis);
                lp.Body.angularDamping = 0.12f;
                lp.Body.angularVelocity = axis * 0.22f + e.W;
            }
            Offroad.Audio.Sfx.At("creak", t.pos, 1f, 0.75f, 10f);
            return lp;
        }

        LoosePart Uproot(WildThing t, WildEvent e)
        {
            bool stump = t.felled;
            if (stump) foreach (var c in t.stump.GetComponentsInChildren<Collider>()) byCollider.Remove(c); else Retire(t);
            t.gone = true;
            t.work = 0f;
            float k = t.K;
            LoosePart lp;
            if (stump)
            {
                Destroy(t.stump);
                lp = Loose(t, WildPart.Piece.Stump, StumpLook(k, Vector3.zero), "Stump", StumpKg(t), MatKind.Logs, new Vector3(t.pos.x, t.ground + 0.55f * k, t.pos.z), t.rot, StumpId, e.Owner);
            }
            else if (t.kind == WildKind.Tree)
            {
                t.whole = true;
                var look = TreeLook(t);
                var roots = StumpLook(k, Vector3.zero);
                roots.transform.SetParent(look.transform, false);
                lp = Loose(t, WildPart.Piece.Trunk, look, $"Uprooted {t.view.name.ToLowerInvariant()}", TrunkKg(t) + StumpKg(t), MatKind.Logs, new Vector3(t.pos.x, t.ground + 0.5f * k, t.pos.z), t.rot, MainId, e.Owner);
                lp.Body.angularDamping = 0.12f;
            }
            else if (t.kind == WildKind.Log)
                lp = Loose(t, WildPart.Piece.Trunk, LogLook(t), t.dead ? "Rotten log" : "Fallen log", MassOf(t), MatKind.Logs, t.pos + Vector3.up * 0.2f, t.rot, MainId, e.Owner);
            else
                lp = Loose(t, t.size < 0.45f ? WildPart.Piece.Stone : WildPart.Piece.Boulder, RockLook(t), t.Name, RockKg(t.size), MatKind.Rock, t.pos + Vector3.up * t.size * 0.3f, t.rot, MainId, e.Owner);
            if (!lp.Remote) { lp.Body.linearVelocity = e.V; lp.Body.angularVelocity = e.W; }
            // The ropes that were on it are on the loose thing now, with enough slack that it isn't flung twice.
            for (int i = 0; i < Winch.All.Count; i++)
            {
                var w = Winch.All[i];
                if (!w.Hooked || t.anchor == null || w.TargetAnchor != t.anchor) continue;
                var tie = lp.GetComponentInChildren<WinchAnchor>();
                if (tie != null) w.HookTo(null, tie, tie.tiePoint, Vector3.Distance(w.HookWorld, tie.TiePointWorld) + 0.2f); else w.Release();
            }
            if (t.anchor != null) Destroy(t.anchor.gameObject);
            Offroad.Audio.Sfx.At(t.kind == WildKind.Rock ? "thud" : "crack", t.pos, 1f, 0.75f, 8f);
            Chips.Burst(t.pos + Vector3.up * 0.2f, Chips.Dirt, 26, 4f);
            // Now and then there's something down there among the roots.
            if (t.size > 0.9f && t.kind != WildKind.Log && Roll(t, 5) % 9 == 0)
            {
                string find = new[] { Junk.MilkCan, Junk.Sign, Junk.Tyre, Junk.Washer, Junk.JerryCan }[Roll(t, 6) % 5];
                var f = LoosePart.Spawn(find, 0.5f, PartLooks.Make(find, 0.5f, t.number), t.pos + Vector3.up * (0.6f + 0.4f * k), Quaternion.Euler(0f, Roll01(t, 7) * 360f, 20f), Id(t, SurpriseId));
                Give(f, e.Owner);
                if (!f.Remote)
                {
                    f.Body.linearVelocity = new Vector3(Roll01(t, 8) - 0.5f, 3.2f, Roll01(t, 9) - 0.5f);
                    Notice.Show($"...there was a {f.Spec.name.ToLowerInvariant()} down there.");
                }
            }
            return lp;
        }

        LoosePart CutUp(WildThing t, WildEvent e)
        {
            // From where the loose thing lies, or from where it stands if it never came out.
            t.cut = true;
            Vector3 pos = e.Pos; Quaternion rot = e.Rot;
            if (t.gone || t.kind == WildKind.Tree) { var src = LoosePart.All.Find(p => p.id == Id(t, MainId)); if (src != null) src.Vanish(); }
            else { Retire(t); t.gone = true; if (t.anchor != null) Destroy(t.anchor.gameObject); }
            LoosePart first = null;
            if (t.kind == WildKind.Rock)
            {
                int n = Mathf.Clamp(Mathf.RoundToInt(t.size * 4.5f), 2, 9);
                for (int i = 0; i < n; i++)
                {
                    float a = i * 2.4f + Roll01(t, i), d = t.size * 0.32f * Mathf.Sqrt((i + 0.5f) / n) + 0.1f, s = Mathf.Lerp(0.3f, 0.42f, Roll01(t, i + 20));
                    var at = pos + new Vector3(Mathf.Cos(a) * d, t.size * 0.1f + 0.25f * (i % 3), Mathf.Sin(a) * d);
                    var lp = Loose(t, WildPart.Piece.Stone, StoneLook(i % 3, s), "Stone", RockKg(s), MatKind.Rock, at, Quaternion.Euler(Roll01(t, i + 40) * 360f, a * 57f, 0f), PiecesId + i, e.Owner);
                    if (!lp.Remote) lp.Body.linearVelocity = new Vector3(Mathf.Cos(a), 0.6f, Mathf.Sin(a)) * 1.3f;
                    if (first == null) first = lp;
                }
                Offroad.Audio.Sfx.At("crack", pos, 1f, 0.7f, 6f);
                Chips.Burst(pos, Chips.Stone, 24, 4f);
                return first;
            }
            bool log = t.kind == WildKind.Log;
            float k = log ? t.size / 6f : t.K, length = log ? t.size : t.size * 0.62f, start = log ? -t.size * 0.5f : 0.1f * k;
            Vector3 axis = rot * (log ? Vector3.forward : Vector3.up);
            int logs = Mathf.Clamp(Mathf.RoundToInt(length / 1.7f), 2, 7);
            float piece = Mathf.Min(1.6f, length / logs - 0.05f);
            for (int i = 0; i < logs; i++)
            {
                float f = (i + 0.5f) / logs, r = Mathf.Max(0.1f, Mathf.Round(0.24f * k * (1f - 0.5f * f) * 50f) / 50f);
                float kg = Mathf.Clamp(Mathf.PI * r * r * piece * 330f * (t.dead ? 0.6f : 1f), 8f, 190f);
                var at = pos + axis * (start + f * length) + Vector3.up * 0.05f;
                var lp = Loose(t, WildPart.Piece.Log, Sawlog(r, piece, t.dead), "Log", kg, MatKind.Logs, at, Quaternion.FromToRotation(Vector3.up, axis), PiecesId + i, e.Owner);
                if (first == null) first = lp;
            }
            if (!t.dead)
                for (int i = 0; i < (t.size > 12f ? 2 : 1); i++)
                    Give(Bundles.Spawn(MatKind.Logs, 14f, pos + axis * (length * (1f + 0.15f * i)) + Vector3.up * 0.5f, Quaternion.Euler(0f, 70f * i + 20f, 0f), Id(t, BrushId + i)), e.Owner);
            if (t.whole) Loose(t, WildPart.Piece.Stump, StumpLook(k, Vector3.zero), "Stump", StumpKg(t), MatKind.Logs, pos, rot, StumpId, e.Owner);
            Offroad.Audio.Sfx.At("crack", pos, 0.9f, 1f, 5f);
            for (int i = 1; i < 4; i++) Chips.Burst(pos + axis * length * 0.35f * i + Vector3.up * 0.4f, Chips.Leaf, 20, 4f);
            return first;
        }

        void Snap(WildThing t, WildEvent e)
        {
            Retire(t);
            t.gone = t.cut = true;
            if (t.anchor != null) Destroy(t.anchor.gameObject);
            Offroad.Audio.Sfx.At("crack", e.Pos, 1f, 0.9f, 5f);
            Chips.Burst(e.Pos + Vector3.up * 0.2f, Chips.Wood, 30, 4f);
            // Two sorry halves, squashed into the ground. Just for show.
            for (int i = -1; i <= 1; i += 2)
            {
                var g = Sawlog(0.18f * t.size / 6f, t.size * 0.36f, true);
                foreach (var c in g.GetComponentsInChildren<Collider>()) Destroy(c);
                g.name = "Broken log";
                g.transform.SetParent(transform, false);
                Vector3 at = t.pos + t.rot * new Vector3(0.15f * i, 0f, i * t.size * 0.27f);
                at.y = ScrapPiles.HeightAt(at) + 0.06f;
                g.transform.SetPositionAndRotation(at, t.rot * Quaternion.Euler(90f + 5f * i, 12f * i, 0f));
                ItemMesh.HideFarAway(g, 0.006f);
            }
        }

        // ------------------------------------------------------------ helpers

        /// <summary>Stop drawing and bumping into it where it stood.</summary>
        void Retire(WildThing t)
        {
            if (NatureView.Instance != null) NatureView.Instance.Hide(t.view, t.at);
            if (t.awake != null) Destroy(t.awake);
            t.awake = null;
            if (t.collider == null) return;
            byCollider.Remove(t.collider);
            Destroy(t.collider);
            t.collider = null;
        }

        /// <summary>Its own object, so it can shake and lean.</summary>
        void Wake(WildThing t)
        {
            if (t.awake != null || t.felled || t.gone) return;
            t.awake = t.kind == WildKind.Tree ? TreeLook(t) : t.kind == WildKind.Log ? LogLook(t) : RockLook(t);
            foreach (var c in t.awake.GetComponentsInChildren<Collider>()) { c.enabled = false; Destroy(c); }
            t.awake.transform.SetParent(transform, false);
            t.awake.transform.SetPositionAndRotation(t.pos, t.rot);
            if (NatureView.Instance != null) NatureView.Instance.Hide(t.view, t.at);
        }

        void Settle(WildThing t)
        {
            if (t.felled && t.stump != null) t.stump.transform.rotation = t.rot;
            if (t.awake == null) return;
            Destroy(t.awake);
            t.awake = null;
            if (NatureView.Instance != null) NatureView.Instance.Show(t.view, t.at, t.size);
        }

        /// <summary>A tree shivers as the axe bites, and leans the way it will go once it's nearly through.</summary>
        public void Shiver(WildThing t, Vector3 dir)
        {
            Wake(t);
            if (t.awake != null) t.awake.transform.rotation = Quaternion.AngleAxis(2.2f * Mathf.Clamp01((t.work - 0.6f) / 0.4f) + 0.5f * Mathf.Sin(Time.time * 40f), Vector3.Cross(Vector3.up, dir)) * t.rot;
        }

        static void Give(LoosePart lp, int owner)
        {
            lp.owner = owner;
            lp.Body.isKinematic = lp.Remote;
        }

        static LoosePart Loose(WildThing t, WildPart.Piece piece, GameObject look, string name, float kg, MatKind mat, Vector3 pos, Quaternion rot, int k, int owner)
        {
            var lp = LoosePart.Spawn("wild." + piece.ToString().ToLowerInvariant(), 1f, look, pos, rot, Id(t, k));
            look.name = "Wild: " + name;
            // Stone is stone in your stock, and gravel out of the grinder.
            lp.own = new PartSpec { id = lp.partId, name = name, kind = PartKind.Junk, massKg = kg, made = new[] { (mat == MatKind.Rock ? MatKind.Gravel : mat, 1f) } };
            lp.stockAs = mat;
            lp.Body.mass = kg;
            var wp = look.AddComponent<WildPart>();
            wp.from = t; wp.piece = piece;
            ScrapPiles.AddTie(lp, TieBox(piece, t, look), always: piece != WildPart.Piece.Stone);
            Give(lp, owner);
            return lp;
        }

        /// <summary>Where the rope goes: round the butt of a trunk, not up in its branches.</summary>
        static Bounds TieBox(WildPart.Piece piece, WildThing t, GameObject look)
            => piece == WildPart.Piece.Trunk && t.kind == WildKind.Tree ? new Bounds(Vector3.up * 0.6f, Vector3.one * 0.2f) : PartLooks.Bounds(look);

        // ------------------------------------------------------------ looks

        static GameObject Parts(string name, NatureView.Part[] parts, Vector3 scale)
        {
            var g = new GameObject(name);
            foreach (var p in parts) Piece(g, p.mesh, p.mat, Vector3.zero, scale);
            return g;
        }

        static Transform Piece(GameObject g, Mesh m, Material mat, Vector3 at, Vector3 scale)
        {
            var c = new GameObject("Look");
            c.transform.SetParent(g.transform, false);
            c.transform.localPosition = at;
            c.transform.localScale = scale;
            c.AddComponent<MeshFilter>().sharedMesh = m;
            c.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return c.transform;
        }

        static GameObject TreeLook(WildThing t)
        {
            var g = Parts("Tree", t.view.near, t.scale);
            var c = g.AddComponent<CapsuleCollider>();
            c.radius = 0.22f * t.K; c.height = t.size * 0.66f; c.center = Vector3.up * (t.size * 0.33f);
            if (!t.dead)
            {
                // The crown: branches hold the trunk up off the ground a little, like a real one lying there.
                var crown = g.AddComponent<SphereCollider>();
                crown.radius = t.size * 0.085f; crown.center = Vector3.up * (t.size * 0.68f);
            }
            return g;
        }

        static GameObject LogLook(WildThing t)
        {
            var g = Parts("Log", t.view.near, t.scale);
            var c = g.AddComponent<CapsuleCollider>();
            c.direction = 2; c.radius = 0.04f * t.size; c.height = t.size;
            return g;
        }

        static GameObject RockLook(WildThing t)
        {
            var g = Parts("Rock", t.view.near, t.scale);
            var c = g.transform.GetChild(0).gameObject.AddComponent<MeshCollider>();
            c.convex = true;
            c.sharedMesh = t.view.far[0].mesh;
            return g;
        }

        static readonly Mesh[] stones = new Mesh[3];
        static Mesh stumpMesh;
        static Mesh StoneMesh(int i) => stones[i] != null ? stones[i] : stones[i] = NatureMeshes.Rock(40 + i, 2, 0.85f);

        static GameObject StoneLook(int i, float size)
        {
            var g = new GameObject("Stone");
            var c = Piece(g, StoneMesh(i), NatureView.Mat("Stone"), Vector3.zero, Vector3.one * size).gameObject.AddComponent<MeshCollider>();
            c.convex = true;
            c.sharedMesh = StoneMesh(i);
            return g;
        }

        static Material soil, sawn;
        static Material Soil => soil != null ? soil : soil = Surfaces.Worn("Root ball", new Color(0.2f, 0.13f, 0.08f), 0.05f, 0f, Surfaces.Bump.Grime, 1f);
        static Material Sawn => sawn != null ? sawn : sawn = Surfaces.Worn("Sawn wood", new Color(0.72f, 0.55f, 0.34f), 0.15f, 0f, Surfaces.Bump.Grime, 0.35f);

        /// <summary>
        /// A stump with its roots and the ball of earth they hold; the ground is at its origin. `notch` is the side the
        /// tree fell to: the wedge cut out there, and the torn strip of wood it hinged on (zero for none).
        /// </summary>
        static GameObject StumpLook(float k, Vector3 notch)
        {
            if (stumpMesh == null) stumpMesh = NatureMeshes.Stump();
            var g = new GameObject("Stump");
            Piece(g, stumpMesh, NatureView.Mat("Trunk"), Vector3.zero, new Vector3(0.56f, 0.44f, 0.56f) * k);
            Piece(g, StoneMesh(0), Soil, Vector3.down * 0.42f * k, new Vector3(1.15f, 0.8f, 1.15f) * k);
            var top = ItemMesh.Make("Sawn top", m => m.Cyl(Vector3.zero, 1f, 0.02f, Sawn));
            top.transform.SetParent(g.transform, false);
            top.transform.localPosition = Vector3.up * 0.442f * k;
            top.transform.localScale = new Vector3(0.52f * k, 1f, 0.52f * k);
            if (notch.sqrMagnitude > 0.01f)
            {
                var cut = ItemMesh.Make("Felling cut", m =>
                {
                    for (int i = 0; i < 7; i++) m.Box(new Vector3((i - 3) * 0.06f, 0.05f + 0.025f * (i * 5 % 4), 0.02f * (i % 2)), new Vector3(0.05f, 0.12f + 0.05f * (i * 5 % 4), 0.035f), Sawn, new Vector3(8f, 0f, (i - 3) * 2f));
                    m.Box(new Vector3(0f, -0.02f, 0.17f), new Vector3(0.36f, 0.09f, 0.16f), Sawn, new Vector3(32f, 0f, 0f));
                });
                cut.transform.SetParent(g.transform, false);
                cut.transform.localPosition = Vector3.up * 0.44f * k;
                cut.transform.localRotation = Quaternion.LookRotation(notch, Vector3.up);
                cut.transform.localScale = Vector3.one * k;
            }
            ItemMesh.RoundCollider(g, Vector3.up * 0.1f * k, 0.28f * k, 0.7f * k);
            var ball = g.AddComponent<SphereCollider>();
            ball.radius = 0.42f * k; ball.center = Vector3.down * 0.42f * k;
            return g;
        }

        /// <summary>A sawn log standing on end: bark round it, pale ends.</summary>
        static GameObject Sawlog(float r, float length, bool dead)
        {
            length = Mathf.Round(length * 20f) / 20f;
            r = Mathf.Round(r * 100f) / 100f;
            var g = ItemMesh.Make($"Log {r:0.00} {length:0.00} {dead}", m =>
            {
                m.Cyl(Vector3.zero, r * 2f, length, NatureView.Mat(dead ? "DeadWood" : "Trunk"));
                m.Cyl(Vector3.zero, r * 1.86f, length + 0.012f, Sawn);
            });
            ItemMesh.RoundCollider(g, Vector3.zero, r, length);
            return g;
        }
    }
}
