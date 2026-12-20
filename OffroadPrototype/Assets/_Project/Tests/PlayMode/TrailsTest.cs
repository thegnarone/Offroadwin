using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Terrain;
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
    /// The roads, trails and clutter near town: the roads can be driven up to their broken spot, everywhere can be got
    /// to slowly without clearing anything, cutting straight across is hard, brush slows a truck and stays flat, and a
    /// broken spot knows when it's fixed. Saves a map and pictures to logs/shots.
    /// </summary>
    public class TrailsTest
    {
        PickupTruck truck;
        Rigidbody rb;
        InputReader input;
        Wild wild;

        [UnityTest, Timeout(1200000)]
        public IEnumerator RoadsAndClutter()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            wild = Wild.Instance;
            Debug.Log($"[Trails] built in {SandboxWorld.LastBuildSeconds:0.0} s; {wild.Things.Count} wild things, {SandboxWorld.BrushCount} brush, {SandboxWorld.TreeCount} trees");
            Map();
            Reach();

            foreach (var t in ValleyLayout.Trails)
            {
                float steep = 0f;
                for (int i = 0; i < t.Points.Count - 2; i++)
                {
                    if (Mathf.Abs(t.Points[i].y - ValleyLayout.RiverZ(t.Points[i].x)) < 130f) continue;
                    float a = ValleyLayout.Height(t.Points[i].x, t.Points[i].y), b = ValleyLayout.Height(t.Points[i + 2].x, t.Points[i + 2].y);
                    steep = Mathf.Max(steep, Mathf.Atan(Mathf.Abs(b - a) / (t.Points[i + 2] - t.Points[i]).magnitude) * Mathf.Rad2Deg);
                }
                Debug.Log($"[Trails] {t.name}: {t.Points.Count * 6} m, steepest {steep:0} degrees");
                Assert.That(steep, Is.LessThan(t.main ? 16f : 24f), t.name);
            }

            // ---- pictures ----
            View("trail_above_town", new Vector3(980f, 190f, 330f), new Vector3(1400f, 10f, 640f));
            View("trail_above_bridge", new Vector3(1010f, 170f, 700f), new Vector3(1330f, 10f, 1100f));
            foreach (var t in ValleyLayout.Trails) Along("trail_" + t.name.Replace(" ", "_").ToLowerInvariant(), t.Points, t.main ? 2 : 6);
            foreach (var b in ValleyLayout.BrokenSpots) { Vector2 p = b.at - b.along * 15f; Eye("trail_broken_" + b.kind, p, b.at, 2.6f); }
            foreach (var l in ValleyLayout.Lots) Eye("trail_lot_" + l.name.Split(' ')[0], l.at + new Vector2(l.half + 14f, 6f), l.at, 5f);
            Eye("trail_thicket", new Vector2(1262f, 520f), new Vector2(1262f, 478f), 2.4f);

            truck = Object.FindObjectsByType<PickupTruck>(FindObjectsSortMode.None).First(v => !v.isTrailer);
            rb = truck.GetComponent<Rigidbody>();
            input = InputReader.Instance;
            input.Scripted = true;
            Time.timeScale = 3f;
            truck.driveMode = DriveMode.FourHigh;

            // ---- along each main road to its broken spot ----
            foreach (var t in ValleyLayout.Trails.Where(t => t.main))
            {
                var spot = ValleyLayout.BrokenSpots.First(b => b.road == t.name);
                float worst = 0f, start = Time.time, best = float.MaxValue;
                Put(t.Points[1], t.Points[2] - t.Points[1]);
                yield return Wait(1f);
                int at = 2; float gone = 0f;
                while (Time.time - start < 150f && best > 13f)
                {
                    Steer(t.Points, ref at, 28f);
                    yield return new WaitForFixedUpdate();
                    var p = new Vector2(rb.position.x, rb.position.z);
                    best = Mathf.Min(best, Vector2.Distance(p, spot.at));
                    worst = Mathf.Max(worst, ValleyLayout.TrailDistance(p.x, p.y));
                    gone += rb.linearVelocity.magnitude * Time.fixedDeltaTime;
                }
                Debug.Log($"[Trails] drove {t.name} to the break: {gone:0} m in {Time.time - start:0} s, at most {worst:0.0} m off the road, {best:0} m from the break");
                input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
                Assert.That(best, Is.LessThan(14f), t.name + " can be driven to its broken spot");
            }
            // ---- a side trail the whole way, brush and all ----
            var side = ValleyLayout.Trails.First(t => t.name == "Old fence trail");
            {
                int laid0 = wild.Laid.Count, at = 2, cut = 0; float start = Time.time, gone = 0f, drag = 0f, still = 0f;
                Put(side.Points[1], side.Points[2] - side.Points[1]);
                yield return Wait(1f);
                while (Time.time - start < 160f && at < side.Points.Count - 2)
                {
                    Steer(side.Points, ref at, 18f);
                    yield return new WaitForFixedUpdate();
                    wild.PushThrough(truck, Time.fixedDeltaTime);   // (no player in this test, so nobody else does it)
                    still = truck.SpeedKmh < 1.5f ? still + Time.fixedDeltaTime : 0f;
                    if (still > 4f)
                    {
                        // A log across the way: cut it, as you would with the axe.
                        still = 0f;
                        var log = wild.Things.Where(t => !t.gone && t.kind != WildKind.Brush).OrderBy(t => Vector3.Distance(t.pos, rb.position + truck.transform.forward * 3f)).First();
                        wild.Do(new WildEvent { Number = log.number, What = (byte)(log.kind == WildKind.Tree ? Act.Uproot : Act.Cut), Pos = log.pos, Rot = log.rot });
                        foreach (var p in Offroad.Salvage.LoosePart.All.Where(p => Vector3.Distance(p.transform.position, log.pos) < 8f).ToList()) p.Vanish();
                        cut++;
                    }
                    gone += rb.linearVelocity.magnitude * Time.fixedDeltaTime;
                    drag = Mathf.Max(drag, wild.BrushDrag);
                }
                input.ScriptThrottle = 0f; input.ScriptSteer = 0f;
                Debug.Log($"[Trails] {side.name}: point {at} of {side.Points.Count}, {gone:0} m in {Time.time - start:0} s, {wild.Laid.Count - laid0} brush laid flat, hardest push {drag:0} N, {cut} things cut out of the way");
                Assert.That(wild.Laid.Count, Is.GreaterThan(laid0));
                Time.timeScale = 1f;
                View("trail_flattened", rb.position - truck.transform.forward * 12f + Vector3.up * 4f, rb.position - truck.transform.forward * 40f);
                Time.timeScale = 3f;
            }

            // ---- straight into the thick of it ----
            var line = Thicket();
            Put(line.from, line.dir);
            yield return Wait(1f);
            {
                int laid0 = wild.Laid.Count; float start = Time.time, top = 0f; Vector3 p0 = rb.position;
                input.ScriptThrottle = 0.8f;
                while (Time.time - start < 12f) { yield return new WaitForFixedUpdate(); wild.PushThrough(truck, Time.fixedDeltaTime); top = Mathf.Max(top, truck.SpeedKmh); }
                input.ScriptThrottle = 0f;
                Debug.Log($"[Trails] straight into a thicket at {line.from}: {Vector3.Distance(p0, rb.position):0} m in 12 s, top {top:0} km/h, {wild.Laid.Count - laid0} laid flat");
                View("trail_into_thicket", rb.position + new Vector3(-9f, 5f, -9f), rb.position);
            }

            // ---- fixing the broken spots ----
            var watch = Object.FindFirstObjectByType<RoadWatch>();
            watch.Look();
            for (int i = 0; i < 3; i++) Assert.That(watch.Open(i), Is.False, ValleyLayout.BrokenSpots[i].road + " starts broken");
            for (int i = 0; i < 3; i++)
            {
                var b = ValleyLayout.BrokenSpots[i];
                if (b.kind == ValleyLayout.BrokenKind.Washout)
                {
                    for (int k = 0; k < 60 && !watch.Open(i); k++)
                    {
                        float road = DeformableTerrain.HeightAt(new Vector3(b.at.x - b.along.x * 7f, 0f, b.at.y - b.along.y * 7f), 0f);
                        for (int s = -2; s <= 2; s++)
                        for (int m = -4; m <= 4; m++)
                        {
                            // Shovel dirt in wherever it's still low.
                            var c = new Vector3(b.at.x + b.along.y * s + b.along.x * m, 0f, b.at.y - b.along.x * s + b.along.y * m);
                            if (DeformableTerrain.HeightAt(c, 0f) > road - 0.2f) continue;
                            DeformableTerrain.ApplyStampAll(new TerrainStamp { Kind = StampKind.Fill, Center = c, Width = 1.2f, Amount = 0.1f });
                        }
                        yield return null;
                        watch.Look();
                    }
                }
                else
                    foreach (var t in wild.Things.Where(t => !t.gone && Vector2.Distance(new Vector2(t.pos.x, t.pos.z), b.at) < 7f && t.kind == (b.kind == ValleyLayout.BrokenKind.Slide ? WildKind.Rock : WildKind.Log)).ToList())
                        wild.Do(new WildEvent { Number = t.number, What = (byte)Act.Cut, Pos = t.pos, Rot = t.rot });
                yield return null;
                watch.Look();
                Debug.Log($"[Trails] {b.road} fixed: {watch.Open(i)}, {DeformableTerrain.HeightAt(new Vector3(b.at.x, 0f, b.at.y), 0f):0.0} m at the middle");
                Assert.That(watch.Open(i), Is.True, b.road + " opens once it's fixed");
            }

            // ---- what was laid flat comes back from its numbers ----
            var list = wild.Laid.ToArray();
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null;
            Wild.Instance.LayFromList(list);
            Assert.That(Wild.Instance.Things.Count(t => t.flat), Is.EqualTo(list.Select(c => c >> 1).Distinct().Count()));
            Time.timeScale = 1f;
            input.Scripted = false;
        }

        // ------------------------------------------------------------ can you get there?

        const int X0 = 960, X1 = 1790, Z0 = 20, Z1 = 1900;

        bool[,] Blocked(float half)
        {
            var no = new bool[X1 - X0, Z1 - Z0];
            for (int x = X0; x < X1; x++)
                for (int z = Z0; z < Z1; z++)
                {
                    float h = ValleyLayout.Height(x, z), a = ValleyLayout.Height(x + 2f, z) - h, b = ValleyLayout.Height(x, z + 2f) - h;
                    bool river = Mathf.Abs(z - ValleyLayout.RiverZ(x)) < 95f, bridge = Mathf.Abs(x - ValleyLayout.BridgeX) < 4f;
                    no[x - X0, z - Z0] = river && !bridge || !river && a * a + b * b > 1.7f;
                }
            foreach (var t in wild.Things)
            {
                if (t.gone || t.kind == WildKind.Brush || t.pos.x < X0 || t.pos.x > X1) continue;
                float r = half + (t.kind == WildKind.Tree ? 0.24f * t.K : t.kind == WildKind.Rock ? (t.size < 0.6f ? -half : 0.5f * t.size) : 0.25f);
                if (r <= 0f) continue;
                Vector3 d = t.kind == WildKind.Log ? t.rot * Vector3.forward * (t.size * 0.5f) : Vector3.zero;
                int n = t.kind == WildKind.Log ? 4 : 0;
                for (int k = -n; k <= n; k++)
                {
                    Vector3 p = t.pos + d * (n == 0 ? 0f : k / (float)n);
                    for (int x = Mathf.CeilToInt(p.x - r); x <= p.x + r; x++)
                        for (int z = Mathf.CeilToInt(p.z - r); z <= p.z + r; z++)
                            if (x >= X0 && x < X1 && z >= Z0 && z < Z1 && (x - p.x) * (x - p.x) + (z - p.z) * (z - p.z) < r * r) no[x - X0, z - Z0] = true;
                }
            }
            return no;
        }

        void Reach()
        {
            var no = Blocked(0.85f);
            var seen = new bool[X1 - X0, Z1 - Z0];
            var q = new Queue<(int, int)>();
            q.Enqueue((1002 - X0, 520 - Z0)); seen[1002 - X0, 520 - Z0] = true;
            while (q.Count > 0)
            {
                var (x, z) = q.Dequeue();
                foreach (var (a, b) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int i = x + a, k = z + b;
                    if (i < 0 || k < 0 || i >= X1 - X0 || k >= Z1 - Z0 || seen[i, k] || no[i, k]) continue;
                    seen[i, k] = true; q.Enqueue((i, k));
                }
            }
            int free = 0, got = 0;
            for (int x = 0; x < X1 - X0; x++) for (int z = 0; z < Z1 - Z0; z++) { if (!no[x, z]) free++; if (seen[x, z]) got++; }
            bool At(Vector2 p, int r) { for (int x = -r; x <= r; x++) for (int z = -r; z <= r; z++) { int i = (int)p.x + x - X0, k = (int)p.y + z - Z0; if (i >= 0 && k >= 0 && i < X1 - X0 && k < Z1 - Z0 && seen[i, k]) return true; } return false; }
            Debug.Log($"[Trails] a small truck can reach {100f * got / free:0.0}% of the open ground without clearing anything");
            foreach (var l in ValleyLayout.Lots) Assert.That(At(l.at, 2), Is.True, l.name + " can be reached");
            foreach (var t in ValleyLayout.Trails) Assert.That(At(t.Points[t.Points.Count - 2], 4), Is.True, "the end of " + t.name + " can be reached");
            foreach (var h in Offroad.Salvage.ScrapSites.HeapSpots) if (h.at.x > X0 && h.at.x < X1) Assert.That(At(h.at, 8), Is.True, h.name + " can be reached");

            // Straight lines of 60 m off the roads: how many are clear of anything solid?
            var r = new System.Random(5);
            int lines = 0, clear = 0;
            while (lines < 400)
            {
                var p = new Vector2(1100f + (float)r.NextDouble() * 480f, 200f + (float)r.NextDouble() * 800f);
                if (SandboxWorld.Overgrown(p.x, p.y) < 0.35f) continue;
                float a = (float)r.NextDouble() * 6.283f; bool ok = true;
                for (int k = 0; k < 60 && ok; k++) { int x = (int)(p.x + Mathf.Cos(a) * k) - X0, z = (int)(p.y + Mathf.Sin(a) * k) - Z0; ok = x >= 0 && z >= 0 && x < X1 - X0 && z < Z1 - Z0 && !no[x, z]; }
                lines++; if (ok) clear++;
            }
            Debug.Log($"[Trails] from overgrown ground, {100f * clear / lines:0}% of straight 60 m lines are clear of anything solid");
            Assert.That(clear / (float)lines, Is.LessThan(0.45f), "cutting straight across should usually be stopped by something");
        }

        (Vector2 from, Vector2 dir) Thicket()
        {
            var main = ValleyLayout.Trails[0].Points;
            (Vector2, Vector2) best = default; float most = -1f;
            for (int i = 20; i < main.Count - 20; i++)
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector2 d = (main[i + 1] - main[i]).normalized, n = new Vector2(-d.y, d.x) * s;
                    float sum = 0f;
                    for (int k = 4; k < 45; k += 4) sum += SandboxWorld.Overgrown(main[i].x + n.x * k, main[i].y + n.y * k);
                    if (sum > most) { most = sum; best = (main[i], n); }
                }
            return best;
        }

        // ------------------------------------------------------------ driving

        void Put(Vector2 p, Vector2 d)
        {
            var at = new Vector3(p.x, 0f, p.y);
            truck.TeleportTo(new Vector3(p.x, DeformableTerrain.HeightAt(at, 0f) + 0.6f, p.y), Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg);
        }

        void Steer(IReadOnlyList<Vector2> line, ref int at, float kmh)
        {
            var p = new Vector2(rb.position.x, rb.position.z);
            while (at < line.Count - 1 && (line[at] - p).magnitude < 8f) at++;
            Vector3 to = truck.transform.InverseTransformPoint(new Vector3(line[at].x, rb.position.y, line[at].y));
            input.ScriptSteer = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * 2f, -1f, 1f);
            input.ScriptThrottle = truck.SpeedKmh < kmh ? 0.7f : 0f;
        }

        static IEnumerator Wait(float seconds) { float end = Time.time + seconds; while (Time.time < end) yield return new WaitForFixedUpdate(); }

        // ------------------------------------------------------------ pictures

        static void Along(string name, IReadOnlyList<Vector2> p, int i) => Eye(name, p[i], p[Mathf.Min(i + 5, p.Count - 1)], 2.6f);

        static void Eye(string name, Vector2 from, Vector2 at, float up)
            => View(name, new Vector3(from.x, DeformableTerrain.HeightAt(new Vector3(from.x, 0f, from.y), 0f) + up, from.y), new Vector3(at.x, DeformableTerrain.HeightAt(new Vector3(at.x, 0f, at.y), 0f) + 1f, at.y));

        static void View(string name, Vector3 from, Vector3 at)
        {
            var cam = Camera.main;
            var chase = cam.GetComponent<ChaseCamera>();
            if (chase != null) chase.enabled = false;
            cam.transform.position = from;
            cam.transform.LookAt(at);
            NatureView.Instance.DrawFor(from); GroundCover.Instance.DrawFor(from, 400);
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            RenderTexture.active = null;
            Save(name, tex);
            rt.Release();
        }

        static void Save(string name, Texture2D tex)
        {
            tex.Apply();
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../logs/shots"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }

        /// <summary>A plan of it all from above, one dot a metre, north up.</summary>
        void Map()
        {
            int w = 900, h = 1900; float x0 = 900f;
            var px = new Color[w * h];
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    ValleyLayout.Sample(x0 + x, z, out float y, out var soil);
                    float y2 = ValleyLayout.Height(x0 + x + 2f, z + 2f);
                    string s = soil.ToString();
                    Color c = s.Contains("Gravel") ? new Color(0.72f, 0.7f, 0.66f) : s.Contains("Hard") || s.Contains("Pave") ? new Color(0.78f, 0.68f, 0.5f) : s.Contains("Dirt") ? new Color(0.62f, 0.48f, 0.32f)
                            : s.Contains("Mud") ? new Color(0.35f, 0.25f, 0.17f) : s.Contains("Clay") ? new Color(0.6f, 0.38f, 0.25f) : s.Contains("Sand") ? new Color(0.88f, 0.8f, 0.6f) : new Color(0.6f, 0.72f, 0.42f);
                    if (Mathf.Abs(z - ValleyLayout.RiverZ(x0 + x)) < 66f) c = new Color(0.35f, 0.55f, 0.7f);
                    px[z * w + x] = c * Mathf.Clamp(1f + (y - y2) * 0.35f, 0.6f, 1.3f);
                }
            foreach (var t in wild.Things)
            {
                int cx = Mathf.RoundToInt(t.pos.x - x0), cz = Mathf.RoundToInt(t.pos.z);
                int r = t.kind == WildKind.Tree ? 2 : t.kind == WildKind.Brush ? 0 : 1;
                Color c = t.kind == WildKind.Tree ? new Color(0.08f, 0.28f, 0.1f) : t.kind == WildKind.Brush ? new Color(0.3f, 0.5f, 0.2f) : t.kind == WildKind.Log ? new Color(0.35f, 0.2f, 0.08f) : new Color(0.3f, 0.3f, 0.32f);
                for (int i = -r; i <= r; i++) for (int k = -r; k <= r; k++) if (cx + i >= 0 && cx + i < w && cz + k >= 0 && cz + k < h) px[(cz + k) * w + cx + i] = c;
            }
            for (int z = -70; z <= 70; z++) for (int x = -4; x <= 4; x++) px[((int)ValleyLayout.RiverZ(1300f) + z) * w + 400 + x] = new Color(0.8f, 0.8f, 0.8f);
            foreach (var b in ValleyLayout.BrokenSpots) for (int i = -7; i <= 7; i++) for (int k = -7; k <= 7; k++) if (Mathf.Abs(Mathf.Abs(i) - Mathf.Abs(k)) < 2) px[((int)b.at.y + k) * w + (int)(b.at.x - x0) + i] = Color.red;
            foreach (var s in Offroad.Salvage.ScrapSites.HeapSpots) if (s.at.x > x0 + 5f && s.at.x < x0 + w - 5f) for (int i = -4; i <= 4; i++) for (int k = -4; k <= 4; k++) px[((int)s.at.y + k) * w + (int)(s.at.x - x0) + i] = new Color(1f, 0.55f, 0f);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.SetPixels(px);
            Save("trail_map", tex);
        }
    }
}
