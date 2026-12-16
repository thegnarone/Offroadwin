using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Offroad.Art.Pickup
{
    /// <summary>
    /// Builds a fictional full-size crew-cab pickup entirely from code: no outside models, no AI service,
    /// no licence. Same method as the mace in Below the Bright (a script writes the mesh), done in C#.
    ///
    /// Proportions match the driving prefab (TruckBuilder): 3.68 m wheelbase, 1.72 m track, 815 mm tyres,
    /// about 6 m long. Origin on the ground under the middle of the wheelbase, +Z forward, +X right.
    ///
    /// Styling is our own: dual round projector lamps under a thin light line, a trapezoid grille with
    /// vertical slats crossed by one body-colour bar, black fender flares, no badges, no lettering.
    ///
    /// Output (menu: Offroad > Art > Build Fictional Pickup Model):
    ///   PickupVisual.prefab   whole truck, every removable panel its own object
    ///   PickupWheel.prefab    one wheel: Tyre and Rim as separate meshes
    ///   Meshes/, Materials/   the generated meshes and HDRP materials
    /// </summary>
    public static class FictionalPickupBuilder
    {
        public const string Root = "Assets/_Project/Art/Vehicles/Pickup";
        public const string PrefabPath = Root + "/PickupVisual.prefab";
        public const string WheelPrefabPath = Root + "/PickupWheel.prefab";

        public const float Wheelbase = 3.68f, Track = 1.72f, TyreRadius = 0.407f, TyreWidth = 0.275f;
        const float FA = Wheelbase / 2f, RA = -Wheelbase / 2f;
        const float ArchR = 0.50f, ArchCY = 0.45f, Belt = 1.36f;

        enum M { Paint, Trim, Chrome, Glass, Tyre, Rim, Lamp, Tail, Amber, Bedliner, Chassis, Plate }

        static readonly (string name, Color color, float smooth, float metal)[] MatDefs =
        {
            ("PickupPaint",    new Color(0.15f, 0.29f, 0.46f), 0.80f, 0.45f),
            ("PickupTrim",     new Color(0.035f, 0.035f, 0.038f), 0.38f, 0f),
            ("PickupChrome",   new Color(0.86f, 0.87f, 0.89f), 0.93f, 1f),
            ("PickupGlass",    new Color(0.02f, 0.028f, 0.035f), 0.97f, 0f),
            ("PickupTyre",     new Color(0.045f, 0.045f, 0.045f), 0.22f, 0f),
            ("PickupRim",      new Color(0.20f, 0.20f, 0.21f), 0.62f, 1f),
            ("PickupLamp",     new Color(0.95f, 0.95f, 0.92f), 0.95f, 0f),
            ("PickupTaillamp", new Color(0.62f, 0.03f, 0.03f), 0.92f, 0f),
            ("PickupAmber",    new Color(0.92f, 0.47f, 0.05f), 0.92f, 0f),
            ("PickupBedliner", new Color(0.06f, 0.06f, 0.065f), 0.12f, 0f),
            ("PickupChassis",  new Color(0.09f, 0.09f, 0.095f), 0.42f, 0.6f),
            ("PickupPlate",    new Color(0.86f, 0.86f, 0.83f), 0.5f, 0f),
        };

        class Part
        {
            public string name;
            public MeshKit kit = new MeshKit();
            public Vector3? hinge;      // pivot for opening; null = centre of the part
            public string group;        // optional holder object
        }

        static List<Part> parts;

        static Part NewPart(string name, Vector3? hinge = null, string group = null)
        {
            var p = new Part { name = name, hinge = hinge, group = group };
            parts.Add(p);
            return p;
        }

        // ================================================================== entry

        [MenuItem("Offroad/Art/Build Fictional Pickup Model")]
        static void BuildMenu()
        {
            var prefab = Build();
            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
        }

        public static GameObject Build()
        {
            EnsureFolder(Root);
            EnsureFolder(Root + "/Meshes");
            EnsureFolder(Root + "/Materials");
            var mats = MakeMaterials();

            parts = new List<Part>();
            BuildBody();
            BuildHood();
            for (int side = -1; side <= 1; side += 2) { BuildDoors(side); BuildLamps(side); BuildRunningBoard(side); }
            BuildTailgate();
            BuildBumpers();
            BuildGrille();
            BuildChassis();
            BuildEngineBay();

            // ---- Wheel: tyre and rim are separate meshes so sizes and types can be swapped ----
            var tyreMesh = SaveMesh(BuildTyre().ToMesh("PickupTyre", Vector3.zero, out var tyreMats), "PickupTyre");
            var rimMesh = SaveMesh(BuildRim().ToMesh("PickupRim", Vector3.zero, out var rimMats), "PickupRim");

            var wheelRoot = new GameObject("PickupWheel");
            AddWheelPieces(wheelRoot.transform, tyreMesh, tyreMats, rimMesh, rimMats, mats);
            PrefabUtility.SaveAsPrefabAsset(wheelRoot, WheelPrefabPath);
            UnityEngine.Object.DestroyImmediate(wheelRoot);

            // ---- Whole truck ----
            var root = new GameObject("PickupVisual");
            var groups = new Dictionary<string, Transform>();
            foreach (var part in parts)
            {
                Bounds b = part.kit.Bounds();
                Vector3 pivot = part.hinge ?? b.center;
                var mesh = SaveMesh(part.kit.ToMesh("Pickup_" + part.name, pivot, out var used), "Pickup_" + part.name);
                var go = new GameObject(part.name);
                Transform parent = root.transform;
                if (part.group != null)
                {
                    if (!groups.TryGetValue(part.group, out parent))
                    {
                        parent = new GameObject(part.group).transform;
                        parent.SetParent(root.transform, false);
                        groups[part.group] = parent;
                    }
                }
                go.transform.SetParent(parent, false);
                go.transform.localPosition = pivot;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = Pick(mats, used);
            }

            var wheels = new GameObject("Wheels").transform;
            wheels.SetParent(root.transform, false);
            foreach (var (name, x, z) in new[] { ("WheelFL", -1f, FA), ("WheelFR", 1f, FA), ("WheelRL", -1f, RA), ("WheelRR", 1f, RA) })
            {
                var w = new GameObject(name).transform;
                w.SetParent(wheels, false);
                w.localPosition = new Vector3(x * Track / 2f, TyreRadius, z);
                // The wheel meshes are made for the right side (rim face toward +X); left wheels turn round.
                if (x < 0) w.localRotation = Quaternion.Euler(0f, 180f, 0f);
                AddWheelPieces(w, tyreMesh, tyreMats, rimMesh, rimMats, mats);
            }

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            int tris = 0;
            foreach (var p in parts) tris += p.kit.TriangleCount;
            Debug.Log($"Fictional pickup built: {parts.Count} body parts, {tris} body triangles, wheel {tyreMesh.triangles.Length / 3 + rimMesh.triangles.Length / 3} triangles each. {PrefabPath}");
            return prefab;
        }

        static void AddWheelPieces(Transform parent, Mesh tyre, int[] tyreMats, Mesh rim, int[] rimMats, Material[] mats)
        {
            var t = new GameObject("Tyre");
            t.transform.SetParent(parent, false);
            t.AddComponent<MeshFilter>().sharedMesh = tyre;
            t.AddComponent<MeshRenderer>().sharedMaterials = Pick(mats, tyreMats);
            var r = new GameObject("Rim");
            r.transform.SetParent(parent, false);
            r.AddComponent<MeshFilter>().sharedMesh = rim;
            r.AddComponent<MeshRenderer>().sharedMaterials = Pick(mats, rimMats);
        }

        static Material[] Pick(Material[] mats, int[] used)
        {
            var r = new Material[used.Length];
            for (int i = 0; i < used.Length; i++) r[i] = mats[used[i]];
            return r;
        }

        // ================================================================== shared shapes

        /// <summary>Body side surface: tucks in very slightly toward the top, like a real truck's side.</summary>
        static float XOut(float y) => 0.995f + (1.0f - y) * 0.02f;

        /// <summary>Cab glass-house half width at height y (narrower at the roof).</summary>
        static float HW(float y) => 0.95f - 0.11f * (y - Belt) / 0.6f;

        static readonly Vector2[] FenderTop =
        {
            new(2.86f, 1.215f), new(2.845f, 1.243f), new(2.79f, 1.264f), new(2.5f, 1.282f),
            new(2.0f, 1.305f), new(1.5f, 1.326f), new(0.99f, 1.345f),
        };

        static float FenderTopY(float z)
        {
            if (z >= FenderTop[0].x) return FenderTop[0].y;
            for (int i = 0; i < FenderTop.Length - 1; i++)
            {
                Vector2 a = FenderTop[i], b = FenderTop[i + 1];
                if (z <= a.x && z >= b.x) return Mathf.Lerp(a.y, b.y, (a.x - z) / (a.x - b.x));
            }
            return FenderTop[FenderTop.Length - 1].y;
        }

        /// <summary>Side outline (z, y) of a panel from zBack to zFront with a wheel arch cut out of its bottom.</summary>
        static List<Vector2> ArchPanel(float zBack, float zFront, float yBot, float archZ, IList<Vector2> topFrontToBack)
        {
            var pts = new List<Vector2> { new(zBack, yBot) };
            float a0 = Mathf.Asin((yBot - ArchCY) / ArchR);
            const int n = 20;
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.Lerp(Mathf.PI - a0, a0, i / (float)n);
                pts.Add(new Vector2(archZ + ArchR * Mathf.Cos(a), ArchCY + ArchR * Mathf.Sin(a)));
            }
            pts.Add(new Vector2(zFront, yBot));
            pts.AddRange(topFrontToBack);
            return pts;
        }

        /// <summary>Extrudes a side outline (z, y) from an inner x to the body side surface.</summary>
        static void SidePanel(MeshKit k, IList<Vector2> zy, int side, float xIn, float outerInset, M mat)
        {
            k.Loft(zy, 2, (s, p) => new Vector3(side * (s == 0 ? xIn : XOut(p.y) - outerInset), p.y, p.x), (int)mat);
        }

        /// <summary>A pressed crease running along the body side, one piece per panel so it stays with doors.</summary>
        static void Swage(MeshKit k, int side, float z0, float z1)
        {
            var prof = new List<Vector2> { new(z0, 1.082f), new(z1, 1.082f), new(z1, 1.098f), new(z0, 1.098f) };
            k.Loft(prof, 2, (s, p) => new Vector3(side * (s == 0 ? XOut(p.y) - 0.01f : XOut(p.y) + (p.y > 1.09f ? 0.006f : 0.002f)), p.y, p.x), (int)M.Paint);
        }

        /// <summary>Black arch trim swept around a wheel arch.</summary>
        static void Flare(MeshKit k, int side, float archZ, float yBot)
        {
            var prof = new List<Vector2> { new(-0.005f, -0.03f), new(0.065f, -0.03f), new(0.065f, 0.022f), new(0.05f, 0.045f), new(0.0f, 0.05f), new(-0.005f, 0.035f) };
            float a0 = Mathf.Asin((yBot - ArchCY) / ArchR);
            const int S = 24;
            k.Loft(prof, S, (s, p) =>
            {
                float a = Mathf.Lerp(Mathf.PI - a0, a0, s / (float)(S - 1));
                float r = ArchR + p.x;
                float y = ArchCY + r * Mathf.Sin(a);
                return new Vector3(side * (XOut(y) + p.y), y, archZ + r * Mathf.Cos(a));
            }, (int)M.Trim);
        }

        // ---- cab glass-house outline (side view), filleted at the roof corners ----
        static readonly Vector2 GA = new(0.98f, Belt), GB = new(0.28f, 1.925f), GC = new(-1.03f, 1.95f), GD = new(-1.10f, Belt);
        const float GBev = 0.035f, GCrown = 0.025f;
        static readonly Vector2 CabCentre = new(-0.05f, 1.45f);

        static List<Vector2> GlassHouseOutline()
        {
            var pts = new List<Vector2> { GA, Vector2.Lerp(GA, GB, 0.33f), Vector2.Lerp(GA, GB, 0.66f) };
            Fillet(pts, GA, GB, GC, 0.15f);
            pts.Add(Vector2.Lerp(GB, GC, 0.35f)); pts.Add(Vector2.Lerp(GB, GC, 0.6f));
            Fillet(pts, GB, GC, GD, 0.12f);
            pts.Add(Vector2.Lerp(GC, GD, 0.6f));
            pts.Add(GD);
            return pts;
        }

        static void Fillet(List<Vector2> pts, Vector2 p0, Vector2 c, Vector2 p2, float d, int steps = 7)
        {
            Vector2 s = c + (p0 - c).normalized * d, e = c + (p2 - c).normalized * d;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                pts.Add((1 - t) * (1 - t) * s + 2 * (1 - t) * t * c + t * t * e);
            }
        }

        static Vector2 OutlineNormal(IList<Vector2> o, int i)
        {
            Vector2 t = o[Mathf.Min(i + 1, o.Count - 1)] - o[Mathf.Max(i - 1, 0)];
            var n = new Vector2(t.y, -t.x).normalized;
            if (Vector2.Dot(n, o[i] - CabCentre) < 0) n = -n;
            return n;
        }

        /// <summary>A point on the cab glass-house top surface. c in [-1,1] runs across the roof; |c| from 1 to 2 rolls over the bevel onto the side.</summary>
        static Vector3 GHPoint(Vector2 P, Vector2 n, float c, float lift = 0f)
        {
            float hw = HW(P.y);
            float ac = Mathf.Abs(c), sg = Mathf.Sign(c);
            if (ac <= 1f)
            {
                Vector2 zy = P + n * (GCrown * (1 - c * c) + lift);
                return new Vector3(c * (hw - GBev), zy.y, zy.x);
            }
            float phi = (ac - 1f) * Mathf.PI * 0.5f;
            Vector2 q = P - n * GBev * (1 - Mathf.Cos(phi)) + n * lift;
            return new Vector3(sg * (hw - GBev + GBev * Mathf.Sin(phi) + lift), q.y, q.x);
        }

        static float WindshieldZ(float y) => GA.x + (GB.x - GA.x) * (y - GA.y) / (GB.y - GA.y);
        static float BackLineZ(float y) => GD.x + (GC.x - GD.x) * (y - GD.y) / (GC.y - GD.y);

        // ================================================================== body

        static void BuildBody()
        {
            var body = NewPart("Body");
            var k = body.kit;

            // ---- glass-house: roof, windshield frame and back panel as one smooth surface ----
            var o = GlassHouseOutline();
            float[] cols = { -2f, -1.66f, -1.33f, -1f, -0.75f, -0.5f, -0.25f, 0f, 0.25f, 0.5f, 0.75f, 1f, 1.33f, 1.66f, 2f };
            var g = new Vector3[o.Count, cols.Length];
            for (int i = 0; i < o.Count; i++)
            {
                var n = OutlineNormal(o, i);
                for (int j = 0; j < cols.Length; j++) g[i, j] = GHPoint(o[i], n, cols[j]);
            }
            k.Surface(g, new Vector3(0, 1.45f, -0.05f), (int)M.Paint);

            // glass-house sides
            for (int side = -1; side <= 1; side += 2)
            {
                var pts = new List<Vector3>();
                for (int i = 0; i < o.Count; i++)
                {
                    var n = OutlineNormal(o, i);
                    Vector2 q = o[i] - n * GBev;
                    pts.Add(new Vector3(side * HW(o[i].y), q.y, q.x));
                }
                k.Polygon(pts, new Vector3(side, 0, 0), (int)M.Paint);

                // black B-pillar between the door windows
                float x0 = HW(1.4f) + 0.005f, x1 = HW(1.88f) + 0.005f;
                k.Polygon(new List<Vector3>
                {
                    new(side * x0, 1.40f, -0.012f), new(side * x0, 1.40f, -0.133f),
                    new(side * x1, 1.88f, -0.133f), new(side * x1, 1.88f, -0.012f),
                }, new Vector3(side, 0, 0), (int)M.Trim);
            }

            // windshield and back glass, each on a rubber surround
            GlassOnLine(k, GA, GB, 0.03f, 0.82f, 0.94f, 0.004f, M.Trim, 1);
            GlassOnLine(k, GA, GB, 0.05f, 0.80f, 0.90f, 0.008f, M.Glass, 1);
            GlassOnLine(k, GD, GC, 0.07f, 0.75f, 0.66f, 0.004f, M.Trim, -1);
            GlassOnLine(k, GD, GC, 0.10f, 0.72f, 0.62f, 0.008f, M.Glass, -1);
            // sliding back window frame bars
            foreach (float cx in new[] { -0.2f, 0.2f })
                GlassOnLine(k, GD, GC, 0.10f, 0.72f, cx + 0.012f, 0.011f, M.Trim, -1, cx - 0.012f);

            // three amber roof marker lamps
            foreach (float x in new[] { -0.3f, 0f, 0.3f })
            {
                float z = 0.06f;
                float yLine = GB.y + (GC.y - GB.y) * (GB.x - z) / (GB.x - GC.x);
                float c = x / (HW(yLine) - GBev);
                float y = yLine + GCrown * (1 - c * c);
                k.ChamferBox(new Vector3(x, y + 0.006f, z), new Vector3(0.07f, 0.022f, 0.035f), 0.008f, (int)M.Amber);
            }

            for (int side = -1; side <= 1; side += 2)
            {
                // front fender
                var fTop = new List<Vector2>(FenderTop);
                var fender = ArchPanel(0.99f, 2.86f, 0.56f, FA, fTop);
                // lower front corner cut back on a slant so it hides behind the wrapped bumper
                int fc = fender.IndexOf(new Vector2(2.86f, 0.56f));
                fender[fc] = new Vector2(2.66f, 0.56f);
                fender.Insert(fc + 1, new Vector2(2.86f, 0.80f));
                SidePanel(k, fender, side, 0.90f, 0f, M.Paint);
                Swage(k, side, 1.0f, 2.80f);
                Flare(k, side, FA, 0.56f);
                // amber side marker near the front
                k.Box(new Vector3(side * (XOut(1.12f) + 0.003f), 1.12f, 2.73f), new Vector3(0.008f, 0.03f, 0.09f), (int)M.Amber);

                // bed side
                var bTop = new List<Vector2> { new(-1.165f, 1.36f), new(-2.80f, 1.36f), new(-2.855f, 1.348f), new(-2.87f, 1.325f) };
                SidePanel(k, ArchPanel(-2.87f, -1.165f, 0.60f, RA, bTop), side, 0.93f, 0f, M.Paint);
                Flare(k, side, RA, 0.60f);
                Swage(k, side, -2.85f, -1.17f);

                // black rocker under the doors
                k.Loft(new List<Vector2> { new(-1.33f, 0.44f), new(1.33f, 0.44f), new(1.33f, 0.535f), new(-1.33f, 0.535f) }, 2,
                       (s, p) => new Vector3(side * (s == 0 ? 0.90f : XOut(p.y) - 0.01f), p.y, p.x), (int)M.Trim);

                // bed wheel tub
                var tub = new List<Vector2>();
                for (int i = 0; i <= 12; i++)
                {
                    float a = Mathf.PI * i / 12f;
                    tub.Add(new Vector2(RA + 0.46f * Mathf.Cos(a), 0.95f + 0.27f * Mathf.Sin(a)));
                }
                k.Loft(tub, 2, (s, p) => new Vector3(side * (s == 0 ? 0.62f : 0.93f), p.y, p.x), (int)M.Bedliner);
            }

            // front fascia behind grille and lamps
            k.Box(new Vector3(0, 0.985f, 2.86f), new Vector3(1.80f, 0.50f, 0.03f), (int)M.Paint);
            // cab: dark inner block (seen when a door is off), panel behind the rear doors
            k.Box(new Vector3(0, 0.93f, -0.0775f), new Vector3(1.85f, 0.86f, 2.105f), (int)M.Trim);
            k.Box(new Vector3(0, 0.96f, -1.15f), new Vector3(1.86f, 0.80f, 0.03f), (int)M.Paint);
            // bed
            k.Box(new Vector3(0, 0.925f, -2.0175f), new Vector3(1.86f, 0.05f, 1.705f), (int)M.Bedliner);
            k.Box(new Vector3(0, 1.155f, -1.19f), new Vector3(1.86f, 0.41f, 0.05f), (int)M.Paint);
        }

        /// <summary>
        /// Glass (or its surround) lying on a straight line of the glass-house between P0 and P1.
        /// u0..u1 along the line, c from -cMax..cMax across (or cMin..cMax when cMin is given).
        /// </summary>
        static void GlassOnLine(MeshKit k, Vector2 P0, Vector2 P1, float u0, float u1, float cMax, float lift, M mat, int _, float cMin = float.NaN)
        {
            if (float.IsNaN(cMin)) cMin = -cMax;
            Vector2 t = P1 - P0;
            var n = new Vector2(t.y, -t.x).normalized;
            Vector2 mid = (P0 + P1) * 0.5f;
            if (Vector2.Dot(n, mid - CabCentre) < 0) n = -n;
            const int R = 5, C = 11;
            var g = new Vector3[R, C];
            for (int i = 0; i < R; i++)
                for (int j = 0; j < C; j++)
                {
                    Vector2 P = Vector2.Lerp(P0, P1, Mathf.Lerp(u0, u1, i / (float)(R - 1)));
                    float c = Mathf.Lerp(cMin, cMax, j / (float)(C - 1));
                    g[i, j] = GHPoint(P, n, c, lift);
                }
            k.Surface(g, new Vector3(0, 1.45f, -0.05f), (int)mat);
        }

        // ================================================================== hood

        static float HoodEdgeY(float z) => FenderTopY(Mathf.Min(z, 2.79f)) - Mathf.Max(0f, z - 2.79f) * 0.4f;

        static void BuildHood()
        {
            var hood = NewPart("Hood", hinge: new Vector3(0, HoodEdgeY(1.0f) + 0.004f, 1.0f));
            var k = hood.kit;
            float[] zs = { 1.0f, 1.12f, 1.3f, 1.5f, 1.7f, 1.9f, 2.1f, 2.3f, 2.5f, 2.65f, 2.75f, 2.82f, 2.845f, 2.862f, 2.872f, 2.876f };
            float[] dzy = { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, -0.018f, -0.045f, -0.08f };
            float[] xs = { -0.89f, -0.888f, -0.875f, -0.84f, -0.75f, -0.6f, -0.48f, -0.40f, -0.32f, -0.16f, 0f, 0.16f, 0.32f, 0.40f, 0.48f, 0.6f, 0.75f, 0.84f, 0.875f, 0.888f, 0.89f };
            var top = new Vector3[zs.Length, xs.Length];
            var under = new Vector3[zs.Length, xs.Length];
            for (int i = 0; i < zs.Length; i++)
                for (int j = 0; j < xs.Length; j++)
                {
                    float x = xs[j], z = zs[i];
                    float lip = Mathf.Abs(x) >= 0.889f ? -0.03f : 0f;
                    float crown = 0.035f * (1f - (x / 0.89f) * (x / 0.89f));
                    // raised centre section, fading in behind the cowl and out before the nose
                    float bulgeX = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.36f, 0.46f, Mathf.Abs(x)));
                    float bulgeZ = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.0f, 1.25f, z)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.55f, 2.8f, z)));
                    float y = HoodEdgeY(z) + 0.004f + crown + 0.022f * bulgeX * bulgeZ + dzy[i] + lip;
                    top[i, j] = new Vector3(x, y, z);
                    under[i, j] = new Vector3(x * 0.995f, y - 0.012f, z - 0.004f);
                }
            k.Surface(top, new Vector3(0, 0.3f, 1.9f), (int)M.Paint);
            k.Surface(under, new Vector3(0, 3f, 1.9f), (int)M.Paint);
        }

        // ================================================================== doors (with their glass and mirror)

        static List<Vector2> WindowOutline(bool front, float grow)
        {
            float yb = 1.425f - grow, yt = 1.86f + grow;
            if (front)
            {
                float zr = -0.03f + grow;
                return new List<Vector2> { new(WindshieldZ(yb) - 0.10f + grow, yb), new(zr, yb), new(zr, yt), new(WindshieldZ(yt) - 0.10f + grow, yt) };
            }
            float zf = -0.115f - grow;
            return new List<Vector2> { new(zf, yb), new(BackLineZ(yb) + 0.10f - grow, yb), new(BackLineZ(yt) + 0.10f - grow, yt), new(zf, yt) };
        }

        static void SideGlass(MeshKit k, int side, bool front)
        {
            foreach (var (grow, lift, mat) in new[] { (0.018f, 0.004f, M.Trim), (0f, 0.008f, M.Glass) })
            {
                var pts = new List<Vector3>();
                foreach (var p in WindowOutline(front, grow)) pts.Add(new Vector3(side * (HW(p.y) + lift), p.y, p.x));
                k.Polygon(pts, new Vector3(side, 0.1f, 0), (int)mat);
            }
        }

        static void BuildDoors(int side)
        {
            string s = side < 0 ? "L" : "R";

            // front door, hinged at its front edge
            var fd = NewPart("DoorF" + s, hinge: new Vector3(side * 0.995f, 0.95f, 0.975f));
            var k = fd.kit;
            k.Loft(new List<Vector2> { new(-0.025f, 0.53f), new(0.93f, 0.53f), new(0.975f, 0.58f), new(0.975f, Belt), new(-0.025f, Belt) }, 2,
                   (st, p) => new Vector3(side * (st == 0 ? 0.935f : XOut(p.y) - 0.003f), p.y, p.x), (int)M.Paint);
            DoorHandle(k, side, 0.10f);
            Swage(k, side, -0.022f, 0.972f);
            SideGlass(k, side, true);
            // tow-style mirror on an arm
            k.Box(new Vector3(side * 1.035f, 1.43f, 0.885f), new Vector3(0.09f, 0.05f, 0.06f), (int)M.Trim);
            var mprof = new List<Vector2> { new(1.07f, 1.36f), new(1.25f, 1.36f), new(1.275f, 1.385f), new(1.275f, 1.60f), new(1.25f, 1.625f), new(1.07f, 1.625f), new(1.055f, 1.60f), new(1.055f, 1.385f) };
            k.Loft(mprof, 2, (st, p) => new Vector3(side * p.x, p.y, st == 0 ? 0.80f : 0.91f), (int)M.Trim);
            k.Polygon(new List<Vector3> { new(side * 1.075f, 1.38f, 0.797f), new(side * 1.255f, 1.38f, 0.797f), new(side * 1.255f, 1.605f, 0.797f), new(side * 1.075f, 1.605f, 0.797f) },
                      new Vector3(0, 0, -1), (int)M.Chrome);

            // rear door, hinged at its front edge
            var rd = NewPart("DoorR" + s, hinge: new Vector3(side * 0.995f, 0.95f, -0.035f));
            k = rd.kit;
            k.Loft(new List<Vector2> { new(-1.135f, 0.56f), new(-1.10f, 0.53f), new(-0.035f, 0.53f), new(-0.035f, Belt), new(-1.135f, Belt) }, 2,
                   (st, p) => new Vector3(side * (st == 0 ? 0.935f : XOut(p.y) - 0.003f), p.y, p.x), (int)M.Paint);
            DoorHandle(k, side, -0.96f);
            Swage(k, side, -1.132f, -0.038f);
            SideGlass(k, side, false);
        }

        static void DoorHandle(MeshKit k, int side, float zc)
        {
            var prof = new List<Vector2> { new(zc - 0.085f, 1.205f), new(zc + 0.085f, 1.205f), new(zc + 0.095f, 1.222f), new(zc + 0.085f, 1.24f), new(zc - 0.085f, 1.24f), new(zc - 0.095f, 1.222f) };
            k.Loft(prof, 2, (s, p) => new Vector3(side * (s == 0 ? XOut(p.y) - 0.01f : XOut(p.y) + 0.014f), p.y, p.x), (int)M.Trim);
        }

        // ================================================================== tailgate

        static void BuildTailgate()
        {
            var tg = NewPart("Tailgate", hinge: new Vector3(0, 0.62f, -2.86f));
            var k = tg.kit;
            k.ChamferBox(new Vector3(0, 0.99f, -2.86f), new Vector3(1.85f, 0.74f, 0.05f), 0.012f, (int)M.Paint);
            k.Box(new Vector3(0, 1.367f, -2.86f), new Vector3(1.85f, 0.014f, 0.056f), (int)M.Trim);     // top cap
            k.ChamferBox(new Vector3(0, 1.295f, -2.887f), new Vector3(0.26f, 0.055f, 0.008f), 0.01f, (int)M.Trim);  // handle
            // pressed horizontal swage line across the gate
            k.ChamferBox(new Vector3(0, 1.03f, -2.887f), new Vector3(1.70f, 0.035f, 0.006f), 0.006f, (int)M.Paint);
        }

        // ================================================================== bumpers

        static float Wrap(float x) { float a = Mathf.Abs(x); return a > 0.78f ? 0.16f * Mathf.Pow((a - 0.78f) / 0.25f, 2f) : 0f; }

        static void BuildBumpers()
        {
            float[] xs = { -1.03f, -0.98f, -0.92f, -0.85f, -0.78f, 0.78f, 0.85f, 0.92f, 0.98f, 1.03f };

            var fb = NewPart("BumperFront");
            var k = fb.kit;
            var fprof = new List<Vector2> { new(2.84f, 0.48f), new(2.97f, 0.49f), new(3.0f, 0.56f), new(3.0f, 0.70f), new(2.97f, 0.78f), new(2.84f, 0.79f) };
            k.Loft(fprof, xs.Length, (s, p) => new Vector3(xs[s], p.y, p.x - Wrap(xs[s])), (int)M.Chassis);
            for (int side = -1; side <= 1; side += 2)
            {
                // fog lamps and tow hooks
                k.Lathe(new List<Vector2> { new(0f, 0f), new(0.008f, 0f), new(0.008f, 0.05f), new(0f, 0.052f) }, 20, new Vector3(side * 0.70f, 0.63f, 3.0f), Vector3.forward, (int)M.Chrome);
                k.Lathe(new List<Vector2> { new(0f, 0f), new(0.011f, 0f), new(0.011f, 0.036f), new(0f, 0.036f) }, 20, new Vector3(side * 0.70f, 0.63f, 3.0f), Vector3.forward, (int)M.Lamp);
                k.ChamferBox(new Vector3(side * 0.42f, 0.50f, 3.02f), new Vector3(0.04f, 0.06f, 0.09f), 0.012f, (int)M.Trim);
            }
            k.Box(new Vector3(0, 0.40f, 2.62f), new Vector3(1.1f, 0.03f, 0.6f), (int)M.Chassis);   // skid plate

            var rb = NewPart("BumperRear");
            k = rb.kit;
            float[] rxs = { -1.0f, -0.95f, -0.9f, -0.84f, -0.78f, 0.78f, 0.84f, 0.9f, 0.95f, 1.0f };
            var rprof = new List<Vector2> { new(-2.86f, 0.50f), new(-2.97f, 0.51f), new(-3.0f, 0.56f), new(-3.0f, 0.70f), new(-2.97f, 0.745f), new(-2.86f, 0.75f) };
            k.Loft(rprof, rxs.Length, (s, p) => new Vector3(rxs[s], p.y, p.x + Wrap(rxs[s] * 1.03f)), (int)M.Chrome);
            k.Box(new Vector3(0, 0.751f, -2.92f), new Vector3(0.6f, 0.006f, 0.11f), (int)M.Trim);       // step pad
            k.Box(new Vector3(0, 0.625f, -3.001f), new Vector3(0.34f, 0.16f, 0.004f), (int)M.Trim);     // plate recess
            k.Box(new Vector3(0, 0.625f, -3.004f), new Vector3(0.305f, 0.13f, 0.004f), (int)M.Plate);   // blank plate
            k.Box(new Vector3(0, 0.47f, -2.97f), new Vector3(0.07f, 0.07f, 0.16f), (int)M.Chassis);     // hitch receiver
        }

        // ================================================================== grille

        static void BuildGrille()
        {
            var gr = NewPart("Grille");
            var k = gr.kit;
            // dark backing
            k.Loft(new List<Vector2> { new(-0.50f, 0.80f), new(0.50f, 0.80f), new(0.56f, 1.20f), new(-0.56f, 1.20f) }, 2,
                   (s, p) => new Vector3(p.x, p.y, s == 0 ? 2.874f : 2.879f), (int)M.Trim);
            // vertical slats
            for (int i = -5; i <= 5; i++)
                k.Box(new Vector3(i * 0.088f, 1.0f, 2.892f), new Vector3(0.016f, 0.39f, 0.026f), (int)M.Chassis);
            // frame
            k.ChamferBox(new Vector3(0, 1.218f, 2.896f), new Vector3(1.19f, 0.036f, 0.04f), 0.01f, (int)M.Chrome);
            k.ChamferBox(new Vector3(0, 0.782f, 2.896f), new Vector3(1.07f, 0.036f, 0.04f), 0.01f, (int)M.Chrome);
            for (int side = -1; side <= 1; side += 2)
            {
                var bar = new List<Vector2> { new(side * 0.49f, 0.765f), new(side * 0.527f, 0.765f), new(side * 0.597f, 1.236f), new(side * 0.56f, 1.236f) };
                k.Loft(bar, 2, (s, p) => new Vector3(p.x, p.y, s == 0 ? 2.876f : 2.916f), (int)M.Chrome);
            }
            // one thick body-colour bar across the middle
            k.ChamferBox(new Vector3(0, 1.0f, 2.905f), new Vector3(1.14f, 0.085f, 0.05f), 0.014f, (int)M.Paint);
        }

        // ================================================================== lamps

        static void BuildLamps(int side)
        {
            string s = side < 0 ? "L" : "R";

            // headlamp: angular black housing, two round projectors, a thin white light line above, amber below
            var hl = NewPart("Headlamp" + s);
            var k = hl.kit;
            var housing = new List<Vector2> { new(0.58f, 1.02f), new(0.94f, 1.02f), new(0.975f, 1.06f), new(0.975f, 1.215f), new(0.63f, 1.215f), new(0.58f, 1.17f) };
            for (int i = 0; i < housing.Count; i++) housing[i] = new Vector2(side * housing[i].x, housing[i].y);
            k.Loft(housing, 2, (st, p) => new Vector3(p.x, p.y, st == 0 ? 2.86f : 2.905f), (int)M.Trim);
            foreach (float x in new[] { 0.70f, 0.855f })
            {
                k.Lathe(new List<Vector2> { new(0f, 0f), new(0.008f, 0f), new(0.008f, 0.050f), new(0f, 0.053f) }, 24, new Vector3(side * x, 1.118f, 2.905f), Vector3.forward, (int)M.Chrome);
                k.Lathe(new List<Vector2> { new(0f, 0f), new(0.012f, 0f), new(0.012f, 0.034f), new(0f, 0.036f) }, 24, new Vector3(side * x, 1.118f, 2.905f), Vector3.forward, (int)M.Lamp);
            }
            k.Box(new Vector3(side * 0.79f, 1.198f, 2.907f), new Vector3(0.32f, 0.011f, 0.006f), (int)M.Lamp);
            k.Box(new Vector3(side * 0.80f, 1.04f, 2.907f), new Vector3(0.25f, 0.018f, 0.006f), (int)M.Amber);

            // tail lamp on the back corner of the bed, wrapping onto the side
            var tl = NewPart("Taillamp" + s);
            k = tl.kit;
            var tprof = new List<Vector2> { new(-2.905f, 0.88f), new(-2.84f, 0.88f), new(-2.80f, 0.95f), new(-2.80f, 1.32f), new(-2.905f, 1.32f) };
            k.Loft(tprof, 2, (st, p) => new Vector3(side * (st == 0 ? 0.915f : XOut(p.y) + 0.008f), p.y, p.x), (int)M.Tail);
            k.Box(new Vector3(side * 0.962f, 1.0f, -2.9065f), new Vector3(0.09f, 0.08f, 0.004f), (int)M.Lamp);   // reverse lamp
        }

        // ================================================================== running boards

        static void BuildRunningBoard(int side)
        {
            var rbp = NewPart("Step" + (side < 0 ? "L" : "R"));
            var k = rbp.kit;
            var prof = new List<Vector2> { new(1.03f, 0.40f), new(1.16f, 0.40f), new(1.175f, 0.415f), new(1.175f, 0.44f), new(1.16f, 0.452f), new(1.03f, 0.452f), new(1.02f, 0.44f), new(1.02f, 0.415f) };
            for (int i = 0; i < prof.Count; i++) prof[i] = new Vector2(side * prof[i].x, prof[i].y);
            k.Loft(prof, 2, (s, p) => new Vector3(p.x, p.y, s == 0 ? -1.18f : 1.18f), (int)M.Trim);
            foreach (float z in new[] { -0.85f, 0f, 0.85f })
                k.Box(new Vector3(side * 0.78f, 0.425f, z), new Vector3(0.48f, 0.03f, 0.06f), (int)M.Chassis);
        }

        // ================================================================== chassis and engine bay

        static void BuildChassis()
        {
            var ch = NewPart("Chassis");
            var k = ch.kit;
            int C = (int)M.Chassis;
            for (int side = -1; side <= 1; side += 2)
            {
                k.Box(new Vector3(side * 0.48f, 0.56f, -0.08f), new Vector3(0.10f, 0.20f, 5.5f), C);              // frame rail
                k.Box(new Vector3(side * 0.60f, 0.50f, RA), new Vector3(0.07f, 0.05f, 1.35f), C);                 // rear leaf spring
                k.Box(new Vector3(side * 0.60f, 0.50f, FA), new Vector3(0.07f, 0.05f, 1.1f), C);                  // front leaf spring
            }
            foreach (float z in new[] { 2.5f, 1.0f, -0.5f, -2.6f })
                k.Box(new Vector3(0, 0.56f, z), new Vector3(0.86f, 0.12f, 0.08f), C);
            foreach (float z in new[] { FA, RA })
            {
                k.Lathe(new List<Vector2> { new(-0.74f, 0f), new(0.74f, 0f), new(0.74f, 0.045f), new(-0.74f, 0.045f) }, 14, new Vector3(0, TyreRadius, z), Vector3.right, C);
                float dx = z > 0 ? -0.1f : 0f;
                k.Lathe(new List<Vector2> { new(-0.13f, 0f), new(0.13f, 0f), new(0.12f, 0.08f), new(0.06f, 0.13f), new(-0.06f, 0.13f), new(-0.12f, 0.08f) }, 16, new Vector3(dx, TyreRadius, z), Vector3.forward, C);
            }
            k.Lathe(new List<Vector2> { new(-1.62f, 0f), new(1.62f, 0f), new(1.62f, 0.035f), new(-1.62f, 0.035f) }, 10, new Vector3(0, 0.45f, -0.1f), Vector3.forward, C);   // driveshaft
            k.Box(new Vector3(0, 0.62f, 0.95f), new Vector3(0.36f, 0.3f, 0.9f), C);         // gearbox
            k.Box(new Vector3(0, 0.55f, 0.35f), new Vector3(0.30f, 0.22f, 0.3f), C);        // transfer case
            k.ChamferBox(new Vector3(-0.74f, 0.60f, -0.70f), new Vector3(0.30f, 0.24f, 0.80f), 0.03f, C);   // fuel tank
            k.Lathe(new List<Vector2> { new(-1.6f, 0f), new(1.6f, 0f), new(1.6f, 0.032f), new(-1.6f, 0.032f) }, 10, new Vector3(0.66f, 0.47f, -1.2f), Vector3.forward, C);   // exhaust
            k.ChamferBox(new Vector3(0.66f, 0.50f, -0.45f), new Vector3(0.22f, 0.16f, 0.6f), 0.04f, C);   // muffler
        }

        static void BuildEngineBay()
        {
            var eb = NewPart("EngineBay");
            var k = eb.kit;
            int C = (int)M.Chassis, T = (int)M.Trim;
            for (int side = -1; side <= 1; side += 2)
            {
                k.Box(new Vector3(side * 0.88f, 1.06f, 1.92f), new Vector3(0.04f, 0.45f, 1.84f), T);   // inner fender
                k.ChamferBox(new Vector3(side * 0.2f, 1.12f, 1.9f), new Vector3(0.16f, 0.1f, 0.8f), 0.025f, T);   // valve cover
            }
            k.Box(new Vector3(0, 0.85f, 1.9f), new Vector3(0.6f, 0.45f, 0.9f), C);          // engine block
            k.Box(new Vector3(0, 1.17f, 1.9f), new Vector3(0.25f, 0.08f, 0.7f), C);         // intake
            k.Box(new Vector3(0, 0.97f, 2.76f), new Vector3(1.5f, 0.46f, 0.05f), T);        // radiator
            k.Box(new Vector3(0.62f, 1.07f, 2.4f), new Vector3(0.25f, 0.2f, 0.18f), T);     // battery
            k.ChamferBox(new Vector3(-0.62f, 1.07f, 2.3f), new Vector3(0.3f, 0.2f, 0.35f), 0.05f, T);   // air box
        }

        // ================================================================== wheel

        /// <summary>All-terrain tyre, 815 mm by 275 mm on an 18 inch rim. Axle along X, outer face toward +X.</summary>
        static MeshKit BuildTyre()
        {
            var k = new MeshKit();
            var carcass = new List<Vector2>
            {
                new(-0.112f, 0.229f), new(0.112f, 0.229f), new(0.124f, 0.245f), new(0.134f, 0.285f), new(0.138f, 0.325f),
                new(0.134f, 0.36f), new(0.124f, 0.383f), new(0.108f, 0.395f), new(-0.108f, 0.395f), new(-0.124f, 0.383f),
                new(-0.134f, 0.36f), new(-0.138f, 0.325f), new(-0.134f, 0.285f), new(-0.124f, 0.245f),
            };
            k.Lathe(carcass, 64, Vector3.zero, Vector3.right, (int)M.Tyre);

            const int N = 32;
            float pitch = Mathf.PI * 2f / N;
            var centre = new List<Vector2> { new(-0.048f, 0.393f), new(0.048f, 0.393f), new(0.048f, 0.402f), new(0.04f, 0.407f), new(-0.04f, 0.407f), new(-0.048f, 0.402f) };
            var shoulderR = new List<Vector2> { new(0.056f, 0.393f), new(0.124f, 0.381f), new(0.131f, 0.396f), new(0.118f, 0.407f), new(0.062f, 0.407f), new(0.056f, 0.401f) };
            var shoulderL = new List<Vector2>();
            foreach (var p in shoulderR) shoulderL.Add(new Vector2(-p.x, p.y));
            for (int i = 0; i < N; i++)
            {
                float th = i * pitch;
                TreadBlock(k, centre, th + (i % 2 == 0 ? 0.08f : -0.08f) * pitch, 0.62f * pitch);
                TreadBlock(k, shoulderR, th, 0.70f * pitch);
                TreadBlock(k, shoulderL, th + 0.5f * pitch, 0.70f * pitch);
            }
            return k;
        }

        static void TreadBlock(MeshKit k, List<Vector2> prof, float centreAngle, float span)
        {
            k.Loft(prof, 3, (s, p) => MeshKit.LathePoint(Vector3.zero, Vector3.right, p.x, p.y, centreAngle + (s - 1) * span * 0.5f), (int)M.Tyre);
        }

        /// <summary>Six-spoke 18 inch rim with a deep lip, lug nuts and a brake disc behind. Outer face toward +X.</summary>
        static MeshKit BuildRim()
        {
            var k = new MeshKit();
            int R = (int)M.Rim, Ch = (int)M.Chrome;
            var barrel = new List<Vector2>
            {
                new(-0.115f, 0.212f), new(0.110f, 0.212f), new(0.125f, 0.226f), new(0.123f, 0.238f), new(0.108f, 0.237f),
                new(0.104f, 0.224f), new(-0.10f, 0.224f), new(-0.108f, 0.234f), new(-0.119f, 0.234f), new(-0.122f, 0.222f),
            };
            k.Lathe(barrel, 56, Vector3.zero, Vector3.right, R);
            k.Lathe(new List<Vector2> { new(0.04f, 0f), new(0.095f, 0f), new(0.095f, 0.03f), new(0.09f, 0.06f), new(0.085f, 0.092f), new(0.04f, 0.095f) }, 36, Vector3.zero, Vector3.right, R);
            k.Lathe(new List<Vector2> { new(0.094f, 0f), new(0.106f, 0f), new(0.104f, 0.024f), new(0.094f, 0.03f) }, 24, Vector3.zero, Vector3.right, Ch);   // centre cap
            // spokes, dished outward toward the lip
            var sq = new List<Vector2> { new(-0.5f, -1f), new(0.5f, -1f), new(0.5f, 0f), new(-0.5f, 0f) };
            for (int i = 0; i < 6; i++)
            {
                float phi = (i * 60f + 30f) * Mathf.Deg2Rad;
                var radial = new Vector3(0, Mathf.Sin(phi), Mathf.Cos(phi));
                var tangent = new Vector3(0, Mathf.Cos(phi), -Mathf.Sin(phi));
                k.Loft(sq, 4, (s, p) =>
                {
                    float t = s / 3f;
                    float r = Mathf.Lerp(0.085f, 0.214f, t), w = Mathf.Lerp(0.052f, 0.034f, t), x = Mathf.Lerp(0.093f, 0.113f, t);
                    return Vector3.right * (x + p.y * 0.024f) + radial * r + tangent * (p.x * w);
                }, R);
                // lug nut between spokes
                float lphi = i * 60f * Mathf.Deg2Rad;
                var c = new Vector3(0, Mathf.Sin(lphi) * 0.062f, Mathf.Cos(lphi) * 0.062f);
                k.Lathe(new List<Vector2> { new(0.094f, 0f), new(0.114f, 0f), new(0.114f, 0.011f), new(0.094f, 0.012f) }, 6, c, Vector3.right, Ch);
            }
            // brake disc behind the spokes
            k.Lathe(new List<Vector2> { new(-0.02f, 0.05f), new(0.006f, 0.05f), new(0.006f, 0.17f), new(-0.02f, 0.17f) }, 36, Vector3.zero, Vector3.right, (int)M.Chassis);
            return k;
        }

        // ================================================================== assets

        static Material[] MakeMaterials()
        {
            var mats = new Material[MatDefs.Length];
            var shader = Shader.Find("HDRP/Lit");
            for (int i = 0; i < MatDefs.Length; i++)
            {
                var (name, color, smooth, metal) = MatDefs[i];
                string path = $"{Root}/Materials/{name}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                {
                    m = new Material(shader);
                    m.SetColor("_BaseColor", color);
                    m.SetFloat("_Smoothness", smooth);
                    m.SetFloat("_Metallic", metal);
                    HDMaterial.ValidateMaterial(m);
                    AssetDatabase.CreateAsset(m, path);
                }
                // An existing material is left as it is, so colour changes made in the editor survive a rebuild.
                mats[i] = m;
            }
            return mats;
        }

        static Mesh SaveMesh(Mesh m, string file)
        {
            string path = $"{Root}/Meshes/{file}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(m, path); return m; }
            EditorUtility.CopySerialized(m, existing);
            existing.name = file;
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int cut = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, cut));
            AssetDatabase.CreateFolder(path.Substring(0, cut), path.Substring(cut + 1));
        }
    }
}
