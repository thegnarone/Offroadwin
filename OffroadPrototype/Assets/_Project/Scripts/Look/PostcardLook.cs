using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace Offroad.Look
{
    /// <summary>
    /// The "dirty postcard" picture: a warm-gold light and teal shade grade, a little haze, a softer painted sky,
    /// a gentle vignette and a soft ink outline round near things. One global volume made in code, laid over
    /// whatever lighting the map has, so every map and every version gets the same look. Start the game with
    /// -nolook to see it without (for before and after pictures).
    /// </summary>
    public class PostcardLook : MonoBehaviour
    {
        public static PostcardLook Instance { get; private set; }
        /// <summary>Off with -nolook on the command line.</summary>
        public static bool Wanted = !System.Environment.CommandLine.Contains("-nolook");

        // ---------------------------------------------------------------- the dials
        // Grade
        public static Color ShadeTint = new Color(0.45f, 0.52f, 0.54f);   // teal in the shadows
        public static Color LightTint = new Color(0.58f, 0.52f, 0.44f);   // warm gold in the light
        public const float ToneBalance = 0f;       // more of the picture counts as "light"
        public const float Contrast = 10f;
        public const float Saturation = 6f;
        // Haze and sky
        public static Color HazeColour = new Color(0.98f, 0.95f, 0.90f);
        public const float HazeDistance = 800f;    // metres until the haze is thick (the map had 900)
        public static Color HorizonTint = new Color(1.00f, 0.95f, 0.88f);
        public static Color ZenithTint = new Color(0.82f, 0.93f, 1.00f);
        // Outline
        public const float OutlineStrength = 0.6f;
        public const float OutlineNear = 12f, OutlineFar = 70f;
        public static Color Ink = new Color(0.22f, 0.16f, 0.12f);

        Volume volume;
        CustomPassVolume passes;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Wanted || Instance != null || Application.isBatchMode) return;
            var go = new GameObject("Postcard look");
            DontDestroyOnLoad(go);
            go.AddComponent<PostcardLook>();
        }

        void Awake()
        {
            Instance = this;
            volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50f;
            volume.sharedProfile = MakeProfile();

            var shader = Resources.Load<Shader>("Look/PostcardOutline");
            if (shader != null)
            {
                passes = gameObject.AddComponent<CustomPassVolume>();
                passes.isGlobal = true;
                passes.injectionPoint = CustomPassInjectionPoint.BeforePostProcess;
                var mat = new Material(shader) { hideFlags = HideFlags.DontSave };
                mat.SetFloat("_Strength", OutlineStrength);
                mat.SetFloat("_Near", OutlineNear);
                mat.SetFloat("_Far", OutlineFar);
                mat.SetFloat("_DepthEdge", 0.06f);
                mat.SetFloat("_NormalEdge", 0.35f);
                mat.SetColor("_Ink", Ink);
                var pass = (FullScreenCustomPass)passes.AddPassOfType(typeof(FullScreenCustomPass));
                pass.name = "Postcard outline";
                pass.fullscreenPassMaterial = mat;
                pass.materialPassName = "Outline";
                pass.fetchColorBuffer = false;
                pass.targetColorBuffer = CustomPass.TargetBuffer.Camera;
                pass.targetDepthBuffer = CustomPass.TargetBuffer.None;
                pass.clearFlags = ClearFlag.None;
            }
            else Debug.LogWarning("[Look] the outline shader is missing: no outline");
            Debug.Log("[Look] postcard look on");
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        static VolumeProfile MakeProfile()
        {
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            p.hideFlags = HideFlags.DontSave;

            var split = p.Add<SplitToning>(true);
            split.shadows.value = ShadeTint;
            split.highlights.value = LightTint;
            split.balance.value = ToneBalance;

            var adjust = p.Add<ColorAdjustments>();
            adjust.contrast.Override(Contrast);
            adjust.saturation.Override(Saturation);
            adjust.colorFilter.Override(new Color(1.00f, 0.99f, 0.96f));   // a touch of sun-bleached paper

            var smh = p.Add<ShadowsMidtonesHighlights>();
            smh.shadows.Override(new Vector4(0.92f, 1.00f, 1.04f, -0.02f)); // deep shade a little cool, not black
            smh.highlights.Override(new Vector4(1.04f, 1.00f, 0.94f, 0f));

            var bloom = p.Add<Bloom>();
            bloom.intensity.Override(0.22f);
            bloom.scatter.Override(0.72f);
            bloom.tint.Override(new Color(1f, 0.9f, 0.75f));

            var vig = p.Add<Vignette>();
            vig.intensity.Override(0.22f);
            vig.smoothness.Override(0.45f);
            vig.color.Override(new Color(0.20f, 0.13f, 0.08f));

            // (The map's own haze and sky are left as they are: overriding them here thickened the haze until the
            // mountains and the blue went. The warmth comes from the grade instead.)
            return p;
        }
    }
}
