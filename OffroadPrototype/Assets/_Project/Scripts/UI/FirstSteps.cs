using System.Collections.Generic;
using Offroad.Building;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Tools;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using Offroad.Yard;
using UnityEngine;

namespace Offroad.UI
{
    /// <summary>
    /// The scratch game's first hour: what to do next and how, from bare hands to driving your first machine out of the
    /// yard, with a marker on the thing to go to. Every step is worked out from how things are (nothing is scripted), so
    /// doing it in another order just skips ahead. Once something of yours has left the yard it never comes back.
    /// </summary>
    public class FirstSteps : MonoBehaviour
    {
        /// <summary>Steel: get something to build a frame from (old planks first: a wooden frame is the quick start; steel comes after).</summary>
        public enum Step { Tools, Steel, Frame, Parts, Weld, Fuel, Drive, Done }
        public static FirstSteps Instance { get; private set; }
        public Step Now { get; private set; }
        public string Title { get; private set; } = "";
        public string How { get; private set; } = "";
        public Vector3? Where { get; private set; }
        string mark;

        const float G = SandboxLayout.Base, SteelFirst = 25f, TimberFirst = 24f;
        static readonly (PartKind kind, string id, int many, string name)[] Needs =
        {
            (PartKind.Axle, PartIds.MicroFrontAxle, 2, "axles"), (PartKind.Wheel, PartIds.MicroWheel, 4, "wheels"), (PartKind.Engine, PartIds.MicroEngine, 1, "engine"),
            (PartKind.Seat, PartIds.BucketSeat, 1, "seat"), (PartKind.Tank, PartIds.TankSmall, 1, "tank"),
        };

        public static void EnsureExists()
        {
            if (Instance != null) Destroy(Instance.gameObject);
            Instance = null;
            if (!SandboxTown.AtYard) return;
            Instance = new GameObject("First steps").AddComponent<FirstSteps>();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>From a save: the steps already behind you.</summary>
        public static int Saved { get => Instance != null ? (int)Instance.Now : 0; set { if (Instance != null) Instance.Now = (Step)Mathf.Clamp(value, 0, (int)Step.Done); } }

        float next;
        void Update()
        {
            if (Time.time < next) return;
            next = Time.time + 0.4f;
            if (Now == Step.Done) NextUp(); else Look();
        }

        // ------------------------------------------------------------------ after the first drive
        // A short list of what's worth doing next, first unfinished one shown. Each line is worked out from how things
        // are, so nothing needs saving. To change the order or add one, edit this table.
        public bool AllDone { get; private set; }
        static bool hadTrailer;
        static readonly (string title, System.Func<bool> done, System.Func<string> how, System.Func<Vector3?> where, string mark)[] Goals =
        {
            ("Sell some scrap", () => Wallet.Earned,
                () => "The dealer in town buys junk and bundles left on his scale. Load your machine up and park it on the scale",
                () => ScrapDealer.ScaleCentre + Vector3.up, "Scrap dealer"),
            ("Fix up the old grinder", () => YardJobs.Has(YardJobs.Job.Grinder), () => JobHow(YardJobs.Job.Grinder), () => JobAt(YardJobs.Job.Grinder), "Grinder"),
            ("Find work in town", () => Offroad.Town.CreekPull.Taken,
                () => "Doreen at the diner has a job going. Go and ask her about it", () => Offroad.Town.TownFolk.Spot("Doreen"), "Doreen"),
            ("Get Doreen's wagon out of the creek", () => Offroad.Town.CreekPull.Out || Offroad.Town.CreekPull.Paid,
                () => Offroad.Town.CreekPull.CardText(out _, out _), () => Offroad.Town.CreekPull.Wagon != null ? Offroad.Town.CreekPull.Wagon.Centre + Vector3.up * 1.2f : (Vector3?)null, "Doreen's wagon"),
            ("Get paid for the wagon", () => Offroad.Town.CreekPull.Paid,
                () => Offroad.Town.CreekPull.CardText(out _, out _), () => Offroad.Town.TownFolk.Spot("Doreen"), "Doreen"),
            ("Build a trailer", () => hadTrailer |= LiveBuild.Builds.Exists(t => t != null && t.isTrailer),
                () => "Haul more each trip. On the empty stand: a frame, two axles, four wheels, a tow tongue and a plank bed. No seat or engine. Back up to its tongue and press X",
                () => null, null),
            ("Mend the garage roof", () => YardJobs.Has(YardJobs.Job.Roof), () => JobHow(YardJobs.Job.Roof), () => JobAt(YardJobs.Job.Roof), "Roof job"),
            ("Put up a second bay", () => YardJobs.Has(YardJobs.Job.SecondBay), () => JobHow(YardJobs.Job.SecondBay), () => JobAt(YardJobs.Job.SecondBay), "Second bay"),
            ("Put up a chain hoist", () => YardJobs.Has(YardJobs.Job.Hoist), () => JobHow(YardJobs.Job.Hoist), () => JobAt(YardJobs.Job.Hoist), "Hoist"),
        };

        static YardJobs.Plan PlanOf(YardJobs.Job j) => System.Array.Find(YardJobs.Plans, p => p.job == j);
        static Vector3? JobAt(YardJobs.Job j) { var p = PlanOf(j); return p == null ? (Vector3?)null : p.board != Vector3.zero ? p.board + Vector3.up * 1.2f : p.at; }
        static string JobHow(YardJobs.Job j)
        {
            var p = PlanOf(j);
            if (p == null) return "";
            string cost = string.Join(", ", System.Array.ConvertAll(p.cost, c => $"{c.kg:0} kg {MaterialStock.Name(c.mat).ToLowerInvariant()} (you have {MaterialStock.Kg(c.mat):0})"));
            bool shortOf = System.Array.Exists(p.cost, c => MaterialStock.Kg(c.mat) < c.kg - 0.05f);
            return $"{char.ToUpperInvariant(p.gives[0])}{p.gives.Substring(1)}. Needs {cost}." + (shortOf ? " Grind scrap for steel, saw logs for timber." : "") + $" Hold {Hold} at its board";
        }

        void NextUp()
        {
            foreach (var g in Goals)
            {
                if (g.done()) continue;
                AllDone = false;
                Say(g.title, g.how(), g.where(), g.mark);
                return;
            }
            AllDone = true; Title = ""; Where = null;
        }

        static string Use => InputReader.Button("E", "B", "A");
        static string Hold => InputReader.Button("left click", "RB", "R");

        void Look()
        {
            var player = VehicleSwitcher.Instance != null ? VehicleSwitcher.Instance.player : null;
            if (player == null) return;
            PickupTruck best = null; Blueprint bp = null; int most = -1;
            bool left = false;
            foreach (var t in LiveBuild.Builds)
            {
                var b = t.TryGetComponent(out VehicleAssembly a) ? a.Blueprint : null;
                if (b == null) continue;
                int n = b.parts.FindAll(p => !PartIds.IsDolly(p.part)).Count;
                if (n > most) { most = n; best = t; bp = b; }
                Vector3 at = t.transform.position;
                if (n > 0 && t.hasDriver && !SandboxLayout.InYard(at.x, at.z)) left = true;
            }
            if (left)
            {
                Now = Step.Done; Where = null;
                Notice.Show("Your first machine, out of the yard on its own wheels. The valley is yours");
                return;
            }

            int beams = bp != null ? bp.parts.FindAll(p => p.IsTube).Count : 0;
            // What the build needs comes from the one guide the drawing screen reads too, so they always agree.
            bool frame = bp != null && BuildGuide.FrameDone(bp);
            int missing = 0; string lacks = "";
            string wanted = null;
            foreach (var need in Needs)
            {
                int on = 0;
                if (bp != null) foreach (var _ in BuildRules.Own(bp, need.kind)) on++;
                if (on >= need.many) continue;
                missing += need.many - on;
                lacks += (lacks == "" ? "" : ", ") + (need.many > 1 ? $"{need.many - on} {(need.many - on == 1 ? need.name.TrimEnd('s') : need.name)}" : need.name);
                wanted ??= need.kind == PartKind.Axle && on == 1 && Has(bp, PartIds.MicroFrontAxle) ? PartIds.MicroRearAxle : need.id;
            }
            bool parts = bp != null && frame && BuildGuide.Next(bp) == null;
            if (bp != null) lacks = BuildGuide.StillNeeds(bp).Replace("Still needs: ", "");
            bool welded = parts && BuildRules.Tacked(bp) == 0;
            bool fuelled = parts && best.TryGetComponent(out FuelSystem fuel) && fuel.Litres > 0.5f;

            // The furthest thing that is done says where you are.
            Step s = Step.Tools;
            if (Hotbar.Has(Tool.Wrench)) s = Step.Steel;
            if (s == Step.Steel && (MaterialStock.Kg(MatKind.Timber) >= TimberFirst || MaterialStock.Kg(MatKind.Steel) >= SteelFirst)) s = Step.Frame;
            if (beams > 0) s = Step.Frame;
            if (frame) s = Step.Parts;
            if (parts) s = Step.Weld;
            if (parts && welded) s = Step.Fuel;
            if (parts && fuelled && (welded || Now == Step.Drive)) s = Step.Drive;
            Now = s;

            var held = SalvageHands.Instance != null ? SalvageHands.Instance.Carrying : null;
            Vector3 me = player.transform.position;
            Vector3 rack = LiveBuild.Rack + Vector3.up * 1.3f;
            float steel = MaterialStock.Kg(MatKind.Steel);
            Vector3 hopper = SandboxYard.GrinderAt + Vector3.up * 1.3f;
            Where = null; mark = null;
            switch (s)
            {
                case Step.Tools:
                    Say("Find some tools", $"Clear a way into the garage ({Use} picks things up) and open the toolbox on the bench", SandboxTown.Home(654.1f, G + 1.3f, 530.6f), "Toolbox");
                    break;
                case Step.Steel:
                {
                    float wood = MaterialStock.Kg(MatKind.Timber);
                    var planks = held != null ? null : Nearest(me, l => l.partId == Junk.Planks);
                    if (held != null && held.partId == Junk.Planks) Say($"Timber for a wooden frame: {wood:0} of {TimberFirst:0} kg", $"Put the planks on the rack in the garage ({Use}): that's timber in your stock", rack, "Rack");
                    else if (held != null) Say($"Get some steel: {steel:0} of {SteelFirst:0} kg", held.IsBundle ? $"Put it on the rack in the garage ({Use}): that's it in your stock" : $"Throw it in the grinder ({Use}). It's old and slow, but it works", held.IsBundle ? rack : hopper, held.IsBundle ? "Rack" : "Grinder");
                    else if (planks != null) Say($"Timber for a wooden frame: {wood:0} of {TimberFirst:0} kg", $"Start with wood: it's quick and you can mend it anywhere. {Use} picks up old planks; take them to the rack in the garage. Steel comes later", planks.Centre, "Old planks");
                    else { var j = Nearest(me, IsSteelJunk); Say($"Get some steel: {steel:0} of {SteelFirst:0} kg", $"No planks left about. {Use} picks up metal junk. Carry it to the old grinder by the garage and throw it in. The steel goes straight into your stock", j != null ? j.Centre : hopper, j != null ? j.Spec?.name : "Grinder"); }
                    break;
                }
                case Step.Frame:
                    bool low = steel < 8f && MaterialStock.Kg(MatKind.Timber) < 12f;
                    if (low) { var pl = held != null ? null : Nearest(me, l => l.partId == Junk.Planks); var j = held != null || pl != null ? null : Nearest(me, IsSteelJunk); Say("Get material for a frame, about 24 kg", "Old planks on the rack give you timber. Or metal junk in the grinder for steel", pl != null ? pl.Centre : j != null ? j.Centre : hopper, pl != null ? "Old planks" : j != null ? j.Spec?.name : "Grinder"); }
                    else if (SalvageHands.Instance != null && SalvageHands.Instance.Beaming && best != null) Say("Build a frame", "Click where a beam starts, then where it ends: two long rails, front to back, and bars across", best.transform.position + Vector3.up * 0.8f, "Build stand");
                    else Say("Build a frame", $"{Use} at the rack takes a beam to the stand. Two long rails, front to back, and bars across", LiveBuild.Rack + Vector3.up * 1.3f, "Rack");
                    break;
                case Step.Parts:
                    if (held != null && BuildRules.Goes(held.Spec)) Say("Bolt the parts on", $"Hold it up to the stand. Where it turns green, hold {Hold}.  Still needs: {lacks}", best.transform.position + Vector3.up * 0.8f, "Build stand");
                    else
                    {
                        // Point at the nearest way to get the next part: the shelf, one lying close by, or the bench, which can always make a makeshift one.
                        var next = BuildGuide.Next(bp);
                        string onShelf = PartSources.OnShelf(next);
                        var lying = onShelf != null ? null : PartSources.Lying(next, me, 40f);
                        string what = next != null ? char.ToUpperInvariant(next.label[0]) + next.label.Substring(1) : "Parts";
                        var bench = Offroad.Crafting.Workbench.Bench;
                        if (onShelf != null) Say("Bolt the parts on", $"{what}: there's one on the shelf. Still needs: {lacks}", LiveBuild.Shelf, "On the shelf");
                        else if (lying != null) Say("Bolt the parts on", $"{what}: there's one lying close by. Still needs: {lacks}", lying.Centre, lying.Spec?.name);
                        else Say("Bolt the parts on", $"{PartSources.Where(next, bp, me)}. Still needs: {lacks}", new Vector3(bench.center.x, G + 1.3f, bench.center.y), "Workbench");
                    }
                    break;
                case Step.Weld:
                    Say("Weld it up", $"Hold {Hold} at the welder. Until then it's only tacked and can shake apart, but you can change it for free", LiveBuild.Welder + Vector3.up, "Welder");
                    break;
                case Step.Fuel:
                    var can = Nearest(me, l => l.partId == Offroad.Crafting.Crafted.Can && l.amount > 0.5f);
                    bool got = held != null && held.partId == Offroad.Crafting.Crafted.Can;
                    Say("Put petrol in it", got ? $"Hold the can by the tank and hold {Hold}" : "There's a jerry can by the bench, and the dead cars have some left in them", got ? best.transform.position + Vector3.up * 0.8f : can != null ? can.Centre : (Vector3?)null, got ? "Tank" : "Jerry can");
                    break;
                case Step.Drive:
                    Say("Take it for a drive", $"{Use} gets you in. Out of the gate and into the valley", best.hasDriver ? (Vector3?)null : best.transform.position + Vector3.up, "Yours");
                    break;
            }
        }

        static bool Has(Blueprint bp, string id) => bp != null && bp.parts.Exists(p => p.part == id);
        static bool Any(Blueprint bp, PartKind kind) { foreach (var _ in BuildRules.Own(bp, kind)) return true; return false; }
        static bool IsSteelJunk(LoosePart l)
        {
            if (!Junk.Is(l.partId) || l.Spec == null || l.Spec.massKg > 40f) return false;
            foreach (var (m, share) in Scrap.MadeOf(l.Spec)) if (m == MatKind.Steel && share > 0.5f) return true;
            return false;
        }

        void Say(string title, string how, Vector3? at, string what) { Title = title; How = how; Where = at; mark = what; }

        static LoosePart Nearest(Vector3 me, System.Func<LoosePart, bool> ok)
        {
            LoosePart best = null; float near = 130f * 130f;
            foreach (var l in LoosePart.All)
            {
                if (l == null || l.Delivered || l.HeldBy >= 0 || l.Stuck || !ok(l)) continue;
                float d = (l.Centre - me).sqrMagnitude;
                if (d < near) { near = d; best = l; }
            }
            return best;
        }

        // ------------------------------------------------------------------ screen

        GUIStyle head, body, tag;
        void OnGUI()
        {
            if (Title == "" || Event.current.type != EventType.Repaint) return;
            // After the first drive it's only a suggestion: kept out of the way while you drive.
            if (Now == Step.Done && VehicleSwitcher.Instance != null && !VehicleSwitcher.Instance.OnFoot) { Marker(); return; }
            if (GarageBuilder.Open || Offroad.Crafting.Workbench.IsOpen || VehicleSwitcher.Busy || Offroad.Saving.SaveGame.Asking) return;
            Ui.Begin();
            if (head == null)
            {
                head = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
                body = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
                tag = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
                head.normal.textColor = new Color(1f, 0.8f, 0.3f); body.normal.textColor = Color.white; tag.normal.textColor = new Color(1f, 0.85f, 0.4f);
            }
            const float w = 400f;
            float tall = body.CalcHeight(new GUIContent(How), w - 28f), x = Ui.W - w - 14f, y = 40f;
            Fill(new Rect(x, y, w, tall + 48f), new Color(0.05f, 0.05f, 0.05f, 0.72f));
            Fill(new Rect(x, y, 4f, tall + 48f), new Color(1f, 0.7f, 0.15f));
            GUI.Label(new Rect(x + 16f, y + 7f, w - 28f, 26f), Now == Step.Done ? "Next up: " + Title : Title, head);
            GUI.Label(new Rect(x + 16f, y + 35f, w - 28f, tall + 4f), How, body);
            Marker();
        }

        void Marker()
        {
            var cam = Camera.main;
            if (cam == null || !Where.HasValue || string.IsNullOrEmpty(mark)) return;
            Vector3 s = cam.WorldToScreenPoint(Where.Value + Vector3.up * 0.5f);
            float far = Vector3.Distance(VehicleSwitcher.Instance.player.transform.position, Where.Value);
            if (far < 2.2f) return;   // you're there: its own hint takes over
            Vector2 at = Ui.At(s);
            bool seen = s.z > 0f && at.x > 60f && at.x < Ui.W - 60f && at.y > 60f && at.y < Ui.H - 130f;
            if (!seen)
            {
                // Off the screen: an edge marker on the side to turn to.
                bool right = Vector3.Dot(Where.Value - cam.transform.position, cam.transform.right) > 0f;
                if (s.z > 0f && at.x > 60f && at.x < Ui.W - 60f) at.y = Mathf.Clamp(at.y, 60f, Ui.H - 130f);
                else at = new Vector2(right ? Ui.W - 90f : 90f, Ui.H * 0.5f);
            }
            var m = GUI.matrix;
            GUI.matrix = m * Matrix4x4.TRS(at, Quaternion.Euler(0f, 0f, 45f), Vector3.one);
            Fill(new Rect(-7f, -7f, 14f, 14f), new Color(0f, 0f, 0f, 0.6f));
            Fill(new Rect(-5f, -5f, 10f, 10f), new Color(1f, 0.75f, 0.2f));
            GUI.matrix = m;
            var r = new Rect(at.x - 90f, at.y - 34f, 180f, 20f);
            string text = $"{mark}  {far:0} m";
            var c = tag.normal.textColor;
            tag.normal.textColor = new Color(0f, 0f, 0f, 0.8f); GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, tag);
            tag.normal.textColor = c; GUI.Label(r, text, tag);
        }

        static void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
