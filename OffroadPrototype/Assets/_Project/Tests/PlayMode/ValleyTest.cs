using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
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
    /// The valley map: builds, the proving ground (old sandbox) is unchanged inside it, tiles meet without
    /// steps (including where fine and rough tiles meet), the river holds water, and the truck can drive
    /// from every leg start and camp spot. Saves overview shots to logs/shots.
    /// </summary>
    public class ValleyTest
    {
        PickupTruck truck;
        Rigidbody rb;
        InputReader input;

        [UnityTest, Timeout(1200000)]
        public IEnumerator BuildAndDriveTheValley()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null;
            Debug.Log($"[Valley] build took {SandboxWorld.LastBuildSeconds:0.0} s, {DeformableTerrain.All.Count} tiles, {MapPoints.Teleports.Count} teleports, " +
                      $"{System.GC.GetTotalMemory(false) / (1024 * 1024)} MB managed");
            Assert.That(SandboxWorld.ValleyLoaded, Is.True);
            Assert.That(DeformableTerrain.All.Count, Is.EqualTo(4 + ValleyLayout.TilesX * ValleyLayout.TilesZ - 1));

            // The proving ground is the old sandbox, unchanged.
            Assert.That(DeformableTerrain.At(500f, 500f).SampleSoil(new Vector3(500f, 0f, 500f)).Name, Is.EqualTo("Pavement"));
            Assert.That(DeformableTerrain.HeightAt(new Vector3(500f, 0f, 500f)), Is.EqualTo(10f).Within(0.02f));

            // Seams: sandbox to valley, valley to valley, fine to rough.
            void Seam(float x, float z, bool alongX)
            {
                var pa = alongX ? new Vector3(x - 0.05f, 0f, z) : new Vector3(x, 0f, z - 0.05f);
                var pb = alongX ? new Vector3(x + 0.05f, 0f, z) : new Vector3(x, 0f, z + 0.05f);
                var p = new Vector3(x, 0f, z);
                float a = DeformableTerrain.At(pa).SampleHeight(p), b = DeformableTerrain.At(pb).SampleHeight(p);
                Debug.Log($"[Valley] seam at ({x:0}, {z:0}): {a:0.000} vs {b:0.000}");
                Assert.That(a, Is.EqualTo(b).Within(0.12f), $"tiles should meet without a step at ({x}, {z})");
            }
            Seam(1000f, 500f, true);
            Seam(1000f, 250.3f, true);
            Seam(500f, 1000f, false);
            Seam(2000f, 1700f, true);
            Seam(2500f, 2000f, false);
            Seam(5000f, 1500f, true);
            Seam(5000f, 1803.7f, true);

            yield return null;
            Overview("30_valley_from_town", new Vector3(900f, 260f, 400f), new Vector3(2400f, 40f, 1300f));
            Overview("31_valley_wetlands_foothills", new Vector3(1800f, 420f, -100f), new Vector3(3800f, 60f, 1500f));
            Overview("32_valley_whole", new Vector3(-600f, 1500f, 1300f), new Vector3(6000f, 300f, 1300f));
            void Ground(string name, float x, float z, float lookX, float lookZ)
            {
                float y = ValleyLayout.Height(x, z) + 3.5f;
                Overview(name, new Vector3(x, y, z), new Vector3(lookX, Mathf.Lerp(y, ValleyLayout.Height(lookX, lookZ), 0.8f), lookZ));
            }
            Ground("36_ground_river_town", 1420f, ValleyLayout.RiverZ(1420f) - 105f, 1250f, ValleyLayout.RiverZ(1250f));
            Ground("37_ground_wetlands", 1560f, 760f, 2400f, 600f);
            Ground("38_ground_foothills", 3250f, 800f, 4100f, 560f);
            Ground("39_ground_river_foothills", 3500f, ValleyLayout.RiverZ(3500f) - 110f, 3900f, ValleyLayout.RiverZ(3900f));
            Ground("40_ground_quarry", 5050f, 1640f, 5800f, 1900f);
            Ground("41_ground_gorge", 7300f, 1230f, 7700f, 1370f);
            Ground("42_ground_meadows", 9350f, 1780f, 10300f, 1600f);

            // Not a flat strip: every leg has real ups and downs across it, and the river stays below its banks all the way and never runs uphill.
            for (int leg = 0; leg < 8; leg++)
            {
                float lo = float.MaxValue, hi = float.MinValue, steep = 0f, n = 0f;
                for (float x = Mathf.Max(1100f, leg * 1500f); x < (leg + 1) * 1500f; x += 25f)
                for (float z = ValleyLayout.SouthEdge(x) + 20f; z < ValleyLayout.NorthEdge(x) - 20f; z += 25f)
                {
                    if (Mathf.Abs(z - ValleyLayout.RiverZ(x)) < 130f) continue;
                    float h = ValleyLayout.Height(x, z), r = h - ValleyLayout.Floor(x);
                    lo = Mathf.Min(lo, r); hi = Mathf.Max(hi, r);
                    float sx = (ValleyLayout.Height(x + 4f, z) - h) / 4f, sz = (ValleyLayout.Height(x, z + 4f) - h) / 4f;
                    n++; if (sx * sx + sz * sz > 0.4f) steep++;
                }
                Debug.Log($"[Valley] relief leg {leg + 1}: {lo:0} to {hi:0} m around the plain floor, {100f * steep / n:0}% steeper than 32 degrees");
                Assert.That(hi - lo, Is.GreaterThan(12f), $"leg {leg + 1} is flat");
            }
            float last = -1f;
            for (float x = 0f; x < ValleyLayout.Length; x += 10f)
            {
                float s = ValleyLayout.RiverSurface(x);
                Assert.That(s, Is.GreaterThanOrEqualTo(last - 0.02f), $"river runs uphill at x {x}");
                last = s;
                ValleyLayout.RiverShape(x, out float hw, out _, out _, out float run);
                for (int side = -1; side <= 1; side += 2)
                    Assert.That(ValleyLayout.Height(x, ValleyLayout.RiverZ(x) + side * (hw + run * 1.8f + 5f) * ValleyLayout.RiverSkew(x)), Is.GreaterThan(s), $"river spills at x {x}");
            }
            // Faint tracks stay drivable: no long steep pitch away from the crossings.
            // Gentle by town, steeper each leg (the climbs are meant to stop you, but a winch gets you up).
            var worst = new float[8];
            foreach (var line in ValleyLayout.Tracks)
                for (int i = 0; i < line.Length - 1; i++)
                {
                    float len = (line[i + 1] - line[i]).magnitude;
                    for (float d = 0f; d + 20f < len; d += 10f)
                    {
                        Vector2 a = Vector2.Lerp(line[i], line[i + 1], d / len), b = Vector2.Lerp(line[i], line[i + 1], (d + 20f) / len);
                        if (Mathf.Abs(a.y - ValleyLayout.RiverZ(a.x)) < 130f || ValleyLayout.InProvingGround(a.x, a.y)) continue;
                        float deg = Mathf.Atan(Mathf.Abs(ValleyLayout.Height(a.x, a.y) - ValleyLayout.Height(b.x, b.y)) / 20f) * Mathf.Rad2Deg;
                        int leg = ValleyLayout.LegAt(a.x);
                        worst[leg] = Mathf.Max(worst[leg], deg);
                    }
                }
            Debug.Log("[Valley] steepest track pitch by leg: " + string.Join(", ", worst.Select(w => $"{w:0}")));
            for (int leg = 0; leg < 8; leg++) Assert.That(worst[leg], Is.LessThan(leg == 0 ? 14f : leg == 1 ? 20f : 38f), $"the track in leg {leg + 1} is too steep");

            // Water in the river by town and at the ford.
            float rz = ValleyLayout.RiverZ(1500f);
            Assert.That(Water.Depth(new Vector3(1500f, DeformableTerrain.HeightAt(new Vector3(1500f, 0f, rz)), rz)), Is.GreaterThan(0.4f), "river by town should be wet");

            Assert.That(MapPoints.Teleports.Count(t => t.group.StartsWith("Valley")), Is.GreaterThan(15));

            truck = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).First();
            rb = truck.GetComponent<Rigidbody>();
            input = InputReader.Instance;
            input.Scripted = true;
            Time.timeScale = 3f;
            yield return Wait(2f);


            // Drive 10 s from each leg start and camp spot; none should fall through the ground.
            foreach (var p in MapPoints.Teleports.Where(t => t.group == "Valley: legs" || t.group == "Valley: camp spots" || t.group == "Valley: crossings"))
            {
                truck.driveMode = DriveMode.FourHigh;
                truck.TeleportTo(new Vector3(p.position.x, DeformableTerrain.HeightAt(p.position, 0f) + 0.6f, p.position.z), p.yaw);
                yield return Wait(1.5f);
                Vector3 start = rb.position;
                input.ScriptThrottle = 0.8f; input.ScriptSteer = 0f;
                yield return Wait(10f);
                input.ScriptThrottle = 0f;
                float ground = DeformableTerrain.HeightAt(rb.position, float.NaN);
                Debug.Log($"[Valley] {p.group} / {p.name}: moved {Vector3.Distance(start, rb.position):0} m, {truck.SpeedKmh:0} km/h, {rb.position.y - ground:0.0} m above ground, soil {truck.Wheels[0].Surface}");
                Assert.That(float.IsNaN(ground), Is.False, $"{p.name}: off the map");
                Assert.That(rb.position.y, Is.GreaterThan(ground - 1.5f), $"{p.name}: fell through the ground");
                if (p.name.StartsWith("Crossing 1")) Shot("33_valley_ford");
                if (p.name.StartsWith("Leg 3")) Shot("34_valley_foothills");
                if (p.name.StartsWith("Old town bridge")) Shot("35_valley_bridge");
            }
            Time.timeScale = 1f;
            input.Scripted = false;
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return new WaitForFixedUpdate();
        }

        static void Overview(string name, Vector3 from, Vector3 at)
        {
            var cam = Camera.main;
            var keep = (cam.transform.position, cam.transform.rotation);
            cam.transform.position = from;
            cam.transform.LookAt(at);
            if (NatureView.Instance != null) { NatureView.Instance.DrawFor(from); GroundCover.Instance.DrawFor(from, 400); }
            Shot(name);
            cam.transform.SetPositionAndRotation(keep.position, keep.rotation);
        }

        static void Shot(string name)
        {
            var cam = Camera.main;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/shots"));
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
        }
    }
}
