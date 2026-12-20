using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using Offroad.Garage;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;

namespace Offroad.Net
{
    /// <summary>A vehicle was rebuilt in the garage: its whole blueprint (a few hundred bytes of JSON).</summary>
    public struct BuildMsg : IBroadcast
    {
        public byte Truck;
        public string Json;
    }

    /// <summary>How a rig is set up: which truck tows (or holds) it, and whether its anchor is planted.</summary>
    public struct RigMsg : IBroadcast
    {
        public byte Truck;
        /// <summary>Truck number of the tower, -1 = not hitched.</summary>
        public sbyte TowedBy;
        public bool OnLift;
        public bool Planted;
    }

    // Garage builds, trailers and anchors in co-op.
    //
    // Builds: the builder's PC rebuilds the vehicle and sends its new blueprint; everyone else rebuilds
    // the same vehicle in place (same name, same place in the truck list). The host keeps the latest
    // blueprint of every changed vehicle for players who join later.
    //
    // Trailers: a hitched trailer is simulated by whoever drives the truck towing it, so truck and trailer
    // move together on that PC and the joint between them works. A parked one belongs to the host.
    public partial class CoopSession
    {
        readonly Dictionary<int, BuildMsg> serverBuilds = new Dictionary<int, BuildMsg>();
        readonly Dictionary<int, RigMsg> serverRigs = new Dictionary<int, RigMsg>();
        bool applyingRig;

        void SetUpBuildSync(FishNet.Managing.Server.ServerManager server, FishNet.Managing.Client.ClientManager client)
        {
            SetUpSalvageSync(server, client);
            server.RegisterBroadcast<BuildMsg>(ServerBuild);
            server.RegisterBroadcast<RigMsg>(ServerRig);
            client.RegisterBroadcast<BuildMsg>(ClientBuild);
            client.RegisterBroadcast<RigMsg>(ClientRig);
            GarageBuilder.Rebuilt -= OnRebuilt;
            GarageBuilder.Rebuilt += OnRebuilt;
            TrailerHitch.Changed -= OnHitchChanged;
            TrailerHitch.Changed += OnHitchChanged;
            EarthAnchor.Changed -= OnAnchorChanged;
            EarthAnchor.Changed += OnAnchorChanged;
        }

        /// <summary>Who simulates a truck: its driver, or for a hitched trailer the driver of the truck towing it.</summary>
        int EffectiveDriver(int[] driverOf, int i)
        {
            if (i < 0 || i >= driverOf.Length) return -1;
            int d = driverOf[i];
            if (d != -1 || i >= trucks.Count) return d;
            var hitch = trucks[i].GetComponent<TrailerHitch>();
            if (hitch == null || hitch.TowedBy == null) return -1;
            int j = trucks.IndexOf(hitch.TowedBy);
            return j >= 0 && j != i && j < driverOf.Length ? driverOf[j] : -1;
        }

        /// <summary>The first truck nobody drives that a player can sit in (not a trailer).</summary>
        int FirstFreeTruck()
        {
            for (int i = 0; i < drivers.Length && i < trucks.Count; i++)
                if (drivers[i] == -1 && !trucks[i].isTrailer) return i;
            return -1;
        }

        void ForgetTruckColliders() => truckColliders = System.Array.Empty<UnityEngine.Collider[]>();

        // ------------------------------------------------------------------ builds

        void OnRebuilt(PickupTruck t)
        {
            ForgetTruckColliders();
            if (!Connected) return;
            int i = trucks.IndexOf(t);
            var asm = t.GetComponent<VehicleAssembly>();
            if (i < 0 || asm == null) return;
            net.ClientManager.Broadcast(new BuildMsg { Truck = (byte)i, Json = asm.blueprintJson });
        }

        void ServerBuild(NetworkConnection conn, BuildMsg msg, Channel channel)
        {
            if (msg.Truck >= serverDrivers.Length || string.IsNullOrEmpty(msg.Json)) return;
            int d = EffectiveDriver(serverDrivers, msg.Truck);
            bool allowed = d == conn.ClientId || (d == -1 && IsHostsOwnClient(conn));
            if (!allowed) return;
            serverBuilds[msg.Truck] = msg;
            net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ClientBuild(BuildMsg msg, Channel channel)
        {
            if (msg.Truck >= trucks.Count) return;
            var t = trucks[msg.Truck];
            var asm = t.GetComponent<VehicleAssembly>();
            if (asm == null || asm.blueprintJson == msg.Json) return;
            var bp = Blueprint.FromJson(msg.Json);
            if (bp == null) return;
            if (!VehicleFactory.Patch(t, asm.Blueprint, bp) && !VehicleFactory.Rebuild(t, bp)) return;
            ForgetTruckColliders();
            UnityEngine.Debug.Log($"[Coop] {t.name} was rebuilt by another player ({bp.parts.Count} parts)");
        }

        // ------------------------------------------------------------------ trailers and anchors

        RigMsg RigOf(int i)
        {
            var t = trucks[i];
            var hitch = t.GetComponent<TrailerHitch>();
            var anchor = t.GetComponent<EarthAnchor>();
            int tower = hitch != null && hitch.TowedBy != null ? trucks.IndexOf(hitch.TowedBy) : -1;
            return new RigMsg
            {
                Truck = (byte)i,
                TowedBy = (sbyte)tower,
                OnLift = hitch != null && hitch.OnLift,
                Planted = anchor != null && anchor.Planted,
            };
        }

        void SendRig(PickupTruck t)
        {
            if (applyingRig || t == null) return;
            int i = trucks.IndexOf(t);
            if (i < 0) return;
            if (drivers.Length == trucks.Count) UpdateAuthority();
            if (Connected) net.ClientManager.Broadcast(RigOf(i));
        }

        void OnHitchChanged(TrailerHitch h) => SendRig(h.Trailer);
        void OnAnchorChanged(EarthAnchor a) => SendRig(a.GetComponent<PickupTruck>());

        void ServerRig(NetworkConnection conn, RigMsg msg, Channel channel)
        {
            if (msg.Truck >= serverDrivers.Length) return;
            serverRigs[msg.Truck] = msg;
            net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ClientRig(RigMsg msg, Channel channel)
        {
            if (msg.Truck >= trucks.Count) return;
            var t = trucks[msg.Truck];
            applyingRig = true;
            try
            {
                var hitch = t.GetComponent<TrailerHitch>();
                if (hitch != null)
                {
                    if (msg.TowedBy >= 0 && msg.TowedBy < trucks.Count) { hitch.Attach(trucks[msg.TowedBy], fromNetwork: true); hitch.OnLift = msg.OnLift; }
                    else hitch.Detach(fromNetwork: true);
                }
                t.GetComponent<EarthAnchor>()?.SetPlanted(msg.Planted, fromNetwork: true);
            }
            finally { applyingRig = false; }
            if (drivers.Length == trucks.Count) UpdateAuthority();
        }

        /// <summary>Host: a player who just joined gets every rebuilt vehicle and every rig's state.</summary>
        void SendBuildsTo(NetworkConnection conn)
        {
            foreach (var m in serverBuilds.Values) net.ServerManager.Broadcast(conn, m);
            foreach (var m in serverRigs.Values) net.ServerManager.Broadcast(conn, m);
        }
    }
}
