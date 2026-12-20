using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using Offroad.Salvage;
using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.Net
{
    /// <summary>What's in a vehicle's tanks (FuelSystem.State), or in a jerry can.</summary>
    public struct FuelMsg : IBroadcast
    {
        /// <summary>Truck number, or -1 for a can.</summary>
        public sbyte Truck;
        public int Can;
        public float[] State;
    }

    /// <summary>Somebody poured fuel into (or drew it out of) a vehicle that another PC looks after.</summary>
    public struct FuelAddMsg : IBroadcast { public byte Truck; public float Litres; }

    // The PC that simulates a vehicle counts its fuel and says what's in it every second while it changes. The host keeps
    // the latest for players who join later.
    public partial class CoopSession
    {
        readonly Dictionary<int, FuelMsg> serverFuel = new Dictionary<int, FuelMsg>(), serverCans = new Dictionary<int, FuelMsg>();
        readonly Dictionary<int, float> fuelSent = new Dictionary<int, float>();
        float fuelTimer;

        void SetUpFuelSync(FishNet.Managing.Server.ServerManager server, FishNet.Managing.Client.ClientManager client)
        {
            server.RegisterBroadcast<FuelMsg>(ServerFuel);
            server.RegisterBroadcast<FuelAddMsg>(ServerFuelAdd);
            client.RegisterBroadcast<FuelMsg>(ClientFuel);
            client.RegisterBroadcast<FuelAddMsg>(ClientFuelAdd);
            FuelSystem.SendState = SendFuel;
            FuelSystem.SendCan = lp => { if (Connected) net.ClientManager.Broadcast(new FuelMsg { Truck = -1, Can = lp.id, State = new[] { lp.amount } }); };
            FuelSystem.SendChange = (t, litres) =>
            {
                int i = Connected ? trucks.IndexOf(t) : -1;
                if (i >= 0) net.ClientManager.Broadcast(new FuelAddMsg { Truck = (byte)i, Litres = litres });
            };
        }

        void SendFuel(PickupTruck t)
        {
            int i = Connected ? trucks.IndexOf(t) : -1;
            if (i < 0 || !t.TryGetComponent(out FuelSystem f)) return;
            fuelSent[i] = f.Litres;
            net.ClientManager.Broadcast(new FuelMsg { Truck = (sbyte)i, State = f.State });
        }

        void StepFuel()
        {
            if (!FuelSystem.Needed || (fuelTimer -= Time.unscaledDeltaTime) > 0f) return;
            fuelTimer = 1f;
            for (int i = 0; i < trucks.Count; i++)
            {
                if (!HasAuthority(i) || trucks[i] == null || !trucks[i].TryGetComponent(out FuelSystem f)) continue;
                if (fuelSent.TryGetValue(i, out float last) && Mathf.Abs(last - f.Litres) < 0.02f) continue;
                SendFuel(trucks[i]);
            }
        }

        void ServerFuel(NetworkConnection conn, FuelMsg msg, Channel channel)
        {
            if (msg.State == null || msg.State.Length > 120) return;
            if (msg.Truck < 0) serverCans[msg.Can] = msg; else if (msg.Truck < serverDrivers.Length) serverFuel[msg.Truck] = msg; else return;
            net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ServerFuelAdd(NetworkConnection conn, FuelAddMsg msg, Channel channel)
        {
            if (msg.Truck < serverDrivers.Length && Mathf.Abs(msg.Litres) < 10f) net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ClientFuel(FuelMsg msg, Channel channel)
        {
            if (msg.State == null) return;
            if (msg.Truck < 0) { var lp = PartById(msg.Can); if (lp != null && msg.State.Length > 0) { lp.amount = msg.State[0]; Crafting.Crafted.WeighCan(lp); } return; }
            if (msg.Truck < trucks.Count) { var f = FuelSystem.On(trucks[msg.Truck]); if (f != null) f.State = msg.State; }
        }

        void ClientFuelAdd(FuelAddMsg msg, Channel channel)
        {
            if (msg.Truck < trucks.Count && HasAuthority(msg.Truck)) FuelSystem.Change(trucks[msg.Truck], msg.Litres);
        }

        void SendFuelTo(NetworkConnection conn)
        {
            foreach (var m in serverFuel.Values) net.ServerManager.Broadcast(conn, m);
            foreach (var m in serverCans.Values) net.ServerManager.Broadcast(conn, m);
        }
    }
}
