using System.Linq;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Vehicle.Parts;
using Offroad.World;
using Offroad.Yard;
using UnityEngine;

namespace Offroad.Building
{
    /// <summary>
    /// The build stand you can see, even with nothing on it: a dark pad on the garage floor with yellow edges, an arrow
    /// and FRONT painted where the front of a build goes, and a BUILD STAND sign behind it. Look at the sign and press
    /// E to start building. Only looks: the build itself stands on its own jig (see Jig), and nothing here gets in the
    /// way of walking round it or carrying parts to it.
    /// </summary>
    public class StandFixture : MonoBehaviour
    {
        static readonly Color Yellow = new Color(0.97f, 0.72f, 0.1f), Pad = new Color(0.16f, 0.27f, 0.29f), Ink = new Color(0.11f, 0.16f, 0.17f);

        public static StandFixture Make(Transform parent)
        {
            var go = new GameObject("Build stand (the one you can see)");
            go.transform.SetParent(parent, false);
            var f = go.AddComponent<StandFixture>();
            f.Build();
            return f;
        }

        /// <summary>The sign you look at to start building, on the map.</summary>
        public static Vector3 SignAt { get; private set; }

        float builtFor = -1f;

        void Build()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            var lim = LiveBuild.Limits;
            builtFor = lim.halfLong;
            Vector3 c = StarterTrucks.StandSpot; c.y = SandboxTown.Ground;
            // Sit on the garage floor, whatever height its slab is.
            foreach (var h in Physics.RaycastAll(c + Vector3.up * 3f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                if (!h.collider.transform.IsChildOf(transform) && h.collider.attachedRigidbody == null) { c.y = h.point.y; break; }
            // The stand's own space: a build's front (+z) faces the way the stand faces (see GarageBuilder.StandHome).
            transform.SetPositionAndRotation(c, Quaternion.Euler(0f, 180f, 0f));
            float hw = lim.halfWide + 0.15f, hl = lim.halfLong + 0.15f;
            var pad = PartMaterials.Paint(Pad);
            var yellow = PartMaterials.Paint(Yellow);
            Flat("Pad", Vector3.zero, new Vector2(hw * 2f, hl * 2f), pad, 0.015f);
            for (int s = -1; s <= 1; s += 2)
            {
                Flat("Edge", new Vector3(s * hw, 0f, 0f), new Vector2(0.09f, hl * 2f + 0.09f), yellow, 0.02f);
                Flat("Edge", new Vector3(0f, 0f, s * hl), new Vector2(hw * 2f + 0.09f, 0.09f), yellow, 0.02f);
            }
            // An arrow down the middle pointing to the front, and FRONT painted at its tip.
            Flat("Arrow", new Vector3(0f, 0f, hl - 0.95f), new Vector2(0.09f, 0.9f), yellow, 0.02f);
            for (int s = -1; s <= 1; s += 2)
            {
                var head = Flat("Arrow head", new Vector3(s * 0.11f, 0f, hl - 0.6f), new Vector2(0.08f, 0.34f), yellow, 0.02f);
                head.localRotation = Quaternion.Euler(0f, -s * 35f, 0f);
            }
            var front = SandboxTown.Sign(transform, "FRONT", Vector3.zero, 0.9f, S180: false, ink: Yellow, board: Pad);
            front.transform.localPosition = new Vector3(0f, 0.04f, hl - 0.3f);
            front.transform.localRotation = Quaternion.Euler(90f, 180f, 0f);
            foreach (var col in front.GetComponentsInChildren<Collider>()) Destroy(col);

            // The sign behind it, on two yellow posts.
            float back = -hl - 0.35f;
            for (int s = -1; s <= 1; s += 2)
            {
                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.name = "Sign post";
                post.transform.SetParent(transform, false);
                post.transform.localPosition = new Vector3(s * 0.8f, 1.15f, back);
                post.transform.localScale = new Vector3(0.07f, 1.15f, 0.07f);
                post.GetComponent<MeshRenderer>().sharedMaterial = yellow;
            }
            var sign = SandboxTown.Sign(transform, "BUILD STAND", Vector3.zero, 1.7f, S180: false, ink: Yellow, board: Ink);
            sign.transform.localPosition = new Vector3(0f, 2.15f, back);
            sign.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            SignAt = transform.TransformPoint(new Vector3(0f, 1.9f, back));
        }

        Transform Flat(string name, Vector3 at, Vector2 size, Material m, float lift)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at + Vector3.up * lift;
            go.transform.localScale = new Vector3(size.x, 0.03f, size.y);   // a low steel mat, so no floor slab hides it
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        void Update()
        {
            // The hoist makes room for longer builds: the pad grows with it.
            if (!Mathf.Approximately(builtFor, LiveBuild.Limits.halfLong)) Build();
        }

        /// <summary>Look at the sign and press E: build on the stand.</summary>
        public static void AddSpot()
        {
            YardSpots.All.Add(new YardSpot
            {
                at = SignAt, reach = 4.5f,
                text = () => GarageBuilder.Open ? null : $"Build stand\n{InputReader.Button("E", "B", "A")}  build here",
                press = () => { if (GarageBuilder.Instance != null) GarageBuilder.Instance.OpenStand(); },
            });
        }
    }
}
