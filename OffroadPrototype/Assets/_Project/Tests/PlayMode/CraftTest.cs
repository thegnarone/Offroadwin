using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Crafting;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// The garage workbench and the handcart, the way a player uses them: short of everything at first, then make a
    /// cart, load it, push it, let the garage unload it, let it roll away and tip it. Then a winch and a log bed on a build.
    /// </summary>
    public class CraftTest
    {
        Camera cam; OnFootPlayer me; InputReader input; SalvageHands hands;

        static IEnumerator Fixed(float s) { for (float t = 0f; t < s; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate(); }

        static IEnumerator Shot(Camera c, Vector3 from, Vector3 at, string name)
        {
            c.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            yield return ScrapBuildShot.Take(c, name);
        }

        static LoosePart Thing(string id, Vector3 at) => LoosePart.Spawn(id, 0.6f, PartLooks.Make(id, 0.6f), at, Quaternion.identity);

        void Look(Vector3 at)
        {
            Vector3 d = Vector3.ProjectOnPlane(at - me.transform.position, Vector3.up).normalized;
            Vector3 eye = me.transform.position + Vector3.up * 1.7f - d * 0.5f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
        }

        IEnumerator Press() { input.ScriptPressInteract(); yield return null; yield return null; yield return null; }

        [UnityTest, Timeout(900000)]
        public IEnumerator MakeACartAndHaulWithIt()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;
            VehicleSwitcher.ScratchStart = true;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            input = InputReader.Instance; input.Scripted = true;
            me = VehicleSwitcher.Instance.player; hands = SalvageHands.Instance;
            try
            {
                float g = SandboxTown.Ground;
                // ---- nothing in stock: nothing to make ----
                foreach (var r in Workbench.AllRecipes) { Assert.That(Workbench.Make(r), Is.False, r.name); Assert.That(Workbench.Short(r), Is.Not.Null); }
                Assert.That(Workbench.BestTool, Is.EqualTo(HandTool.Wrench));
                me.Teleport(new Vector3(640f, g + 1f, 480f), 0f);
                Assert.That(Workbench.Near(me.transform.position), Is.False);
                me.Teleport(SandboxTown.Home(655f, g + 0.1f, 528.5f), 0f);
                Look(SandboxTown.Home(655f, g + 1.1f, 530.5f));
                yield return Fixed(0.4f);
                yield return ScrapBuildShot.Take(cam, "craft_bench");
                yield return Press();
                Assert.That(Offroad.Tools.Hotbar.Has(Tool.Wrench), Is.True, "E at the bench takes the wrench lying on it");
                yield return Press();
                Assert.That(Workbench.IsOpen, Is.True, "E at the bench opens it");
                Assert.That(VehicleSwitcher.Busy, Is.True);
                yield return Press();
                Assert.That(Workbench.IsOpen || VehicleSwitcher.Busy, Is.False, "and E closes it");

                // ---- the tools ----
                foreach (MatKind m in System.Enum.GetValues(typeof(MatKind))) MaterialStock.Add(m, 200f);
                foreach (var r in Workbench.ToolRecipes) { Assert.That(Workbench.Make(r), Is.True, r.name); Assert.That(Workbench.Make(r), Is.False, "one is enough: " + r.name); }
                Assert.That(Hotbar.Has(Tool.Axe) && Hotbar.Has(Tool.Shovel) && Hotbar.Has(Tool.Pickaxe) && Hotbar.Has(Tool.Torch), Is.True);
                Assert.That(Workbench.BestTool, Is.EqualTo(HandTool.ImpactGun));

                // ---- a click makes the card clicked, there and then, and nothing else ----
                {
                    var rod = Workbench.MakeshiftRecipes.First(r => r.id == PartIds.RodFrontAxle);
                    var seat = Workbench.MakeshiftRecipes.First(r => r.id == PartIds.PlankSeat);
                    int rods = PartsBin.Count(PartIds.RodFrontAxle), seats = PartsBin.Count(PartIds.PlankSeat), tanks = PartsBin.Count(PartIds.TankSmall);
                    Workbench.Instance.Begin(rod);
                    Assert.That(PartsBin.Count(PartIds.RodFrontAxle), Is.EqualTo(rods + 1), "made on the click, no waiting");
                    Workbench.Instance.Begin(seat);
                    Assert.That(PartsBin.Count(PartIds.PlankSeat), Is.EqualTo(seats + 1), "a second click while the first is still ringing makes the second card at once");
                    yield return Fixed(3f);
                    Assert.That(PartsBin.Count(PartIds.RodFrontAxle), Is.EqualTo(rods + 1), "nothing extra turns up later");
                    Assert.That(PartsBin.Count(PartIds.PlankSeat), Is.EqualTo(seats + 1));
                    Assert.That(PartsBin.Count(PartIds.TankSmall), Is.EqualTo(tanks), "nothing unclicked gets made");
                }

                // ---- the cart ----
                float steel = MaterialStock.Kg(MatKind.Steel);
                var recipe = Workbench.FieldRecipes.First(r => r.id == Crafted.Cart);
                yield return Press();
                Workbench.Instance.Begin(recipe);
                yield return Fixed(recipe.seconds + 0.5f);
                Workbench.Instance.Close();
                Assert.That(Handcart.All.Count, Is.EqualTo(1));
                Assert.That(steel - MaterialStock.Kg(MatKind.Steel), Is.EqualTo(15f).Within(0.1f));
                var cart = Handcart.All[0];
                yield return Fixed(3f);
                Debug.Log($"[Craft] cart stands at {cart.transform.position}, leaning {Vector3.Angle(cart.transform.up, Vector3.up):0.0} degrees, {cart.Part.Body.linearVelocity.magnitude:0.00} m/s");
                Assert.That(Vector3.Angle(cart.transform.up, Vector3.up), Is.LessThan(8f), "it stands on its wheels and legs");
                Assert.That(cart.Part.Delivered, Is.False, "the garage doesn't take it in");
                Vector3 cp = cart.transform.position;
                yield return Shot(cam, cp + new Vector3(2f, 1.5f, -1.8f), cp + Vector3.up * 0.5f, "craft_cart");

                // ---- push it outside, along the road ----
                Vector3 road = new Vector3(640f, 0f, 480f); road.y = ScrapPiles.HeightAt(road);
                cart.Part.Body.position = road + Vector3.up * 0.1f; cart.Part.Body.rotation = Quaternion.identity;
                cart.transform.SetPositionAndRotation(road + Vector3.up * 0.1f, Quaternion.identity);
                yield return Fixed(1.5f);

                // Load it by looking at it with something in your hands.
                me.Teleport(Ground(cart.transform.position + Vector3.left * 1.5f), 90f);
                var wheel = Thing(PartIds.MicroWheel, me.transform.position + new Vector3(0f, 1.2f, 0.5f));
                yield return null;
                hands.PickUp(wheel);
                Look(cart.TrayPoint);
                yield return Fixed(0.4f);
                yield return Press();
                Assert.That(cart.Cargo.Contains(wheel), Is.True, "looking at the cart, E puts it aboard");
                Assert.That(hands.Carrying, Is.Null);
                var engine = Thing(PartIds.MicroEngine, cart.transform.position + Vector3.up * 3f);
                Assert.That(cart.Put(engine), Is.True);
                int more = 0;
                while (more < 12)
                {
                    var next = Thing(more % 2 == 0 ? PartIds.MicroWheel : PartIds.BucketSeat, cart.transform.position + Vector3.up * 3f);
                    string no = cart.WhyNot(next);
                    Debug.Log($"[Craft] {next.Spec.name}, half {next.Extents}: {no ?? "fits"}");
                    if (!cart.Put(next)) { Object.Destroy(next.gameObject); break; }   // the one that didn't fit isn't left to fall under the wheels
                    Debug.Log($"[Craft]   at {next.strapPos}");
                    more++;
                }
                Debug.Log($"[Craft] aboard: {cart.Cargo.Count} things, {cart.Load:0} kg; body {cart.Part.Body.mass:0} kg. Then: {cart.WhyNot(Thing(PartIds.MicroEngine, cart.transform.position + Vector3.up * 5f + Vector3.right * 3f))}");
                Assert.That(cart.Load, Is.LessThanOrEqualTo(Handcart.MaxLoad));
                Assert.That(cart.Cargo.Count, Is.GreaterThanOrEqualTo(3), "an engine and a couple more (the new, fuller part looks pile a little higher)");
                yield return Fixed(1f);
                cp = cart.transform.position;
                yield return Shot(cam, cp + new Vector3(2.4f, 1.9f, -2.2f), cp + Vector3.up * 0.7f, "craft_loaded");

                // Take the handles and walk.
                me.Teleport(Ground(cart.HandlePoint + cart.transform.forward * -0.45f), cart.transform.eulerAngles.y);
                Look(cart.HandlePoint);
                yield return null; yield return null;
                yield return Press();
                Assert.That(hands.Carrying, Is.SameAs(cart.Part), "E at the handles takes hold");
                Vector3 from = cart.transform.position;
                // Junk in the way gets shoved along: the cart doesn't try to climb it.
                Thing(PartIds.BucketSeat, Ground(from + cart.transform.forward * 4f) + Vector3.up * 0.4f).transform.rotation = Quaternion.Euler(0f, 30f, 40f);
                input.ScriptMove = new Vector2(0f, 1f);
                float lean = 0f, gap = 0f;
                for (float t = 0f; t < 5f; t += Time.fixedDeltaTime)
                {
                    cam.transform.SetPositionAndRotation(me.transform.position + new Vector3(0f, 2f, -3f), Quaternion.identity);
                    float now = Vector3.Angle(cart.transform.up, Vector3.up);
                    if (now > 20f && lean <= 20f)
                        Debug.Log($"[Craft] leaning {now:0} at {t:0.00} s, {cart.Part.Body.position}; touching: " + string.Join(", ", Physics.OverlapBox(cart.Part.Body.position + Vector3.up * 1f, new Vector3(0.8f, 1f, 1.3f)).Where(c => !c.transform.IsChildOf(cart.transform)).Select(c => $"{c.name} {c.transform.position}")));
                    lean = Mathf.Max(lean, now);
                    gap = Mathf.Max(gap, Vector3.Distance(cart.transform.position, me.transform.position));
                    yield return new WaitForFixedUpdate();
                }
                Debug.Log($"[Craft] pushed {Vector3.Distance(from, cart.transform.position):0.0} m in 5 s with {cart.Load:0} kg, leaned {lean:0} at most, never more than {gap:0.0} m from you");
                yield return Shot(cam, me.transform.position + new Vector3(3.2f, 1.6f, 0.4f), me.transform.position + new Vector3(0f, 0.8f, 0.6f), "craft_pushing");
                input.ScriptMove = Vector2.zero;
                Assert.That(Vector3.Distance(from, cart.transform.position), Is.GreaterThan(4f));
                Assert.That(lean, Is.LessThan(30f));
                Assert.That(gap, Is.LessThan(1.9f));
                foreach (var c in cart.Cargo) Assert.That(Vector3.Distance(c.Centre, cart.TrayPoint), Is.LessThan(1.6f), "the load stays on");

                // ---- park it in the garage: it unloads itself ----
                hands.PutDown();
                yield return null;
                int engines = PartsBin.Count(PartIds.MicroEngine), count = cart.Cargo.Count;
                cart.Part.Body.position = SandboxTown.Home(662f, g + 0.06f, 526f); cart.transform.position = cart.Part.Body.position;
                cart.Part.Body.linearVelocity = Vector3.zero;
                yield return Fixed(1.2f + count * 0.5f + 1.5f);
                Assert.That(cart.Cargo.Count, Is.Zero, "everything went in");
                Assert.That(PartsBin.Count(PartIds.MicroEngine), Is.EqualTo(engines + 1));
                Assert.That(cart.Part.Delivered, Is.False);

                // ---- tip it: the load goes everywhere ----
                cart.Part.Body.position = road + Vector3.up * 0.4f; cart.transform.position = cart.Part.Body.position;
                yield return Fixed(0.5f);
                cart.Put(Thing(PartIds.MicroWheel, road + Vector3.up * 3f)); cart.Put(Thing(PartIds.MicroWheel, road + Vector3.up * 3f));
                cart.Part.Body.rotation = Quaternion.Euler(0f, 0f, 95f); cart.transform.rotation = cart.Part.Body.rotation;
                cart.Part.Body.WakeUp();
                yield return Fixed(0.5f);
                Assert.That(cart.Cargo.Count, Is.Zero, "over it goes");
                cart.Part.Body.rotation = Quaternion.identity;

                // ---- let go on a steep bank and it leaves without you ----
                Vector3 bank = Steep(road, out Vector3 down);
                cart.Part.Body.position = bank + Vector3.up * 0.15f; cart.Part.Body.rotation = Quaternion.LookRotation(down);
                cart.transform.SetPositionAndRotation(cart.Part.Body.position, cart.Part.Body.rotation);
                cart.Part.Body.linearVelocity = cart.Part.Body.angularVelocity = Vector3.zero;
                yield return Fixed(5f);
                Debug.Log($"[Craft] let go on a {Vector3.Angle(Vector3.up, down) - 90f:0} degree bank: rolled {Vector3.Distance(bank, cart.transform.position):0.0} m");
                Assert.That(Vector3.Distance(bank, cart.transform.position), Is.GreaterThan(3f), "it rolls away");

                // ---- mats: picked up, put down, not delivered ----
                Assert.That(Workbench.Make(Workbench.FieldRecipes.First(r => r.id == Crafted.Mat)), Is.True);
                yield return Fixed(4f);
                Assert.That(LoosePart.All.Count(l => l.partId == Crafted.Mat && !l.Delivered), Is.EqualTo(2));
            }
            finally
            {
                input.ScriptMove = Vector2.zero; input.Scripted = false; VehicleSwitcher.ScratchStart = false;
            }
        }

        static Vector3 Ground(Vector3 p) { p.y = ScrapPiles.HeightAt(p) + 0.05f; return p; }

        /// <summary>Somewhere open with a slope of 18 to 28 degrees, nearest `from`.</summary>
        static Vector3 Steep(Vector3 from, out Vector3 down)
        {
            for (float r = 20f; r < 900f; r += 10f)
                for (int a = 0; a < 24; a++)
                {
                    Vector3 p = from + Quaternion.Euler(0f, a * 15f, 0f) * Vector3.forward * r;
                    if (Offroad.Terrain.DeformableTerrain.At(p) == null) continue;
                    p.y = ScrapPiles.HeightAt(p);
                    float dx = ScrapPiles.HeightAt(p + Vector3.right * 2f) - ScrapPiles.HeightAt(p - Vector3.right * 2f), dz = ScrapPiles.HeightAt(p + Vector3.forward * 2f) - ScrapPiles.HeightAt(p - Vector3.forward * 2f);
                    Vector3 n = new Vector3(-dx, 4f, -dz).normalized;
                    float deg = Vector3.Angle(n, Vector3.up);
                    if (deg < 18f || deg > 28f) continue;
                    down = Vector3.ProjectOnPlane(Vector3.down, n).normalized;
                    Vector3 q = p + down * 5f;
                    if (q.y - ScrapPiles.HeightAt(q) < -0.5f || Physics.CheckSphere(p + Vector3.up * 1.2f, 0.8f)) continue;
                    return p;
                }
            down = Vector3.forward;
            return from;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator WinchAndBedOnABuild()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter(); MaterialStock.Reset(); MaterialStock.Add(MatKind.Steel, 60f);
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            StarterTrucks.EnsureTrailers();
            var stand = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
            GarageBuilder.EnsureExists();
            var gb = GarageBuilder.Instance;
            gb.OpenOn(null, stand);
            yield return null;
            foreach (var r in Workbench.BuildRecipes) Assert.That(Workbench.Make(r), Is.True, r.name);
            Assert.That(PartsBin.Count(PartIds.LogBed), Is.EqualTo(1));
            float y = GarageBuilder.RailY, half = PartCatalog.Get(PartIds.MicroFrontAxle).axle.track * 0.5f;
            gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f));
            foreach (float z in new[] { -1.25f, -0.25f, 0.4f, 1.25f }) gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z));
            gb.AddPart(PartIds.MicroFrontAxle, new Vector3(0f, 0f, 0.85f)); gb.AddPart(PartIds.MicroRearAxle, new Vector3(0f, 0f, -0.85f));
            gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, 0.85f)); gb.AddPart(PartIds.MicroWheel, new Vector3(half, 0f, -0.85f));
            gb.AddPart(PartIds.BucketSeat, new Vector3(0f, y + 0.021f, 0.4f)); gb.AddPart(PartIds.MicroEngine, new Vector3(0f, y + 0.021f, 1.0f));
            Assert.That(gb.AddPart(PartIds.SmallWinch, new Vector3(0f, y + 0.021f, 1.25f)), Is.True);
            Assert.That(gb.AddPart(PartIds.LogBed, new Vector3(0f, y + 0.021f, -0.8f)), Is.True);
            Assert.That(stand.GetComponent<Winch>(), Is.Not.Null, "the winch works on a drawn build");
            Assert.That(gb.TestDrive(), Is.True);
            yield return Fixed(2f);
            var c = Camera.main;
            var chase = c.GetComponent<ChaseCamera>(); if (chase != null) chase.enabled = false;
            // Something set on the bed stays there.
            var load = Thing(PartIds.MicroWheel, stand.transform.TransformPoint(new Vector3(0f, y + 0.5f, -0.8f)));
            yield return Fixed(2f);
            Assert.That(load.VehicleUnder(), Is.SameAs(stand), "a wheel rests on the bed");
            yield return Shot(c, stand.transform.TransformPoint(new Vector3(-2.6f, 1.9f, -2.8f)), stand.transform.TransformPoint(new Vector3(0f, 0.5f, 0f)), "craft_bed");
            Debug.Log($"[Craft] build with bed and winch: {stand.mass:0} kg, tilt {Vector3.Angle(stand.transform.up, Vector3.up):0}");
            Assert.That(Vector3.Angle(stand.transform.up, Vector3.up), Is.LessThan(15f));
        }
    }
}
