using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using Offroad.Crafting;
using Offroad.Salvage;
using UnityEngine;

namespace Offroad.Net
{
    /// <summary>Somebody made something at the workbench that stands out in the world: a handcart, a grip mat.</summary>
    public struct MadeMsg : IBroadcast
    {
        public int Id;
        public string What;
        public sbyte Owner;
        public float Condition;
        public Vector3 Pos;
        public Quaternion Rot;
    }

    // After it's made it is a loose part like any other. The host keeps the list for players who join later.
    public partial class CoopSession
    {
        readonly List<MadeMsg> serverMade = new List<MadeMsg>();

        void SetUpMadeSync(FishNet.Managing.Server.ServerManager server, FishNet.Managing.Client.ClientManager client)
        {
            server.RegisterBroadcast<MadeMsg>(ServerMade);
            client.RegisterBroadcast<MadeMsg>(ClientMade);
            Crafted.Made -= OnMade;
            Crafted.Made += OnMade;
        }

        /// <summary>Something from the workbench, or a vehicle part off a shelf or a machine.</summary>
        static bool Known(string what) => Crafted.Is(what) || Offroad.Building.BuildRules.Goes(Offroad.Vehicle.Parts.PartCatalog.Get(what));

        void OnMade(LoosePart lp)
        {
            if (!Connected || lp == null) return;
            net.ClientManager.Broadcast(new MadeMsg { Id = lp.id, What = lp.partId, Condition = lp.condition, Owner = (sbyte)myId, Pos = lp.transform.position, Rot = lp.transform.rotation });
            SendPart(lp);
        }

        void ServerMade(NetworkConnection conn, MadeMsg msg, Channel channel)
        {
            if (!Known(msg.What) || serverMade.Exists(m => m.Id == msg.Id)) return;
            serverMade.Add(msg);
            net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ClientMade(MadeMsg msg, Channel channel)
        {
            if (!Known(msg.What) || PartById(msg.Id) != null) return;
            var lp = Crafted.Is(msg.What) ? Crafted.Spawn(msg.What, msg.Pos, msg.Rot, msg.Id)
                : LoosePart.Spawn(msg.What, msg.Condition, PartLooks.Make(msg.What, msg.Condition), msg.Pos, msg.Rot, msg.Id);
            lp.owner = msg.Owner;
            lp.Body.isKinematic = lp.Remote;
        }
    }
}
