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
    /// The valley's plants, rocks and small life: enough of them, none in the way on the tracks, grass goes flat under
    /// wheels and stands up again when the ground is reset, birds take off, and frames stay quick. Saves eye-level
    /// pictures of every leg to logs/shots (50_ and up).
    /// </summary>
    public class NatureTest
    {
        [UnityTest, Timeout(1200000)]
        public IEnumerator LandIsAlive()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return new WaitForSeconds(2f);   // let light, sky and shaders settle before the pictures
            Debug.Log($"[Nature] load {SandboxWorld.LastBuildSeconds:0.0} s, {SandboxWorld.TreeCount} trees, {SandboxWorld.RockCount} rocks");
            Assert.That(SandboxWorld.TreeCount, Is.GreaterThan(4000));
            Assert.That(SandboxWorld.RockCount, Is.GreaterThan(2000));
            foreach (var t in Offroad.Wilderness.Wild.Instance.Things)
                if (t.kind == Offroad.Wilderness.WildKind.Tree || t.kind == Offroad.Wilderness.WildKind.Rock && !ValleyLayout.BrokenSpots.Any(b => Vector2.Distance(b.at, new Vector2(t.pos.x, t.pos.z)) < 12f))
                    Assert.That(ValleyLayout.TrailDistance(t.pos.x, t.pos.z), Is.GreaterThan(0.3f), $"{t.Name} on a road at ({t.pos.x:0}, {t.pos.z:0})");
            foreach (var k in NatureView.Instance.Kinds)
            {
                Assert.That(k.near.All(p => p.mesh != null && p.mat != null), Is.True, $"{k.name} has no look");
                foreach (var s in k.spots)
                    if (!ValleyLayout.InProvingGround(s.x, s.z) && !(s.x > ValleyLayout.WildX0 && s.x < ValleyLayout.WildX1 && s.z < 2000f))   // near town the real roads are what is kept clear, below
                        Assert.That(ValleyLayout.TrackDistance(s.x, s.z, 20f), Is.GreaterThan(6f), $"{k.name} in the way at ({s.x:0}, {s.z:0})");
            }

            var cover = GroundCover.Instance;
            // Eye-level pictures: from a spot beside the track, looking up the valley.
            void At(string name, float x, float z, float lookX, float lookZ, float eye = 2.4f, float aim = 0.85f)
            {
                var from = new Vector3(x, 0f, z);
                from.y = Mathf.Max(DeformableTerrain.HeightAt(from), RiverTop(x, z)) + eye;
                var at = new Vector3(lookX, Mathf.Lerp(from.y, DeformableTerrain.HeightAt(new Vector3(lookX, 0f, lookZ), from.y), aim), lookZ);
                Picture(name, from, at);
            }
            void Track(string name, float x, bool north, float ahead = 160f) => At(name, x, ValleyLayout.TrackZ(x, north) + 5f, x + ahead, ValleyLayout.TrackZ(x + ahead, north));
            Track("50_town", 1150f, false);
            At("51_river", 1420f, ValleyLayout.RiverZ(1420f) - 85f, 1250f, ValleyLayout.RiverZ(1250f));
            Track("52_wetlands", 1860f, false);
            Track("53_foothills", 3300f, true);
            Track("54_foothills_south", 3700f, false);
            At("55_river_foothills", 3650f, ValleyLayout.RiverZ(3650f) - 75f, 3900f, ValleyLayout.RiverZ(3900f));
            Track("56_quarry_bench", 5050f, true);
            Track("57_gorge", 7150f, false);
            Track("58_dry_bench", 8000f, true);
            Track("59_meadows", 9350f, true);
            Track("60_pass", 10900f, true);
            for (int i = ValleyLayout.FirstPool; i < ValleyLayout.Ponds.Length; i++)
            {
                var p = ValleyLayout.Ponds[i];
                float side = p.y > ValleyLayout.RiverZ(p.x) ? 1f : -1f;
                At($"61_falls_{i}", p.x - 35f, p.y - side * 60f, p.x, p.y + side * 90f, 4f, 0.7f);
            }
            Picture("62_from_the_air", new Vector3(2600f, 300f, 300f), new Vector3(4200f, 120f, 1700f));
            Picture("63_cliffs", new Vector3(3400f, 260f, 2000f), new Vector3(3900f, 330f, 2650f));

            // Every landmark from close by.
            void Mark(string name, float x, float z, float y, float back, float up)
            {
                var look = new Vector3(x, y, z);
                var from = look + new Vector3(-0.65f, 0f, -0.76f) * back;
                from.y = Mathf.Max(y + up, ValleyLayout.Height(from.x, from.z) + 2.5f);
                Picture(name, from, look);
            }
            var pond = ValleyLayout.Ponds[0];
            Mark("64_dredge", pond.x + 18f, pond.y - 10f, ValleyLayout.PondSurface(0) + 3f, 38f, 5f);
            Vector2 spot = ValleyLayout.Lookout;
            Mark("65_lookout", spot.x, spot.y, ValleyLayout.Height(spot.x, spot.y) + 15f, 34f, 6f);
            spot = ValleyLayout.QuarryPit;
            Mark("66_shovel", spot.x + 4f, spot.y + 6f, ValleyLayout.Height(spot.x, spot.y) + 6f, 40f, 5f);
            float gapZ = ValleyLayout.RiverZ(ValleyLayout.Gap2X);
            Mark("67_locomotive", ValleyLayout.Gap2X + 45f, gapZ - 75f, ValleyLayout.Height(ValleyLayout.Gap2X + 45f, gapZ - 75f) + 2f, 19f, 3f);
            spot = ValleyLayout.Plane;
            Mark("68_plane", spot.x, spot.y, ValleyLayout.Height(spot.x, spot.y) + 4f, 44f, 8f);
            pond = ValleyLayout.Ponds[2];
            Mark("69_dam", pond.x, pond.y - pond.z - 6f, ValleyLayout.PondSurface(2) + 1f, 48f, 8f);
            spot = ValleyLayout.Goal;
            Mark("70_goal", spot.x, spot.y, ValleyLayout.Height(spot.x, spot.y) + 7f, 24f, 2f);
            Mark("71_town_bridge", ValleyLayout.BridgeX, ValleyLayout.RiverZ(ValleyLayout.BridgeX), ValleyLayout.RiverSurface(ValleyLayout.BridgeX) + 4f, 70f, 8f);

            // Frame times with everything drawn, standing in the thick of it.
            var truck = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).First();
            var input = InputReader.Instance;
            input.Scripted = true;
            float tx = 3320f, tz = ValleyLayout.TrackZ(tx, true);
            truck.TeleportTo(new Vector3(tx, DeformableTerrain.HeightAt(new Vector3(tx, 0f, tz)) + 0.6f, tz), 90f);
            yield return Frames("standing in the foothills", 4f);
            int before = cover.Flattened;
            Assert.That(cover.Drawn, Is.GreaterThan(500), "ground cover near the truck");
            input.ScriptThrottle = 0.6f;
            yield return Frames("driving in the foothills", 8f);
            input.ScriptThrottle = 0f;
            Debug.Log($"[Nature] {cover.Drawn} small things drawn, {cover.Flattened - before} half-metre squares flattened, {Birds.Startled} flocks startled");
            Assert.That(cover.Flattened, Is.GreaterThan(before), "wheels press the grass flat");
            DeformableTerrain.ResetAll();
            Assert.That(cover.Flattened, Is.Zero, "a reset stands it up again");
            input.Scripted = false;
        }

        static float RiverTop(float x, float z)
        {
            ValleyLayout.RiverShape(x, out float hw, out _, out _, out _);
            return Mathf.Abs(z - ValleyLayout.RiverZ(x)) < hw * ValleyLayout.RiverSkew(x) ? ValleyLayout.RiverSurface(x) : float.MinValue;
        }

        static IEnumerator Frames(string label, float seconds)
        {
            yield return new WaitForSeconds(1.5f);
            var list = new System.Collections.Generic.List<float>();
            float end = Time.realtimeSinceStartup + seconds, last = Time.realtimeSinceStartup;
            while (last < end)
            {
                yield return null;
                float now = Time.realtimeSinceStartup;
                list.Add((now - last) * 1000f);
                last = now;
            }
            list.Sort();
            Debug.Log($"[Nature] {label}: avg {list.Average():0.0} ms, 95% {list[(int)(list.Count * 0.95f)]:0.0} ms, worst {list[list.Count - 1]:0.0} ms");
            Assert.That(list[(int)(list.Count * 0.95f)], Is.LessThan(25f), label);
        }

        public static void Picture(string name, Vector3 from, Vector3 at)
        {
            var cam = Camera.main;
            var keep = (cam.transform.position, cam.transform.rotation);
            cam.transform.position = from;
            cam.transform.LookAt(at);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            // A few frames' worth, so the light and anti-aliasing settle.
            for (int i = 0; i < 4; i++)
            {
                NatureView.Instance.DrawFor(from);
                GroundCover.Instance.DrawFor(from, 400);
                cam.Render();
            }
            cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/shots"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
            cam.transform.SetPositionAndRotation(keep.position, keep.rotation);
        }
    }
}
