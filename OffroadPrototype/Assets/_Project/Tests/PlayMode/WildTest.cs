using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Terrain;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Wilderness;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// The wild you can use, done with the button a player holds: find the tools, fell a tree where you aimed it,
    /// cut it up, split a boulder, dig, gather sticks, drag a stump; and a winch that tears out what the ground
    /// can't hold. Saves pictures to logs/shots.
    /// </summary>
    public class WildTest
    {
        Camera cam;
        OnFootPlayer me;
        InputReader input;

        IEnumerator Begin(bool scratch)
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;
            VehicleSwitcher.ScratchStart = scratch;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            input = InputReader.Instance;
            input.Scripted = true;
            me = VehicleSwitcher.Instance.player;
            Random.InitState(5);
        }

        void End()
        {
            VehicleSwitcher.ScratchStart = false;
            if (input != null) { input.ScriptPrimary = input.ScriptSecondary = false; input.Scripted = false; }
        }

        static Vector3 Ground(Vector3 p) { p.y = ScrapPiles.HeightAt(p); return p; }

        /// <summary>Stand `back` metres from `at` on the `from` side and look at it, as the camera over your shoulder would.</summary>
        void Stand(Vector3 at, Vector3 from, float back)
        {
            from = Vector3.ProjectOnPlane(from, Vector3.up).normalized;
            Vector3 p = Ground(at + from * back);
            me.Teleport(p + Vector3.up * 0.05f, Quaternion.LookRotation(-from).eulerAngles.y);
            Look(at, from);
        }

        void Look(Vector3 at, Vector3 from)
        {
            Vector3 eye = me.transform.position + Vector3.up * 1.7f + from * 0.4f + Vector3.Cross(Vector3.up, from) * 0.5f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
        }

        IEnumerator HoldFor(float seconds, System.Func<bool> until)
        {
            input.ScriptPrimary = true;
            for (float t = 0f; t < seconds && !until(); t += Time.deltaTime) yield return null;
            input.ScriptPrimary = false;
            yield return null; yield return null;
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator HandsAndTools()
        {
            yield return Begin(true);
            try
            {
                var wild = Wild.Instance;
                Debug.Log($"[Wild] {wild.Things.Count} things: {wild.Things.Count(t => t.kind == WildKind.Tree)} trees, {wild.Things.Count(t => t.kind == WildKind.Log)} logs ({wild.Things.Count(t => t.kind == WildKind.Log && t.dead)} rotten), {wild.Things.Count(t => t.kind == WildKind.Rock)} rocks");
                Assert.That(Hotbar.Has(Tool.Hands), Is.True);
                Assert.That(Hotbar.Has(Tool.Wrench) || Hotbar.Has(Tool.Axe) || Hotbar.Has(Tool.Shovel) || Hotbar.Has(Tool.Pickaxe) || Hotbar.Has(Tool.Torch), Is.False, "you start with bare hands");
                Vector3 wood = Ground(new Vector3(SandboxWorld.WoodX, 0f, SandboxWorld.WoodZ));
                yield return Shot(wood + new Vector3(-48f, 16f, 46f), wood, "wild_wood");
                yield return Shot(wood + new Vector3(-62f, 5f, 24f), wood + new Vector3(-62f, 0f, 0f), "wild_stones");

                // ---- the tools lying about ----
                foreach (var pick in ToolPickup.All.ToList())
                {
                    Debug.Log($"[Wild] {pick.name} at {pick.transform.position}");
                    yield return Shot(ClearView(pick.Middle), pick.Middle, "wild_find_" + pick.tool);
                    Vector3 open = pick.tool == Tool.Wrench || pick.tool == Tool.Shovel ? Vector3.back : Vector3.forward;   // the bench is behind the wrench, the garage wall behind the shovel
                    Assert.That(Physics.CheckSphere(pick.Middle + open * 1.1f + Vector3.up * 0.5f, 0.3f), Is.False, pick.name + " can be walked up to, not inside something");
                    if (pick.tool == Tool.Torch) continue;
                    Stand(pick.Middle, open, 1.1f);
                    yield return null; yield return null;
                    input.ScriptPressInteract();
                    yield return null; yield return null;
                    Assert.That(Hotbar.Has(pick.tool), Is.True, $"E takes the {pick.tool}");
                }

                // ---- fell a tree the way you aim it ----
                var tree = wild.Things.Where(t => t.kind == WildKind.Tree && !t.dead && t.size > 9f && Vector3.Distance(t.pos, wood) < 34f).OrderByDescending(t => Vector3.Distance(t.pos, wood)).First();
                Vector3 outward = Vector3.ProjectOnPlane(tree.pos - wood, Vector3.up).normalized;
                Stand(tree.pos + Vector3.up * 1.1f, -outward, 1.6f);
                yield return null; yield return null;
                Vector3 side = Vector3.Cross(Vector3.up, outward);
                Vector3 watch = tree.pos + side * (tree.size * 1.25f) + outward * tree.size * 0.4f + Vector3.up * 4f, mid = tree.pos + outward * tree.size * 0.35f + Vector3.up * tree.size * 0.3f;
                float started = Time.time;
                input.ScriptPrimary = true;
                yield return Wait(1.2f);
                yield return ShotKeep(watch, mid, "wild_fell_0");
                yield return HoldFor(16f, () => tree.felled);
                Assert.That(tree.felled, Is.True, "holding the button brings it down");
                Debug.Log($"[Wild] {tree.Name} {tree.size:0.0} m felled in {Time.time - started:0.0} s");
                var trunk = LoosePart.All.Single(l => l.id == Wild.Id(tree, Wild.MainId));
                float t0 = Time.time, landed = -1f, fastest = 0f; int shot = 1;
                while (Time.time - t0 < 14f)
                {
                    float over = Vector3.Angle(trunk.transform.up, Vector3.up);
                    if (shot < 5 && over > shot * 19f) { yield return ShotKeep(watch, mid, "wild_fell_" + shot); shot++; }
                    fastest = Mathf.Max(fastest, trunk.Body.linearVelocity.magnitude);
                    if (over > 78f && landed < 0f) landed = Time.time - t0;
                    if (trunk.Body.IsSleeping()) break;
                    yield return new WaitForFixedUpdate();
                }
                float fell = Vector3.Angle(Vector3.ProjectOnPlane(trunk.transform.up, Vector3.up), outward);
                Debug.Log($"[Wild] on the ground after {landed:0.0} s, {fell:0} degrees off the aim, fastest {fastest:0.0} m/s, at rest after {Time.time - t0:0.0} s, butt {Vector3.Distance(trunk.transform.position, tree.pos):0.0} m from the stump");
                yield return Shot(watch, mid, "wild_fell_5");
                yield return Shot(tree.pos + side * 3f - outward * 2f + Vector3.up * 1.8f, tree.pos + Vector3.up * 0.3f, "wild_stump");
                Assert.That(landed, Is.InRange(1f, 9f), "it takes its time but it comes down");
                Assert.That(fell, Is.LessThan(25f), "the way it was aimed");
                Assert.That(fastest, Is.LessThan(16f));
                Assert.That(trunk.GetComponentsInChildren<MeshRenderer>().Length, Is.GreaterThanOrEqualTo(2), "branches and all");

                // ---- cut it up ----
                Vector3 butt = trunk.transform.TransformPoint(Vector3.up * 2f);
                Stand(butt, side, 1.5f);
                yield return null; yield return null;
                yield return HoldFor(9f, () => tree.cut);
                Assert.That(tree.cut, Is.True, "the axe makes logs of it");
                yield return Wait(3f);
                var logs = LoosePart.All.Where(l => l.id >= Wild.Id(tree, Wild.PiecesId) && l.id < Wild.Id(tree, Wild.SurpriseId)).ToList();
                Debug.Log("[Wild] cut into " + string.Join(", ", logs.Select(l => $"{l.Spec.name} {l.Spec.massKg:0} kg")));
                Assert.That(logs.Count, Is.GreaterThanOrEqualTo(3));
                foreach (var l in logs) Assert.That(l.Centre.y - ScrapPiles.HeightAt(l.Centre), Is.InRange(-0.3f, 2f), l.name);
                yield return Shot(watch, mid, "wild_logs");

                // Grab one with bare hands, drag it, let go.
                var log = logs.Where(l => l.DragOnly).OrderBy(l => l.Spec.massKg).FirstOrDefault() ?? logs[0];
                Hotbar.Instance.Pick(Tool.Hands);
                Stand(log.Centre, side, 1.2f);
                yield return null; yield return null;
                Vector3 was = log.Centre;
                input.ScriptPrimary = true;
                yield return null; yield return null;
                Assert.That(SalvageHands.Instance.Carrying, Is.SameAs(log), "hold to grab it");
                input.ScriptMove = Vector2.zero;
                for (float t = 0f; t < 4f; t += Time.fixedDeltaTime) { me.Teleport(Ground(me.transform.position + side * 0.7f * Time.fixedDeltaTime) + Vector3.up * 0.05f, Quaternion.LookRotation(-side).eulerAngles.y); yield return new WaitForFixedUpdate(); }
                input.ScriptPrimary = false;
                yield return null; yield return null;
                Assert.That(SalvageHands.Instance.Carrying, Is.Null, "let go and it drops");
                Debug.Log($"[Wild] a {log.Spec.massKg:0} kg log dragged {Vector3.Distance(was, log.Centre):0.0} m");
                Assert.That(Vector3.Distance(was, log.Centre), Is.GreaterThan(1f));

                // ---- split a boulder ----
                var rock = wild.Things.Where(t => t.kind == WildKind.Rock && t.size > 0.75f).OrderBy(t => Vector3.Distance(t.pos, wood)).First();
                Hotbar.Instance.Pick(Tool.Pickaxe);
                Stand(rock.pos, Vector3.back, rock.size * 0.5f + 1f);
                yield return null; yield return null;
                yield return Shot(rock.pos + new Vector3(2.4f, 1.7f, -2.4f), rock.pos, "wild_rock_before");
                Look(rock.pos, Vector3.back);
                yield return HoldFor(12f, () => rock.cut);
                Assert.That(rock.cut, Is.True, "the pickaxe splits it");
                yield return Wait(2.5f);
                yield return Shot(rock.pos + new Vector3(2.4f, 1.7f, -2.4f), rock.pos, "wild_rock_after");
                var stone = LoosePart.All.First(l => l.id == Wild.Id(rock, Wild.PiecesId));
                MaterialStock.Reset();
                float kg = stone.Spec.massKg;
                stone.Deliver();
                Assert.That(MaterialStock.Kg(MatKind.Rock), Is.EqualTo(kg).Within(0.1f), "stone in the stock");
                MaterialStock.Reset();

                // ---- dig round one and lever it out ----
                var buried = wild.Things.Where(t => t.kind == WildKind.Rock && !t.gone && t.size > 0.5f && t.size < 1.2f).OrderBy(t => Vector3.Distance(t.pos, wood)).First();
                float before = Wild.Hold(buried);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    DeformableTerrain.ApplyStampAll(new TerrainStamp { Kind = StampKind.Dig, Center = buried.pos + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * buried.size * 0.62f, Width = 0.75f, Amount = 0.4f });
                }
                yield return null;
                Debug.Log($"[Wild] {buried.size:0.0} m boulder holds {before / 1000f:0.0} kN, dug round ({Wild.DugOut(buried):0.00}) {Wild.Hold(buried) / 1000f:0.0} kN");
                Assert.That(Wild.Hold(buried), Is.LessThan(before * 0.8f));

                // ---- the shovel, by hand ----
                Vector3 dirt = Ground(wood + new Vector3(0f, 0f, 45f));
                Hotbar.Instance.Pick(Tool.Shovel);
                Stand(dirt, Vector3.forward, 1.5f);
                yield return null; yield return null;
                float level = ScrapPiles.HeightAt(dirt);
                yield return HoldFor(2f, () => false);
                Debug.Log($"[Wild] two seconds of digging: {level - ScrapPiles.HeightAt(dirt):0.00} m deep, {SalvageHands.Instance.Spoil:0.00} of a load");
                Assert.That(level - ScrapPiles.HeightAt(dirt), Is.GreaterThan(0.15f));

                // ---- sticks, all at once ----
                Hotbar.Instance.Pick(Tool.Hands);
                int bundles = LoosePart.All.Count(l => l.IsBundle);
                var by = wild.Things.Where(t => t.kind == WildKind.Tree && !t.felled && Vector3.Distance(t.pos, wood) < 25f).First();
                Vector3 floor = Ground(by.pos + new Vector3(2f, 0f, 1f));
                Stand(floor, new Vector3(1f, 0f, 0.5f), 1.4f);
                yield return null; yield return null;
                yield return HoldFor(2.4f, () => LoosePart.All.Count(l => l.IsBundle) > bundles);
                Assert.That(LoosePart.All.Count(l => l.IsBundle), Is.EqualTo(bundles + 1), "one bundle for the whole patch");
                yield return Wait(1f);
                yield return Shot(floor + new Vector3(1.6f, 1.2f, 1.6f), floor, "wild_bundle");
            }
            finally { End(); }
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator WinchTearsThingsOut()
        {
            yield return Begin(false);
            try
            {
                var wild = Wild.Instance;
                for (int i = 0; i < Hotbar.Count; i++) Assert.That(Hotbar.Has((Tool)i), Is.True, "the sandbox has every tool");
                Vector3 wood = Ground(new Vector3(SandboxWorld.WoodX, 0f, SandboxWorld.WoodZ));

                // Same rule for everything: bigger and firmer holds more.
                var big = wild.Things.Where(t => t.kind == WildKind.Tree && !t.dead).OrderByDescending(t => t.size).First();
                var small = wild.Things.Where(t => t.kind == WildKind.Tree && !t.dead).OrderBy(t => t.size).First();
                Debug.Log($"[Wild] {big.size:0} m tree holds {Wild.Hold(big) / 1000f:0} kN, {small.size:0} m one {Wild.Hold(small) / 1000f:0} kN");
                Assert.That(Wild.Hold(big), Is.GreaterThan(Wild.Hold(small) * 3f));
                Assert.That(Wild.SoilHold("Deep mud"), Is.LessThan(Wild.SoilHold("Grass")));

                // A truck on firm ground against a small stump: the stump loses.
                var truck = Object.FindObjectsByType<PickupTruck>().First(t => t.name == "Pickup");
                var winch = truck.GetComponent<Winch>();
                var near = wild.Things.Where(t => t.kind == WildKind.Tree && !t.dead && Vector3.Distance(t.pos, wood) < 40f).OrderBy(t => t.size).ToList();
                var stump = near[0];
                Vector3 outward = Vector3.ProjectOnPlane(stump.pos - wood, Vector3.up).normalized;
                wild.Do(new WildEvent { Number = stump.number, What = (byte)Act.Fell, V = -outward });
                yield return Wait(6f);
                Vector3 park = Ground(stump.pos + outward * 14f);
                truck.TeleportTo(park, Quaternion.LookRotation(-outward).eulerAngles.y);
                VehicleSwitcher.Instance.EnterVehicle(truck);
                yield return Wait(2f);
                cam.transform.position = truck.transform.position + outward * 6f + Vector3.up * 3f;
                cam.transform.rotation = Quaternion.LookRotation(stump.pos - cam.transform.position);
                yield return null;
                input.ScriptWinch = true;
                yield return null; yield return null;
                Assert.That(winch.Hooked, Is.True, winch.Message);
                Assert.That(winch.TargetAnchor.wildNumber, Is.EqualTo(stump.number), "hooked to the stump you look at: " + winch.Message);
                float hold = Wild.Hold(stump), peak = 0f;
                Vector3 parked = truck.transform.position;
                input.ScriptReel = 1; input.ScriptBrake = 1f;
                float t0 = Time.time;
                string hud = null;
                for (float t = 0f; t < 25f && !stump.gone; t += Time.fixedDeltaTime) { peak = Mathf.Max(peak, winch.Tension); if (Mathf.Repeat(t, t < 1f ? 0.1f : 2f) < Time.fixedDeltaTime) Debug.Log($"[Wild] t {t:0.0}: {winch.Tension / 1000f:0.0} kN, brake {input.Brake:0.0}, speed {truck.Body.linearVelocity.magnitude:0.00}, rope {winch.Distance:0.0} of {winch.Length:0.0}, driver {truck.hasDriver}, {truck.Wheels[0].Surface}"); hud = Wild.HudLine(winch) ?? hud; yield return new WaitForFixedUpdate(); }
                Debug.Log($"[Wild] stump ({stump.size:0.0} m tree) held {hold / 1000f:0} kN; peak pull {peak / 1000f:0} kN; out: {stump.gone} after {Time.time - t0:0.0} s, truck moved {Vector3.Distance(parked, truck.transform.position):0.0} m. {hud}");
                Assert.That(stump.gone, Is.True, "the winch beats a small stump");
                var loose = LoosePart.All.Single(l => l.id == Wild.Id(stump, Wild.StumpId));
                yield return Wait(0.4f);
                yield return ShotKeep(stump.pos + Vector3.Cross(Vector3.up, outward) * 5f + Vector3.up * 2f, stump.pos + Vector3.up * 0.5f, "wild_stump_out");
                yield return Wait(3f);
                Assert.That(winch.Hooked, Is.True, "the rope is still on it: " + winch.Message);
                Assert.That(winch.TargetWorld.y - ScrapPiles.HeightAt(winch.TargetWorld), Is.InRange(-0.5f, 3f));
                Assert.That(stump.ground - ScrapPiles.HeightAt(stump.pos), Is.GreaterThan(0.1f), "a hole where it was");
                input.ScriptReel = 0; input.ScriptBrake = 0f;
                input.ScriptWinch = true;
                yield return null; yield return null;

                // A big tree is a proper anchor: it holds and the truck moves.
                Assert.That(Wild.Hold(big), Is.GreaterThan(winch.maxPull), "the biggest trees beat this winch");

                // Slow pull flops out, hard yank flies at you; never faster than the cap.
                var rocks = wild.Things.Where(t => t.kind == WildKind.Rock && !t.gone && t.size > 0.5f && t.size < 0.9f).OrderBy(t => Vector3.Distance(t.pos, wood)).Take(8).ToList();
                float slow = 0f, hard = 0f;
                for (int i = 0; i < rocks.Count; i++)
                {
                    var lp = wild.TearOut(rocks[i], Vector3.right, i % 2 == 0 ? 0f : 1f);
                    Vector3 from = lp.Centre;
                    float fast = 0f;
                    for (float t = 0f; t < 3f; t += Time.fixedDeltaTime) { fast = Mathf.Max(fast, lp.Body.linearVelocity.magnitude); yield return new WaitForFixedUpdate(); }
                    float far = Vector3.Distance(from, lp.Centre);
                    if (i % 2 == 0) slow += far; else hard += far;
                    Debug.Log($"[Wild] {rocks[i].size:0.00} m rock, {(i % 2 == 0 ? "slow pull" : "hard yank")}: {far:0.0} m, fastest {fast:0.0} m/s");
                    Assert.That(fast, Is.LessThan(16f));
                }
                Assert.That(hard, Is.GreaterThan(slow * 1.5f), "a yank throws them further");

                // Pull a whole tree over, roots and all.
                var whole = near[1];
                wild.TearOut(whole, outward, 0.5f);
                yield return Wait(6f);
                var wt = LoosePart.All.Single(l => l.id == Wild.Id(whole, Wild.MainId));
                Debug.Log($"[Wild] uprooted tree leans {Vector3.Angle(wt.transform.up, Vector3.up):0} degrees");
                Assert.That(Vector3.Angle(wt.transform.up, Vector3.up), Is.GreaterThan(60f), "it goes over");
                yield return Shot(whole.pos + Vector3.Cross(Vector3.up, outward) * 9f + Vector3.up * 4f, whole.pos + outward * 3f, "wild_uprooted");

                // Rotten logs go crack under a wheel, sound ones don't.
                var rotten = wild.Things.First(t => t.kind == WildKind.Log && t.dead);
                var sound = wild.Things.First(t => t.kind == WildKind.Log && !t.dead);
                foreach (var l in new[] { rotten, sound })
                {
                    truck.TeleportTo(l.pos + l.rot * Vector3.right * 1.2f, (l.rot * Quaternion.Euler(0f, 90f, 0f)).eulerAngles.y);
                    input.ScriptThrottle = 0.5f;
                    yield return Wait(3f);
                    input.ScriptThrottle = 0f;
                }
                Assert.That(rotten.gone, Is.True, "snapped");
                Assert.That(sound.gone, Is.False, "still whole");
                yield return Shot(rotten.pos + new Vector3(4f, 2.5f, 4f), rotten.pos, "wild_snapped");

                // Replaying what happened gives the same world (late joiners, saved games).
                Assert.That(wild.History.Count, Is.GreaterThan(10));
                Assert.That(LoosePart.All.Select(p => p.id).Distinct().Count(), Is.EqualTo(LoosePart.All.Count), "every loose thing has its own id");
            }
            finally { End(); }
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        /// <summary>A picture without moving on in time, then the camera goes back where it was.</summary>
        /// <summary>Somewhere a couple of metres off with nothing in the way.</summary>
        static Vector3 ClearView(Vector3 at)
        {
            for (int i = 0; i < 16; i++)
            {
                Vector3 d = Quaternion.Euler(0f, 40f + i * 22.5f, 0f) * new Vector3(0f, 0.9f, 2.2f);
                if (!Physics.SphereCast(at + d.normalized * 0.3f, 0.15f, d.normalized, out _, d.magnitude)) return at + d;
            }
            return at + new Vector3(0.6f, 0.8f, 0.8f);
        }

        IEnumerator ShotKeep(Vector3 pos, Vector3 look, string name)
        {
            Vector3 p = cam.transform.position; Quaternion r = cam.transform.rotation;
            float ts = Time.timeScale;
            Time.timeScale = 0f;
            yield return Shot(pos, look, name);
            Time.timeScale = ts;
            cam.transform.SetPositionAndRotation(p, r);
            yield return null;
        }

        IEnumerator Shot(Vector3 pos, Vector3 look, string name)
        {
            bool held = input.ScriptPrimary;
            pos.y = Mathf.Max(pos.y, ScrapPiles.HeightAt(pos) + 1f);
            for (int i = 0; i < 6; i++) { cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos)); yield return null; }
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../logs/shots"));
            System.IO.Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            // Trees, stones and grass are drawn for the player's eye: ask for them here, and let the light settle.
            for (int i = 0; i < 4; i++)
            {
                if (NatureView.Instance != null) { NatureView.Instance.DrawFor(pos); GroundCover.Instance.DrawFor(pos, 400); }
                cam.Render();
            }
            cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release();
            input.ScriptPrimary = held;
        }
    }
}
