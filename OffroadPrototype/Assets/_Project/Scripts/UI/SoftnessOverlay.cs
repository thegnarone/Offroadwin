using Offroad.Player;
using Offroad.Soil;
using Offroad.Terrain;
using UnityEngine;

namespace Offroad.UI
{
    /// <summary>
    /// Dev overlay for tuning: colours the ground around you by how soft it is. Each square metre gets a tile
    /// coloured by how deep a micro truck's tyre would sink there standing still: green firm, yellow soft,
    /// red deep. Pale blue marks very slick ground (ice). Turned on in F2 > Soils.
    /// </summary>
    public class SoftnessOverlay : MonoBehaviour
    {
        const int N = 48;                 // tiles across
        const float Cell = 1f, Tile = 0.7f;
        // A micro truck's tyre: about a quarter of 740 kg on a 0.3 m tyre, 0.2 m wide, at 35 psi.
        const float LoadKN = 1.8f, Radius = 0.3f, Width = 0.2f, PressureKPa = 240f * 1.15f + 25f;

        static SoftnessOverlay instance;
        static bool on;

        public static bool On
        {
            get => on;
            set
            {
                on = value;
                if (on && instance == null) instance = new GameObject("SoftnessOverlay").AddComponent<SoftnessOverlay>();
                if (instance != null) instance.gameObject.SetActive(on);
            }
        }

        Mesh mesh;
        Texture2D colours;
        Vector3[] verts;
        float timer;

        void Awake()
        {
            mesh = new Mesh { name = "Softness overlay", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            verts = new Vector3[N * N * 4];
            var uv = new Vector2[verts.Length];
            var tris = new int[N * N * 6];
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                int c = z * N + x, v = c * 4, t = c * 6;
                var mid = new Vector2((x + 0.5f) / N, (z + 0.5f) / N);   // each tile shows its own pixel
                for (int k = 0; k < 4; k++) uv[v + k] = mid;
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v + 1; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
            mesh.vertices = verts;
            mesh.uv = uv;
            mesh.triangles = tris;
            colours = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var shader = Shader.Find("HDRP/Lit");
            var mat = shader != null ? new Material(shader) : new Material(Shader.Find("Standard"));
            mat.SetTexture("_BaseColorMap", colours);
            mat.SetTexture("_MainTex", colours);
            mat.SetFloat("_Smoothness", 0f);
            mat.SetColor("_EmissiveColor", Color.white * 0.6f);
            mat.SetTexture("_EmissiveColorMap", colours);
            mat.EnableKeyword("_EMISSIVE_COLOR_MAP");
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        void Update()
        {
            if ((timer -= Time.unscaledDeltaTime) > 0f) return;
            timer = 0.3f;
            var terrain = DeformableTerrain.Instance;
            if (terrain == null) return;
            var sw = VehicleSwitcher.Instance;
            Vector3 centre = sw != null && sw.Current != null && !sw.OnFoot ? sw.Current.transform.position
                           : sw != null && sw.player != null ? sw.player.transform.position
                           : Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            float ox = Mathf.Floor(centre.x) - N * 0.5f * Cell, oz = Mathf.Floor(centre.z) - N * 0.5f * Cell;
            var px = new Color32[N * N];
            float pad = (Cell - Tile) * 0.5f;
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                int c = z * N + x, v = c * 4;
                float x0 = ox + x * Cell + pad, z0 = oz + z * Cell + pad;
                var mid = new Vector3(x0 + Tile * 0.5f, 0f, z0 + Tile * 0.5f);
                float h = DeformableTerrain.HeightAt(mid, 0f) + 0.06f;
                verts[v] = new Vector3(x0, h, z0);
                verts[v + 1] = new Vector3(x0 + Tile, h, z0);
                verts[v + 2] = new Vector3(x0, h, z0 + Tile);
                verts[v + 3] = new Vector3(x0 + Tile, h, z0 + Tile);
                var dt = DeformableTerrain.At(mid);
                if (dt == null) { px[c] = new Color32(80, 80, 80, 255); continue; }
                var sample = dt.SampleSoil(mid);
                float sink = Mathf.Min(SoilModel.Sinkage(sample.Soil, LoadKN, Radius, Width, PressureKPa), sample.DepthToBase);
                Color col = sink < 0.02f ? Color.Lerp(new Color(0.2f, 0.75f, 0.25f), new Color(0.95f, 0.85f, 0.2f), sink / 0.02f)
                          : Color.Lerp(new Color(0.95f, 0.85f, 0.2f), new Color(0.9f, 0.15f, 0.1f), Mathf.Clamp01((sink - 0.02f) / 0.1f));
                if (sample.Soil.tyreFriction < 0.25f && sink < 0.02f) col = new Color(0.55f, 0.8f, 1f);
                px[c] = col;
            }
            colours.SetPixels32(px);
            colours.Apply(false);
            mesh.vertices = verts;
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
        }

        void OnDestroy() { if (instance == this) instance = null; }
    }
}
