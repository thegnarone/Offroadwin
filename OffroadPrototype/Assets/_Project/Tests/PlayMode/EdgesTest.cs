using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Terrain;
using Offroad.UI;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// Hard edges: every leg has real drop-offs, more of them up the valley, none of them on the ways through, and
    /// no tile seam is cracked by one. Finds the best of them itself and takes their picture (logs/shots, edge_).
    /// </summary>
    public class EdgesTest
    {
        static float H(float x, float z) => DeformableTerrain.HeightAt(new Vector3(x, 0f, z), float.NaN);

        [UnityTest, Timeout(1200000)]
        public IEnumerator LandHasHardEdges()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return new WaitForSeconds(2f);
            Debug.Log($"[Edges] load {SandboxWorld.LastBuildSeconds:0.0} s, {SandboxWorld.TreeCount} trees, {SandboxWorld.RockCount} rocks");

            var share = new float[8];
            for (int leg = 0; leg < 8; leg++)
            {
                // Every 8 m: how far does the ground drop within 4 m?
                var best = new List<(float drop, Vector2 at, Vector2 down)>();
                int n = 0, sheer = 0; float most = 0f;
                for (float x = Mathf.Max(1150f, leg * 1500f); x < Mathf.Min(11900f, (leg + 1) * 1500f); x += 8f)
                    for (float z = ValleyLayout.SouthEdge(x) + 25f; z < ValleyLayout.NorthEdge(x) - 25f; z += 8f)
                    {
                        ValleyLayout.RiverShape(x, out float hw, out _, out _, out float run);
                        bool river = Mathf.Abs(z - ValleyLayout.RiverZ(x)) < (hw + run + 10f) * ValleyLayout.RiverSkew(x);
                        float dx = H(x + 2f, z) - H(x - 2f, z), dz = H(x, z + 2f) - H(x, z - 2f), drop = Mathf.Sqrt(dx * dx + dz * dz);
                        if (river) continue;
                        n++;
                        if (drop < 4.5f) continue;   // 48 degrees
                        sheer++;
                        most = Mathf.Max(most, drop);
                        var down = new Vector2(-dx, -dz).normalized;
                        float whole = H(x - down.x * 7f, z - down.y * 7f) - H(x + down.x * 7f, z + down.y * 7f);
                        best.Add((whole, new Vector2(x, z), down));
                    }
                share[leg] = 100f * sheer / n;
                best = best.OrderByDescending(b => b.drop).ToList();
                Debug.Log($"[Edges] leg {leg + 1}: {share[leg]:0.0}% of the land is a cliff; biggest {(best.Count > 0 ? best[0].drop : 0f):0} m, steepest {Mathf.Atan(most / 4f) * Mathf.Rad2Deg:0} degrees" + (best.Count > 0 ? $" at ({best[0].at.x:0}, {best[0].at.y:0})" : ""));
                Assert.That(sheer, Is.GreaterThan(10), $"leg {leg + 1} has no edges");
                var shown = new List<Vector2>();
                foreach (var b in best)
                {
                    if (shown.Count == 2) break;
                    if (shown.Any(s => (s - b.at).magnitude < 250f)) continue;
                    shown.Add(b.at);
                    Vector2 side = new Vector2(-b.down.y, b.down.x), eye = b.at + b.down * 30f + side * 22f;
                    var from = new Vector3(eye.x, 0f, eye.y);
                    from.y = H(eye.x, eye.y) + 2.6f;
                    var at = new Vector3(b.at.x, H(b.at.x, b.at.y) + 1f, b.at.y);
                    from.y = Mathf.Max(from.y, at.y - 9f);
                    NatureTest.Picture($"edge_{leg + 1}{(char)('a' + shown.Count - 1)}", from, at);
                }
                float mx = (Mathf.Max(1150f, leg * 1500f) + (leg + 1) * 1500f) * 0.5f - 350f, mz = ValleyLayout.TrackZ(mx, leg % 2 == 1);
                NatureTest.Picture($"edge_air_{leg + 1}", new Vector3(mx, ValleyLayout.Height(mx, mz) + 110f, mz), new Vector3(mx + 420f, ValleyLayout.Height(mx + 420f, mz), mz + (leg % 2 == 1 ? 120f : -120f)));
            }
            Assert.That(share.Skip(2).Average(), Is.GreaterThan(share.Take(2).Average()), "more of it further up");

            // The banks: where the river has cut straight down.
            int cut = 0, banks = 0; float shotX = 0f;
            for (float x = 1400f; x < 11900f; x += 20f)
                for (int s = -1; s <= 1; s += 2)
                {
                    ValleyLayout.RiverShape(x, out float hw, out float drop, out _, out _);
                    float edge = ValleyLayout.RiverZ(x) + s * (hw + 0.5f) * ValleyLayout.RiverSkew(x), up = ValleyLayout.Height(x, edge + s * (4f + drop * 0.3f)) - ValleyLayout.RiverSurface(x);
                    banks++;
                    if (up < drop * 0.7f) continue;
                    cut++;
                    if (shotX == 0f && x > 3100f && s > 0) shotX = x;
                }
            Debug.Log($"[Edges] {100f * cut / banks:0}% of the river bank is cut steep");
            Assert.That(cut, Is.GreaterThan(banks / 10));
            if (shotX > 0f)
            {
                float rz = ValleyLayout.RiverZ(shotX), y = ValleyLayout.RiverSurface(shotX);
                NatureTest.Picture("edge_bank", new Vector3(shotX - 40f, y + 3f, rz - 10f), new Vector3(shotX + 15f, y + 3f, rz + 60f));
            }

            // A way round everything: along the faint tracks nothing is sheer, and nothing solid stands there.
            foreach (var line in ValleyLayout.Tracks)
                for (int i = 0; i < line.Length - 1; i++)
                    for (float d = 0f; d < (line[i + 1] - line[i]).magnitude; d += 6f)
                    {
                        Vector2 p = Vector2.MoveTowards(line[i], line[i + 1], d), dir = (line[i + 1] - line[i]).normalized;
                        if (Mathf.Abs(p.y - ValleyLayout.RiverZ(p.x)) < 130f || ValleyLayout.InProvingGround(p.x, p.y)) continue;
                        float rise = Mathf.Abs(H(p.x + dir.x * 2f, p.y + dir.y * 2f) - H(p.x - dir.x * 2f, p.y - dir.y * 2f)) / 4f;
                        Assert.That(rise, Is.LessThan(1.2f), $"the track at ({p.x:0}, {p.y:0}) goes over an edge");
                    }

            // No cracks between tiles.
            float worst = 0f; Vector2 where = default;
            foreach (var a in DeformableTerrain.All)
                foreach (var b in DeformableTerrain.All)
                {
                    float size = a.UnityTerrain.terrainData.size.x;
                    Vector3 pa = a.transform.position, pb = b.transform.position;
                    bool east = Mathf.Abs(pb.x - pa.x - size) < 0.1f && Mathf.Abs(pb.z - pa.z) < 0.1f, north = Mathf.Abs(pb.z - pa.z - size) < 0.1f && Mathf.Abs(pb.x - pa.x) < 0.1f;
                    if (!east && !north || b.UnityTerrain.terrainData.size.x != size) continue;
                    for (float t = 1f; t < size; t += 1.5f)
                    {
                        var p = east ? new Vector3(pa.x + size, 0f, pa.z + t) : new Vector3(pa.x + t, 0f, pa.z + size);
                        if (p.x > 11950f || p.z < ValleyLayout.SouthEdge(p.x) || p.z > ValleyLayout.NorthEdge(p.x)) continue;
                        float gap = Mathf.Abs(a.SampleHeight(p) - b.SampleHeight(p));
                        if (gap > worst) { worst = gap; where = new Vector2(p.x, p.z); }
                    }
                }
            Debug.Log($"[Edges] widest crack between tiles on the valley floor: {worst:0.00} m at ({where.x:0}, {where.y:0})");
            Assert.That(worst, Is.LessThan(0.6f));
        }
    }
}
