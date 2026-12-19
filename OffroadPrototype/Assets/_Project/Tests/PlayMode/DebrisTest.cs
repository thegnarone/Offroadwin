using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Terrain;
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
    /// Debris is real: every thing in every heap is a loose part you can take, lying still until touched; pull one
    /// out and the rest settles instead of exploding; wrecks and crates give up what's in them; scrap grinds and
    /// breaks up into what it's made of.
    /// </summary>
    public class DebrisTest
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator EverythingInAHeapIsReal()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null;
            foreach (var t in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) t.hasDriver = false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Wreck.EnsureAll();
            Debug.Log($"[Debris] all salvage made in {clock.ElapsedMilliseconds} ms: {LoosePart.All.Count} loose things, {Wreck.All.Count} wrecks and crates");
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;

            var heap = LoosePart.All.Where(l => l.id >= Heaps.IdBase && l.id < Heaps.IdBase + 10000).ToList();
            Debug.Log("[Debris] heaps: " + string.Join(", ", heap.GroupBy(p => p.Spec.name).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} x {g.Key}")));
            Assert.That(heap.Count, Is.GreaterThan(250));
            Assert.That(LoosePart.All.Select(p => p.id).Distinct().Count(), Is.EqualTo(LoosePart.All.Count), "every item has its own id");
            Assert.That(Wreck.All.Select(w => w.index).Distinct().Count(), Is.EqualTo(Wreck.All.Count));
            Assert.That(Wreck.All.Count, Is.EqualTo(ScrapSites.All.Count + 1), "every wreck and crate is there");
            Assert.That(Wreck.All.Max(w => w.index), Is.LessThan(255), "fits the co-op message");
            foreach (var s in ScrapSites.All)
            {
                var p = ScrapPiles.Ground(s.at);
                float slope = Vector3.Angle(ScrapPiles.Normal(p), Vector3.up);
                Debug.Log($"[Debris] {s.name} ({s.at.x:0}, {s.at.y:0}) slope {slope:0}, water {Water.Depth(p):0.0}");
                Assert.That(Water.Depth(p), Is.LessThan(0.05f), $"{s.name} at {s.at} is under water");
                Assert.That(slope, Is.LessThan(20f), $"{s.name} at {s.at} is on a slope");
            }
            yield return Fixed(3f);
            int awake = LoosePart.All.Count(l => !l.Stuck && !l.Body.IsSleeping());
            Debug.Log($"[Debris] {awake} awake after 3 s");
            foreach (var l in heap)
            {
                Assert.That(l.Untouched, Is.True, $"{l.Spec.name} {l.id} at {l.transform.position} moved by itself");
                Assert.That(l.Centre.y - ScrapPiles.HeightAt(l.Centre), Is.InRange(-0.3f, 2.4f), $"{l.Spec.name} {l.id} floats or is sunk");
            }

            // Pictures: each kind of find.
            foreach (var (name, at, from) in Views())
                yield return Shot(cam, at + from, at + Vector3.up * 0.5f, name);

            // Pull the bottom thing out of a heap: the rest settles near where it was.
            var first = heap.Where(l => (l.id - Heaps.IdBase) / Heaps.PerHeap == 0).ToList();
            var was = first.ToDictionary(l => l, l => l.transform.position);
            var big = first.OrderByDescending(l => l.Body.mass).First();
            big.PickUp(0);
            Vector3 to = big.Centre + Vector3.up * 1.4f + Vector3.right * 2.5f;
            for (float t = 0f; t < 2f; t += Time.fixedDeltaTime) { big.Carry(to, Quaternion.identity, Time.fixedDeltaTime); yield return new WaitForFixedUpdate(); }
            big.Drop();
            yield return Fixed(4f);
            float most = 0f;
            foreach (var l in first.Where(l => l != big))
            {
                float d = Vector3.Distance(l.transform.position, was[l]);
                most = Mathf.Max(most, d);
                Assert.That(d, Is.LessThan(3.5f), $"{l.Spec.name} flew off");
                Assert.That(l.Centre.y, Is.GreaterThan(ScrapPiles.HeightAt(l.Centre) - 0.3f), $"{l.Spec.name} fell through");
            }
            Debug.Log($"[Debris] took the {big.Spec.name} out of the heap: the rest moved {most:0.00} m at most, {first.Count(l => l.Body.IsSleeping())} of {first.Count} at rest again");
            yield return Shot(cam, was[big] + new Vector3(3.2f, 2.2f, -3.6f), was[big], "debris_heap_after");

            // A crate: the lid, then what was inside, then planks.
            float perPart = BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut + 0.1f;
            var crate = Wreck.All.First(w => w.name == "Crate");
            Assert.That(crate.Ready(1), Is.False, "nothing to knock apart until it's open");
            var inside = crate.Work(0, -1, perPart, 1f);
            Assert.That(inside, Is.Not.Null); Assert.That(inside.partId, Is.EqualTo(PartIds.MicroWheel));
            yield return Fixed(1f);
            yield return Shot(cam, crate.transform.position + new Vector3(2f, 1.8f, -2.2f), crate.transform.position + Vector3.up * 0.5f, "debris_crate_open");
            var planks = crate.Work(1, -1, perPart, 1f);
            Assert.That(planks.partId, Is.EqualTo(Junk.Planks));
            // Every wreck has something left to take, and it all comes off without trouble.
            foreach (var w in Wreck.All.Where(w => w != crate))
            {
                Assert.That(w.points.Count, Is.GreaterThan(1), w.name);
                for (int i = 0; i < w.points.Count; i++)
                {
                    var lp = w.Work(i, -1, perPart, 1f);
                    Assert.That(lp, Is.Not.Null, $"{w.name}: {w.points[i].partId}");
                    Assert.That(lp.Spec, Is.Not.Null, $"{w.name}: {w.points[i].partId}");
                }
            }
            yield return Fixed(2f);
            foreach (var l in LoosePart.All) Assert.That(l.Centre.y, Is.GreaterThan(ScrapPiles.HeightAt(l.Centre) - 1.2f), $"{l.Spec.name} fell through the ground at {l.Centre}");

            // Breaking a thing up by hand on the pad gives less than the grinder would.
            MaterialStock.Reset();
            var drum = LoosePart.All.First(l => l.partId == Junk.Drum);
            float full = Scrap.Yield(drum.Spec, drum.condition).Sum(y => y.kg);
            drum.Deliver();
            Assert.That(MaterialStock.Kg(MatKind.Steel), Is.EqualTo(full * Junk.ByHand).Within(0.1f));
            MaterialStock.Reset();
        }

        static IEnumerable<(string, Vector3, Vector3)> Views()
        {
            Vector3 G(float x, float z) => ScrapPiles.Ground(new Vector2(x, z));
            for (int i = 0; i < 4; i++) { var p = ScrapPiles.Piles[new[] { 0, 1, 3, 4 }[i]]; yield return ($"debris_pile_{i}", G(p.at.x, p.at.y), new Vector3(3.6f, 2.3f, -4f)); }
            yield return ("debris_micro", G(572f, 562f), new Vector3(-4.5f, 2.4f, -4.5f));
            yield return ("debris_farm", G(833f, 563f), new Vector3(-7f, 3.5f, -8f));
            yield return ("debris_spill", G(872f, 487f), new Vector3(-9f, 4f, -11f));
            foreach (int i in new[] { 8, 9, 12, 13, 16, 17, 20, 21, 24 })
            {
                if (i >= ScrapSites.All.Count) continue;
                var s = ScrapSites.All[i];
                yield return ($"debris_valley_{i}", G(s.at.x, s.at.y), new Vector3(-5.5f, 3f, -6f));
            }
        }

        /// <summary>Every scrap item and part on a bench, for looking at.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator ItemPictures()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            Vector3 o = ScrapPiles.Ground(new Vector2(700f, 541f));
            var ids = Junk.Specs().Select(s => s.id).ToList();
            for (int i = 0; i < ids.Count; i++)
                PartLooks.Make(ids[i], 0.5f, i).transform.SetPositionAndRotation(o + new Vector3((i % 7) * 1.9f - 5.7f, 0.02f, (i / 7) * 2.1f), Quaternion.Euler(0f, 25f, 0f));
            yield return Shot(cam, o + new Vector3(0f, 5.2f, -6.2f), o + new Vector3(0f, 0.2f, 1.9f), "items_junk");
            Vector3 q = ScrapPiles.Ground(new Vector2(700f, 552f));
            var parts = new[] { PartIds.MicroEngine, PartIds.EngineRattler, PartIds.EnginePickup, PartIds.MicroFrontAxle, PartIds.MicroRearAxle, PartIds.TrailerAxle, PartIds.Driveshaft, PartIds.SpringsStock, PartIds.SpringsLift, PartIds.SpringsHeavy,
                                PartIds.MicroWheel, PartIds.WheelAllTerrain, PartIds.WheelMud, PartIds.WheelPickup };
            for (int i = 0; i < parts.Length; i++)
                PartLooks.Make(parts[i]).transform.SetPositionAndRotation(q + new Vector3((i % 5) * 1.6f - 3.2f, 0.02f, (i / 5) * 1.5f), Quaternion.Euler(0f, 35f, 0f));
            yield return Shot(cam, q + new Vector3(0f, 2.9f, -3.6f), q + new Vector3(0f, 0.2f, 1.2f), "items_parts");
            yield return Shot(cam, q + new Vector3(-1.6f, 1.2f, -1.9f), q + new Vector3(-1.6f, 0.3f, 0f), "items_engines");
        }

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        static IEnumerator Shot(Camera cam, Vector3 pos, Vector3 look, string name)
        {
            pos.y = Mathf.Max(pos.y, ScrapPiles.HeightAt(pos) + 1.2f);
            for (int i = 0; i < 8; i++) { cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos)); yield return null; }
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../logs/shots"));
            System.IO.Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release();
        }
    }
}
