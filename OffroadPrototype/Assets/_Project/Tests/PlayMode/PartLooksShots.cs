using System.Collections;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>
    /// Pictures only: lays out a timber frame, a steel frame and every buildable part on a workshop floor and takes
    /// close-ups and a play-distance view (logs/shots/partlooks_*.png), to judge how the parts look.
    /// </summary>
    public class PartLooksShots
    {
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        static IEnumerator Shot(Camera c, Vector3 from, Vector3 at, string name, float fov = 50f)
        {
            c.fieldOfView = fov;
            c.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            yield return ScrapBuildShot.Take(c, "partlooks_" + name);
        }

        static void Beam(Transform root, Vector3 a, Vector3 b, float size, bool wood, Material paint)
        {
            var go = new GameObject("Beam");
            go.transform.SetParent(root, false);
            go.transform.localPosition = a;
            var pl = new PartPlacement(PartIds.Tube, a, 0.7f) { end = b, size = size, material = wood ? TubeSizes.Timber : TubeSizes.Steel, welded = Mathf.Abs(a.y - b.y) > 0.1f || Mathf.Abs(a.z - b.z) > 2f };
            var spec = PartCatalog.Get(PartIds.Tube);
            PartShapes.DrawnTube(new PartBuild { root = root, part = go.transform, spec = spec, placement = pl, condition = 0.7f, Paint = paint });
        }

        static void Frame(Transform root, bool wood, Material paint)
        {
            float rail = wood ? 0.12f : 0.06f, cross = wood ? 0.08f : 0.042f, y = 0.35f;
            foreach (float x in new[] { -0.5f, 0.5f }) Beam(root, V(x, y, -1.1f), V(x, y, 1.1f), rail, wood, paint);
            foreach (float z in new[] { -1.1f, 0f, 1.1f }) Beam(root, V(-0.5f, y, z), V(0.5f, y, z), cross, wood, paint);
            foreach (float x in new[] { -0.5f, 0.5f }) Beam(root, V(x, y, -0.3f), V(x * 0.8f, 1.3f, -0.4f), cross, wood, paint);
            Beam(root, V(-0.4f, 1.3f, -0.4f), V(0.4f, 1.3f, -0.4f), cross, wood, paint);
        }

        static GameObject Put(string id, Vector3 at, float yaw = 0f)
        {
            var g = PartLooks.Make(id, 0.6f);
            g.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            foreach (var rb in g.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
            return g;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator PartPictures()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = false;
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null; yield return null;
            var cam = Camera.main;
            foreach (var mb in cam.GetComponents<MonoBehaviour>()) if (mb.GetType().Name.Contains("Camera") && mb.GetType().Name != "HDAdditionalCameraData") mb.enabled = false;
            cam.nearClipPlane = 0.05f;

            Vector3 O = new Vector3(600f, 160f, 470f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = O - Vector3.up * 0.1f; floor.GetComponent<BoxCollider>().size = V(30f, 0.2f, 20f); floor.GetComponent<MeshFilter>().sharedMesh = Offroad.World.Surfaces.MetricBox(V(30f, 0.2f, 20f));
            floor.GetComponent<Renderer>().sharedMaterial = Offroad.World.Surfaces.Worn("Shot floor", new Color(0.42f, 0.38f, 0.33f), 0.15f, 0f, Offroad.World.Surfaces.Bump.Grime, 0.15f, 3f);
            var back = GameObject.CreatePrimitive(PrimitiveType.Cube);
            back.transform.position = O + V(0f, 3f, 8f); back.GetComponent<BoxCollider>().size = V(30f, 6f, 0.2f); back.GetComponent<MeshFilter>().sharedMesh = Offroad.World.Surfaces.MetricBox(V(30f, 6f, 0.2f));
            back.GetComponent<Renderer>().sharedMaterial = Offroad.World.Surfaces.Worn("Shot wall", new Color(0.5f, 0.44f, 0.36f), 0.1f, 0f, Offroad.World.Surfaces.Bump.Siding, 1f, 2f);

            var timber = new GameObject("Timber frame").transform; timber.position = O + V(-4f, 0f, 0f);
            Frame(timber, true, null);
            var steel = new GameObject("Steel frame").transform; steel.position = O + V(-1.3f, 0f, 0f);
            Frame(steel, false, PartMaterials.Paint(new Color(0.55f, 0.12f, 0.08f)));

            // Wheels, axles, engines in rows in front of the frames.
            float x = 1.2f;
            foreach (var id in new[] { PartIds.MicroWheel, PartIds.WheelAllTerrain, PartIds.WheelMud, PartIds.WheelPickup, PartIds.WheelWood })
            { Put(id, O + V(x, 0f, -1.6f), -110f); x += 0.75f; }
            Put(PartIds.MicroFrontAxle, O + V(2.5f, 0f, 0.2f));
            Put(PartIds.MicroRearAxle, O + V(2.5f, 0f, 1.2f));
            Put(PartIds.TrailerAxle, O + V(2.5f, 0f, 2.3f));
            x = 5.0f;
            foreach (var id in new[] { PartIds.MicroEngine, PartIds.EngineRattler, PartIds.EnginePickup }) { Put(id, O + V(x, 0f, -1.4f), 150f); x += 1.1f; }
            Put(PartIds.BucketSeat, O + V(5.0f, 0f, 0.6f), 200f);
            Put(PartIds.BenchSeat, O + V(6.4f, 0f, 0.6f), 200f);
            Put(PartIds.SmallWinch, O + V(7.7f, 0f, 0.6f), 200f);
            Put(PartIds.TankSmall, O + V(5.0f, 0f, 1.8f), 20f);
            Put(PartIds.TankFlat, O + V(6.0f, 0f, 1.8f), 20f);
            Put(PartIds.TankDrum, O + V(7.2f, 0f, 1.8f), 20f);
            Put(PartIds.PlankBed, O + V(-4f, 0f, 3.4f), 10f);
            Put(PartIds.LogBed, O + V(-2.2f, 0f, 3.4f), -10f);
            Put(PartIds.MicroBed, O + V(0.4f, 0f, 4.2f), 0f);
            Put(PartIds.TrailerDeck, O + V(3.4f, 0f, 4.4f), 0f);
            Put(PartIds.BuggyFrame, O + V(-7f, 0f, 1.5f), 30f);
            Put(PartIds.MicroFrame, O + V(9.6f, 0f, 1.5f), 0f);
            Put(PartIds.Driveshaft, O + V(1.4f, 0f, 2.4f), 0f);
            Put(PartIds.SpringsStock, O + V(1.4f, 0f, 1.0f), 0f);
            var standCar = VehicleFactory.Build(Blueprints.Stand("Look stand"), O + V(-9.5f, 0.6f, 4.5f), Quaternion.Euler(0f, 30f, 0f));

            // A whole micro truck for scale and the in-game wheel look.
            var truck = VehicleFactory.Build(Blueprints.MicroTruck("Look truck"), O + V(-9f, 0.6f, -3.5f), Quaternion.Euler(0f, 60f, 0f));
            yield return new WaitForSeconds(1.5f);
            if (truck != null) { var rb = truck.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true; }
            if (standCar != null) { var rb2 = standCar.GetComponent<Rigidbody>(); if (rb2 != null) rb2.isKinematic = true; }
            Debug.Log($"[PartLooks] triangles: {Tris(timber)} timber frame, {Tris(steel)} steel frame");

            yield return Shot(cam, O + V(-2.6f, 2.6f, -4.2f), O + V(-2.6f, 0.4f, 0.3f), "frames");
            yield return Shot(cam, O + V(-3.2f, 0.75f, -1.75f), O + V(-3.5f, 0.35f, -1.1f), "timber_close", 45f);
            yield return Shot(cam, O + V(-0.6f, 0.75f, -1.75f), O + V(-0.8f, 0.35f, -1.1f), "steel_close", 45f);
            yield return Shot(cam, O + V(2.7f, 1.0f, -3.4f), O + V(2.7f, 0.3f, -1.6f), "wheels");
            yield return Shot(cam, O + V(1.5f, 0.6f, -2.5f), O + V(1.2f, 0.25f, -1.6f), "wheel_close", 40f);
            yield return Shot(cam, O + V(2.5f, 1.8f, -1.2f), O + V(2.5f, 0.1f, 1.2f), "axles");
            yield return Shot(cam, O + V(6.1f, 1.4f, -3.4f), O + V(6.1f, 0.3f, -1.4f), "engines");
            yield return Shot(cam, O + V(5.1f, 0.9f, -2.3f), O + V(5.0f, 0.25f, -1.4f), "engine_close", 40f);
            yield return Shot(cam, O + V(6.3f, 1.4f, -0.9f), O + V(6.3f, 0.3f, 1.2f), "seats_tanks_winch");
            yield return Shot(cam, O + V(-0.8f, 2.6f, 0.6f), O + V(-0.8f, 0.2f, 3.8f), "beds");
            yield return Shot(cam, O + V(-7f, 2.2f, -1.5f), O + V(-7f, 0.6f, 1.5f), "buggy_frame");
            yield return Shot(cam, O + V(-6.5f, 2.0f, -6.6f), O + V(-9f, 0.6f, -3.5f), "truck");
            yield return Shot(cam, O + V(-7.3f, 1.6f, 2.4f), O + V(-9.5f, 0.3f, 4.5f), "dolly");
            yield return Shot(cam, O + V(0f, 4.5f, -9f), O + V(0f, 0.3f, 0.5f), "overview", 60f);
            Assert.Pass();
        }

        static int Tris(Transform t)
        {
            int n = 0;
            foreach (var f in t.GetComponentsInChildren<MeshFilter>()) if (f.sharedMesh != null) n += f.sharedMesh.triangles.Length / 3;
            return n;
        }
    }
}
