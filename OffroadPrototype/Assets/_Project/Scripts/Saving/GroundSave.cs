using System.Collections.Generic;
using System.IO;
using Offroad.Terrain;
using UnityEngine;

namespace Offroad.Saving
{
    /// <summary>
    /// The changed ground: ruts, holes, heaps, laid gravel. The ground grid remembers which squares (32 by 32 samples)
    /// anything has ever touched, and only those are written, to the millimetre.
    /// </summary>
    public static class GroundSave
    {
        /// <summary>Write every touched square. Only reads plain arrays, so it can run off the main thread.</summary>
        public static int Write(BinaryWriter w, List<GroundGrid> grids)
        {
            int squares = 0;
            w.Write(grids.Count);
            foreach (var g in grids)
            {
                w.Write(g.Origin.x); w.Write(g.Origin.y); w.Write(g.Res); w.Write(g.AlphaRes); w.Write(g.Layers);
                var hs = Touched(g.TouchedHeights);
                var ps = Touched(g.TouchedPaint);
                w.Write(hs.Count);
                foreach (int b in hs)
                {
                    g.HeightBlock(b, out int x0, out int z0, out int x1, out int z1);
                    float low = float.MaxValue;
                    for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) low = Mathf.Min(low, g.Height[z * g.Res + x]);
                    w.Write(b); w.Write(low);
                    // One kind of number after another: they squash better that way.
                    for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) w.Write((ushort)Mathf.Clamp(Mathf.RoundToInt((g.Height[z * g.Res + x] - low) * 1000f), 0, 65535));
                    for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) w.Write((short)Mathf.Clamp(Mathf.RoundToInt((g.Height[z * g.Res + x] - g.Hardpan[z * g.Res + x]) * 1000f), -32768, 32767));
                    for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) w.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(g.Packed[z * g.Res + x] * 10000f), 0, 65535));
                }
                w.Write(ps.Count);
                foreach (int b in ps)
                {
                    g.PaintBlock(b, out int x0, out int z0, out int x1, out int z1);
                    w.Write(b);
                    for (int l = 0; l < g.Layers; l++)
                        for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) w.Write(g.Alpha[(z * g.AlphaRes + x) * g.Layers + l]);
                    for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) w.Write(g.Soil[z * g.AlphaRes + x]);
                }
                squares += hs.Count + ps.Count;
            }
            return squares;
        }

        static List<int> Touched(bool[] t)
        {
            var l = new List<int>();
            for (int i = 0; i < t.Length; i++) if (t[i]) l.Add(i);
            return l;
        }

        /// <summary>Put it all back and show it. False if it stops at ground this map doesn't have.</summary>
        public static bool Read(BinaryReader r)
        {
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var at = new Vector2(r.ReadSingle(), r.ReadSingle());
                int res = r.ReadInt32(), ar = r.ReadInt32(), layers = r.ReadInt32();
                DeformableTerrain tile = null;
                foreach (var t in DeformableTerrain.All) if (t.Grid != null && (t.Grid.Origin - at).sqrMagnitude < 0.01f) tile = t;
                if (tile == null || tile.Grid.Res != res || tile.Grid.AlphaRes != ar || tile.Grid.Layers != layers)
                {
                    Debug.LogWarning($"[Save] the ground at {at} doesn't fit this map");
                    return false;
                }
                var g = tile.Grid;
                tile.Flush(true);
                int hs = r.ReadInt32();
                for (int k = 0; k < hs; k++)
                {
                    int b = r.ReadInt32();
                    float low = r.ReadSingle();
                    g.HeightBlock(b, out int x0, out int z0, out int x1, out int z1);
                    for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) g.Height[z * res + x] = low + r.ReadUInt16() * 0.001f;
                    for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) g.Hardpan[z * res + x] = g.Height[z * res + x] - r.ReadInt16() * 0.001f;
                    for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) g.Packed[z * res + x] = r.ReadUInt16() * 0.0001f;
                    g.TouchHeights(b);
                    tile.Flush(true);
                }
                int ps = r.ReadInt32();
                for (int k = 0; k < ps; k++)
                {
                    int b = r.ReadInt32();
                    g.PaintBlock(b, out int x0, out int z0, out int x1, out int z1);
                    for (int l = 0; l < layers; l++)
                        for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) g.Alpha[(z * ar + x) * layers + l] = r.ReadByte();
                    for (int z = z0; z < z1; z++) for (int x = x0; x < x1; x++) g.Soil[z * ar + x] = r.ReadByte();
                    g.TouchPaint(b);
                    tile.Flush(true);
                }
            }
            return true;
        }
    }
}
