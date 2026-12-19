using Offroad.Terrain;
using UnityEngine;

namespace Offroad.Player
{
    /// <summary>
    /// Quick dig/fill tool for testing (press T). Left mouse digs, right mouse fills (G switches between dirt and gravel),
    /// scroll changes the size. Uses the same stamps as everything else, so it's the start of the
    /// shovel/blade and of player-built paths later.
    /// </summary>
    public class TerrainTool : MonoBehaviour
    {
        public ChaseCamera chaseCamera;
        public float radius = 2f;
        public float minRadius = 0.5f, maxRadius = 8f;
        [Tooltip("Metres per second at the centre of the brush.")]
        public float rate = 0.6f;
        [Tooltip("Terrain layer that filled soil is painted as.")]
        public int fillLayer = 1;
        [Tooltip("What right-click fills with, by soil name; G cycles. Gravel over mud is how you fix a mud spot.")]
        public string[] fillSoils = { "", "Gravel" };
        int fillChoice;

        /// <summary>What the fill puts down, for the HUD.</summary>
        public string FillName => fillSoils[fillChoice] == "" ? "dirt" : fillSoils[fillChoice].ToLowerInvariant();

        public bool Active { get; private set; }
        /// <summary>Set while the dev menu is open so clicks on it don't dig.</summary>
        public bool Blocked { get; set; }
        public bool HasTarget { get; private set; }
        public Vector3 TargetPoint { get; private set; }

        LineRenderer ring;
        Camera cam;

        void Start()
        {
            cam = Camera.main;
            var go = new GameObject("ToolRing");
            go.transform.SetParent(transform, false);
            ring = go.AddComponent<LineRenderer>();
            ring.loop = true;
            ring.positionCount = 48;
            ring.widthMultiplier = 0.08f;
            ring.useWorldSpace = true;
            var shader = Shader.Find("HDRP/Unlit");
            if (shader != null)
            {
                var m = new Material(shader);
                m.SetColor("_UnlitColor", new Color(1f, 0.75f, 0.2f));
                ring.material = m;
            }
            ring.enabled = false;
        }

        void Update()
        {
            var input = InputReader.Instance;
            if (input == null || DeformableTerrain.All.Count == 0) return;

            // In the game you dig with the shovel in your hand; this big one is a sandbox toy.
            if (input.ToolPressed)
            {
                if (VehicleSwitcher.ScratchStart) { if (Offroad.Tools.Hotbar.Instance != null) Offroad.Tools.Hotbar.Instance.Pick(Offroad.Tools.Tool.Shovel); }
                else Active = !Active;
            }
            if (Active && input.FillMaterialPressed) fillChoice = (fillChoice + 1) % fillSoils.Length;
            if (chaseCamera != null) chaseCamera.FreeCursor = Active && !input.UsingPad;
            ring.enabled = false;
            HasTarget = false;
            if (!Active || Blocked) return;

            radius = Mathf.Clamp(radius + input.Zoom * 4f, minRadius, maxRadius);

            Ray ray = cam.ScreenPointToRay(input.Pointer);
            if (input.UsingPad && chaseCamera != null && chaseCamera.target != null)
            {
                // With a controller: aim at the ground a few metres ahead of you, the way the camera faces.
                Vector3 ahead = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                Vector3 spot = chaseCamera.target.position + ahead * (3.5f + radius);
                ray = new Ray(spot + Vector3.up * 30f, Vector3.down);
            }
            if (!Physics.Raycast(ray, out RaycastHit hit, 500f, ~0, QueryTriggerInteraction.Ignore)) return;
            var ground = DeformableTerrain.ForCollider(hit.collider);
            if (ground == null) return;
            HasTarget = true;
            TargetPoint = hit.point;
            DrawRing(ground, hit.point);

            bool dig = input.Primary, fill = input.Secondary;
            if (dig == fill) return;
            int newSoil = 0, paint = fillLayer;
            if (fill && fillSoils[fillChoice] != "")
            {
                int i = ground.SoilIndex(fillSoils[fillChoice]);
                if (i >= 0) { newSoil = i + 1; paint = ground.Soils[i].textureLayer; }
            }
            DeformableTerrain.ApplyStampAll(new TerrainStamp
            {
                NewSoil = dig ? 0 : newSoil,
                Kind = dig ? StampKind.Dig : StampKind.Fill,
                Center = hit.point,
                Width = radius,
                Amount = rate * Time.deltaTime,
                SoilLayer = dig ? -1 : paint,
                PaintStrength = 0.1f,
            });
        }

        void DrawRing(DeformableTerrain ground, Vector3 c)
        {
            ring.enabled = true;
            for (int i = 0; i < ring.positionCount; i++)
            {
                float a = i / (float)ring.positionCount * Mathf.PI * 2f;
                Vector3 p = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                p.y = DeformableTerrain.HeightAt(p, c.y) + 0.06f;
                ring.SetPosition(i, p);
            }
        }
    }
}
