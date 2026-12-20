using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// The grinder: a wheel and the engine off the wreck go into the hopper, come out as steel, rubber and copper
    /// bundles (aluminium straight into stock), and the bundles go into stock by themselves after a moment.
    /// </summary>
    public class GrinderTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator GrindPartsIntoBundles()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            PartsBin.ResetToStarter();
            MaterialStock.Reset();
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            foreach (var other in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) other.hasDriver = false;
            var gr = Grinder.Instance;
            Assert.That(gr, Is.Not.Null, "the grinder stands by the garage");
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            Vector3 view = gr.transform.position + new Vector3(2.2f, 2.3f, -3.2f);
            yield return ShotFrom(cam, "grinder", view, gr.Hopper);

            Wreck.EnsureAll();
            // Steel beams lie in the heaps already: only what the grinder makes counts here.
            var already = new System.Collections.Generic.HashSet<LoosePart>(LoosePart.All);
            var wreck = Wreck.Pickup;
            float perPart = BoltTuning.NutsPerPart * BoltTuning.SecondsPerNut;
            var wheel = wreck.Work(0, -1, perPart + 0.1f, 1f);
            var engine = wreck.Work(4, -1, perPart + 0.1f, 1f);
            Assert.That(wheel != null && engine != null);

            // The wheel: dropped in, it starts grinding by itself and comes out rubber and steel.
            Put(wheel, gr.Hopper + Vector3.up * 0.6f);
            yield return Fixed(1.2f);
            Assert.That(gr.Grinding, Is.EqualTo(wheel), "the grinder takes the wheel");
            yield return Fixed(Grinder.GrindSeconds - 0.6f);
            Assert.That(wheel == null, Is.True, "the wheel is gone");
            var bundles = LoosePart.All.Where(p => p.IsBundle && !already.Contains(p)).ToList();
            Debug.Log("[Grinder] wheel gave: " + string.Join(", ", bundles.Select(b => b.Spec.name)));
            Assert.That(bundles.Any(b => b.partId == Scrap.BundleId(MatKind.Rubber)), "rubber");
            Assert.That(bundles.Any(b => b.partId == Scrap.BundleId(MatKind.Steel)), "steel");

            // The engine: steel and copper bundles, aluminium and plastic into stock. Picture mid-grind.
            yield return Fixed(2f);
            Assert.That(MaterialStock.Kg(MatKind.Rubber), Is.GreaterThan(1f), "the wheel's rubber is in stock");
            Assert.That(LoosePart.All.Count(p => p.IsBundle && !already.Contains(p)), Is.EqualTo(0), "nothing left lying about");
            float engineKg = engine.Spec.massKg;
            float cond = engine.condition;
            Put(engine, gr.Hopper + Vector3.up * 0.8f);
            yield return Fixed(1.5f);
            Assert.That(gr.Grinding, Is.EqualTo(engine));
            yield return ShotFrom(cam, "grinder_grinding", view, gr.Hopper, settle: 3);
            yield return Fixed(Grinder.GrindSeconds - 0.6f);
            Assert.That(engine == null, Is.True, "the engine is gone");
            bundles = LoosePart.All.Where(p => p.IsBundle && !already.Contains(p)).ToList();
            Debug.Log("[Grinder] all bundles: " + string.Join(", ", bundles.Select(b => b.Spec.name)) + "   stock: " + MaterialStock.Summary());
            Assert.That(bundles.Any(b => b.partId == Scrap.BundleId(MatKind.Copper)), "copper from the engine");
            Assert.That(MaterialStock.Kg(MatKind.Aluminium), Is.EqualTo(engineKg * 0.2f * Scrap.Recovery(cond)).Within(0.5f), "aluminium straight to stock");
            Assert.That(bundles.All(b => b.amount <= Scrap.MaxBundleKg + 0.01f), "no bundle over 15 kg");
            Assert.That(bundles.All(b => b != null && b.transform.position.y > SandboxTown.Ground - 0.5f), "bundles land on the ground, not through it");
            yield return ShotFrom(cam, "grinder_bundles", view, gr.Chute);

            // A moment later: into stock.
            float bundled = bundles.Sum(b => b.amount);
            float before = MaterialStock.Kg(MatKind.Steel) + MaterialStock.Kg(MatKind.Rubber) + MaterialStock.Kg(MatKind.Copper);
            yield return Fixed(3f);
            float after = MaterialStock.Kg(MatKind.Steel) + MaterialStock.Kg(MatKind.Rubber) + MaterialStock.Kg(MatKind.Copper);
            Debug.Log($"[Grinder] stock after: {MaterialStock.Summary()}");
            Assert.That(after - before, Is.EqualTo(bundled).Within(0.5f), "every bundle went into stock");
            Assert.That(LoosePart.All.Count(p => p.IsBundle && !already.Contains(p)), Is.EqualTo(0));
        }

        static void Put(LoosePart lp, Vector3 at)
        {
            lp.Body.position = at;
            lp.Body.rotation = Quaternion.identity;
            lp.transform.SetPositionAndRotation(at, Quaternion.identity);
            lp.Body.linearVelocity = Vector3.zero;
            lp.Body.angularVelocity = Vector3.zero;
        }

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        static IEnumerator ShotFrom(Camera cam, string name, Vector3 pos, Vector3 look, int settle = 20)
        {
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            for (int i = 0; i < settle; i++) yield return null;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/shots"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release();
        }
    }
}
