using System.IO;
using Offroad.Player;
using Offroad.Soil;
using Offroad.Terrain;
using Offroad.UI;
using Offroad.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Builds the 512 m test map from code: terrain shape, soil paint, trees, rocks, light, sky,
    /// camera and the truck. After the first build, edit the map by hand in the editor (sculpt,
    /// paint mud) and don't rebuild, or your edits are replaced.
    /// Menu: Offroad > Build Test Map. Command line: -executeMethod Offroad.EditorTools.MapBuilder.BuildAllFromCommandLine
    /// </summary>
    public static class MapBuilder
    {
        const string MapFolder = "Assets/_Project/Map";
        const string ScenePath = "Assets/_Project/Scenes/TestMap.unity";
        const string SoilFolder = "Assets/_Project/Soils";
        const float MapSize = 512f, MapHeight = 120f;
        const int HeightRes = 4097, AlphaRes = 2048;

        // Landmarks (world metres)
        static readonly Vector2 TrackCentre = new Vector2(256, 256);
        const float TrackA = 165f, TrackB = 150f;
        static readonly Vector2 Hill = new Vector2(380, 410);
        static readonly Vector2 Bog = new Vector2(395, 236);
        static readonly Vector2 Spawn = new Vector2(421, 262);
        const float DitchX = 76f, DitchZ0 = 232f, DitchZ1 = 282f;

        [MenuItem("Offroad/Build Test Map")]
        public static void BuildFromMenu()
        {
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Rebuild test map?",
                    "This replaces the test map, including any sculpting or painting you did on it.", "Rebuild", "Cancel"))
                return;
            BuildAll();
        }

        public static void BuildAllFromCommandLine()
        {
            ProjectSetup.ConfigureHdrp();
            BuildAll();
        }

        static void BuildAll()
        {
            Directory.CreateDirectory(MapFolder);
            Directory.CreateDirectory(SoilFolder);
            Directory.CreateDirectory("Assets/_Project/Scenes");
            GroundTextures.GenerateAll();
            var soils = MakeSoils();
            var truckPrefab = TruckBuilder.Build();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var terrainData = MakeTerrainData();
            var terrainGo = UnityEngine.Terrain.CreateTerrainGameObject(terrainData);
            terrainGo.name = "Terrain";
            var terrain = terrainGo.GetComponent<UnityEngine.Terrain>();
            terrain.materialTemplate = TerrainMaterial();
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 250f;
            terrain.drawInstanced = false; // instanced terrain loses its lighting in built games
            var deform = terrainGo.AddComponent<DeformableTerrain>();
            deform.layerSoils = new[] { soils.grass, soils.dirt, soils.mud };
            deform.baseSoil = soils.dirt;

            PlaceTrees(terrainData);
            PlaceRocks(terrainData);
            MakeLighting();

            // Truck at the spawn, facing along the track.
            var truck = (GameObject)PrefabUtility.InstantiatePrefab(truckPrefab);
            float sy = terrainData.GetInterpolatedHeight(Spawn.x / MapSize, Spawn.y / MapSize);
            truck.transform.position = new Vector3(Spawn.x, sy + 0.35f, Spawn.y);
            truck.transform.rotation = Quaternion.Euler(0f, 0f, 0f);

            var systems = new GameObject("Systems");
            systems.AddComponent<InputReader>();
            var hud = systems.AddComponent<DebugHud>();
            var tool = systems.AddComponent<TerrainTool>();
            hud.truck = truck.GetComponent<PickupTruck>();
            hud.tool = tool;

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 3000f;
            var hdCam = camGo.AddComponent<HDAdditionalCameraData>();
            // Temporal anti-aliasing: stops fine ground textures sparkling and crawling as the camera moves.
            hdCam.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
            camGo.AddComponent<AudioListener>();
            var chase = camGo.AddComponent<ChaseCamera>();
            chase.target = truck.transform;
            tool.chaseCamera = chase;
            camGo.transform.position = truck.transform.position + new Vector3(0, 3, -9);
            camGo.transform.LookAt(truck.transform.position + Vector3.up);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[Offroad] Test map built: " + ScenePath);
        }

        // ---------------- Soils ----------------

        internal static (SoilType grass, SoilType dirt, SoilType mud) MakeSoils()
        {
            // Only created if missing, so tuning done in the Inspector is never overwritten.
            var dirt = Soil("FirmDirt", s =>
            {
                // Firm, slightly moist clay-loam track (Wong: lean clay ~22% moisture).
                s.n = 0.2f; s.kc = 16.43f; s.kphi = 1724.69f; s.cohesionKPa = 68.95f; s.frictionAngleDeg = 20f;
                s.shearModulusK = 0.02f; s.treadBite = 1.3f; s.tyreFriction = 0.85f; s.tyreRollingResistance = 0.02f;
                s.layerDepth = 0.3f; s.displacedFraction = 0.15f; s.excavationRate = 0.001f; s.bulldozeFactor = 0f;
                s.rutRepaintLayer = -1;
            });
            var grass = Soil("GrassTopsoil", s =>
            {
                // Grass over firm loam: a bit softer and slipperier, and ruts tear it to dirt.
                s.n = 0.3f; s.kc = 12f; s.kphi = 2500f; s.cohesionKPa = 30f; s.frictionAngleDeg = 22f;
                s.shearModulusK = 0.025f; s.treadBite = 1.3f; s.tyreFriction = 0.75f; s.tyreRollingResistance = 0.025f; s.stickiness = 0.35f;
                s.layerDepth = 0.25f; s.displacedFraction = 0.2f; s.excavationRate = 0.002f; s.bulldozeFactor = 0f;
                s.rutRepaintLayer = 1;
            });
            var mud = Soil("DeepMud", s =>
            {
                // Saturated clay, a bit firmer than Wong's heavy clay at 40% moisture so a 4x4 can push through: sinks, sticks, and digs out under wheelspin.
                s.n = 0.15f; s.kc = 2.5f; s.kphi = 150f; s.cohesionKPa = 30f; s.frictionAngleDeg = 12f;
                s.shearModulusK = 0.03f; s.treadBite = 1.7f; s.tyreFriction = 0.45f; s.tyreRollingResistance = 0.03f; s.stickiness = 1f;
                s.layerDepth = 0.3f; s.displacedFraction = 0.6f; s.excavationRate = 0.0015f; s.bulldozeFactor = 0.12f;
                s.rutRepaintLayer = -1;
            });
            return (grass, dirt, mud);
        }

        internal static SoilType Soil(string name, System.Action<SoilType> setup)
        {
            string path = $"{SoilFolder}/{name}.asset";
            var s = AssetDatabase.LoadAssetAtPath<SoilType>(path);
            if (s != null) return s;
            s = ScriptableObject.CreateInstance<SoilType>();
            setup(s);
            AssetDatabase.CreateAsset(s, path);
            return s;
        }

        // ---------------- Terrain ----------------

        static TerrainData MakeTerrainData()
        {
            string path = $"{MapFolder}/TestMap_Terrain.asset";
            AssetDatabase.DeleteAsset(path);
            var data = new TerrainData { heightmapResolution = HeightRes };
            data.size = new Vector3(MapSize, MapHeight, MapSize);
            data.alphamapResolution = AlphaRes;
            data.baseMapResolution = 1024;
            data.SetDetailResolution(512, 16);
            // Save the asset first: paint textures set before this are not stored with it.
            AssetDatabase.CreateAsset(data, path);

            var heights = new float[HeightRes, HeightRes];
            float step = MapSize / (HeightRes - 1);
            for (int z = 0; z < HeightRes; z++)
            for (int x = 0; x < HeightRes; x++)
                heights[z, x] = Mathf.Clamp01(HeightAt(x * step, z * step) / MapHeight);
            data.SetHeights(0, 0, heights);

            data.terrainLayers = new[]
            {
                Layer("Grass", 5f, 0.12f),
                Layer("Dirt", 4f, 0.18f),
                Layer("Mud", 4f, 0.6f),
            };

            var alpha = new float[AlphaRes, AlphaRes, 3];
            float acell = MapSize / AlphaRes;
            for (int z = 0; z < AlphaRes; z++)
            for (int x = 0; x < AlphaRes; x++)
            {
                float wx = (x + 0.5f) * acell, wz = (z + 0.5f) * acell;
                Vector3 n = data.GetInterpolatedNormal(wx / MapSize, wz / MapSize);
                float slope = Vector3.Angle(n, Vector3.up);
                Paint(wx, wz, slope, out float grass, out float dirt, out float mud);
                alpha[z, x, 0] = grass; alpha[z, x, 1] = dirt; alpha[z, x, 2] = mud;
            }
            data.SetAlphamaps(0, 0, alpha);
            data.SyncTexture(TerrainData.AlphamapTextureName);
            foreach (var t in data.alphamapTextures)
                if (!AssetDatabase.Contains(t)) AssetDatabase.AddObjectToAsset(t, data);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            return data;
        }

        internal static TerrainLayer Layer(string name, float tile, float smoothness)
        {
            string path = $"{MapFolder}/Layer_{name}.terrainlayer";
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            bool isNew = l == null;
            if (isNew) l = new TerrainLayer();
            l.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{GroundTextures.Folder}/{name}_Albedo.png");
            l.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{GroundTextures.Folder}/{name}_Normal.png");
            l.tileSize = new Vector2(tile, tile);
            l.smoothness = smoothness;
            // Our colour textures have no smoothness in them (alpha is 1 everywhere). Reading alpha as smoothness
            // made the whole ground mirror-glossy, so use the number above instead.
            l.smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly;
            l.metallic = 0f;
            l.normalScale = name switch { "Sand" => 0.5f, "Dirt" => 0.7f, "Grass" => 0.7f, "Mud" => 0.8f, "Rock" => 0.9f, _ => 1f };
            if (name == "Snow") l.diffuseRemapMax = new Vector4(0.72f, 0.74f, 0.78f, 1f);   // full white blows out in the sun
            GroundPhotos.Use(l, name);   // a photo beats the coded picture
            if (isNew) AssetDatabase.CreateAsset(l, path); else EditorUtility.SetDirty(l);
            return l;
        }

        internal static Material TerrainMaterial()
        {
            string path = $"{MapFolder}/TerrainLit.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("HDRP/TerrainLit")); AssetDatabase.CreateAsset(m, path); }
            // The terrain is made while the game runs, so a build can't see which shader options it needs and
            // leaves them out (the ground then doesn't draw). Switching them on here keeps them in.
            m.EnableKeyword("_TERRAIN_8_LAYERS");
            m.EnableKeyword("_NORMALMAP");
            m.EnableKeyword("_MASKMAP");
            m.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---- The shape of the land ----

        /// <summary>GLSL-style smoothstep: 0 below e0, 1 above e1, smooth in between. (Mathf.SmoothStep is different.)</summary>
        static float Smooth(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }

        static float P(float x, float z, float scale, float ox, float oz) => Mathf.PerlinNoise(x / scale + ox, z / scale + oz) - 0.5f;

        /// <summary>Big smooth landforms only (used for the track so it follows the land without bumps).</summary>
        static float Macro(float x, float z)
        {
            float h = 24f;
            h += P(x, z, 220f, 3.1f, 7.7f) * 14f;
            h += P(x, z, 90f, 11.3f, 2.9f) * 5f;
            float dh = Vector2.Distance(new Vector2(x, z), Hill);
            h += 20f * Mathf.Exp(-(dh / 55f) * (dh / 55f));
            h += 7f * Mathf.Exp(-(dh / 26f) * (dh / 26f)); // steeper top for a real climb
            float edge = Mathf.Min(Mathf.Min(x, z), Mathf.Min(MapSize - x, MapSize - z));
            float rim = 1f - Smooth(0f, 50f, edge);
            h += 35f * rim * rim;
            return h;
        }

        static float CreekZ(float x) => 250f + 55f * Mathf.Sin(x / 85f + 0.6f);

        static float TrackDistance(float x, float z)
        {
            Vector2 d = new Vector2(x, z) - TrackCentre;
            float theta = Mathf.Atan2(d.y, d.x);
            float a = TrackA + 10f * Mathf.Sin(3f * theta);
            float b = TrackB + 8f * Mathf.Cos(2f * theta);
            float rho = new Vector2(d.x / a, d.y / b).magnitude;
            return Mathf.Abs(rho - 1f) * (a + b) * 0.5f;
        }

        static float HeightAt(float x, float z)
        {
            float macro = Macro(x, z);
            float micro = P(x, z, 7f, 5.5f, 1.3f) * 0.35f + P(x, z, 2.3f, 9.1f, 4.4f) * 0.12f + P(x, z, 0.8f, 2.2f, 8.8f) * 0.04f;

            float trackMask = 1f - Smooth(2.5f, 6.5f, TrackDistance(x, z));
            float h = macro + micro * (1f - 0.75f * trackMask) - 0.12f * trackMask;

            // Creek: a winding channel with soft banks. Shallower where the track fords it.
            float dc = Mathf.Abs(z - CreekZ(x));
            float creek = 2.6f * (1f - Smooth(3f, 16f, dc));
            h -= creek * (1f - 0.55f * trackMask);

            // Bog: a shallow mud hollow near the spawn.
            float db = Vector2.Distance(new Vector2(x, z), Bog);
            h -= 1.1f * (1f - Smooth(0f, 18f, db));

            // Ditch beside the far side of the track: 4.5 m wide, 2.2 m deep, ramps at both ends.
            float w = Mathf.Abs(x - DitchX);
            if (w < 3.5f && z > DitchZ0 - 6f && z < DitchZ1 + 6f)
            {
                float across = 1f - Smooth(1.4f, 3.5f, w);
                float along = Smooth(DitchZ0 - 6f, DitchZ0 + 2f, z) * (1f - Smooth(DitchZ1 - 2f, DitchZ1 + 6f, z));
                h -= 2.2f * across * along;
            }
            return h;
        }

        static void Paint(float x, float z, float slope, out float grass, out float dirt, out float mud)
        {
            float dTrack = TrackDistance(x, z);
            float dc = Mathf.Abs(z - CreekZ(x));
            float db = Vector2.Distance(new Vector2(x, z), Bog);

            float m = 1f - Smooth(6f, 9f, dc);                                   // creek bed
            float flats = Smooth(0.08f, 0.16f, P(x, z, 30f, 4.4f, 6.6f)) * (1f - Smooth(14f, 32f, dc));
            m = Mathf.Max(m, flats);                                                         // mud flats by the creek
            m = Mathf.Max(m, 1f - Smooth(13f, 17f, db));                          // the bog
            bool inDitch = Mathf.Abs(x - DitchX) < 1.8f && z > DitchZ0 && z < DitchZ1;
            if (inDitch) m = 1f;                                                             // ditch bottom
            float puddles = Smooth(0.2f, 0.26f, P(x, z, 22f, 7.3f, 1.9f)) * (1f - Smooth(2f, 4f, dTrack));
            m = Mathf.Max(m, puddles);                                                       // mud holes on the track

            float d = 1f - Smooth(3f, 5.5f, dTrack);                               // the track
            d = Mathf.Max(d, Smooth(26f, 34f, slope));                             // steep banks
            d = Mathf.Max(d, 0.8f * Smooth(0.15f, 0.22f, P(x, z, 40f, 1.7f, 3.3f))); // bare patches
            d = Mathf.Max(d, 1f - Smooth(9f, 13f, dc));                            // creek banks

            mud = m;
            dirt = d * (1f - m);
            grass = (1f - d) * (1f - m);
        }

        // ---------------- Props ----------------

        static void PlaceTrees(TerrainData data)
        {
            var parent = new GameObject("Trees").transform;
            var bark = TruckBuilder.Mat("Bark", new Color(0.23f, 0.17f, 0.11f), 0.15f, 0f);
            var leaves = new[]
            {
                TruckBuilder.Mat("LeavesA", new Color(0.13f, 0.24f, 0.08f), 0.2f, 0f),
                TruckBuilder.Mat("LeavesB", new Color(0.18f, 0.28f, 0.09f), 0.2f, 0f),
            };
            var rng = new System.Random(7);
            int placed = 0;
            for (int tries = 0; tries < 4000 && placed < 220; tries++)
            {
                float x = 30f + (float)rng.NextDouble() * (MapSize - 60f);
                float z = 30f + (float)rng.NextDouble() * (MapSize - 60f);
                if (TrackDistance(x, z) < 9f || Mathf.Abs(z - CreekZ(x)) < 18f) continue;
                if (Vector2.Distance(new Vector2(x, z), Bog) < 24f || Vector2.Distance(new Vector2(x, z), Spawn) < 20f) continue;
                if (Mathf.Abs(x - DitchX) < 10f && z > DitchZ0 - 12f && z < DitchZ1 + 12f) continue;
                if (P(x, z, 60f, 8.8f, 0.4f) < -0.05f) continue; // clumps, not an even scatter
                float y = data.GetInterpolatedHeight(x / MapSize, z / MapSize);
                if (Vector3.Angle(data.GetInterpolatedNormal(x / MapSize, z / MapSize), Vector3.up) > 22f) continue;

                float height = 7f + (float)rng.NextDouble() * 5f;
                float trunkR = 0.22f + (float)rng.NextDouble() * 0.15f;
                var tree = new GameObject("Tree" + placed);
                tree.transform.SetParent(parent);
                tree.transform.position = new Vector3(x, y - 0.2f, z);
                tree.transform.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
                var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                trunk.name = "Trunk";
                trunk.transform.SetParent(tree.transform, false);
                trunk.transform.localPosition = new Vector3(0, height * 0.5f, 0);
                trunk.transform.localScale = new Vector3(trunkR * 2f, height * 0.5f, trunkR * 2f);
                trunk.GetComponent<MeshRenderer>().sharedMaterial = bark;
                var leaf = leaves[rng.Next(leaves.Length)];
                for (int c = 0; c < 3; c++)
                {
                    var crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    crown.name = "Crown" + c;
                    Object.DestroyImmediate(crown.GetComponent<Collider>());
                    crown.transform.SetParent(tree.transform, false);
                    float s = (3.6f - c * 0.9f) * (height / 10f);
                    crown.transform.localPosition = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.8f, height * (0.62f + c * 0.14f), ((float)rng.NextDouble() - 0.5f) * 0.8f);
                    crown.transform.localScale = new Vector3(s * 1.1f, s, s * 1.1f);
                    crown.GetComponent<MeshRenderer>().sharedMaterial = leaf;
                }
                GameObjectUtility.SetStaticEditorFlags(tree, StaticEditorFlags.BatchingStatic);
                placed++;
            }
        }

        static void PlaceRocks(TerrainData data)
        {
            var parent = new GameObject("Rocks").transform;
            var rock = TruckBuilder.Mat("Rock", new Color(0.42f, 0.40f, 0.37f), 0.25f, 0f);
            var rng = new System.Random(11);
            int placed = 0;
            for (int tries = 0; tries < 3000 && placed < 90; tries++)
            {
                bool nearHill = rng.NextDouble() < 0.45;
                float x, z;
                if (nearHill)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = 15f + (float)rng.NextDouble() * 55f;
                    x = Hill.x + Mathf.Cos(a) * r; z = Hill.y + Mathf.Sin(a) * r;
                }
                else { x = 30f + (float)rng.NextDouble() * (MapSize - 60f); z = 30f + (float)rng.NextDouble() * (MapSize - 60f); }
                if (x < 20f || z < 20f || x > MapSize - 20f || z > MapSize - 20f) continue;
                if (TrackDistance(x, z) < 6f || Vector2.Distance(new Vector2(x, z), Spawn) < 15f) continue;
                float y = data.GetInterpolatedHeight(x / MapSize, z / MapSize);
                float size = 0.6f + (float)rng.NextDouble() * (nearHill ? 2.4f : 1.6f);
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Rock" + placed;
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(parent);
                go.transform.position = new Vector3(x, y - size * 0.18f, z);
                go.transform.rotation = Quaternion.Euler((float)rng.NextDouble() * 30f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 30f);
                go.transform.localScale = new Vector3(size * (1f + (float)rng.NextDouble() * 0.6f), size * 0.65f, size);
                go.GetComponent<MeshRenderer>().sharedMaterial = rock;
                var mc = go.AddComponent<MeshCollider>();
                mc.convex = true;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                placed++;
            }
        }

        // ---------------- Light and sky ----------------

        internal static void MakeLighting(string profilePath = "Assets/_Project/Settings/TestMapVolume.asset")
        {
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sunGo.AddComponent<HDAdditionalLightData>();
            sun.lightUnit = LightUnit.Lux;
            sun.intensity = 100000f;
            sun.useColorTemperature = true;
            sun.colorTemperature = 5600f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);


            AssetDatabase.DeleteAsset(profilePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);

            var env = profile.Add<VisualEnvironment>(true);
            env.skyType.value = (int)SkyType.PhysicallyBased;
            env.skyAmbientMode.value = SkyAmbientMode.Dynamic;
            profile.Add<PhysicallyBasedSky>(true);

            var exposure = profile.Add<Exposure>(true);
            // Fixed exposure for a sunny day: predictable while tuning. (Automatic can come back with caves/sheds.)
            exposure.mode.value = ExposureMode.Fixed;
            exposure.fixedExposure.value = 13.8f;

            var fog = profile.Add<Fog>(true);
            fog.enabled.value = true;
            fog.meanFreePath.value = 900f;
            fog.baseHeight.value = 0f;
            fog.maximumHeight.value = 120f;

            var shadows = profile.Add<HDShadowSettings>(true);
            shadows.maxShadowDistance.value = 220f;

            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volGo = new GameObject("Sky and Fog Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
        }
    }
}
