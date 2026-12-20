using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using Offroad.Wilderness;

namespace Offroad.Net
{
    /// <summary>Brush that was laid flat or cleared, as numbers (see Wild.Laid).</summary>
    public struct BrushMsg : IBroadcast { public int[] Codes; }

    // Brush in co-op. A truck in a thicket lays several a second, so they are gathered up and sent a few times a second.
    public partial class CoopSession
    {
        const int BrushPerMsg = 200;
        readonly List<int> serverBrush = new List<int>(), brushOut = new List<int>();
        readonly HashSet<int> serverBrushSet = new HashSet<int>();
        float brushWait;

        void SetUpBrushSync(FishNet.Managing.Server.ServerManager server, FishNet.Managing.Client.ClientManager client)
        {
            server.RegisterBroadcast<BrushMsg>(ServerBrush);
            client.RegisterBroadcast<BrushMsg>(ClientBrush);
            Wild.BrushLaid -= OnBrush;
            Wild.BrushLaid += OnBrush;
        }

        void OnBrush(int code) { if (Connected) brushOut.Add(code); }

        void SendBrush(float dt)
        {
            brushWait -= dt;
            if (brushOut.Count == 0 || brushWait > 0f || !Connected) return;
            brushWait = 0.25f;
            foreach (var part in Split(brushOut)) net.ClientManager.Broadcast(new BrushMsg { Codes = part });
            brushOut.Clear();
        }

        static IEnumerable<int[]> Split(List<int> all)
        {
            for (int i = 0; i < all.Count; i += BrushPerMsg) yield return all.GetRange(i, System.Math.Min(BrushPerMsg, all.Count - i)).ToArray();
        }

        void ServerBrush(NetworkConnection conn, BrushMsg msg, Channel channel)
        {
            if (msg.Codes == null) return;
            foreach (int c in msg.Codes) if (serverBrushSet.Add(c)) serverBrush.Add(c);
            net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ClientBrush(BrushMsg msg, Channel channel) { if (Wild.Instance != null && msg.Codes != null) Wild.Instance.LayFromList(msg.Codes); }

        void SendBrushTo(NetworkConnection conn) { foreach (var part in Split(serverBrush)) net.ServerManager.Broadcast(conn, new BrushMsg { Codes = part }); }
    }
}
