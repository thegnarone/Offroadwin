using System.IO;
using Offroad.Player;
using Offroad.Soil;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using S = Offroad.World.SandboxLayout.S;

namespace Offroad.EditorTools
{
    /// <summary>
    /// Makes the dev sandbox scene: the soil assets, ground textures and paint layers it needs, light and
    /// sky, camera, and the truck at the hub. The ground itself is built from SandboxLayout every time
    /// the scene starts (SandboxWorld), so rebuilding this scene never loses anything you'd miss.
    /// Menu: Offroad > Build Dev Sandbox. Command line: -executeMethod Offroad.EditorTools.SandboxBuilder.BuildFromCommandLine
    /// </summary>
    public static class SandboxBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Sandbox.unity";
        public const string ValleyPath = "Assets/_Project/Scenes/Valley.unity";
        const string SoilFolder = "Assets/_Project/Soils";

        [MenuItem("Offroad/Build Dev Sandbox")]
        public static void Build()
        {
            Directory.CreateDirectory(SoilFolder);
            GroundTextures.GenerateSandboxSet();
            var soils = MakeSoils(out SoilType firm);
            var layers = new[]
            {
                MapBuilder.Layer("Grass", 5f, 0.05f),
                MapBuilder.Layer("Dirt", 4f, 0.08f),
                MapBuilder.Layer("Mud", 4f, 0.45f),
                MapBuilder.Layer("Gravel", 3f, 0.06f),
                MapBuilder.Layer("Pavement", 6f, 0.08f),
                MapBuilder.Layer("Sand", 5f, 0.04f),
                MapBuilder.Layer("Rock", 11f, 0.12f),
                MapBuilder.Layer("Snow", 5f, 0.3f),
            };
            var truckPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Pickup.prefab");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var world = new GameObject("Sandbox").AddComponent<SandboxWorld>();
            world.soils = soils;
            world.baseSoil = firm;
            world.layers = layers;
            world.terrainMaterial = MapBuilder.TerrainMaterial();
            world.bark = TruckBuilder.Mat("Bark", new Color(0.23f, 0.17f, 0.11f), 0.15f, 0f);
            world.leavesA = TruckBuilder.Mat("LeavesA", new Color(0.13f, 0.24f, 0.08f), 0.2f, 0f);
            world.leavesB = TruckBuilder.Mat("LeavesB", new Color(0.18f, 0.28f, 0.09f), 0.2f, 0f);
            world.post = TruckBuilder.Mat("WinchPost", new Color(0.85f, 0.55f, 0.1f), 0.3f, 0f);
            world.ramp = TexturedMat("Kicker", "Assets/_Project/Art/Ground/Pavement_Albedo.png", new Color(0.85f, 0.82f, 0.78f), 0.25f);
            world.boulder = TexturedMat("Boulder", "Assets/_Project/Art/Ground/Rock_Albedo.png", Color.white, 0.2f);
            world.water = WaterMat();

            MapBuilder.MakeLighting("Assets/_Project/Settings/SandboxVolume.asset");

            // Truck at the hub, facing the soil strips (west).
            var truck = (GameObject)PrefabUtility.InstantiatePrefab(truckPrefab);
            truck.transform.position = new Vector3(500f, SandboxLayout.Base + 0.6f, 500f);
            truck.transform.rotation = Quaternion.Euler(0f, 270f, 0f);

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
            camGo.transform.position = truck.transform.position + new Vector3(9, 3, 0);
            camGo.transform.LookAt(truck.transform.position + Vector3.up);

            // The valley map is the same scene with the valley switched on (the sandbox becomes its proving ground).
            world.valley = true;
            EditorSceneManager.SaveScene(scene, ValleyPath, true);
            world.valley = false;
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ValleyPath, true),
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene("Assets/_Project/Scenes/TestMap.unity", true),
            };
            AssetDatabase.SaveAssets();
            Debug.Log("[Offroad] Dev sandbox built: " + ScenePath);
        }

        /// <summary>An opaque HDRP material with a ground texture, about 3 m per repeat.</summary>
        static Material TexturedMat(string name, string texturePath, Color tint, float smoothness)
        {
            var m = TruckBuilder.Mat(name, tint, smoothness, 0f);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (tex != null)
            {
                m.SetTexture("_BaseColorMap", tex);
                m.SetTextureScale("_BaseColorMap", new Vector2(1f / 3f, 1f / 3f));
            }
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>See-through, glossy blue-green water.</summary>
        static Material WaterMat()
        {
            var m = TruckBuilder.Mat("Water", new Color(0.16f, 0.3f, 0.32f, 0.62f), 0.95f, 0f);
            m.SetFloat("_SurfaceType", 1f);   // transparent
            m.SetFloat("_BlendMode", 0f);     // alpha
            m.SetFloat("_EnableFogOnTransparent", 1f);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        public static void BuildFromCommandLine()
        {
            ProjectSetup.ConfigureHdrp();
            Build();
        }

        /// <summary>
        /// The sandbox soils, in SandboxLayout.S order. Numbers are only set when a soil is first made, so
        /// tuning done in the dev menu or Inspector is kept; the description, look and base are always set.
        /// </summary>
        static SoilType[] MakeSoils(out SoilType firm)
        {
            var old = MapBuilder.MakeSoils();
            firm = old.dirt;

            SoilType Hard(string name, float mu, float roll) => MapBuilder.Soil(name, s =>
            {
                // Pavement-like: no sinking, grip is rubber against the surface.
                s.n = 1f; s.kc = 0f; s.kphi = 2000000f; s.cohesionKPa = 2000f; s.frictionAngleDeg = 40f; s.shearModulusK = 0.001f;
                s.treadBite = 1f; s.tyreFriction = mu; s.tyreRollingResistance = roll; s.stickiness = 0f;
                s.layerDepth = 0f; s.displacedFraction = 0f; s.excavationRate = 0f; s.bulldozeFactor = 0f; s.rutRepaintLayer = -1;
            });

            var pavement = Hard("Pavement", 1.0f, 0.015f);
            var rock = Hard("Rock", 0.9f, 0.02f);
            var ice = Hard("Ice", 0.1f, 0.01f);
            var hardpack = MapBuilder.Soil("Hardpack", s =>
            {
                s.n = 0.6f; s.kc = 20f; s.kphi = 6000f; s.cohesionKPa = 70f; s.frictionAngleDeg = 32f; s.shearModulusK = 0.01f;
                s.treadBite = 1.15f; s.tyreFriction = 0.75f; s.tyreRollingResistance = 0.022f; s.stickiness = 0.1f;
                s.layerDepth = 0.03f; s.displacedFraction = 0.1f; s.excavationRate = 0.0003f; s.bulldozeFactor = 0f; s.rutRepaintLayer = -1;
            });
            var washboard = MapBuilder.Soil("Washboard", s =>
            {
                s.n = 0.6f; s.kc = 20f; s.kphi = 6000f; s.cohesionKPa = 70f; s.frictionAngleDeg = 32f; s.shearModulusK = 0.01f;
                s.treadBite = 1.15f; s.tyreFriction = 0.7f; s.tyreRollingResistance = 0.022f; s.stickiness = 0.1f;
                s.layerDepth = 0.02f; s.displacedFraction = 0.1f; s.excavationRate = 0f; s.bulldozeFactor = 0f; s.rutRepaintLayer = -1;
            });
            var gravel = MapBuilder.Soil("Gravel", s =>
            {
                s.n = 0.8f; s.kc = 10f; s.kphi = 8000f; s.cohesionKPa = 8f; s.frictionAngleDeg = 36f; s.shearModulusK = 0.015f;
                s.treadBite = 1.1f; s.tyreFriction = 0.65f; s.tyreRollingResistance = 0.025f; s.stickiness = 0f;
                s.layerDepth = 0.05f; s.displacedFraction = 0.3f; s.excavationRate = 0.0008f; s.bulldozeFactor = 0.02f; s.rutRepaintLayer = -1;
            });
            var loose = MapBuilder.Soil("LooseDirt", s =>
            {
                s.n = 0.5f; s.kc = 5f; s.kphi = 1100f; s.cohesionKPa = 3f; s.frictionAngleDeg = 30f; s.shearModulusK = 0.025f;
                s.treadBite = 1.4f; s.tyreFriction = 0.6f; s.tyreRollingResistance = 0.025f; s.stickiness = 0.2f;
                s.layerDepth = 0.2f; s.displacedFraction = 0.35f; s.excavationRate = 0.002f; s.bulldozeFactor = 0.05f; s.rutRepaintLayer = -1;
            });
            var sand = MapBuilder.Soil("Sand", s =>
            {
                // Dry sand (Wong): barely any cohesion, sinks and drags.
                s.n = 1.1f; s.kc = 0.99f; s.kphi = 1528f; s.cohesionKPa = 1f; s.frictionAngleDeg = 30f; s.shearModulusK = 0.01f;
                s.treadBite = 1.1f; s.tyreFriction = 0.5f; s.tyreRollingResistance = 0.03f; s.stickiness = 0f;
                s.layerDepth = 0.5f; s.displacedFraction = 0.5f; s.excavationRate = 0.002f; s.bulldozeFactor = 0.08f; s.rutRepaintLayer = -1;
            });
            var clay = MapBuilder.Soil("DeepClay", s =>
            {
                // Softer and stickier than the mud, and twice as deep.
                s.n = 0.12f; s.kc = 1.5f; s.kphi = 100f; s.cohesionKPa = 25f; s.frictionAngleDeg = 6f; s.shearModulusK = 0.04f;
                s.treadBite = 1.8f; s.tyreFriction = 0.3f; s.tyreRollingResistance = 0.035f; s.stickiness = 1f;
                s.layerDepth = 0.5f; s.displacedFraction = 0.6f; s.excavationRate = 0.002f; s.bulldozeFactor = 0.18f; s.rutRepaintLayer = -1;
            });
            var snow = MapBuilder.Soil("Snow", s =>
            {
                // Rough first numbers (Wong's snow, stiffened); tuned with the cold corner later.
                s.n = 1.6f; s.kc = 4f; s.kphi = 4000f; s.cohesionKPa = 4f; s.frictionAngleDeg = 25f; s.shearModulusK = 0.04f;
                s.treadBite = 1.2f; s.tyreFriction = 0.3f; s.tyreRollingResistance = 0.03f; s.stickiness = 0.5f;
                s.layerDepth = 0.2f; s.displacedFraction = 0.05f; s.excavationRate = 0.001f; s.bulldozeFactor = 0.1f; s.rutRepaintLayer = -1;
            });

            // The wet zone's bog and clay: the same soils with deeper soft layers (0.6 m and 0.9 m).
            SoilType Deeper(string name, SoilType from, float depth)
            {
                var s = MapBuilder.Soil(name, d => EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(from), d));
                s.layerDepth = depth;
                return s;
            }
            var bogMud = Deeper("BogMud", old.mud, 0.6f);
            var bogClay = Deeper("BogClay", clay, 0.9f);

            void Set(SoilType s, S id, SoilType under, string feel)
            {
                s.textureLayer = (int)SandboxLayout.SoilTexture[(int)id];
                s.baseSoil = under;
                s.feel = feel;
                EditorUtility.SetDirty(s);
            }
            Set(pavement, S.Pavement, pavement, "Full grip, no sinking. Sport and highway tyres shine; mud tyres squirm.");
            Set(hardpack, S.Hardpack, firm, "Firm dirt road. Good grip, faint tracks, nothing gets stuck.");
            Set(gravel, S.Gravel, firm, "Loose stones on top: slides wide in corners, light ruts.");
            Set(washboard, S.Washboard, firm, "Hard ripples: at speed the wheels skip. Slow down or air down.");
            Set(old.grass, S.Grass, firm, "Slippery on climbs; ruts tear it down to dirt.");
            Set(loose, S.LooseDirt, firm, "Soft and dusty: digs in and the ruts stay. Trail or mud tyres, 4H.");
            Set(sand, S.Sand, firm, "Deep and draggy: keep your momentum, 4H, air down. 2H digs itself in.");
            Set(old.mud, S.Mud, firm, "Deep and sticky. 2H gets stuck; mud tyres in 4H or 4L pull through.");
            Set(clay, S.Clay, firm, "The worst of it: deepest and stickiest. Mud tyres, 4L, or the winch.");
            Set(rock, S.Rock, rock, "Hard and grippy. Low pressure and 4L for the steep stuff.");
            Set(snow, S.Snow, hardpack, "Not tuned yet: soft, packs down into a track.");
            Set(ice, S.Ice, ice, "Not tuned yet: almost no grip. 4H gets you moving, nothing stops you.");
            Set(firm, S.FirmDirt, firm, "Firm base soil under the soft layers.");
            Set(bogMud, S.BogMud, firm, "Mud with a 0.6 m soft layer: proper bog.");
            Set(bogClay, S.BogClay, firm, "Clay with a 0.9 m soft layer. Mud tyres, 4L, or the winch.");
            AssetDatabase.SaveAssets();

            return new[] { pavement, hardpack, gravel, washboard, old.grass, loose, sand, old.mud, clay, rock, snow, ice, firm, bogMud, bogClay };
        }
    }
}
