using System.Collections.Generic;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Terrain;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Wilderness;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    // Working with tools. One rule: look at it, hold the button. The right tool comes out by itself if you have it.
    //
    //   tree      axe: it falls away from you, so walk round it to aim (a line on the ground shows where)
    //   felled tree, fallen log    axe: logs and brush
    //   boulder   pickaxe: stones you can carry
    //   ground    shovel: dig, and tip out what you dug; gravel and sand come out in sacks
    //   ground by trees, bare hands: gather up the sticks
    //   loose thing, bare hands: hold to grab it, let go to drop it; too heavy to lift, you drag or roll it
    //   scrap, torch: cut it up where it lies
    public partial class SalvageHands
    {
        public const float ToolReach = 3.2f;
        /// <summary>The hardest one person can drag, newtons.</summary>
        public const float DragPush = 1150f;

        WildThing aimThing;
        WildPart aimWild;
        bool aimGround; Vector3 groundAt; string groundSoil;
        ToolPickup aimTool;
        float hitWait, sweep, torch;
        LoosePart torchOn;
        Vector3 sweepAt;
        bool grabbed, pressWas;
        readonly HashSet<long> swept = new HashSet<long>();
        readonly List<WildThing> around = new List<WildThing>();
        /// <summary>Soil on the shovel waiting to be tipped out, 0..1, and which soil it is.</summary>
        public float Spoil { get; private set; }
        string spoilSoil;
        float sack;

        static readonly RaycastHit[] toolHits = new RaycastHit[24];

        /// <summary>What the crosshair is on, for tools: something wild, a tool lying there, or the ground.</summary>
        void AimTools(OnFootPlayer me)
        {
            aimThing = null; aimWild = null; aimGround = false;
            aimTool = ToolPickup.Near(me.transform.position + Vector3.up * 0.6f, 2f);
            var cam = Camera.main;
            if (cam == null || Carrying != null) return;
            Vector3 body = me.transform.position + Vector3.up;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            // Nothing between the camera and your own back counts.
            float skip = Mathf.Max(0f, Vector3.Dot(body - ray.origin, ray.direction) - 0.5f);
            int n = Physics.RaycastNonAlloc(ray, toolHits, 30f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; int pick = -1;
            for (int i = 0; i < n; i++)
            {
                var h = toolHits[i];
                if (h.distance < skip || h.distance >= best || h.collider.transform.IsChildOf(me.transform)) continue;
                best = h.distance; pick = i;
            }
            if (pick < 0) return;
            var hit = toolHits[pick];
            if (Vector3.Distance(hit.point, body) > ToolReach) return;
            if (Wild.Instance != null) aimThing = Wild.Instance.Of(hit.collider);
            if (aimThing != null) { if (aimWreck == null) aimPart = null; return; }
            var lp = hit.collider.GetComponentInParent<LoosePart>();
            if (lp != null && lp.TryGetComponent(out aimWild)) { aimPart = lp; aimWreck = null; return; }
            var ground = DeformableTerrain.ForCollider(hit.collider);
            if (ground == null) return;
            aimGround = true;
            groundAt = hit.point;
            groundSoil = ground.SampleSoil(hit.point).Name;
        }

        /// <summary>Tool work for this frame. True if the button was used here.</summary>
        bool ToolsUpdate(OnFootPlayer me, InputReader input)
        {
            var bar = Hotbar.Instance;
            if (bar == null) return false;
            bar.Working = false;
            float dt = Time.deltaTime;
            hitWait -= dt;
            bool press = input.Primary && !pressWas;
            pressWas = input.Primary;

            // Holding on to something you grabbed: let go of the button and it drops.
            if (Carrying != null)
            {
                if (grabbed && !input.Primary) { LoadOrPutDown(); grabbed = false; }
                return true;
            }
            grabbed = false;
            if (bar.Current == Tool.ComeAlong) return ComeAlongUpdate(me, input, bar, press);
            ShowFall(me, aimThing != null && aimThing.kind == WildKind.Tree && !aimThing.felled && Hotbar.Has(Tool.Axe) ? aimThing : null);
            if (!input.Primary) { sweep = 0f; torch = 0f; }

            if (bar.Current == Tool.Shovel && (aimGround || aimThing != null || Spoil > 0f)) return Shovel(me, input, bar, dt);
            if (!input.Primary) return false;

            if (bar.Current == Tool.Axe && aimThing == null && aimPart == null && aimWreck == null && BrushAhead(me) != null) return ClearBrush(me, bar, dt);
            if (aimWreck == null && aimThing != null) return WorkThing(me, bar, aimThing, dt, press);
            if (aimWreck == null && aimWild != null && aimWild.Cuttable)
            {
                Tool need = aimWild.piece == WildPart.Piece.Trunk ? Tool.Axe : Tool.Pickaxe;
                // A trunk is only good for cutting. A boulder you might want to roll, so that takes the pickaxe in your hand.
                if (need == Tool.Axe ? Ready(bar, need, press) : bar.Current == need) { Chop(me, bar, aimWild.from, aimWild, dt); return true; }
                if (need == Tool.Axe) return true;
            }
            if (bar.Current == Tool.Torch && aimPart != null && aimPart.HeldBy < 0 && !aimPart.Remote && aimPart.StrappedTo == null && Cuttable(aimPart)) { Torch(me, bar, dt); return true; }
            // Bare hands (or whatever you're holding: you put it away to pick something up).
            if (aimPart != null && aimWreck == null && aimPart.StrappedTo == null && aimPart.HeldBy < 0 && !aimPart.Stuck && aimPart.VehicleUnder() == null)
            {
                if (press) { PickUp(aimPart); grabbed = !IsCan(aimPart); }   // a can stays in your hand, so the button can pour
                return true;
            }
            if (aimGround && aimPart == null && aimWreck == null && (bar.Current == Tool.Hands || bar.Current == Tool.Wrench)) return Sweep(me, dt, press);
            return false;
        }

        /// <summary>Have the tool in hand, taking it out if you own it.</summary>
        static bool Ready(Hotbar bar, Tool need, bool press)
        {
            if (bar.Current == need) return true;
            if (Hotbar.Has(need)) { bar.Pick(need); return true; }
            if (press) Notice.Show(need == Tool.Axe ? "You need an axe for that" : "You need a pickaxe for that (or dig round it and lever it out)");
            return false;
        }

        // ------------------------------------------------------------ chopping and splitting

        bool WorkThing(OnFootPlayer me, Hotbar bar, WildThing t, float dt, bool press)
        {
            // Small enough, or dug out far enough, to lever out by hand.
            if (ByHand(t) && bar.Current != Tool.Pickaxe)
            {
                working = true;
                t.work += dt / 0.9f;
                if (t.work >= 1f)
                {
                    Vector3 to = Vector3.ProjectOnPlane(me.transform.position - t.pos, Vector3.up).normalized;
                    Wild.Instance.Do(new WildEvent { Number = t.number, What = (byte)Act.Uproot, V = to * 0.8f + Vector3.up * 1.2f, W = Vector3.Cross(Vector3.up, to) * 1.5f });
                }
                return true;
            }
            if (t.IsStump)
            {
                if (press) Notice.Show($"The stump is holding on: about {Wild.Hold(t) / 1000f:0} kN. Pull it with a winch, or dig round it");
                return true;
            }
            if (!Ready(bar, t.kind == WildKind.Rock ? Tool.Pickaxe : Tool.Axe, press)) return true;
            Chop(me, bar, t, null, dt);
            return true;
        }

        static bool ByHand(WildThing t) => (t.kind == WildKind.Rock || t.IsStump) && (t.size < 0.45f || Wild.DugOut(t) > 0.75f);

        /// <summary>How long it takes with steady swings, seconds.</summary>
        public static float WorkSeconds(WildThing t)
        {
            if (t.kind == WildKind.Tree && !t.felled && !t.whole) return Mathf.Clamp(3f + (t.size - 7f) * 0.75f, 2.5f, 11f) * (t.dead ? 0.7f : 1f);
            if (t.kind == WildKind.Rock) return Mathf.Clamp(1.5f + t.size * 3f, 2f, 10f);
            return Mathf.Clamp(t.size * 0.3f, 2f, 5f);
        }

        void Chop(OnFootPlayer me, Hotbar bar, WildThing t, WildPart loose, float dt)
        {
            working = bar.Working = true;
            t.work += dt / WorkSeconds(t);
            bool rock = t.kind == WildKind.Rock, standing = t.kind == WildKind.Tree && loose == null;
            Vector3 at = loose != null ? (aimPart != null ? aimPart.Centre : loose.transform.position) : t.pos + Vector3.up * (standing ? 0.8f : 0.2f);
            Vector3 away = Vector3.ProjectOnPlane((loose != null ? at : t.pos) - me.transform.position, Vector3.up).normalized;
            if (loose != null && !rock) at = me.transform.position + away * 1.2f + Vector3.up * 0.3f;
            if (standing) { at -= away * 0.25f * t.K; if (t.work < 1f) Wild.Instance.Shiver(t, away); }
            me.transform.rotation = Quaternion.RotateTowards(me.transform.rotation, Quaternion.LookRotation(away), 360f * dt);
            if (hitWait <= 0f)
            {
                hitWait = Hotbar.SwingSeconds;
                Offroad.Audio.Sfx.At(rock ? "pick" : "chop", at, 0.9f, 1f - 0.12f * Mathf.Clamp01(t.K), 4f);
                Chips.Burst(at, rock ? Chips.Stone : Chips.Wood, 7, 2.6f);
                if (standing && t.work > 0.75f) Offroad.Audio.Sfx.At("creak", t.pos, 0.7f, 0.9f, 8f);
            }
            if (t.work < 1f) return;
            t.work = 0f;
            if (standing)
            {
                // A big one doesn't always go quite where you meant.
                float off = Random.Range(-6f, 6f) * Mathf.Clamp01(t.K);
                Wild.Instance.Do(new WildEvent { Number = t.number, What = (byte)Act.Fell, V = Quaternion.Euler(0f, off, 0f) * away });
                Notice.Show(t.size > 11f ? "TIMBERRR!" : "Timber!");
            }
            else
            {
                var from = loose != null ? loose.transform : null;
                Wild.Instance.Do(new WildEvent { Number = t.number, What = (byte)Act.Cut, Pos = from != null ? from.position : t.pos, Rot = from != null ? from.rotation : t.rot });
            }
        }

        // ------------------------------------------------------------ brush

        float brushWork;

        WildThing BrushAhead(OnFootPlayer me) => Wild.Instance != null ? Wild.Instance.BrushNear(me.transform.position + me.transform.forward * 1.1f, 1.7f) : null;

        /// <summary>Swing at the brush in front of you till it's gone: a couple of swings a bush, so you can walk a path clear.</summary>
        bool ClearBrush(OnFootPlayer me, Hotbar bar, float dt)
        {
            var t = BrushAhead(me);
            working = bar.Working = true;
            brushWork += dt / (t.sapling ? 1.1f : 0.7f);
            Vector3 at = t.pos + Vector3.up * 0.5f, away = Vector3.ProjectOnPlane(t.pos - me.transform.position, Vector3.up).normalized;
            if (away.sqrMagnitude > 0.5f) me.transform.rotation = Quaternion.RotateTowards(me.transform.rotation, Quaternion.LookRotation(away), 360f * dt);
            if (hitWait <= 0f)
            {
                hitWait = Hotbar.SwingSeconds;
                Offroad.Audio.Sfx.At(t.sapling ? "chop" : "step_grass", at, 0.8f, 1.25f, 3f);
                Chips.Burst(at, Chips.Leaf, 8, 2.4f);
            }
            if (brushWork < 1f) return true;
            brushWork = 0f;
            Wild.Instance.Lay(t, away, true, true);
            return true;
        }

        // ------------------------------------------------------------ where it will fall

        LineRenderer fallLine;

        void ShowFall(OnFootPlayer me, WildThing t)
        {
            if (t == null) { if (fallLine != null) fallLine.enabled = false; return; }
            if (fallLine == null)
            {
                fallLine = new GameObject("Fall line").AddComponent<LineRenderer>();
                fallLine.transform.SetParent(transform, false);
                fallLine.positionCount = 16;
                fallLine.alignment = LineAlignment.TransformZ;
                fallLine.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                fallLine.widthCurve = new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(0.86f, 0.1f), new Keyframe(0.865f, 0.7f), new Keyframe(1f, 0f));
                fallLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var sh = Shader.Find("HDRP/Unlit");
                if (sh != null) { var m = new Material(sh); m.SetColor("_UnlitColor", new Color(1f, 0.78f, 0.25f)); fallLine.material = m; }
            }
            fallLine.enabled = true;
            Vector3 dir = Vector3.ProjectOnPlane(t.pos - me.transform.position, Vector3.up).normalized;
            for (int i = 0; i < fallLine.positionCount; i++)
            {
                Vector3 p = t.pos + dir * Mathf.Lerp(0.5f, t.size, i / (fallLine.positionCount - 1f));
                p.y = DeformableTerrain.HeightAt(p, p.y) + 0.12f;
                fallLine.SetPosition(i, p);
            }
        }

        // ------------------------------------------------------------ digging

        bool Shovel(OnFootPlayer me, InputReader input, Hotbar bar, float dt)
        {
            bool dig = input.Primary, tip = input.Secondary && Spoil > 0f;
            if (dig == tip) return dig;
            Vector3 at = aimGround ? groundAt : aimThing != null ? me.transform.position + Vector3.ProjectOnPlane(aimThing.pos - me.transform.position, Vector3.up).normalized * 1.1f : me.transform.position + me.transform.forward * 1.2f;
            var ground = DeformableTerrain.At(at);
            if (ground == null) return true;
            string soil = ground.SampleSoil(at).Name, s = soil.ToLowerInvariant();
            working = bar.Working = true;
            if (dig && (s.Contains("pavement") || s.Contains("rock") || s == "ice"))
            {
                if (hitWait <= 0f) { hitWait = 0.6f; Offroad.Audio.Sfx.At("pick", at, 0.6f, 1.2f); Notice.Show("Too hard to dig here"); }
                return true;
            }
            int newSoil = 0, paint = -1;
            if (tip)
            {
                int i = ground.SoilIndex(spoilSoil ?? "");
                if (i >= 0) { newSoil = i + 1; paint = ground.Soils[i].textureLayer; }
            }
            DeformableTerrain.ApplyStampAll(new TerrainStamp
            {
                Kind = dig ? StampKind.Dig : StampKind.Fill, Center = at, Width = 0.75f, Amount = 0.32f * dt,
                NewSoil = newSoil, SoilLayer = paint, PaintStrength = 0.08f,
            });
            if (hitWait <= 0f)
            {
                hitWait = Hotbar.SwingSeconds;
                Offroad.Audio.Sfx.At(s.Contains("gravel") ? "step_gravel" : s.Contains("mud") ? "step_mud" : "step_dirt", at, 1f, 0.75f, 3f);
                Chips.Burst(at + Vector3.up * 0.1f, Chips.Dirt, 6, 2f);
            }
            if (tip) { Spoil = Mathf.Max(0f, Spoil - dt / 4f); return true; }
            bool gravel = s.Contains("gravel"), sand = s.Contains("sand");
            if (gravel || sand)
            {
                // Worth keeping: it goes in a sack.
                sack += dt / 2.6f;
                if (sack >= 1f) { sack = 0f; Make(gravel ? MatKind.Gravel : MatKind.Sand, 20f, me.transform.position + me.transform.right * 0.9f + Vector3.up * 0.4f); Notice.Show($"A sack of {(gravel ? "gravel" : "sand")}"); }
            }
            else
            {
                if (spoilSoil != soil) spoilSoil = soil;
                Spoil = Mathf.Min(1f, Spoil + dt / 4f);
            }
            return true;
        }

        // ------------------------------------------------------------ sticks

        static long SweepCell(Vector3 p) => ((long)Mathf.FloorToInt(p.x / 7f) << 32) ^ (uint)Mathf.FloorToInt(p.z / 7f);

        /// <summary>There are sticks lying about here: near trees or fallen logs, and nobody has been over it yet.</summary>
        bool Sticks(Vector3 at)
        {
            if (Wild.Instance == null || swept.Contains(SweepCell(at))) return false;
            Wild.Instance.Near(at, 6.5f, around);
            foreach (var t in around) if (t.kind != WildKind.Rock) return true;
            return false;
        }

        /// <summary>Gather up every stick round here in one go.</summary>
        bool Sweep(OnFootPlayer me, float dt, bool press)
        {
            if (sweep <= 0f) { if (!press || !Sticks(groundAt)) return false; sweepAt = groundAt; }
            working = true;
            sweep += dt / 1.6f;
            if (hitWait <= 0f) { hitWait = 0.35f; Offroad.Audio.Sfx.At("step_grass", sweepAt, 0.8f, 0.8f); Chips.Burst(sweepAt, Chips.Wood, 4, 1.5f); }
            if (sweep < 1f) return true;
            sweep = 0f;
            swept.Add(SweepCell(sweepAt));
            Make(MatKind.Logs, 8f, sweepAt + Vector3.up * 0.3f);
            Notice.Show("All the sticks round here, in one bundle");
            return true;
        }

        static LoosePart Make(MatKind mat, float kg, Vector3 at)
        {
            var lp = Bundles.Spawn(mat, kg, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            Grinder.Announce(lp);
            return lp;
        }

        // ------------------------------------------------------------ cutting torch

        static bool Cuttable(LoosePart lp)
        {
            if (lp.IsBundle || lp.own != null || lp.Spec == null) return false;
            foreach (var (m, share) in Scrap.MadeOf(lp.Spec)) if (m == MatKind.Steel && share >= 0.3f) return true;
            return false;
        }

        /// <summary>Cut a piece of scrap into bundles where it lies: less to carry, though the torch burns some of it away.</summary>
        void Torch(OnFootPlayer me, Hotbar bar, float dt)
        {
            if (torchOn != aimPart) { torchOn = aimPart; torch = 0f; }
            working = bar.Working = true;
            torch += dt / Mathf.Clamp(aimPart.Spec.massKg / 18f, 1.2f, 8f);
            if (hitWait <= 0f) { hitWait = 0.11f; JoinFx.Sparks(aimPart.Centre + Random.insideUnitSphere * 0.15f, Vector3.up, 7); if (Random.value < 0.3f) Offroad.Audio.Sfx.At("ratchet", aimPart.Centre, 0.35f, 0.6f); }
            if (torch < 1f) return;
            torch = 0f;
            var lp = aimPart; var spec = lp.Spec; Vector3 at = lp.Centre;
            int n = 0;
            foreach (var (mat, kg) in Scrap.Yield(spec, lp.condition))
            {
                if (!Scrap.IsBundled(mat) || mat == MatKind.Rubber) continue;   // rubber and plastic just burn
                foreach (var b in Scrap.Bundles(kg * 0.85f)) { Make(mat, b, at + new Vector3((n % 3 - 1) * 0.45f, 0.25f + 0.3f * (n / 3), (n % 2) * 0.35f)); n++; }
            }
            lp.Consume();
            Notice.Show($"{spec.name} cut up: {n} bundle{(n == 1 ? "" : "s")}");
        }

        // ------------------------------------------------------------ what it says

        /// <summary>The line for whatever tool job you're looking at, and how far along it is (-1 = nothing yet).</summary>
        string ToolText(out float bar)
        {
            bar = -1f;
            string Need(Tool t) => Hotbar.Has(t) ? "" : $"   (you need {(t == Tool.Axe ? "an axe" : "a pickaxe")})";
            if (aimTool != null) return $"{Hotbar.NameOf(aimTool.tool)}\n{Use}  take it";
            var hb = Hotbar.Instance;
            if (hb == null) return null;
            if (hb.Current == Tool.ComeAlong && Carrying == null) return ComeAlongText(out bar);
            if (hb.Current == Tool.Shovel && (aimGround || aimThing != null))
            {
                string dug = aimThing != null ? $"{aimThing.Name}: {Wild.DugOut(aimThing) * 100f:0}% dug free, holds about {Wild.Hold(aimThing) / 1000f:0} kN" : $"Ground: {groundSoil}";
                return $"{dug}\nHold {Hold}: dig" + (Spoil > 0.02f ? $"   Hold {InputReader.Button("right click", "LB", "L")}: tip out what you dug ({Spoil * 100f:0}%)" : "");
            }
            if (aimThing != null)
            {
                var t = aimThing;
                if (t.work > 0.01f) bar = t.work;
                if (ByHand(t)) return $"{t.Name}, {Wild.MassOf(t):0} kg\nHold {Hold}: lever it out" + (t.size >= 0.5f && t.kind == WildKind.Rock ? ", or split it with the pickaxe" : "");
                if (t.kind == WildKind.Tree && !t.felled) return $"{t.Name}, {t.size:0} m\nHold {Hold}: chop it down. It falls away from you, so walk round it to aim{Need(Tool.Axe)}";
                if (t.IsStump) return $"Stump, holding about {Wild.Hold(t) / 1000f:0} kN\nRip it out with a winch, or dig round it with a shovel and lever it out";
                if (t.kind == WildKind.Log) return $"{t.Name}\nHold {Hold}: cut it into logs{Need(Tool.Axe)}";
                return $"Boulder, {Wild.MassOf(t):0} kg, holding about {Wild.Hold(t) / 1000f:0} kN\nHold {Hold}: split it{Need(Tool.Pickaxe)}.   Or pull it with a winch, or dig round it";
            }
            if (aimWild != null && aimPart != null)
            {
                if (aimWild.from.work > 0.01f) bar = aimWild.from.work;
                string what = $"{aimPart.Spec.name}, {aimPart.Spec.massKg:0} kg\n";
                if (aimWild.Cuttable && aimWild.piece == WildPart.Piece.Trunk) return what + $"Hold {Hold}: cut it into logs and brush{Need(Tool.Axe)}.   Or drag it off whole with a winch";
                string split = aimWild.Cuttable ? "   With the pickaxe out: split it." : "";
                return what + (aimPart.VehicleUnder() != null ? $"Hold {Hold}: strap it down.   {Use}  grab it" : $"Hold {Hold}: {(aimPart.DragOnly ? "drag or roll it" : "grab it")}, let go to drop it.{split}   Garage floor or rack: into your stock" + (aimWild.from.kind == WildKind.Rock ? ".   Grinder: gravel" : ""));
            }
            if (aimPart != null && hb.Current == Tool.Torch && Cuttable(aimPart)) { if (torch > 0f) bar = torch; return $"{aimPart.Spec.name}, {aimPart.Spec.massKg:0} kg\nHold {Hold}: cut it into bundles right here"; }
            if (hb.Current == Tool.Axe && aimPart == null && aimWreck == null && Me is OnFootPlayer who)
            {
                var b = BrushAhead(who);
                if (b != null) { if (brushWork > 0.01f) bar = brushWork; return $"{b.Name}\nHold {Hold}: clear it"; }
            }
            if (aimGround && aimPart == null && aimWreck == null && (hb.Current == Tool.Hands || hb.Current == Tool.Wrench) && (sweep > 0f || Sticks(groundAt))) { if (sweep > 0f) bar = sweep; return $"Sticks and brush\nHold {Hold}: gather them all up"; }
            return null;
        }
    }
}
