using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Terrain;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// Loose salvage out in the valley: real parts lying on dry, reachable ground (not floating or sunk by
    /// mistake), some half-buried, better ones further up; a buried one can be dug out by hand and carried, and
    /// a truck that hits a loose part knocks it away.
    /// </summary>
    public class ValleySalvageTest
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator PartsLieAboutAndDigOut()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null;
            foreach (var t in Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) t.hasDriver = false;
            Wreck.EnsureAll();
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;

            var parts = LoosePart.All.Where(l => l.id >= ValleySalvage.IdBase && l.id < ValleySalvage.IdBase + 10000).ToList();
            var stuck = parts.Where(l => l.Stuck).ToList();
            Debug.Log($"[ValleySalvage] {ValleySalvage.Spots.Count} spots, {parts.Count} parts, {stuck.Count} buried: " +
                      string.Join(", ", parts.GroupBy(p => p.Spec.name).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} x {g.Key}")));
            Assert.That(parts.Count, Is.GreaterThan(100));
            Assert.That(parts.Select(p => p.id).Distinct().Count(), Is.EqualTo(parts.Count), "every part has its own id");
            Assert.That(stuck.Count, Is.InRange(parts.Count / 5, parts.Count * 3 / 5), "some buried, most not");
            for (int leg = 0; leg < 8; leg++) Assert.That(ValleySalvage.Spots.Count(s => s.leg == leg), Is.GreaterThan(1), $"salvage in leg {leg + 1}");
            foreach (var s in ValleySalvage.Spots)
            {
                var p = new Vector3(s.x, 0f, s.z); p.y = ScrapPiles.HeightAt(p);
                float slope = Mathf.Atan(new Vector2(ValleyLayout.Height(s.x + 3f, s.z) - ValleyLayout.Height(s.x - 3f, s.z), ValleyLayout.Height(s.x, s.z + 3f) - ValleyLayout.Height(s.x, s.z - 3f)).magnitude / 6f) * Mathf.Rad2Deg;
                if (slope > 22f || Water.Depth(p) > 0f) Debug.Log($"[ValleySalvage] {s.name} at ({s.x:0}, {s.z:0}): slope {slope:0}, water {Water.Depth(p):0.0} m");
                Assert.That(Water.Depth(p), Is.LessThan(0.1f), $"{s.name} is under water");
                Assert.That(s.z, Is.InRange(ValleyLayout.SouthEdge(s.x), ValleyLayout.NorthEdge(s.x)), $"{s.name} is up the wall");
                Assert.That(slope, Is.LessThan(34f), $"{s.name} is on a cliff");
            }
            yield return Fixed(2f);
            foreach (var l in parts)
            {
                float over = l.Centre.y - ScrapPiles.HeightAt(l.Centre);
                Assert.That(over, Is.InRange(-0.9f, 1.2f), $"{l.Spec.name} {l.id} is {over:0.0} m over the ground");
                Assert.That(l.Untouched || l.Stuck, Is.True, $"{l.Spec.name} {l.id} moved by itself");
            }

            foreach (int i in new[] { 1, 12, 24 })
            {
                var s = ValleySalvage.Spots[i];
                var at = new Vector3(s.x, ScrapPiles.HeightAt(new Vector3(s.x, 0f, s.z)), s.z);
                yield return Shot(cam, at + new Vector3(-7f, 3.2f, -5f), at + Vector3.up * 0.5f, $"valley_salvage_{i}");
            }

            // Dig one out by hand and lift it.
            var b = stuck[0].GetComponent<BuriedScrap>();
            float before = b.Burial, need = b.Breakout;
            Assert.That(b.DugOut, Is.False);
            Vector3 c = stuck[0].Centre;
            int digs = 0;
            for (; digs < 60 && !b.DugOut; digs++)
            {
                float a = digs * 1.9f;
                DeformableTerrain.ApplyStampAll(new TerrainStamp { Kind = StampKind.Dig, Center = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (digs % 3) * 0.5f, Width = 1.6f, Amount = 0.08f, SoilLayer = -1 });
                yield return new WaitForFixedUpdate();
            }
            Debug.Log($"[ValleySalvage] {stuck[0].Spec.name}: {before * 100f:0}% under, {need / 1000f:0.0} kN; after {digs} digs {b.Burial * 100f:0}% under, {b.Breakout / 1000f:0.0} kN");
            Assert.That(b.DugOut, Is.True, "it can be dug out by hand");
            b.Free(0);
            var lp = stuck[0];
            lp.PickUp(0);
            Vector3 to = lp.Centre + Vector3.up * 0.8f + Vector3.right * 2f;
            for (float t = 0f; t < 2f; t += Time.fixedDeltaTime) { lp.Carry(to, Quaternion.identity, Time.fixedDeltaTime); yield return new WaitForFixedUpdate(); }
            Assert.That(Vector3.Distance(lp.Centre, to), Is.LessThan(1f), "then carried");
            lp.Drop();
        }

        static IEnumerator Fixed(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        static IEnumerator Shot(Camera cam, Vector3 pos, Vector3 look, string name)
        {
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
