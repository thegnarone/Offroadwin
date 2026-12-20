using UnityEngine;

namespace Offroad.Player
{
    /// <summary>
    /// The people you can play as: ordinary working folk in worn clothes. Each is one of the two free Quaternius bodies,
    /// reshaped in code to an everyday build (see <see cref="BodyShaper"/>), with clothes, hair and a cap. Add one by
    /// adding a line; co-op sends only the number, so keep the order.
    /// </summary>
    public static class Outfits
    {
        public enum Pattern : byte { Plain, Canvas, Denim, Check }
        public enum Hair : byte { None, Buzzed, Parted, Long, Buns, BuzzedFemale }

        public class Outfit
        {
            public string name, blurb;
            public bool female, darkSkin;
            /// <summary>Metres tall.</summary>
            public float height = 1.76f;
            /// <summary>How far the gym muscle comes off: 0 none, 1 a lot. Belly: 0 none, 1 a good one.</summary>
            public float lean = 0.75f, belly;
            public Color top, bottom, boots = new Color(0.2f, 0.14f, 0.09f), hairColour = new Color(0.16f, 0.11f, 0.07f);
            public Pattern topPattern = Pattern.Canvas, bottomPattern = Pattern.Canvas;
            /// <summary>Second colour of a check.</summary>
            public Color check;
            public Hair hair;
            public bool beard, cap;
            public Color capColour;
            /// <summary>One piece: the top runs down the legs too (no belt line).</summary>
            public bool coveralls;
        }

        public static readonly Outfit[] All =
        {
            new Outfit
            {
                name = "Dale", blurb = "Mechanic. Faded coveralls, older than he is.",
                height = 1.78f, lean = 0.8f, belly = 0.25f, coveralls = true,
                top = new Color(0.25f, 0.3f, 0.36f), bottom = new Color(0.25f, 0.3f, 0.36f),
                hair = Hair.Buzzed, cap = true, capColour = new Color(0.42f, 0.38f, 0.3f), hairColour = new Color(0.22f, 0.15f, 0.09f),
            },
            new Outfit
            {
                name = "Rosa", blurb = "Hauler. Canvas jacket, jeans, no patience.",
                female = true, darkSkin = true, height = 1.67f, lean = 0.85f,
                top = new Color(0.36f, 0.36f, 0.24f), bottom = new Color(0.22f, 0.28f, 0.38f), bottomPattern = Pattern.Denim,
                hair = Hair.Buns, hairColour = new Color(0.08f, 0.06f, 0.05f),
            },
            new Outfit
            {
                name = "Walt", blurb = "Old logger. Flannel and a belly that earned it.",
                height = 1.74f, lean = 0.85f, belly = 0.9f,
                top = new Color(0.5f, 0.13f, 0.1f), check = new Color(0.08f, 0.07f, 0.07f), topPattern = Pattern.Check,
                bottom = new Color(0.33f, 0.27f, 0.2f),
                hair = Hair.Parted, beard = true, hairColour = new Color(0.62f, 0.6f, 0.56f),
            },
            new Outfit
            {
                name = "Jo", blurb = "Welder. Tan coveralls, sleeves to the elbow.",
                female = true, height = 1.7f, lean = 0.8f, coveralls = true,
                top = new Color(0.56f, 0.47f, 0.33f), bottom = new Color(0.56f, 0.47f, 0.33f),
                hair = Hair.Long, hairColour = new Color(0.35f, 0.22f, 0.12f),
            },
            new Outfit
            {
                name = "Marcus", blurb = "Scrapper. Denim jacket, work pants.",
                darkSkin = true, height = 1.82f, lean = 0.7f,
                top = new Color(0.3f, 0.38f, 0.48f), topPattern = Pattern.Denim, bottom = new Color(0.25f, 0.24f, 0.21f),
                hair = Hair.Buzzed, hairColour = new Color(0.06f, 0.05f, 0.04f), cap = true, capColour = new Color(0.12f, 0.12f, 0.12f),
            },
        };

        public static Outfit Get(int i) => All[((i % All.Length) + All.Length) % All.Length];

        const string Key = "Offroad.Outfit";
        static int fromCommandLine = -2;

        /// <summary>"-outfit N" on the command line (the co-op test launchers give each window its own person); -1 if not given.</summary>
        static int CommandLine
        {
            get
            {
                if (fromCommandLine != -2) return fromCommandLine;
                fromCommandLine = -1;
                var args = System.Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++)
                    if (args[i] == "-outfit" && int.TryParse(args[i + 1], out int n)) fromCommandLine = ((n % All.Length) + All.Length) % All.Length;
                return fromCommandLine;
            }
        }

        static int session = -1;

        /// <summary>Who you play as on this PC. Kept between games (a command-line pick lasts this game only).</summary>
        public static int Mine
        {
            get => session >= 0 ? session : CommandLine >= 0 ? CommandLine : ((PlayerPrefs.GetInt(Key, 0) % All.Length) + All.Length) % All.Length;
            set { session = value; if (CommandLine < 0) { PlayerPrefs.SetInt(Key, value); PlayerPrefs.Save(); } }
        }

        /// <summary>A test or measuring run: don't stop to ask who you are.</summary>
        public static bool Automated
        {
            get
            {
                if (Application.isBatchMode || CommandLine >= 0) return true;
                foreach (var a in System.Environment.GetCommandLineArgs())
                    if (a == "-nettest" || a == "-benchshot" || a == "-perfprobe" || a == "-launchtest") return true;
                return false;
            }
        }

        /// <summary>True once you've picked (the picker shows on a first game).</summary>
        public static bool Chosen
        {
            get => PlayerPrefs.GetInt(Key + ".chosen", 0) == 1;
            set { PlayerPrefs.SetInt(Key + ".chosen", value ? 1 : 0); PlayerPrefs.Save(); }
        }
    }
}
