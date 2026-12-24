using System;
using System.Collections;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Transporting;
using FishNet.Transporting.Tugboat;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Terrain;
using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.Net
{
    /// <summary>
    /// Co-op: one player hosts, up to three more join. Built on FishNet (free, no account needed).
    ///
    /// How it works, in plain terms:
    /// - Each PC simulates the truck its own player drives, so driving feels exactly like single player,
    ///   and sends where the truck is about 30 times a second. Other PCs show that truck smoothly, a tenth
    ///   of a second behind.
    /// - The host simulates the parked trucks and decides who may get into which truck.
    /// - Every ground change (ruts, digging, gravel) goes to the host, which passes it to everyone and keeps
    ///   a list, so a player who joins late gets the same ground.
    ///
    /// Start it from the dev menu (Co-op tab) or the command line: -host, or -join 127.0.0.1.
    /// Other options: -input keyboard|gamepad (which devices this window listens to), -window left|right
    /// (half the screen each), -lan (let other PCs on your network join), -nettest (automated check).
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class CoopSession : MonoBehaviour
    {
        public const ushort Port = 7790;
        public const int MaxPlayers = 4;
        const float TruckSendInterval = 1f / 30f;
        const float PlayerSendInterval = 1f / 20f;
        const float StampSendInterval = 0.05f;
        const int StampsPerMessage = 300;
        const int MaxGroundHistory = 400000;

        public static CoopSession Instance { get; private set; }

        public enum Role { Off, Host, Client }
        public Role Mode { get; private set; }
        public string Status { get; private set; } = "Not connected";
        public bool Connected => net != null && net.ClientManager.Started && myId >= 0;
        public int MyId => myId;
        public int PlayerCount => Connected ? others.Count + 1 : 0;
        public long PingMs => net != null ? net.TimeManager.RoundTripTime : 0;
        public int GroundChangesSent { get; private set; }
        public int GroundChangesReceived { get; private set; }
        public IReadOnlyList<PickupTruck> Trucks => trucks;

        // ---- command line ----
        static string argMode = "", argAddress = "127.0.0.1", argWindow = "";
        static bool argLan, argTest;

        NetworkManager net;
        int myId = -1;
        readonly List<PickupTruck> trucks = new List<PickupTruck>();
        int[] drivers = Array.Empty<int>();        // who drives each truck, as this PC last heard from the host
        int[] serverDrivers = Array.Empty<int>();  // the host's own list (host only)
        Puppet[] puppets = Array.Empty<Puppet>();
        readonly Dictionary<int, RemotePlayer> others = new Dictionary<int, RemotePlayer>();
        readonly List<TerrainStamp> outgoing = new List<TerrainStamp>();
        /// <summary>Every ground change since the map loaded (or the last reset), in the order applied here.</summary>
        readonly List<TerrainStamp> groundHistory = new List<TerrainStamp>();
        bool applyingFromNetwork, wantTruck, firstPick;
        PickupTruck waitingFor;
        const float JoinPatience = 45f;
        string joinAddress = "";
        float retryAt = -1f;
        float waitingSince, joinStarted, playerTimer, stampTimer, slowTimer;
        int fixedSteps;
        string notice = "";
        float noticeTime;

        VehicleSwitcher Switcher => VehicleSwitcher.Instance;

        // ------------------------------------------------------------------ set-up

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ReadCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                string next = i + 1 < args.Length ? args[i + 1] : "";
                if (a == "-host") argMode = "host";
                else if (a == "-join") { argMode = "join"; if (next != "" && !next.StartsWith("-")) argAddress = next; }
                else if (a == "-window") argWindow = next.ToLowerInvariant();
                else if (a == "-lan") argLan = true;
                else if (a == "-nettest") argTest = true;
                else if (a == "-onfoot") VehicleSwitcher.ScratchStart = true;
                else if (a == "-buildshot") Offroad.Garage.BuildShot.Requested = true;
                else if (a == "-benchshot") Offroad.Crafting.BenchShot.Requested = true;
            }
            if (!string.IsNullOrEmpty(argMode) || argTest || Offroad.Crafting.BenchShot.Requested || Offroad.Garage.BuildShot.Requested) Offroad.Saving.SaveGame.Off = true;
            if (argMode == "join") VehicleSwitcher.StartOnFoot = true;
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (FindAnyObjectByType<CoopSession>() != null || FindAnyObjectByType<PickupTruck>() == null) return;
            new GameObject("Co-op").AddComponent<CoopSession>();
        }

        void Awake()
        {
            Instance = this;
            DeformableTerrain.StampMade += OnStampMade;
        }

        void Start()
        {
            if (argWindow == "left" || argWindow == "right") StartCoroutine(PlaceWindow(argWindow == "right"));
            else if (argWindow == "screen1" || argWindow == "screen2") StartCoroutine(FullScreenOn(argWindow == "screen2" ? 1 : 0));
            if (argMode == "host") Host(argLan);
            else if (argMode == "join") Join(argAddress);
            if (argTest) StartCoroutine(NetTest());
        }

        void OnDestroy()
        {
            DeformableTerrain.StampMade -= OnStampMade;
            TearDownWinchSync();
            TearDownComeAlongSync();
            GarageBuilder.Rebuilt -= OnRebuilt;
            TrailerHitch.Changed -= OnHitchChanged;
            TearDownSalvageSync();
            EarthAnchor.Changed -= OnAnchorChanged;
            if (Mode != Role.Off) Leave();
            if (Instance == this) Instance = null;
        }

        void OnApplicationQuit()
        {
            if (Mode != Role.Off) Leave();
        }

        /// <summary>Full screen on monitor 1 or 2 (falls back to the main monitor if there is no second one).</summary>
        IEnumerator FullScreenOn(int monitor)
        {
            yield return new WaitForSecondsRealtime(0.5f);
            var displays = new List<DisplayInfo>();
            Screen.GetDisplayLayout(displays);
            displays.Sort((a, b) => a.workArea.x.CompareTo(b.workArea.x));
            if (monitor >= displays.Count) monitor = 0;
            var d = displays[monitor];
            Screen.fullScreenMode = FullScreenMode.Windowed;
            yield return Screen.MoveMainWindowTo(d, new Vector2Int(0, 0));
            Screen.SetResolution(d.width, d.height, FullScreenMode.FullScreenWindow);
            Debug.Log($"[Coop] full screen on monitor {monitor + 1} of {displays.Count} ({d.width}x{d.height})");
        }

        /// <summary>Half the screen for this window, so two copies sit side by side.</summary>
        IEnumerator PlaceWindow(bool right)
        {
            yield return new WaitForSecondsRealtime(0.5f);
            var display = Screen.mainWindowDisplayInfo;
            int w = display.width / 2, h = display.height - 90;
            Screen.fullScreenMode = FullScreenMode.Windowed;
            Screen.SetResolution(w, h, FullScreenMode.Windowed);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Screen.MoveMainWindowTo(display, new Vector2Int(right ? w : 0, 30));
            Debug.Log($"[Coop] window {Screen.width}x{Screen.height} at the {(right ? "right" : "left")} of a {display.width}x{display.height} screen");
        }

        /// <summary>The trucks, in the same order on every PC (by name), with a micro truck for each player.</summary>
        void SetUpTrucks()
        {
            trucks.Clear();
            if (FindObjectsByType<PickupTruck>().Length == 0) return;
            Vehicle.Parts.StarterTrucks.EnsureTrailers();
            Salvage.Wreck.EnsureAll();
            for (int i = 0; i < MaxPlayers && i < Vehicle.Parts.StarterTrucks.Trucks.Length; i++)
            {
                var t = Vehicle.Parts.StarterTrucks.Ensure(i);
                if (t != null) Switcher?.Register(t);
            }
            trucks.AddRange(FindObjectsByType<PickupTruck>());
            trucks.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            drivers = new int[trucks.Count];
            for (int i = 0; i < drivers.Length; i++) drivers[i] = -1;
            puppets = new Puppet[trucks.Count];
            for (int i = 0; i < puppets.Length; i++) puppets[i] = new Puppet(trucks[i]);
        }

        void MakeManager()
        {
            if (net != null) return;
            var go = new GameObject("Network (FishNet)");
            go.SetActive(false);
            var tugboat = go.AddComponent<Tugboat>();
            net = go.AddComponent<NetworkManager>();
            net.SpawnablePrefabs = ScriptableObject.CreateInstance<SinglePrefabObjects>();
            go.SetActive(true);
            tugboat.SetMaximumClients(MaxPlayers);

            var server = net.ServerManager;
            server.RegisterBroadcast<HelloMsg>(ServerHello);
            server.RegisterBroadcast<TruckStateMsg>(ServerTruckState);
            server.RegisterBroadcast<PlayerStateMsg>(ServerPlayerState);
            server.RegisterBroadcast<DriveRequestMsg>(ServerDriveRequest);
            server.RegisterBroadcast<StampsMsg>(ServerStamps);
            server.RegisterBroadcast<ResetGroundMsg>(ServerResetGround);
            server.OnRemoteConnectionState += ServerConnectionChanged;

            var client = net.ClientManager;
            client.RegisterBroadcast<WelcomeMsg>(ClientWelcome);
            client.RegisterBroadcast<TruckStateMsg>(ClientTruckState);
            client.RegisterBroadcast<PlayerStateMsg>(ClientPlayerState);
            client.RegisterBroadcast<DriversMsg>(ClientDrivers);
            client.RegisterBroadcast<StampsMsg>(ClientStamps);
            client.RegisterBroadcast<ResetGroundMsg>(ClientResetGround);
            client.RegisterBroadcast<PlayerLeftMsg>(ClientPlayerLeft);
            SetUpWinchSync(server, client);
            SetUpComeAlongSync(server, client);
            SetUpBuildSync(server, client);
            client.OnAuthenticated += () => client.Broadcast(new HelloMsg { Version = 1 });
            client.OnClientConnectionState += ClientConnectionChanged;
        }

        void HookSwitcher(bool on)
        {
            VehicleSwitcher.AskToDrive = on ? AskToDrive : null;
            VehicleSwitcher.DrivenByOther = on ? DrivenByOther : null;
            var sw = Switcher;
            if (sw == null) return;
            sw.LeftVehicle -= OnLeftVehicle;
            if (on) sw.LeftVehicle += OnLeftVehicle;
        }

        // ------------------------------------------------------------------ host, join, leave

        /// <summary>Start a game others can join. lan = let other PCs on your network in (Windows may ask about the firewall).</summary>
        public void Host(bool lan = false)
        {
            if (Mode != Role.Off) return;
            SetUpTrucks();
            MakeManager();
            Application.runInBackground = true;
            var transport = (Tugboat)net.TransportManager.Transport;
            // Same-PC testing listens on this PC only, which Windows doesn't ask about.
            transport.SetServerBindAddress(lan ? "0.0.0.0" : "127.0.0.1", IPAddressType.IPv4);
            transport.SetServerBindAddress(lan ? "::" : "::1", IPAddressType.IPv6);
            serverDrivers = new int[trucks.Count];
            for (int i = 0; i < serverDrivers.Length; i++) serverDrivers[i] = -1;
            Mode = Role.Host;
            HookSwitcher(true);
            if (!net.ServerManager.StartConnection(Port)) { Status = $"Could not host: port {Port} is busy (another copy already hosting?)"; Leave(keepStatus: true); return; }
            net.ClientManager.StartConnection("127.0.0.1", Port);
            wantTruck = true;
            Status = lan ? $"Hosting. Friends on your network join {LocalAddress()}" : "Hosting (this PC only)";
            Debug.Log("[Coop] " + Status);
        }

        /// <summary>Join a game hosted at `address` (127.0.0.1 = this PC).</summary>
        public void Join(string address)
        {
            if (Mode != Role.Off) return;
            SetUpTrucks();
            MakeManager();
            Application.runInBackground = true;
            Mode = Role.Client;
            HookSwitcher(true);
            var sw = Switcher;
            if (sw != null && !sw.OnFoot) sw.GetOut();
            // Until the host says otherwise, every truck is someone else's to simulate.
            foreach (var t in trucks) { t.hasDriver = false; t.SetRemote(true); }
            groundHistory.Clear();
            wantTruck = true;
            joinStarted = Time.unscaledTime;
            joinAddress = address;
            net.ClientManager.StartConnection(address, Port);
            Status = $"Joining {address}...";
            Debug.Log("[Coop] " + Status);
        }

        public void Leave(bool keepStatus = false)
        {
            if (net != null)
            {
                if (net.ClientManager.Started) net.ClientManager.StopConnection();
                if (net.ServerManager.Started) net.ServerManager.StopConnection(true);
            }
            foreach (var p in others.Values) if (p != null) Destroy(p.gameObject);
            others.Clear();
            foreach (var t in trucks) if (t != null) t.SetRemote(false);
            HookSwitcher(false);
            Mode = Role.Off;
            myId = -1;
            waitingFor = null;
            outgoing.Clear();
            Offroad.Building.LiveBuild.GiveUp();
            if (!keepStatus) Status = "Not connected";
        }

        static string LocalAddress()
        {
            try
            {
                foreach (var ip in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
                    if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(ip))
                        return ip.ToString();
            }
            catch (Exception) { }
            return "this PC's address";
        }

        void ClientConnectionChanged(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState != LocalConnectionState.Stopped || Mode == Role.Off) return;
            if (Mode == Role.Client && myId < 0 && Time.unscaledTime - joinStarted < JoinPatience)
            {
                // The host may still be loading the map: keep knocking.
                Status = $"Waiting for the host at {joinAddress}...";
                retryAt = Time.unscaledTime + 1f;
                return;
            }
            Status = Mode == Role.Client ? "Lost the connection to the host" : "Stopped hosting";
            Debug.Log("[Coop] " + Status);
            Leave(keepStatus: true);
        }

        // ------------------------------------------------------------------ the host's side

        bool IsHostsOwnClient(NetworkConnection conn) => net.ClientManager.Started && conn.ClientId == net.ClientManager.Connection.ClientId;

        void ServerConnectionChanged(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState != RemoteConnectionState.Stopped) return;
            bool changed = false;
            for (int i = 0; i < serverDrivers.Length; i++)
                if (serverDrivers[i] == conn.ClientId) { serverDrivers[i] = -1; changed = true; }
            if (changed) net.ServerManager.Broadcast(new DriversMsg { DriverOf = (int[])serverDrivers.Clone() });
            ForgetComeAlong(conn.ClientId);
            net.ServerManager.Broadcast(new PlayerLeftMsg { Id = conn.ClientId });
        }

        void ServerHello(NetworkConnection conn, HelloMsg msg, Channel channel)
        {
            if (net.ServerManager.Clients.Count > MaxPlayers) { conn.Disconnect(true); return; }
            bool own = IsHostsOwnClient(conn);
            int count = own ? 0 : groundHistory.Count;
            net.ServerManager.Broadcast(conn, new WelcomeMsg { YourId = conn.ClientId, GroundChanges = count });
            // Bring a late joiner's ground up to date: every change so far, in order.
            for (int i = 0; i < count; i += StampsPerMessage)
            {
                int n = Mathf.Min(StampsPerMessage, count - i);
                net.ServerManager.Broadcast(conn, new StampsMsg { Stamps = groundHistory.GetRange(i, n).ToArray() });
            }
            net.ServerManager.Broadcast(conn, new DriversMsg { DriverOf = (int[])serverDrivers.Clone() });
            SendWinchesTo(conn);
            SendComeAlongsTo(conn);
            SendBuildsTo(conn);
            SendSalvageTo(conn);
            Debug.Log($"[Coop] player {conn.ClientId} joined{(own ? " (host)" : $", sent {count} ground changes")}");
        }

        void ServerTruckState(NetworkConnection conn, TruckStateMsg msg, Channel channel)
        {
            if (msg.Truck >= serverDrivers.Length) return;
            int d = EffectiveDriver(serverDrivers, msg.Truck);
            bool allowed = d == conn.ClientId || (d == -1 && IsHostsOwnClient(conn));
            if (allowed) net.ServerManager.BroadcastExcept(conn, msg, true, Channel.Unreliable);
        }

        void ServerPlayerState(NetworkConnection conn, PlayerStateMsg msg, Channel channel)
        {
            msg.Id = conn.ClientId;
            net.ServerManager.BroadcastExcept(conn, msg, true, Channel.Unreliable);
        }

        void ServerDriveRequest(NetworkConnection conn, DriveRequestMsg msg, Channel channel)
        {
            if (msg.Truck >= serverDrivers.Length) return;
            if (msg.Enter && serverDrivers[msg.Truck] == -1)
            {
                for (int i = 0; i < serverDrivers.Length; i++)
                    if (serverDrivers[i] == conn.ClientId) serverDrivers[i] = -1;   // one truck at a time
                serverDrivers[msg.Truck] = conn.ClientId;
            }
            else if (!msg.Enter && serverDrivers[msg.Truck] == conn.ClientId)
                serverDrivers[msg.Truck] = -1;
            // Everyone gets the list, the asker too (so a "no" is heard as well).
            net.ServerManager.Broadcast(new DriversMsg { DriverOf = (int[])serverDrivers.Clone() });
        }

        void ServerStamps(NetworkConnection conn, StampsMsg msg, Channel channel)
        {
            if (msg.Stamps == null) return;
            net.ServerManager.BroadcastExcept(conn, msg);
        }

        void ServerResetGround(NetworkConnection conn, ResetGroundMsg msg, Channel channel)
        {
            if (IsHostsOwnClient(conn)) net.ServerManager.BroadcastExcept(conn, msg);
        }

        // ------------------------------------------------------------------ every player's side

        void ClientWelcome(WelcomeMsg msg, Channel channel)
        {
            myId = msg.YourId;
            Status = Mode == Role.Host ? "Hosting as player 1" + (argLan ? $" (others join {LocalAddress()})" : "") : $"Connected as player {myId + 1}";
            if (msg.GroundChanges > 0) Say($"Loading {msg.GroundChanges} ground changes from the host...");
            Debug.Log($"[Coop] welcome: player id {myId}, {msg.GroundChanges} ground changes to come");
        }

        void ClientDrivers(DriversMsg msg, Channel channel)
        {
            if (msg.DriverOf == null || msg.DriverOf.Length != trucks.Count) return;
            drivers = msg.DriverOf;
            UpdateAuthority();

            var sw = Switcher;
            if (sw == null) return;
            // A truck we asked for: in we get, or someone beat us to it.
            if (waitingFor != null)
            {
                int w = trucks.IndexOf(waitingFor);
                if (w >= 0 && drivers[w] == myId) { sw.EnterVehicle(waitingFor); waitingFor = null; firstPick = false; }
                else if (w >= 0 && drivers[w] != -1)
                {
                    waitingFor = null;
                    int free = firstPick ? FirstFreeTruck() : -1;
                    if (free >= 0) Ask(free); else Say("Someone else got in first.");
                }
            }
            // Someone took the truck we're sitting in (only possible if we never got it): climb out.
            if (sw.Current != null)
            {
                int c = trucks.IndexOf(sw.Current);
                if (c >= 0 && drivers[c] != -1 && drivers[c] != myId) sw.GetOut();
            }
            // Just joined: ask for the truck we're in (host), or the first free one.
            if (wantTruck && myId >= 0)
            {
                wantTruck = false;
                firstPick = true;
                int pick = sw.Current != null ? trucks.IndexOf(sw.Current) : -1;
                if (pick < 0 || drivers[pick] != -1)
                {
                    pick = FirstFreeTruck();
                }
                if (pick >= 0) Ask(pick);
            }
        }

        /// <summary>Simulate the trucks that are ours (driven by us, or parked if we host); show the rest.</summary>
        void UpdateAuthority()
        {
            for (int i = 0; i < trucks.Count; i++)
            {
                bool ours = HasAuthority(i);
                if (ours && trucks[i].Remote)
                {
                    var last = puppets[i].Latest;
                    trucks[i].SetRemote(false, last.Velocity, last.AngularVelocity);
                }
                else if (!ours && !trucks[i].Remote)
                {
                    trucks[i].hasDriver = false;
                    trucks[i].SetRemote(true);
                    puppets[i].Clear();
                }
            }
        }

        bool HasAuthority(int truck)
        {
            int d = EffectiveDriver(drivers, truck);
            return d == myId && myId >= 0 || (d == -1 && Mode == Role.Host);
        }

        void ClientTruckState(TruckStateMsg msg, Channel channel)
        {
            if (msg.Truck < trucks.Count && trucks[msg.Truck].Remote) puppets[msg.Truck].Add(msg, Time.time);
        }

        void ClientPlayerState(PlayerStateMsg msg, Channel channel)
        {
            if (msg.Id == myId) return;
            if (!others.TryGetValue(msg.Id, out var p) || p == null)
            {
                p = RemotePlayer.Create(msg.Id);
                others[msg.Id] = p;
                Say($"Player {msg.Id + 1} joined.");
            }
            p.Receive(msg, msg.Truck >= 0 && msg.Truck < trucks.Count ? trucks[msg.Truck] : null);
        }

        void ClientPlayerLeft(PlayerLeftMsg msg, Channel channel)
        {
            Offroad.Salvage.ComeAlong.Remove(msg.Id, false);
            if (others.TryGetValue(msg.Id, out var p))
            {
                if (p != null) Destroy(p.gameObject);
                others.Remove(msg.Id);
                Say($"Player {msg.Id + 1} left.");
            }
        }

        void ClientStamps(StampsMsg msg, Channel channel)
        {
            if (msg.Stamps == null) return;
            applyingFromNetwork = true;
            try
            {
                foreach (var s in msg.Stamps)
                {
                    DeformableTerrain.ApplyFromNetwork(s);
                    Remember(s);
                }
            }
            finally { applyingFromNetwork = false; }
            GroundChangesReceived += msg.Stamps.Length;
        }

        void ClientResetGround(ResetGroundMsg msg, Channel channel)
        {
            DeformableTerrain.ResetAll();
            groundHistory.Clear();
            Say("The host reset the ground.");
        }

        /// <summary>Reset the ground for everyone (host only while connected).</summary>
        public bool ResetGroundEverywhere()
        {
            if (Mode == Role.Client) { Say("Only the host can reset the ground."); return false; }
            DeformableTerrain.ResetAll();
            groundHistory.Clear();
            outgoing.Clear();
            if (Connected) net.ClientManager.Broadcast(new ResetGroundMsg());
            return true;
        }

        // ------------------------------------------------------------------ getting in and out

        bool AskToDrive(PickupTruck v)
        {
            if (!Connected) { Say("Still connecting..."); return false; }
            int t = trucks.IndexOf(v);
            if (t < 0 || drivers[t] == myId) return true;
            if (drivers[t] != -1) { Say($"Player {drivers[t] + 1} is driving that one."); return false; }
            Ask(t);
            return false;
        }

        void Ask(int truck)
        {
            waitingFor = trucks[truck];
            waitingSince = Time.unscaledTime;
            net.ClientManager.Broadcast(new DriveRequestMsg { Truck = (byte)truck, Enter = true });
        }

        bool DrivenByOther(PickupTruck v)
        {
            int t = trucks.IndexOf(v);
            return t >= 0 && drivers[t] != -1 && drivers[t] != myId;
        }

        void OnLeftVehicle(PickupTruck v)
        {
            int t = trucks.IndexOf(v);
            if (t >= 0 && Connected) net.ClientManager.Broadcast(new DriveRequestMsg { Truck = (byte)t, Enter = false });
        }

        // ------------------------------------------------------------------ ground changes

        void OnStampMade(TerrainStamp s)
        {
            if (applyingFromNetwork) return;
            Remember(s);
            if (Connected) outgoing.Add(s);
        }

        void Remember(in TerrainStamp s)
        {
            if (groundHistory.Count < MaxGroundHistory) groundHistory.Add(s);
            else if (groundHistory.Count == MaxGroundHistory) { Debug.LogWarning("[Coop] ground history full: players joining from now on won't see every rut"); groundHistory.Add(s); }
        }

        // ------------------------------------------------------------------ sending

        void FixedUpdate()
        {
            if (!Connected) { ClearBumps(); StepPuppets(); return; }
            // Our trucks: every third physics step (about 33 a second); parked ones that aren't moving twice a second.
            fixedSteps++;
            bool slowTick = (slowTimer += Time.fixedDeltaTime) >= 0.5f;
            if (slowTick) slowTimer = 0f;
            if (fixedSteps % 3 == 0)
                for (int i = 0; i < trucks.Count; i++)
                {
                    if (!HasAuthority(i)) continue;
                    var body = trucks[i].Body;
                    bool moving = body.linearVelocity.sqrMagnitude > 0.0025f || body.angularVelocity.sqrMagnitude > 0.0025f;
                    if (moving || EffectiveDriver(drivers, i) == myId || slowTick) net.ClientManager.Broadcast(StateOf(i), Channel.Unreliable);
                }
            SendPartPoses();
            SoftBumps();
            StepPuppets();
        }

        void StepPuppets()
        {
            float now = Time.fixedTime;
            foreach (var p in puppets) p.Step(now);
        }

        /// <summary>Wheel i, or a stand-in reading zero if it has fewer (a one-axle trailer has two).</summary>
        static (float Extension, float Omega) W(RaycastWheel[] w, int i) => i < w.Length && w[i] != null ? (w[i].Extension, w[i].Omega) : (0f, 0f);
        static float[] MoreOf(RaycastWheel[] w)
        {
            if (w.Length <= 4) return null;
            var more = new float[(w.Length - 4) * 2];
            for (int i = 4; i < w.Length; i++) { more[(i - 4) * 2] = w[i].Extension; more[(i - 4) * 2 + 1] = w[i].Omega; }
            return more;
        }

        TruckStateMsg StateOf(int i)
        {
            PickupTruck t = trucks[i];
            var w = t.Wheels;
            var body = t.Body;
            return new TruckStateMsg
            {
                Truck = (byte)i,
                Time = Time.fixedTime,
                Position = body.position,
                Rotation = body.rotation,
                Velocity = body.linearVelocity,
                AngularVelocity = body.angularVelocity,
                Extension = new Vector4(W(w, 0).Extension, W(w, 1).Extension, W(w, 2).Extension, W(w, 3).Extension),
                Spin = new Vector4(W(w, 0).Omega, W(w, 1).Omega, W(w, 2).Omega, W(w, 3).Omega),
                More = MoreOf(w),
                Steer = new Vector2(t.SteerNow, 0f),
                Flags = (byte)((int)t.driveMode | (t.rearLocker ? 4 : 0)),
                TyreSize = (byte)t.tyreSize,
                TyreTread = (byte)t.tyreTread,
                TyrePressure = t.tyrePressureKPa,
                Rpm = (ushort)Mathf.Clamp(t.EngineRpm, 0f, 65000f),
                Throttle = (byte)Mathf.RoundToInt(Mathf.Clamp01(t.ThrottleOut) * 255f),
            };
        }

        void Update()
        {
            SendBrush(Time.unscaledDeltaTime);
            if (retryAt > 0f && Time.unscaledTime >= retryAt && Mode == Role.Client)
            {
                retryAt = -1f;
                net.ClientManager.StartConnection(joinAddress, Port);
            }
            if (Mode == Role.Client && myId < 0 && Time.unscaledTime - joinStarted > JoinPatience)
            {
                Status = "Could not reach the host (is it running? same address?)";
                Leave(keepStatus: true);
                return;
            }
            if (!Connected) return;
            if (waitingFor != null && Time.unscaledTime - waitingSince > 3f) waitingFor = null;
            StepFuel();

            var sw = Switcher;
            if (sw != null && (playerTimer += Time.unscaledDeltaTime) >= PlayerSendInterval)
            {
                playerTimer = 0f;
                bool onFoot = sw.OnFoot;
                var inIt = sw.Current != null ? sw.Current : sw.Riding;
                Transform where = onFoot || inIt == null ? sw.player.transform : inIt.transform;
                net.ClientManager.Broadcast(new PlayerStateMsg
                {
                    OnFoot = onFoot,
                    Truck = (sbyte)(onFoot || inIt == null ? -1 : trucks.IndexOf(inIt)),
                    Position = where.position,
                    Yaw = where.eulerAngles.y,
                    Action = (byte)(onFoot && sw.player.Look != null ? sw.player.Look.action : 0),
                    Grounded = !onFoot || sw.player.Look == null || sw.player.Look.grounded,
                    Outfit = (byte)Offroad.Player.Outfits.Mine,
                }, Channel.Unreliable);
            }

            if ((stampTimer += Time.unscaledDeltaTime) >= StampSendInterval && outgoing.Count > 0)
            {
                stampTimer = 0f;
                for (int i = 0; i < outgoing.Count; i += StampsPerMessage)
                {
                    int n = Mathf.Min(StampsPerMessage, outgoing.Count - i);
                    net.ClientManager.Broadcast(new StampsMsg { Stamps = outgoing.GetRange(i, n).ToArray() });
                }
                GroundChangesSent += outgoing.Count;
                outgoing.Clear();
            }
        }

        // ------------------------------------------------------------------ on screen

        void Say(string text) { notice = text; noticeTime = Time.unscaledTime; Debug.Log("[Coop] " + text); }

        /// <summary>One line for the HUD.</summary>
        public string HudLine
        {
            get
            {
                if (Mode == Role.Off) return null;
                string line = Connected
                    ? $"CO-OP: {Status}, {PlayerCount} player{(PlayerCount == 1 ? "" : "s")}, ping {PingMs} ms, ground changes sent {GroundChangesSent} / got {GroundChangesReceived}"
                    : "CO-OP: " + Status;
                if (Time.unscaledTime - noticeTime < 4f) line += "\n" + notice;
                return line;
            }
        }

        GUIStyle nameTag;

        void OnGUI()
        {
            if (!Connected || Camera.main == null) return;
            Offroad.UI.Ui.Begin();
            nameTag ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15 };
            foreach (var p in others.Values)
            {
                if (p == null) continue;
                Vector3 s = Camera.main.WorldToScreenPoint(p.LabelPoint);
                if (s.z <= 0f) continue;
                Vector2 at = Offroad.UI.Ui.At(s);
                var r = new Rect(at.x - 80f, at.y - 12f, 160f, 24f);
                GUI.color = Color.black; GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), p.Label, nameTag);
                GUI.color = RemotePlayer.ColourOf(p.Id); GUI.Label(r, p.Label, nameTag);
            }
            GUI.color = Color.white;
        }

        // ------------------------------------------------------------------ automated check (-nettest)

        /// <summary>A short fingerprint of a build, to see two PCs have the same one.</summary>
        static uint Hash(string s) { uint h = 2166136261; foreach (char c in s) { h ^= c; h *= 16777619; } return h; }

        IEnumerator NetTest()
        {
            string role = argMode;
            float start = Time.time;
            while (!(Connected && Switcher != null && !Switcher.OnFoot) && Time.time - start < 60f) yield return null;
            var sw = Switcher;
            if (!Connected || sw == null || sw.OnFoot)
            {
                Debug.Log($"[NetTest] {role}: FAILED to connect and get a truck: {Status}");
                Application.Quit();
                yield break;
            }
            Debug.Log($"[NetTest] {role}: connected={Connected} id={myId} driving={(sw != null && sw.Current != null ? sw.Current.name : "nothing")} after {Time.time - start:0.0} s");
            while (PlayerCount < 2 && Time.time - start < 60f) yield return null;
            yield return new WaitForSeconds(2f);

            // Each side digs a hole beside its truck: the other side should see it.
            Vector3 mine = sw.Current.transform.position + sw.Current.transform.right * 6f;
            float before = DeformableTerrain.HeightAt(mine);
            for (int i = 0; i < 30; i++)
                DeformableTerrain.ApplyStampAll(new TerrainStamp { Kind = StampKind.Dig, Center = mine, Width = 2f, Amount = 0.05f, SoilLayer = -1 });
            Debug.Log($"[NetTest] {role}: dug at ({mine.x:0.0}, {mine.z:0.0}): {before:0.00} -> {DeformableTerrain.HeightAt(mine):0.00}");

            var input = InputReader.Instance;
            if (role == "join")
            {
                input.Scripted = true;
                input.ScriptThrottle = 0.6f;
                input.ScriptSteer = 0.15f;
            }
            for (int s = 0; s < 10; s++)
            {
                yield return new WaitForSeconds(1f);
                var line = new System.Text.StringBuilder($"[NetTest] {role} t={s + 1}:");
                for (int i = 0; i < trucks.Count; i++)
                    line.Append($" | {trucks[i].name} {(trucks[i].Remote ? "shown" : "simulated")} at ({trucks[i].transform.position.x:0.0}, {trucks[i].transform.position.z:0.0}) {trucks[i].SpeedKmh:0} km/h");
                line.Append($" | ground sent {GroundChangesSent} got {GroundChangesReceived} | ping {PingMs} ms | others {others.Count}");
                Debug.Log(line.ToString());
            }
            if (role == "join") { input.ScriptThrottle = 0f; input.ScriptBrake = 1f; }
            yield return new WaitForSeconds(3f);
            foreach (var o in others.Values) Debug.Log($"[NetTest] {role}: sees player {o.Id + 1} {(o.OnFoot ? "on foot" : "driving")} at {o.LabelPoint}");

            // Winch: the host parks 18 m behind the other player's truck, hooks it and reels it in.
            // Each side reports the gap and whether it sees the rope.
            if (role == "join") { input.ScriptBrake = 0f; }
            PickupTruck mineT = sw.Current, theirs = null;
            for (int i = 0; i < trucks.Count; i++) if (drivers[i] >= 0 && drivers[i] != myId) theirs = trucks[i];
            if (role == "host" && theirs != null)
            {
                Vector3 back = theirs.transform.position - Vector3.ProjectOnPlane(theirs.transform.forward, Vector3.up).normalized * 18f;
                mineT.TeleportTo(back, theirs.transform.eulerAngles.y);
                yield return new WaitForSeconds(1.5f);
                input.Scripted = true;
                input.ScriptWinch = true;
                yield return null; yield return null;
                input.ScriptReel = 1;
            }
            for (int s = 0; s < 12; s++)
            {
                yield return new WaitForSeconds(1f);
                var line = new System.Text.StringBuilder($"[NetTest] {role} winch t={s + 1}:");
                foreach (var t in trucks)
                {
                    var w = t.GetComponent<Vehicle.Winch>();
                    if (w != null && w.Hooked) line.Append($" | {t.name} rope to {w.TargetWinch?.name ?? w.TargetAnchor?.name} {w.Distance:0.0} m (rope {w.Length:0.0}, {(w.Reel > 0 ? "reeling" : "holding")}, pull {w.Tension / 1000f:0} kN)");
                }
                if (theirs != null) line.Append($" | gap {Vector3.Distance(mineT.transform.position, theirs.transform.position):0.0} m");
                Debug.Log(line.ToString());
                if (s == 9 && role == "host") input.ScriptReel = 0;
            }
            var shotDir = System.IO.Path.Combine(Application.dataPath, "..");
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shotDir, $"nettest_{role}.png"));
            yield return new WaitForSeconds(1f);

            // Garage: the host puts its truck on the lift, swaps the engine (left half bolted for the
            // picture), then finishes. The other side should see the new engine arrive.
            if (role == "host") { input.ScriptReel = 0; input.ScriptWinch = false; mineT.GetComponent<Vehicle.Winch>()?.Release(); }
            yield return new WaitForSeconds(1f);
            var gb = GarageBuilder.Instance;
            if (role == "host" && gb != null)
            {
                mineT.TeleportTo(new Vector3(658f, 0f, 521f), 0f);
                yield return new WaitForSeconds(1.5f);
                gb.OpenOn(mineT, mineT);
                var slot = System.Linq.Enumerable.First(gb.Slots, s => s.kind == Vehicle.Parts.PartKind.Engine);
                gb.Work(gb.CurrentBlueprint.parts.Find(slot.Holds), -1, 10f);
                gb.Drop(Vehicle.Parts.PartIds.EngineRattler, slot);
                gb.Work(gb.CurrentBlueprint.parts.Find(slot.Holds), 1, 1.4f);
                gb.Select(gb.CurrentBlueprint.parts.Find(slot.Holds));
                yield return new WaitForSeconds(1.5f);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shotDir, "nettest_garage.png"));
                yield return new WaitForSeconds(1f);
                gb.Pick(Vehicle.Parts.PartIds.WheelMud);
                gb.HoverSlot = System.Linq.Enumerable.First(gb.Slots, s => s.kind == Vehicle.Parts.PartKind.Wheel);   // the red ghost: old wheels still on
                yield return new WaitForSeconds(1f);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shotDir, "nettest_garage_pick.png"));
                yield return new WaitForSeconds(1f);
                gb.HoverSlot = null;
                gb.Pick(null);
                gb.Work(gb.CurrentBlueprint.parts.Find(slot.Holds), 1, 10f);
                Debug.Log($"[NetTest] host: garage done={gb.Done()}");
            }
            else yield return new WaitForSeconds(5f);
            yield return new WaitForSeconds(2f);
            foreach (var t in trucks)
            {
                var asm = t.GetComponent<Vehicle.Parts.VehicleAssembly>();
                if (asm != null && asm.blueprintJson.Contains(Vehicle.Parts.PartIds.EngineRattler))
                    Debug.Log($"[NetTest] {role}: {t.name} has the Rattler engine ({t.mass:0} kg, {(t.Remote ? "shown" : "simulated")})");
            }

            // Building by hand: both at once on the same stand. Every change should get on, except the one both go for.
            var stand = trucks.Find(GarageBuilder.IsStand);
            if (stand != null)
            {
                void Try(string what, Offroad.Building.BuildOp op) => Offroad.Building.LiveBuild.Ask(stand, op, (ok, why, off) =>
                    Debug.Log($"[NetTest] {role}: build {what}: {(ok ? "done" : "refused, " + why)}{(off != null ? $", got back {off.part} {off.condition:0.00}" : "")}"));
                Offroad.Building.BuildOp Beam(Vector3 a, Vector3 b) => new Offroad.Building.BuildOp { kind = Offroad.Building.BuildOp.Kind.Beam, part = new Vehicle.Parts.PartPlacement(Vehicle.Parts.PartIds.Tube, a, 1f) { end = b, size = 0.042f } };
                float z = role == "host" ? 1f : -1f;
                Try("rail", Beam(new Vector3(-0.5f * z, 0.5f, -1.25f), new Vector3(-0.5f * z, 0.5f, 1.25f)));
                Try("crossbar", Beam(new Vector3(-0.5f, 0.5f, z), new Vector3(0.5f, 0.5f, z)));
                Try("middle bar (both want it)", Beam(new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)));
                yield return new WaitForSeconds(role == "host" ? 2f : 6f);   // (the host gets here a little later)
                var axle = new Vehicle.Parts.PartPlacement(role == "host" ? Vehicle.Parts.PartIds.MicroFrontAxle : Vehicle.Parts.PartIds.MicroRearAxle, new Vector3(0f, 0f, 0.9f * z), 0.63f);
                Try("axle", new Offroad.Building.BuildOp { kind = Offroad.Building.BuildOp.Kind.Add, part = axle });
                yield return new WaitForSeconds(1.5f);
                if (role == "join") Try("axle off", new Offroad.Building.BuildOp { kind = Offroad.Building.BuildOp.Kind.TakeOff, part = axle });
                yield return new WaitForSeconds(1.5f);
                if (role == "join") Offroad.Salvage.SalvageHands.Instance.Receive(Vehicle.Parts.PartIds.MicroRearAxle, 0.63f, Offroad.Building.LiveBuild.Shelf);
                yield return new WaitForSeconds(1.5f);
                var sb = stand.GetComponent<Vehicle.Parts.VehicleAssembly>().Blueprint;
                var names = sb.parts.FindAll(p => !Vehicle.Parts.PartIds.IsDolly(p.part)).ConvertAll(p => p.part); names.Sort(string.CompareOrdinal);
                Debug.Log($"[NetTest] {role}: the stand has {string.Join(", ", names)}; loose axles {Salvage.LoosePart.All.FindAll(p => p.partId == Vehicle.Parts.PartIds.MicroRearAxle && Mathf.Abs(p.condition - 0.63f) < 0.01f).Count}");

                // The drawing screen in a friend's game: the joiner draws a roll hoop on the same stand, the host makes it,
                // and both end up with the very same build.
                if (role == "join" && gb != null)
                {
                    MaterialStock.Add(MatKind.Steel, 40f);
                    gb.OpenOn(null, stand);
                    bool sent = gb.DrawTube(new Vector3(0.5f, 0.5f, -0.5f), new Vector3(0.4f, 1.6f, -0.6f));
                    yield return new WaitForSeconds(1.5f);
                    Debug.Log($"[NetTest] join: drew a hoop on the drawing screen: {(sent ? "sent" : "refused")}, {stand.GetComponent<Vehicle.Parts.VehicleAssembly>().Blueprint.parts.FindAll(p => p.IsTube).Count} beams now");
                    gb.Done();
                }
                else yield return new WaitForSeconds(1.5f);
                yield return new WaitForSeconds(2f);
                string json = stand.GetComponent<Vehicle.Parts.VehicleAssembly>().blueprintJson;
                Debug.Log($"[NetTest] {role}: drawn stand {stand.GetComponent<Vehicle.Parts.VehicleAssembly>().Blueprint.parts.FindAll(p => p.IsTube).Count} beams, build {Hash(json):x8}");
            }

            // Trailer: the host hitches Trailer 1 and pulls it a few metres; the other side watches it follow.
            var trailer = trucks.Find(t => t.name == "Trailer 1");
            var hitch = trailer != null ? trailer.GetComponent<TrailerHitch>() : null;
            if (role == "host" && hitch != null)
            {
                Quaternion r = trailer.transform.rotation;
                Vector3 pos = hitch.CouplerWorld - r * TrailerHitch.TowPointOf(mineT) + Vector3.up * 0.05f;
                mineT.Body.position = pos; mineT.Body.rotation = r;
                mineT.transform.SetPositionAndRotation(pos, r);
                mineT.Body.linearVelocity = Vector3.zero; mineT.Body.angularVelocity = Vector3.zero;
                yield return new WaitForFixedUpdate();
                hitch.Attach(mineT);
                yield return new WaitForSeconds(1f);
                input.Scripted = true; input.ScriptBrake = 0f; input.ScriptThrottle = 0.5f; input.ScriptSteer = 0f;
            }
            for (int s = 0; s < 6; s++)
            {
                yield return new WaitForSeconds(1f);
                if (trailer != null)
                    Debug.Log($"[NetTest] {role} trailer t={s + 1}: Trailer 1 {(trailer.Remote ? "shown" : "simulated")} at ({trailer.transform.position.x:0.0}, {trailer.transform.position.z:0.0}) towed by {(hitch.TowedBy != null ? hitch.TowedBy.name : "nobody")}");
                if (s == 3 && role == "host") { input.ScriptThrottle = 0f; input.ScriptBrake = 1f; }
            }

            // Salvage: the host takes a wheel off the wreck and carries it 4 m; the joiner should see it go
            // and follow. Then the host puts it on the parts shelf and it vanishes on both.
            var wreck = Salvage.Wreck.All.Count > 0 ? Salvage.Wreck.All[0] : null;
            Salvage.LoosePart wheel = null;
            if (role == "host" && wreck != null)
            {
                wheel = wreck.Work(0, -1, 10f, 1f);
                yield return new WaitForSeconds(1f);
                wheel.PickUp(myId);
                Vector3 to = wheel.Centre + Vector3.right * 4f + Vector3.up * 0.6f;
                for (float t = 0f; t < 2f; t += Time.fixedDeltaTime) { wheel.Carry(to, Quaternion.identity, Time.fixedDeltaTime); yield return new WaitForFixedUpdate(); }
                wheel.Drop();
            }
            else
            {
                // The joiner takes a loose part lying in the valley and frees a buried one: the host should see both move.
                var found = PartById(Salvage.ValleySalvage.IdBase);
                var sunk = Salvage.LoosePart.All.Find(p => p.Stuck && p.id > Salvage.ValleySalvage.IdBase);
                if (role == "join" && found != null && sunk != null)
                {
                    sunk.GetComponent<Salvage.BuriedScrap>().Free(myId);
                    found.PickUp(myId);
                    Vector3 to = found.Centre + Vector3.right * 3f + Vector3.up * 0.6f;
                    for (float t = 0f; t < 2f; t += Time.fixedDeltaTime) { found.Carry(to, Quaternion.identity, Time.fixedDeltaTime); yield return new WaitForFixedUpdate(); }
                    found.Drop();
                    yield return new WaitForSeconds(1.2f);
                }
                else yield return new WaitForSeconds(3.2f);
            }
            yield return new WaitForSeconds(1.5f);
            Debug.Log($"[NetTest] {role}: {Salvage.LoosePart.All.Count} loose parts, {Salvage.LoosePart.All.FindAll(p => p.Stuck).Count} stuck, {Salvage.LoosePart.All.FindAll(p => p.Untouched).Count} untouched");
            foreach (var lp in Salvage.LoosePart.All.FindAll(p => !p.Untouched && !p.Stuck))
                Debug.Log($"[NetTest] {role}: loose part {lp.id} {lp.Spec?.name} at ({lp.Centre.x:0.0}, {lp.Centre.y:0.0}, {lp.Centre.z:0.0}) owner {lp.owner} {(lp.Remote ? "shown" : "simulated")}");
            if (wreck != null) Debug.Log($"[NetTest] {role}: wreck wheel 0 {(wreck.points[0].Removed ? "is off" : "still on")}");

            // The wild: the host fells a tree, yanks its stump out and bucks the trunk; the joiner throws a boulder
            // out of the ground and splits another. Both should end up with the same things in the same places.
            var wild = Offroad.Wilderness.Wild.Instance;
            if (wild != null)
            {
                Vector3 wood = new Vector3(World.SandboxWorld.WoodX, 0f, World.SandboxWorld.WoodZ);
                float Off(Offroad.Wilderness.WildThing w) => Vector2.Distance(new Vector2(w.pos.x, w.pos.z), new Vector2(wood.x, wood.z));
                Offroad.Wilderness.WildThing Nearest(System.Func<Offroad.Wilderness.WildThing, bool> ok) { Offroad.Wilderness.WildThing best = null; foreach (var w in wild.Things) if (!w.gone && ok(w) && (best == null || Off(w) < Off(best))) best = w; return best; }
                var tree = Nearest(w => w.kind == Offroad.Wilderness.WildKind.Tree && !w.dead);
                var rock = Nearest(w => w.kind == Offroad.Wilderness.WildKind.Rock && w.size > 0.5f);
                var rock2 = Nearest(w => w.kind == Offroad.Wilderness.WildKind.Rock && w.size > 0.5f && w != rock);
                if (role == "host") wild.Do(new Offroad.Wilderness.WildEvent { Number = tree.number, What = (byte)Offroad.Wilderness.Act.Fell, V = Vector3.right });
                else { wild.TearOut(rock, Vector3.forward, 0.7f); wild.Do(new Offroad.Wilderness.WildEvent { Number = rock2.number, What = (byte)Offroad.Wilderness.Act.Cut, Pos = rock2.pos, Rot = rock2.rot }); }
                var bush = Nearest(w => w.kind == Offroad.Wilderness.WildKind.Brush && !w.flat && w.number % 2 == (role == "host" ? 0 : 1));
                if (bush != null) wild.Lay(bush, Vector3.right, role != "host", true);
                yield return new WaitForSeconds(8f);
                var trunk = PartById(Offroad.Wilderness.Wild.Id(tree, Offroad.Wilderness.Wild.MainId));
                Debug.Log($"[NetTest] {role}: tree {tree.number} felled {tree.felled}, trunk {(trunk == null ? "MISSING" : $"at {trunk.transform.position} {(trunk.Remote ? "shown" : "simulated")} tilt {Vector3.Angle(trunk.transform.up, Vector3.up):0}")}");
                if (role == "host" && trunk != null)
                {
                    wild.TearOut(tree, Vector3.left, 0.2f);
                    wild.Do(new Offroad.Wilderness.WildEvent { Number = tree.number, What = (byte)Offroad.Wilderness.Act.Cut, Pos = trunk.transform.position, Rot = trunk.transform.rotation });
                }
                yield return new WaitForSeconds(4f);
                var made = Salvage.LoosePart.All.FindAll(p => p.GetComponent<Offroad.Wilderness.WildPart>() != null || p.id >= Offroad.Wilderness.Wild.IdBase);
                made.Sort((a, b) => a.id.CompareTo(b.id));
                foreach (var p in made) Debug.Log($"[NetTest] {role}: wild {p.id} {p.Spec?.name} at ({p.Centre.x:0.0}, {p.Centre.y:0.0}, {p.Centre.z:0.0}) {(p.Remote ? "shown" : "simulated")}");
                Debug.Log($"[NetTest] {role}: {made.Count} wild pieces, {wild.History.Count} things happened to the wild, brush laid: {string.Join(" ", System.Linq.Enumerable.OrderBy(wild.Laid, c => c))}");
            }
            if (role == "host" && wheel != null)
            {
                wheel.Deliver();
                // And a lump of steel through the grinder: the joiner sees it go in, and the bundles come and go.
                var hood = Salvage.LoosePart.All.Find(p => p.partId == Salvage.Junk.Hood && !p.Stuck);
                if (hood != null) { hood.PickUp(0); hood.Drop(); Salvage.Grinder.Instance.ThrowIn(hood); Debug.Log($"[NetTest] host: ground part {hood.id}"); }
            }
            yield return new WaitForSeconds(role == "join" ? 9f : 5f);
            Debug.Log($"[NetTest] {role}: loose parts left {Salvage.LoosePart.All.Count}, pickup wheels in my bin {Garage.PartsBin.Count(Vehicle.Parts.PartIds.WheelPickup)}, part msgs sent {PartsSent} got {PartsGot} relayed {PartsRelayed}");
            yield return new WaitForSeconds(2f);
            Debug.Log($"[NetTest] {role}: done");
            Application.Quit();
        }

        // ------------------------------------------------------------------ a truck someone else simulates

        /// <summary>Shows a truck another PC simulates: a tenth of a second behind, smoothly, from its reports.</summary>
        class Puppet
        {
            const float Delay = 0.1f, MaxExtrapolate = 0.25f;
            readonly PickupTruck truck;
            readonly List<TruckStateMsg> snaps = new List<TruckStateMsg>(32);
            float offset;
            bool haveOffset;
            public TruckStateMsg Latest;

            public Puppet(PickupTruck t) => truck = t;

            public void Clear() { snaps.Clear(); haveOffset = false; }

            public void Add(in TruckStateMsg m, float now)
            {
                // Clock difference between the PCs plus the quickest a message has made it here.
                float o = now - m.Time;
                if (!haveOffset || o < offset) { offset = o; haveOffset = true; }
                else offset += (o - offset) * 0.01f;
                if (snaps.Count > 0 && m.Time <= snaps[snaps.Count - 1].Time) return;
                snaps.Add(m);
                if (snaps.Count > 30) snaps.RemoveAt(0);
                Latest = m;
            }

            public void Step(float now)
            {
                if (!truck.Remote || snaps.Count == 0) return;
                float t = now - offset - Delay;
                TruckStateMsg a = snaps[0], b = a;
                float k = 0f;
                if (t >= snaps[snaps.Count - 1].Time) { a = b = snaps[snaps.Count - 1]; }
                else if (t > snaps[0].Time)
                    for (int i = 0; i < snaps.Count - 1; i++)
                        if (t < snaps[i + 1].Time)
                        {
                            a = snaps[i]; b = snaps[i + 1];
                            k = Mathf.InverseLerp(a.Time, b.Time, t);
                            break;
                        }

                Vector3 pos; Quaternion rot;
                if (a.Time == b.Time && t > a.Time)
                {
                    // Nothing newer yet: carry on along the last known motion for a moment.
                    float ahead = Mathf.Min(t - a.Time, MaxExtrapolate);
                    pos = a.Position + a.Velocity * ahead;
                    float spin = a.AngularVelocity.magnitude * ahead * Mathf.Rad2Deg;
                    rot = spin > 0.01f ? Quaternion.AngleAxis(spin, a.AngularVelocity.normalized) * a.Rotation : a.Rotation;
                }
                else
                {
                    pos = Vector3.Lerp(a.Position, b.Position, k);
                    rot = Quaternion.Slerp(a.Rotation, b.Rotation, k);
                }
                var body = truck.Body;
                body.MovePosition(pos);
                body.MoveRotation(rot);

                var w = truck.Wheels;
                Vector4 ext = Vector4.Lerp(a.Extension, b.Extension, k);
                Vector2 steer = Vector2.Lerp(a.Steer, b.Steer, k);
                PickupTruck.Steer(w, truck.transform, steer.x);
                for (int wi = 0; wi < w.Length; wi++)
                {
                    float e = wi < 4 ? ext[wi] : b.More != null && b.More.Length > (wi - 4) * 2 + 1 ? b.More[(wi - 4) * 2] : w[wi].Extension;
                    float s = wi < 4 ? b.Spin[wi] : b.More != null && b.More.Length > (wi - 4) * 2 + 1 ? b.More[(wi - 4) * 2 + 1] : w[wi].Omega;
                    w[wi].ShowRemote(e, s, w[wi].SteerAngle);
                }
                truck.ShowRemoteSpeed(Vector3.Lerp(a.Velocity, b.Velocity, k).magnitude * 3.6f);
                truck.ShowRemoteEngine(Mathf.Lerp(a.Rpm, b.Rpm, k), b.Throttle / 255f);
                truck.driveMode = (DriveMode)(b.Flags & 3);
                truck.rearLocker = (b.Flags & 4) != 0;
                if (b.TyreSize != truck.tyreSize || b.TyreTread != truck.tyreTread || !Mathf.Approximately(b.TyrePressure, truck.tyrePressureKPa))
                {
                    truck.tyreSize = b.TyreSize;
                    truck.tyreTread = b.TyreTread;
                    truck.tyrePressureKPa = b.TyrePressure;
                    truck.ApplyTyres();
                }
            }
        }
    }
}
