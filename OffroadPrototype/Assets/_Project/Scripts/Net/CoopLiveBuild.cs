using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using Offroad.Building;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Net
{
    /// <summary>Somebody wants to change a build: bolt this on, take that off, weld it up.</summary>
    public struct BuildAskMsg : IBroadcast { public byte Truck; public int Ticket; public string Op; }

    /// <summary>What the host made of it, and the piece that came off if one did.</summary>
    public struct BuildAnswerMsg : IBroadcast { public int Ticket; public bool Ok; public string Why; public string Off; }

    // Building by hand in co-op. Changes are asked for one at a time and the host makes them in the order they arrive, so
    // any number of people can work on the same machine. Everyone (the one who asked too) then gets the new blueprint the
    // same way as after any garage build (CoopBuild). Parts and material stay with whoever is holding them until the
    // answer comes, so nothing is lost or doubled when two people go for the same spot.
    public partial class CoopSession
    {
        const float BuildReach = 9f;

        void SetUpLiveBuildSync(FishNet.Managing.Server.ServerManager server, FishNet.Managing.Client.ClientManager client)
        {
            server.RegisterBroadcast<BuildAskMsg>(ServerBuildAsk);
            client.RegisterBroadcast<BuildAnswerMsg>(ClientBuildAnswer);
            LiveBuild.Send = (t, op, ticket) =>
            {
                int i = Connected && Mode == Role.Client ? trucks.IndexOf(t) : -1;
                if (i < 0) return false;
                net.ClientManager.Broadcast(new BuildAskMsg { Truck = (byte)i, Ticket = ticket, Op = JsonUtility.ToJson(op) });
                return true;
            };
            LiveBuild.Guest = () => Connected && Mode == Role.Client;
            LiveBuild.FriendsNear = at =>
            {
                int n = 0;
                if (Connected) foreach (var p in others.Values) if (p != null && p.OnFoot && Vector3.Distance(p.transform.position, at) < 4f) n++;
                return n;
            };
        }

        void ServerBuildAsk(NetworkConnection conn, BuildAskMsg msg, Channel channel)
        {
            var a = new BuildAnswerMsg { Ticket = msg.Ticket };
            BuildOp op = null;
            // (A whole build, for undo on the drawing screen, runs to a few kilobytes.)
            if (msg.Op != null && msg.Op.Length < 200000) try { op = JsonUtility.FromJson<BuildOp>(msg.Op); } catch (System.ArgumentException) { }
            if (op == null || op.part == null || msg.Truck >= trucks.Count) a.Why = "It isn't there any more";
            else if (EffectiveDriver(serverDrivers, msg.Truck) != -1) a.Why = "Somebody's driving it";
            else if (!op.board && others.TryGetValue(conn.ClientId, out var who) && who != null && who.OnFoot && Vector3.Distance(who.transform.position, trucks[msg.Truck].transform.position) > BuildReach) a.Why = "Too far away";
            else
            {
                a.Ok = LiveBuild.Apply(trucks[msg.Truck], op, out a.Why, out PartPlacement off);
                if (off != null) a.Off = JsonUtility.ToJson(off);
            }
            net.ServerManager.Broadcast(conn, a);
        }

        void ClientBuildAnswer(BuildAnswerMsg msg, Channel channel) =>
            LiveBuild.Answer(msg.Ticket, msg.Ok, msg.Why, string.IsNullOrEmpty(msg.Off) ? null : JsonUtility.FromJson<PartPlacement>(msg.Off));
    }
}
