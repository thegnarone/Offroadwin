using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using Offroad.Wilderness;
using UnityEngine;

namespace Offroad.Net
{
    /// <summary>Something happened to a tree, a log or a boulder: felled, pulled out, cut up, snapped.</summary>
    public struct WildMsg : IBroadcast
    {
        public int Number;
        public byte What;
        public sbyte Owner;
        public Vector3 V, W, Pos;
        public Quaternion Rot;
    }

    // The wild in co-op.
    //
    // Every PC plants the same trees and rocks with the same numbers, so "tree 812 was felled that way" is
    // all that needs sending. The loose things it makes get the same ids everywhere and after that they are
    // ordinary loose parts: the PC that did it moves them and reports where they are. The host keeps the list,
    // in order, for players who join later.
    public partial class CoopSession
    {
        readonly List<WildMsg> serverWild = new List<WildMsg>();

        void SetUpWildSync(FishNet.Managing.Server.ServerManager server, FishNet.Managing.Client.ClientManager client)
        {
            server.RegisterBroadcast<WildMsg>(ServerWild);
            client.RegisterBroadcast<WildMsg>(ClientWild);
            Wild.Happened -= OnWild;
            Wild.Happened += OnWild;
        }

        void OnWild(WildEvent e)
        {
            if (!Connected) return;
            net.ClientManager.Broadcast(new WildMsg { Number = e.Number, What = e.What, Owner = (sbyte)myId, V = e.V, W = e.W, Pos = e.Pos, Rot = e.Rot });
        }

        void ServerWild(NetworkConnection conn, WildMsg msg, Channel channel)
        {
            // Two players finished together: first wins. (A felled tree's stump can still come out later, so it's per action.)
            if (serverWild.Exists(m => m.Number == msg.Number && m.What == msg.What)) return;
            serverWild.Add(msg);
            net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ClientWild(WildMsg msg, Channel channel)
        {
            if (Wild.Instance == null) return;
            Wild.Instance.Apply(new WildEvent { Number = msg.Number, What = msg.What, Owner = msg.Owner, V = msg.V, W = msg.W, Pos = msg.Pos, Rot = msg.Rot });
        }
    }
}
