using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Offroad.Crafting;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Terrain;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.Wilderness;
using Offroad.World;
using UnityEngine;

namespace Offroad.Saving
{
    /// <summary>
    /// The scratch game saves itself: every couple of minutes, shortly after you finish something in the garage, and
    /// when you quit. Starting it again asks whether to carry on or start over (starting over keeps the old game as a
    /// backup beside the new one). The sandbox and co-op are for trying things and always start fresh.
    ///
    /// A save is what's different from a fresh map. Loading builds the fresh map and then does it all again: ground
    /// first, then wrecks, trees and boulders, then every loose thing is put where you left it, then your vehicles.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public class SaveGame : MonoBehaviour
    {
        /// <summary>Goes up by one whenever the map itself changes shape. Older saves keep the garage, not the ground.</summary>
        public static int World = 4;
        const string Magic = "OFFROADSAVE";
        const float Every = 120f;

        public static SaveGame Instance { get; private set; }
        /// <summary>Tests and the launch checks save somewhere else, so they never touch a real game.</summary>
        public static string Folder = Environment.GetEnvironmentVariable("OFFROAD_SAVE_DIR");
        /// <summary>Never save or load (development runs, co-op).</summary>
        public static bool Off;
        static string Dir => string.IsNullOrEmpty(Folder) ? Path.Combine(Application.persistentDataPath, "saves") : Folder;
        public static string FilePath => Path.Combine(Dir, "scratch.save");
        static string BackupPath => Path.Combine(Dir, "scratch.old.save");

        /// <summary>Things taken away for good since the game began, by id.</summary>
        static readonly HashSet<int> gone = new HashSet<int>();

        float hours, sinceSave, soon = -1f, savedShown = -10f;
        bool asking, sure, wasBusy;
        int choice;
        SaveData found;
        string trouble;
        Task writing;
        ChaseCamera chase;

        public static void EnsureExists()
        {
            if (!VehicleSwitcher.ScratchStart || Off) return;
            if (Application.isEditor && string.IsNullOrEmpty(Folder)) return;
            if (Instance == null) Instance = new GameObject("Save game").AddComponent<SaveGame>();
        }

        void Awake()
        {
            gone.Clear();
            LoosePart.Gone += OnGone;
            LoosePart.DeliveredHere += OnDelivered;
            if (!File.Exists(FilePath)) return;
            try { found = Read(FilePath, out _, headerOnly: true); }
            catch (Exception e) { trouble = e.Message; Debug.LogWarning("[Save] can't read the save: " + e.Message); }
            asking = true;
        }

        void Start() { if (asking) Hold(true); }

        void OnDestroy()
        {
            LoosePart.Gone -= OnGone;
            LoosePart.DeliveredHere -= OnDelivered;
            if (Instance == this) Instance = null;
        }

        static void OnGone(int id) => gone.Add(id);
        void OnDelivered(LoosePart lp) => Soon();

        /// <summary>Something worth keeping just happened: save in a moment.</summary>
        public static void Soon() { if (Instance != null && Instance.soon < 0f) Instance.soon = 6f; }

        /// <summary>The start question is up (nothing else gets the controls).</summary>
        public static bool Asking => Instance != null && Instance.asking;

        void Hold(bool on)
        {
            VehicleSwitcher.Busy = on;
            if (chase == null) chase = FindAnyObjectByType<ChaseCamera>();
            if (chase != null) chase.PanelOpen = on;
            var sw = VehicleSwitcher.Instance;
            if (sw != null && sw.player != null) sw.player.enabled = !on;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (asking) { Ask(); return; }
            hours += dt / 3600f;
            sinceSave += dt;
            bool busy = VehicleSwitcher.Busy;
            if (wasBusy && !busy) Soon();   // just left the workbench or the build stand
            wasBusy = busy;
            if (busy) return;
            if (soon >= 0f)
            {
                soon -= dt;
                if (soon < 0f) { Save(); return; }
            }
            if (sinceSave > Every) Save();
        }

        void OnApplicationQuit()
        {
            if (asking || (hours < 1f / 60f && !File.Exists(FilePath))) return;   // nothing has happened yet
            Save(wait: true);
        }

        // ------------------------------------------------------------ saving

        /// <summary>Write it all down. The slow part (ground, squashing, the disk) happens off the main thread.</summary>
        public void Save(bool wait = false)
        {
            soon = -1f;
            if (!Written)
            {
                if (!wait) { soon = 3f; return; }
                try { writing.Wait(); } catch (Exception) { }
            }
            sinceSave = 0f;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string json = JsonUtility.ToJson(Gather());
            var grids = DeformableTerrain.All.Where(t => t.Grid != null && t.Grid.AnyTouched).Select(t => t.Grid).ToList();
            long[] flat = GroundCover.Instance != null ? GroundCover.Instance.PressedFlat() : new long[0];
            string path = FilePath, dir = Dir;
            double here = clock.Elapsed.TotalMilliseconds;
            void Write()
            {
                try
                {
                    Directory.CreateDirectory(dir);
                    string tmp = path + ".tmp";
                    int squares;
                    using (var f = File.Create(tmp))
                    using (var z = new DeflateStream(f, System.IO.Compression.CompressionLevel.Fastest))
                    using (var b = new BufferedStream(z, 1 << 16))
                    using (var w = new BinaryWriter(b))
                    {
                        w.Write(Magic);
                        w.Write(json);
                        squares = GroundSave.Write(w, grids);
                        w.Write(flat.Length);
                        foreach (long l in flat) w.Write(l);
                    }
                    // The old file stays whole until the new one is finished.
                    if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                    Debug.Log($"[Save] saved: {json.Length / 1024} KB of things, {squares} squares of ground, {new FileInfo(path).Length / 1024} KB on disk. {here:0.0} ms in the game, {clock.ElapsedMilliseconds} ms in all");
                }
                catch (Exception e) { Debug.LogError("[Save] couldn't save: " + e); }
            }
            savedShown = Time.unscaledTime;
            if (wait) Write(); else writing = Task.Run(Write);
        }

        /// <summary>The last save is on the disk.</summary>
        public bool Written => writing == null || writing.IsCompleted;

        SaveData Gather()
        {
            var d = new SaveData
            {
                world = World, savedAt = DateTime.Now.ToString("d MMM yyyy, HH:mm"), hours = hours, nextId = LoosePart.NextId,
                tools = Hotbar.OwnedBits, hands = Workbench.HandBits, jobs = (int)Offroad.Yard.YardJobs.Done, steps = Offroad.UI.FirstSteps.Saved, townJobs = Offroad.Town.CreekPull.Saved,
            };
            var sw = VehicleSwitcher.Instance;
            if (sw != null)
            {
                var at = sw.Current == null ? sw.player.transform : sw.Current.transform;
                d.you = at.position; d.facing = at.eulerAngles.y;
                d.driving = sw.Current == null ? "" : sw.Current.name;
                foreach (var v in sw.Vehicles)
                {
                    if (v == null || !GarageBuilder.IsStand(v)) continue;
                    var a = v.GetComponent<VehicleAssembly>();
                    if (a != null) d.cars.Add(new SaveData.Car { name = v.name, blueprint = a.blueprintJson, seed = a.seed, pos = v.transform.position, rot = v.transform.rotation, fuel = Offroad.Vehicle.FuelSystem.On(v).State });
                }
            }
            d.cash = Wallet.Cash; d.earned = Wallet.Earned; d.weldRods = WeldRods.Rods;
            foreach (var kv in MaterialStock.Snapshot()) if (kv.Value > 0.01f) d.stock.Add(new SaveData.Stock { what = kv.Key.ToString(), kg = kv.Value });
            foreach (var kv in PartsBin.Snapshot()) if (kv.Value.Count > 0) d.bin.Add(new SaveData.Bin { part = kv.Key, worn = kv.Value });
            foreach (var t in ToolPickup.All) d.lying.Add((int)t.tool);
            foreach (var w in Wreck.All)
                for (int i = 0; i < w.points.Count; i++)
                    if (w.points[i].Removed) d.stripped.Add(new SaveData.Strip { wreck = w.index, point = i, id = w.points[i].looseId });
            if (Wild.Instance != null) { d.wild.AddRange(Wild.Instance.History); d.brush.AddRange(Wild.Instance.Laid); }
            d.gone.AddRange(gone);
            foreach (var kv in SalvageHands.Drained) d.drained.Add(new SaveData.Drain { wreck = kv.Key, litres = kv.Value });
            foreach (var lp in LoosePart.All)
            {
                if (lp == null || lp.Delivered || lp.Stuck) continue;
                if (lp.GetComponent<BuriedScrap>() != null) d.freed.Add(lp.id);
                if (lp.Untouched) continue;
                d.pieces.Add(new SaveData.Piece
                {
                    id = lp.id, part = lp.partId, label = lp.label, condition = lp.condition, amount = lp.amount,
                    pos = lp.transform.position, rot = lp.transform.rotation,
                    strap = lp.StrappedTo != null ? lp.StrappedTo.name : "", cart = lp.Cart != null ? lp.Cart.Part.id : 0,
                    onPos = lp.strapPos, onRot = lp.strapRot,
                });
            }
            return d;
        }

        // ------------------------------------------------------------ loading

        static SaveData Read(string path, out byte[] rest, bool headerOnly = false)
        {
            rest = null;
            using (var f = File.OpenRead(path))
            using (var z = new DeflateStream(f, CompressionMode.Decompress))
            using (var b = new BufferedStream(z, 1 << 16))
            using (var r = new BinaryReader(b))
            {
                if (r.ReadString() != Magic) throw new InvalidDataException("not a save file");
                var d = JsonUtility.FromJson<SaveData>(r.ReadString());
                if (d == null) throw new InvalidDataException("empty save");
                if (headerOnly) return d;
                var all = new MemoryStream();
                b.CopyTo(all);
                rest = all.ToArray();
                return d;
            }
        }

        /// <summary>Put the saved game into the fresh world. False if the file can't be used (the world is still fresh then).</summary>
        public bool Load()
        {
            SaveData d; byte[] rest;
            try { d = Read(FilePath, out rest); }
            catch (Exception e) { Debug.LogError("[Save] can't load: " + e.Message); return false; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool sameMap = d.world == World;
            hours = d.hours;
            Audio.Sfx.Muted = true;
            try
            {
                if (sameMap) Ground(rest);
                GarageThings(d);
                if (sameMap) WorldThings(d);
                Cars(d, sameMap);
                Pieces(d, sameMap);
                You(d, sameMap);
            }
            finally { Audio.Sfx.Muted = false; }
            Debug.Log($"[Save] loaded the game from {d.savedAt}: {d.cars.Count} vehicles, {d.pieces.Count} loose things, {d.wild.Count} trees and rocks, {d.stripped.Count} parts off wrecks, in {clock.ElapsedMilliseconds} ms"
                      + (sameMap ? "" : $" (map {d.world}, now {World}: garage and vehicles only)"));
            sinceSave = 0f;
            return true;
        }

        static void Ground(byte[] packed)
        {
            using (var r = new BinaryReader(new MemoryStream(packed)))
            {
                if (!GroundSave.Read(r)) return;
                var flat = new long[r.ReadInt32()];
                for (int i = 0; i < flat.Length; i++) flat[i] = r.ReadInt64();
                if (GroundCover.Instance != null) GroundCover.Instance.PressFlat(flat);
            }
        }

        static void GarageThings(SaveData d)
        {
            var stock = new Dictionary<MatKind, float>();
            foreach (var s in d.stock) if (Enum.TryParse(s.what, out MatKind m)) stock[m] = s.kg;
            MaterialStock.Restore(stock);
            Wallet.Restore(d.cash, d.earned);
            WeldRods.Restore(d.weldRods);
            PartsBin.Restore(d.bin.Where(b => PartCatalog.Get(b.part) != null).ToDictionary(b => b.part, b => b.worn));
            // Saved before engines needed petrol: here is a tank, so nothing you built is left standing.
            if (d.version < 2) PartsBin.Put(PartIds.TankFlat, 0.8f);
            Hotbar.OwnedBits = d.tools;
            Workbench.HandBits = d.hands;
            Offroad.Yard.YardJobs.Set((Offroad.Yard.YardJobs.Job)d.jobs);
            Offroad.UI.FirstSteps.Saved = d.steps;
            Offroad.Town.CreekPull.Saved = d.townJobs;
            foreach (var t in ToolPickup.All.ToList()) if (!d.lying.Contains((int)t.tool)) Destroy(t.gameObject);
        }

        static void WorldThings(SaveData d)
        {
            int me = SalvageHands.LocalPlayer();
            foreach (int id in d.gone) gone.Add(id);
            SalvageHands.Drained.Clear();
            foreach (var x in d.drained) SalvageHands.Drained[x.wreck] = x.litres;
            foreach (var s in d.stripped)
            {
                var w = Wreck.All.Find(x => x.index == s.wreck);
                if (w != null) w.RemoveFromNetwork(s.point, s.id, me);
            }
            foreach (int id in d.freed)
            {
                var lp = LoosePart.All.Find(p => p.id == id);
                if (lp != null && lp.TryGetComponent(out BuriedScrap b)) b.Free(me, fromNetwork: true);
            }
            if (Wild.Instance != null && d.brush != null) Wild.Instance.LayFromList(d.brush);
            if (Wild.Instance != null)
                foreach (var e in d.wild)
                {
                    var mine = e;
                    mine.Owner = (sbyte)me;
                    Wild.Instance.Apply(mine);
                }
            foreach (var lp in LoosePart.All.ToList()) if (gone.Contains(lp.id)) lp.Vanish();
        }

        static void Cars(SaveData d, bool sameMap)
        {
            var sw = VehicleSwitcher.Instance;
            int k = 0;
            foreach (var c in d.cars)
            {
                var bp = Blueprint.FromJson(c.blueprint);
                if (bp == null) continue;
                var had = sw.Vehicles.FirstOrDefault(v => v != null && v.name == c.name);
                // On a map that has changed they wait in a row by the garage.
                bool stay = sameMap || SandboxTown.GarageFloor.Contains(new Vector2(c.pos.x, c.pos.z));
                Vector3 pos = stay ? c.pos : (SandboxTown.AtYard ? SandboxYard.Row(k++) : new Vector3(683f + 4f * k++, 0f, 518f));
                Quaternion rot = stay ? c.rot : Quaternion.Euler(0f, 180f, 0f);
                if (had != null)
                {
                    var a = had.GetComponent<VehicleAssembly>();
                    if (a != null) a.seed = c.seed;
                    VehicleFactory.Rebuild(had, bp);
                }
                else
                {
                    bp.name = c.name;
                    had = VehicleFactory.Build(bp, pos, rot, c.seed);
                    if (had == null) continue;
                    sw.Register(had);
                }
                had.hasDriver = false;
                if (c.fuel != null && c.fuel.Length > 0) Offroad.Vehicle.FuelSystem.On(had).State = c.fuel;
                if (stay) had.PutExactly(pos, rot); else had.TeleportTo(pos, 180f);
            }
            Physics.SyncTransforms();
        }

        static void Pieces(SaveData d, bool sameMap)
        {
            LoosePart.NextId = Mathf.Max(LoosePart.NextId, d.nextId);
            var byId = new Dictionary<int, LoosePart>();
            foreach (var lp in LoosePart.All) if (lp != null && !lp.Delivered) byId[lp.id] = lp;
            int row = 0;
            foreach (var p in d.pieces)
            {
                bool made = Crafted.Is(p.part);
                if (!sameMap && !made) continue;
                Vector3 pos = sameMap ? p.pos : SandboxTown.Home(660.5f + 1.1f * (row % 5), SandboxTown.Ground + 0.1f + 0.5f * (row++ / 5), 527.2f);
                Quaternion rot = sameMap ? p.rot : Quaternion.identity;
                if (!byId.TryGetValue(p.id, out var lp))
                {
                    var mat = Scrap.BundleMat(p.part);
                    if (made) lp = Crafted.Spawn(p.part, pos, rot, p.id);
                    else if (mat.HasValue) lp = Bundles.Spawn(mat.Value, p.amount, pos, rot, p.id);
                    else if (Junk.Is(p.part) || PartCatalog.Get(p.part) != null) lp = LoosePart.Spawn(p.part, p.condition, PartLooks.Make(p.part, p.condition, p.id), pos, rot, p.id);
                    else continue;
                    if (!string.IsNullOrEmpty(p.label)) lp.label = p.label;
                    byId[p.id] = lp;
                }
                if (p.part == Crafted.Can) { lp.amount = p.amount; Crafted.WeighCan(lp); }
                lp.Settle(pos, rot);
            }
            if (!sameMap) return;
            // Now everything exists: straps and carts. (A pile on a cart was loaded bottom first, but their places are all written down.)
            var sw = VehicleSwitcher.Instance;
            foreach (var p in d.pieces)
            {
                if (!byId.TryGetValue(p.id, out var lp)) continue;
                if (p.cart != 0)
                {
                    if (byId.TryGetValue(p.cart, out var c) && c.TryGetComponent(out Handcart cart)) lp.Board(cart, p.onPos, p.onRot, fromNetwork: true);
                }
                else if (!string.IsNullOrEmpty(p.strap))
                {
                    var v = sw.Vehicles.FirstOrDefault(x => x != null && x.name == p.strap);
                    if (v == null) continue;
                    lp.strapPos = p.onPos; lp.strapRot = p.onRot;
                    lp.Settle(v.transform.TransformPoint(p.onPos), v.transform.rotation * p.onRot);
                    lp.Strap(v, fromNetwork: true);
                }
            }
        }

        static void You(SaveData d, bool sameMap)
        {
            if (!sameMap) return;
            var sw = VehicleSwitcher.Instance;
            var v = string.IsNullOrEmpty(d.driving) ? null : sw.Vehicles.FirstOrDefault(x => x != null && x.name == d.driving);
            if (v != null) { sw.EnterVehicle(v); return; }
            Vector3 at = d.you;
            at.y = Mathf.Max(at.y, DeformableTerrain.HeightAt(at, at.y)) + 0.05f;
            sw.player.Teleport(at, d.facing);
        }

        // ------------------------------------------------------------ the question at the start

        void Ask()
        {
            var input = InputReader.Instance;
            VehicleSwitcher.Busy = true;
            if (input == null) return;
            if (input.MenuUpPressed) { choice = 0; sure = false; }
            if (input.MenuDownPressed) choice = 1;
            if (input.MenuPickPressed) { if (choice == 0) CarryOn(); else StartOver(); }
            if (input.PadCancelPressed) sure = false;
        }

        /// <summary>Carry on from the save.</summary>
        public void CarryOn()
        {
            if (found == null) return;
            asking = false;
            Hold(false);
            if (Load()) { Notice.Show("Welcome back"); return; }
            asking = true; found = null; trouble = "the file is damaged";
            Hold(true);
        }

        /// <summary>Start over (asks twice). The old game is kept as a backup.</summary>
        public void StartOver()
        {
            if (!sure) { sure = true; return; }
            try
            {
                if (File.Exists(FilePath))
                {
                    if (File.Exists(BackupPath)) File.Replace(FilePath, BackupPath, null); else File.Move(FilePath, BackupPath);
                }
            }
            catch (Exception e) { Debug.LogError("[Save] couldn't set the old game aside: " + e.Message); return; }
            asking = false;
            Hold(false);
        }

        static readonly Color Ink = new Color(0.93f, 0.92f, 0.88f), Dim = new Color(0.68f, 0.7f, 0.7f), Amber = new Color(1f, 0.72f, 0.2f);
        GUIStyle big, mid, small;

        static void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
        static void Text(Rect r, string s, GUIStyle st, Color c) { st.normal.textColor = c; st.hover.textColor = c; GUI.Label(r, s, st); }

        void OnGUI()
        {
            if (!asking && Time.unscaledTime - savedShown > 2f) return;
            Ui.Begin();
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold };
                mid = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                small = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
            }
            if (!asking) { Text(new Rect(Ui.W - 66f, 34f, 60f, 22f), "Saved", small, new Color(1f, 1f, 1f, 0.7f)); return; }
            GUI.depth = -10;
            Fill(new Rect(0f, 0f, Ui.W, Ui.H), new Color(0.02f, 0.03f, 0.03f, 0.72f));
            const float w = 560f, h = 310f;
            float x = (Ui.W - w) * 0.5f, y = (Ui.H - h) * 0.42f;
            Fill(new Rect(x, y, w, h), new Color(0.07f, 0.08f, 0.09f, 0.97f));
            Fill(new Rect(x, y, w, 4f), Amber);
            Text(new Rect(x + 28f, y + 20f, w, 40f), "PLAY FROM SCRATCH", big, Ink);
            bool pad = InputReader.Instance != null && InputReader.Instance.UsingPad;
            string last = "Your saved game can't be read: " + trouble;
            if (found != null)
            {
                last = $"Last played {found.savedAt}, {(found.hours < 1f ? $"{found.hours * 60f:0} minutes" : $"{found.hours:0.0} hours")} in.";
                if (found.world != World) last += " The map has changed since: you keep your garage, stock and vehicles.";
            }
            if (Choice(new Rect(x + 28f, y + 76f, w - 56f, 88f), "Carry on", last, found != null, pad && choice == 0)) CarryOn();
            string over = sure ? "Once more to begin with nothing. Your old game is kept as a backup." : "A fresh map, an empty garage and a wrench.";
            if (Choice(new Rect(x + 28f, y + 176f, w - 56f, 88f), sure ? "Really start over?" : "Start over", over, true, pad && choice == 1)) StartOver();
            if (pad) Text(new Rect(x + 28f, y + 274f, w - 56f, 24f), "D-pad  choose      A  pick", small, Dim);
        }

        bool Choice(Rect r, string head, string line, bool can, bool chosen)
        {
            bool hot = can && (r.Contains(Event.current.mousePosition) || chosen);
            Fill(r, hot ? new Color(0.2f, 0.22f, 0.24f) : new Color(0.14f, 0.155f, 0.17f));
            Fill(new Rect(r.x, r.y, 4f, r.height), hot ? Amber : Dim);
            Text(new Rect(r.x + 18f, r.y + 8f, r.width - 30f, 30f), head, mid, can ? Ink : Dim);
            Text(new Rect(r.x + 18f, r.y + 38f, r.width - 30f, 46f), line, small, Dim);
            return can && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }
    }
}
