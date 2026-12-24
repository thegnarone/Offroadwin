using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using Offroad.Salvage;
using UnityEngine;

namespace Offroad.Net
{
    /// <summary>A player's come-along: what it's hooked between and how far it's cranked in (On false: taken off).</summary>
    public struct ComeAlongMsg : IBroadcast
    {
        public int Player;
        public bool On;
        public byte PKind, AKind;
        public int PTarget, ATarget;
        public string PVehicle, AVehicle;
        public Vector3 PLocal, ALocal;
        public float Length;
        public sbyte Reel;
    }

    // Come-alongs in co-op: the player who hooked one cranks it and tells everyone; every PC shows the strap and
    // pulls whatever it simulates (like truck winches). The host keeps each player's for anyone who joins later.
    public partial class CoopSession
    {
        readonly Dictionary<int, ComeAlongMsg> serverComeAlongs = new Dictionary<int, ComeAlongMsg>();
        bool applyingComeAlong;

        void SetUpComeAlongSync(FishNet.Managing.Server.ServerManager server, FishNet.Managing.Client.ClientManager client)
        {
            server.RegisterBroadcast<ComeAlongMsg>(ServerComeAlong);
            client.RegisterBroadcast<ComeAlongMsg>(ClientComeAlong);
            ComeAlong.Changed -= OnComeAlongChanged; ComeAlong.Changed += OnComeAlongChanged;
            ComeAlong.Unhooked -= OnComeAlongOff; ComeAlong.Unhooked += OnComeAlongOff;
        }

        void TearDownComeAlongSync() { ComeAlong.Changed -= OnComeAlongChanged; ComeAlong.Unhooked -= OnComeAlongOff; }

        void OnComeAlongChanged(ComeAlong c, bool important)
        {
            if (!Connected || applyingComeAlong || c == null || c.Winch == null) return;
            var p = c.Pulled; var a = c.Anchor;
            net.ClientManager.Broadcast(new ComeAlongMsg
            {
                Player = c.Player, On = true,
                PKind = p.kind, PTarget = p.target, PVehicle = p.vehicle ?? "", PLocal = p.local,
                AKind = a.kind, ATarget = a.target, AVehicle = a.vehicle ?? "", ALocal = a.local,
                Length = c.Winch.Length, Reel = (sbyte)(c.Cranking ? 1 : 0),
            }, important ? Channel.Reliable : Channel.Unreliable);
        }

        void OnComeAlongOff(int player)
        {
            if (!Connected || applyingComeAlong) return;
            net.ClientManager.Broadcast(new ComeAlongMsg { Player = player, On = false, PVehicle = "", AVehicle = "" });
        }

        void ServerComeAlong(NetworkConnection conn, ComeAlongMsg msg, Channel channel)
        {
            if (msg.Player != conn.ClientId) return;   // only your own
            if (msg.On) serverComeAlongs[msg.Player] = msg; else serverComeAlongs.Remove(msg.Player);
            net.ServerManager.BroadcastExcept(conn, msg, true, channel);
        }

        void SendComeAlongsTo(NetworkConnection conn)
        {
            foreach (var m in serverComeAlongs.Values) net.ServerManager.Broadcast(conn, m);
        }

        void ForgetComeAlong(int player) => serverComeAlongs.Remove(player);

        void ClientComeAlong(ComeAlongMsg msg, Channel channel)
        {
            if (msg.Player == SalvageHands.LocalPlayer()) return;
            applyingComeAlong = true;
            try
            {
                if (!msg.On) { ComeAlong.Remove(msg.Player, false); return; }
                var p = new RopeEnd { kind = msg.PKind, target = msg.PTarget, vehicle = msg.PVehicle, local = msg.PLocal };
                var a = new RopeEnd { kind = msg.AKind, target = msg.ATarget, vehicle = msg.AVehicle, local = msg.ALocal };
                var c = ComeAlong.Of(msg.Player);
                if (c == null || !c.Pulled.Same(p) || !c.Anchor.Same(a)) c = ComeAlong.Apply(msg.Player, p, a, msg.Length, true);
                if (c != null) c.SetFromNetwork(msg.Length, msg.Reel);
            }
            finally { applyingComeAlong = false; }
        }
    }
}
