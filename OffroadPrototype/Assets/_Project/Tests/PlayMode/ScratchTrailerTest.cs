using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Building;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// The scratch start's second build: once the first buggy has driven off the stand, an empty stand comes back,
    /// a trailer goes together on it from bench parts (rod axles, wooden wheels, a tow tongue, a plank bed), the
    /// buggy hitches it, pulls it with scrap in the bed, and the dealer buys what's in the bed of a trailer on his scale.
    /// </summary>
    public class ScratchTrailerTest
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator BuildHitchLoadAndSell()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true; VehicleSwitcher.ScratchStart = true;
            FuelSystem.Needed = false;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            MaterialStock.Add(MatKind.Steel, 120f);
            MaterialStock.Add(MatKind.Timber, 60f);
            Wallet.Reset();
            yield return SceneManager.LoadSceneAsync("Sandbox");
            for (int f = 0; f < 30; f++) yield return null;
            MaterialStock.Add(MatKind.Steel, 120f); MaterialStock.Add(MatKind.Timber, 60f);
            try
            {
                foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
                var stand = GameObject.Find("Stand 1")?.GetComponent<PickupTruck>();
                if (stand == null) stand = StarterTrucks.MakeStand("Stand 1");
                VehicleSwitcher.Instance?.Register(stand);
                GarageBuilder.EnsureExists();
                var gb = GarageBuilder.Instance;
                float y = GarageBuilder.RailY;

                // The first buggy, as in MakeshiftBuildTest.
                gb.OpenOn(null, stand);
                yield return null;
                Debug.Log($"[ScratchTrailer] stand {stand.name} at {stand.transform.position}, steel {MaterialStock.Kg(MatKind.Steel):0}, tools {Offroad.UI.FirstSteps.Instance?.Now}");
                if (!gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f))) Assert.Fail("first tube refused: " + Notice.Text);
                foreach (float z in new[] { -1.25f, -0.25f, 1.25f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);
                PartsBin.Put(PartIds.RodFrontAxle, 1f); PartsBin.Put(PartIds.RodRearAxle, 1f);
                for (int i = 0; i < 4; i++) PartsBin.Put(PartIds.WheelWood, 1f);
                PartsBin.Put(PartIds.PlankSeat, 1f); PartsBin.Put(PartIds.PumpEngine, 0.9f); PartsBin.Put(PartIds.TankSmall, 1f);
                float half = PartCatalog.Get(PartIds.RodFrontAxle).axle.track * 0.5f;
                Assert.That(gb.AddPart(PartIds.RodFrontAxle, new Vector3(0f, 0f, 0.85f)), Is.True);
                Assert.That(gb.AddPart(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.85f)), Is.True);
                Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, 0.85f)), Is.True);
                Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, -0.85f)), Is.True);
                Assert.That(gb.AddPart(PartIds.PlankSeat, new Vector3(0f, y + 0.021f, -0.25f)), Is.True);
                Assert.That(gb.AddPart(PartIds.PumpEngine, new Vector3(0f, y + 0.021f, -1.25f)), Is.True);
                Assert.That(gb.AddPart(PartIds.TankSmall, new Vector3(0f, y + 0.021f, 1.25f)), Is.True, "tank: " + Notice.Text);
                Assert.That(gb.TestDrive(), Is.True);
                yield return null;
                var buggy = stand;
                var bb = buggy.GetComponent<Rigidbody>();
                foreach (var tk in buggy.GetComponent<FuelSystem>().Tanks) tk.litres = tk.capacity;
                Debug.Log($"[ScratchTrailer] buggy {buggy.mass:0} kg, tow point {TrailerHitch.TowPointOf(buggy)}");

                // Park it outside the garage door; a fresh stand should come back.
                Vector3 outside = StarterTrucks.StandSpot + new Vector3(0f, 0f, -14f);
                bb.position = outside + Vector3.up * 0.6f; buggy.transform.position = bb.position; bb.linearVelocity = Vector3.zero;
                PickupTruck stand2 = null;
                for (float t = 0f; t < 8f && stand2 == null; t += Time.deltaTime)
                {
                    yield return null;
                    stand2 = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).FirstOrDefault(v => v != buggy && GarageBuilder.IsStand(v));
                }
                Assert.That(stand2, Is.Not.Null, "an empty stand comes back once the buggy has gone");
                Debug.Log($"[ScratchTrailer] new stand: {stand2.name} at {stand2.transform.position} (spot {StarterTrucks.StandSpot})");

                // The trailer: a frame, rod axles, wooden wheels, a tow tongue and a plank bed.
                gb.OpenOn(null, stand2);
                yield return null;
                Assert.That(gb.DrawTube(new Vector3(0.5f, y, -1.25f), new Vector3(0.5f, y, 1.25f)), Is.True);
                foreach (float z in new[] { -1.25f, 1.25f }) Assert.That(gb.DrawTube(new Vector3(-0.5f, y, z), new Vector3(0.5f, y, z)), Is.True);
                PartsBin.Put(PartIds.RodFrontAxle, 1f); PartsBin.Put(PartIds.RodRearAxle, 1f);
                for (int i = 0; i < 4; i++) PartsBin.Put(PartIds.WheelWood, 1f);
                PartsBin.Put(PartIds.TowTongue, 1f); PartsBin.Put(PartIds.PlankBed, 1f);
                Assert.That(gb.AddPart(PartIds.RodFrontAxle, new Vector3(0f, 0f, 0.85f)), Is.True);
                Assert.That(gb.AddPart(PartIds.RodRearAxle, new Vector3(0f, 0f, -0.85f)), Is.True);
                Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, 0.85f)), Is.True);
                Assert.That(gb.AddPart(PartIds.WheelWood, new Vector3(half, 0f, -0.85f)), Is.True);
                Assert.That(gb.AddPart(PartIds.TowTongue, new Vector3(0f, y + 0.021f, 1.25f)), Is.True, "tongue on the front bar");
                bool bed = gb.AddPart(PartIds.PlankBed, new Vector3(0f, y + 0.021f, 0f));
                var tbp = gb.CurrentBlueprint;
                Debug.Log($"[ScratchTrailer] bed fitted {bed}; parts: " + string.Join(", ", tbp.parts.Select(p => p.part)) + "; " + BuildGuide.StillNeeds(tbp));
                Assert.That(bed, Is.True, "a plank bed goes on a trailer frame");
                Assert.That(BuildGuide.Purpose(tbp), Is.EqualTo(BuildPurpose.Trailer));
                Assert.That(gb.TestDrive(), Is.True);
                yield return null;
                var trailer = stand2;
                Assert.That(trailer.isTrailer, Is.True);
                var hitch = trailer.GetComponent<TrailerHitch>();
                for (float t = 0f; t < 1f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();

                // Back the buggy up to the tongue and hitch.
                Quaternion rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(trailer.transform.forward, Vector3.up));
                Vector3 pos = hitch.CouplerWorld - rot * TrailerHitch.TowPointOf(buggy) + Vector3.up * 0.05f;
                bb.position = pos; bb.rotation = rot; buggy.transform.SetPositionAndRotation(pos, rot); bb.linearVelocity = Vector3.zero; bb.angularVelocity = Vector3.zero;
                yield return new WaitForFixedUpdate();
                Assert.That(TrailerHitch.NearestFree(buggy), Is.EqualTo(hitch), "the tongue is in reach of the buggy's hook");
                hitch.Attach(buggy);
                for (float t = 0f; t < 1f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();

                // Scrap in the bed.
                var bedPart = trailer.GetComponentsInChildren<VehiclePart>().First(p => p.partId == PartIds.PlankBed);
                var bedBox = bedPart.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, b2) => { a.Encapsulate(b2); return a; });
                Debug.Log($"[ScratchTrailer] bed box centre {trailer.transform.InverseTransformPoint(bedBox.center)} size {bedBox.size}");
                Debug.Log("[ScratchTrailer] bed colliders: " + string.Join(", ", bedPart.GetComponentsInChildren<Collider>(true).Select(c => $"{c.name} {c.GetType().Name} on={c.enabled} trig={c.isTrigger} layer={c.gameObject.layer} {c.bounds.center - trailer.transform.position} {c.bounds.size}")) + "; trailer colliders near the bed top: " + trailer.GetComponentsInChildren<Collider>().Count(c => c.bounds.max.y > bedBox.max.y - 0.1f));
                var loads = new[] { Junk.Tyre, Junk.Motor, Junk.Tyre }.Select((id, i) =>
                {
                    Vector3 on = bedBox.center + trailer.transform.forward * ((i - 1) * 0.4f) + Vector3.up * (bedBox.extents.y + 0.1f);
                    var lp = ScrapPiles.LayDown(id, on, 0f, 0.4f, 700000 + i);
                    lp.Settle(on + Vector3.up * 0.15f, trailer.transform.rotation);
                    lp.Body.WakeUp();
                    return lp;
                }).ToList();
                for (float t = 0f; t < 1.5f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                float loadKg = loads.Sum(l => l.Body.mass);
                Debug.Log($"[ScratchTrailer] trailer {trailer.mass:0} kg with {loadKg:0} kg of scrap; load heights " + string.Join(", ", loads.Select(l => (l.Centre.y - trailer.transform.position.y).ToString("0.00"))));

                // Pull it away (out from the garage, down the yard).
                var cam = Camera.main;
                var chase = cam.GetComponent<ChaseCamera>();
                if (chase != null) chase.enabled = false;
                var input = InputReader.Instance;
                input.Scripted = true;
                VehicleSwitcher.Instance.EnterVehicle(buggy);
                for (float t = 0f; t < 0.5f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                Vector3 start = trailer.transform.position;
                input.ScriptThrottle = 1f;
                float topKmh = 0f;
                float nextLog = 0f;
                for (float t = 0f; t < 10f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate(); topKmh = Mathf.Max(topKmh, buggy.SpeedKmh);
                    if (t >= nextLog)
                    {
                        nextLog += 1f;
                        string W(PickupTruck v) => string.Join(" ", v.GetComponentsInChildren<RaycastWheel>().Select(w => $"[{w.Load:0}N s{w.Sinkage * 100f:0}cm tr{w.Traction:0} rs{w.Resistance:0} sl{w.SlipRatio:0.00}]"));
                        Debug.Log($"[ScratchTrailer] t{t:0} {buggy.SpeedKmh:0.0} km/h rpm {buggy.EngineRpm:0} thr {buggy.ThrottleOut:0.00} brk {buggy.BrakeOut:0.00} dead {buggy.engineDead} towed {trailer.towed} tb {trailer.towBrake:0.00} kin {trailer.Body.isKinematic}\n  buggy {W(buggy)}\n  trailer {W(trailer)}");
                    }
                }
                input.ScriptThrottle = 0f; input.ScriptBrake = 1f;
                for (float t = 0f; t < 1.5f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                input.ScriptBrake = 0f;
                float pulled = Vector3.Distance(start, trailer.transform.position);
                int still = loads.Count(l => l != null && trailer.transform.InverseTransformPoint(l.Centre).y > -0.2f && Mathf.Abs(trailer.transform.InverseTransformPoint(l.Centre).z) < 1.6f && Mathf.Abs(trailer.transform.InverseTransformPoint(l.Centre).x) < 0.9f);
                Debug.Log($"[ScratchTrailer] pulled {pulled:0.0} m in 10 s, top {topKmh:0} km/h, {still} of {loads.Count} still in the bed, buggy tilt {Vector3.Angle(buggy.transform.up, Vector3.up):0}, trailer tilt {Vector3.Angle(trailer.transform.up, Vector3.up):0}");
                Vector3 cp = trailer.transform.TransformPoint(new Vector3(-3.5f, 2.2f, -2.5f));
                cam.transform.SetPositionAndRotation(cp, Quaternion.LookRotation(trailer.transform.position + trailer.transform.forward * 1.5f + Vector3.up * 0.4f - cp));
                yield return ScrapBuildShot.Take(cam, "scratch_trailer");
                Assert.That(pulled, Is.GreaterThan(8f), "the first buggy can pull a loaded trailer");
                Assert.That(still, Is.EqualTo(loads.Count), "the scrap stays in the bed");
                Assert.That(Vector3.Angle(trailer.transform.up, Vector3.up), Is.LessThan(30f));

                FirstSteps.Saved = (int)FirstSteps.Step.Done;
                yield return new WaitForSeconds(0.6f);
                Debug.Log($"[ScratchTrailer] next up before the sale: {FirstSteps.Instance.Title}: {FirstSteps.Instance.How}");
                Assert.That(FirstSteps.Instance.Title, Is.EqualTo("Sell some scrap"));
                // At the dealer: the trailer on his scale, and what's in the bed is bought.
                hitch.Detach();
                buggy.hasDriver = false;
                Vector3 c = ScrapDealer.ScaleCentre;
                var trb = trailer.GetComponent<Rigidbody>();
                Vector3 offset = trailer.transform.position;
                var rel = loads.Where(l => l != null).Select(l => (l, l.transform.position - offset)).ToList();
                trb.position = c + Vector3.up * 0.4f; trailer.transform.position = trb.position; trb.linearVelocity = Vector3.zero;
                foreach (var (l, d) in rel) { l.Body.position = trb.position + d; l.transform.position = l.Body.position; l.Body.linearVelocity = Vector3.zero; l.Body.WakeUp(); }
                float before = Wallet.Cash;
                for (float t = 0f; t < 8f && loads.Any(l => l != null); t += Time.deltaTime) yield return null;
                Debug.Log($"[ScratchTrailer] at the dealer: {loads.Count(l => l == null)} of {loads.Count} sold for {Wallet.Text(Wallet.Cash - before)}; trailer still there {trailer != null}");
                Assert.That(loads.All(l => l == null), Is.True, "the dealer buys what's in the bed of a trailer on his scale");
                Assert.That(trailer != null, Is.True, "but not the trailer itself");
                yield return new WaitForSeconds(0.6f);
                Debug.Log($"[ScratchTrailer] next up after the sale: {FirstSteps.Instance.Title}: {FirstSteps.Instance.How}");
                Assert.That(FirstSteps.Instance.Title, Is.EqualTo("Fix up the old grinder"), "the card moves on to the first garage job");
            }
            finally
            {
                if (InputReader.Instance != null) InputReader.Instance.Scripted = false;
                VehicleSwitcher.ScratchStart = false; VehicleSwitcher.AutoSetup = false; VehicleSwitcher.Busy = false;
            }
        }
    }
}
