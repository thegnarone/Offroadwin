using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.Net
{
    /// <summary>A truck's winch rope, from the PC that drives (or, parked, the host that simulates) the truck.</summary>
    public struct WinchMsg : IBroadcast
    {
        public byte Truck;
        /// <summary>0 not hooked, 1 hooked to a truck, 2 hooked to an anchor, 3 hooked to a piece of salvage, 4 hooked to a tree, stump or boulder.</summary>
        public byte Kind;
        /// <summary>Truck number, anchor number (numbered the same on every PC) or loose-part id.</summary>
        public int Target;
        /// <summary>Where on the target the rope ties on, in the target's own space.</summary>
        public Vector3 Local;
        public float Length;
        public sbyte Reel;
    }

    // Winch ropes and truck-to-truck bumps in co-op.
    //
    // Ropes: every PC runs every winch and pushes only the trucks it simulates, so both ends of a rope
    // are pulled by the PCs that own them. The owner of the winch's truck decides the hook and the
    // length and tells everyone; the host keeps the latest rope of each truck for players who join later.
    //
    // Bumps: a truck shown from another PC is moved by that PC, so to the physics here it is as heavy as
    // a wall. Real collisions between our trucks and shown ones are switched off and replaced by a soft
    // push that each PC applies to its own truck: both sides give, like two trucks nudging each other.
    public partial class CoopSession
    {
        readonly Dictionary<int, WinchMsg> serverWinches = new Dictionary<int, WinchMsg>();
        bool applyingWinch;

        void SetUpWinchSync(FishNet.Managing.Server.ServerManager server, FishNet.Managing.Client.ClientManager client)
        {
            server.RegisterBroadcast<WinchMsg>(ServerWinch);
            client.RegisterBroadcast<WinchMsg>(ClientWinch);
            Winch.Changed -= OnWinchChanged;
            Winch.Changed += OnWinchChanged;
        }

        void TearDownWinchSync() => Winch.Changed -= OnWinchChanged;

        int TruckIndexOf(Winch w)
        {
            for (int i = 0; i < trucks.Count; i++) if (trucks[i] != null && trucks[i].gameObject == w.gameObject) return i;
            return -1;
        }

        WinchMsg WinchStateOf(int i, Winch w)
        {
            var m = new WinchMsg { Truck = (byte)i, Length = w.Length, Reel = (sbyte)w.Reel, Local = w.TargetLocalPoint };
            if (w.TargetWinch != null) { m.Kind = 1; m.Target = TruckIndexOf(w.TargetWinch); }
            else if (w.TargetAnchor != null && w.TargetAnchor.wildNumber >= 0) { m.Kind = 4; m.Target = w.TargetAnchor.wildNumber; }
            else if (w.TargetAnchor != null && w.TargetAnchor.loose)
            {
                var lp = w.TargetAnchor.GetComponentInParent<Salvage.LoosePart>();
                m.Kind = 3;
                m.Target = lp != null ? lp.id : -1;
            }
            else if (w.TargetAnchor != null)
            {
                m.Kind = 2;
                m.Target = -1;
                int fixedOnes = 0;   // loose ones come and go, so they don't count
                foreach (var a in WinchAnchor.All) { if (a.loose) continue; if (a == w.TargetAnchor) m.Target = fixedOnes; fixedOnes++; }
            }
            if (m.Kind != 0 && m.Target < 0) m.Kind = 0;
            return m;
        }

        void OnWinchChanged(Winch w, bool important)
        {
            if (!Connected || applyingWinch) return;
            int i = TruckIndexOf(w);
            if (i < 0 || !HasAuthority(i)) return;
            net.ClientManager.Broadcast(WinchStateOf(i, w), important ? Channel.Reliable : Channel.Unreliable);
        }

        void ServerWinch(NetworkConnection conn, WinchMsg msg, Channel channel)
        {
            if (msg.Truck >= serverDrivers.Length) return;
            int d = EffectiveDriver(serverDrivers, msg.Truck);
            bool allowed = d == conn.ClientId || (d == -1 && IsHostsOwnClient(conn));
            if (!allowed) return;
            serverWinches[msg.Truck] = msg;
            net.ServerManager.BroadcastExcept(conn, msg, true, channel);
        }

        /// <summary>Host: a player who just joined gets every rope that is out.</summary>
        void SendWinchesTo(NetworkConnection conn)
        {
            foreach (var m in serverWinches.Values)
                if (m.Kind != 0) net.ServerManager.Broadcast(conn, m);
        }

        void ClientWinch(WinchMsg msg, Channel channel)
        {
            if (msg.Truck >= trucks.Count || HasAuthority(msg.Truck)) return;
            var w = trucks[msg.Truck].GetComponent<Winch>();
            if (w == null) return;
            applyingWinch = true;
            try
            {
                Winch targetWinch = msg.Kind == 1 && msg.Target >= 0 && msg.Target < trucks.Count ? trucks[msg.Target].GetComponent<Winch>() : null;
                WinchAnchor anchor = null;
                if (msg.Kind == 2) { int k = 0; foreach (var a in WinchAnchor.All) { if (a.loose) continue; if (k++ == msg.Target) { anchor = a; break; } } }
                if (msg.Kind == 4 && Wilderness.Wild.Instance != null) anchor = Wilderness.Wild.Instance.AnchorFor(Wilderness.Wild.Instance.Get(msg.Target));
                if (msg.Kind == 3) { var lp = PartById(msg.Target); anchor = lp != null ? lp.GetComponentInChildren<WinchAnchor>() : null; }
                if (targetWinch == null && anchor == null) { if (w.Hooked) w.Release(); }
                else if (!w.Hooked || w.TargetWinch != targetWinch || w.TargetAnchor != anchor || w.TargetLocalPoint != msg.Local)
                    w.HookTo(targetWinch, anchor, msg.Local, msg.Length);
                w.SetFromNetwork(msg.Length, msg.Reel);
            }
            finally { applyingWinch = false; }
        }

        // ------------------------------------------------------------------ soft bumps

        [Tooltip("Newtons per metre two trucks overlap.")]
        public float bumpStiffness = 350000f;
        [Tooltip("Newtons per metre a second they close on each other.")]
        public float bumpDamping = 25000f;
        [Tooltip("Hardest a bump can push, newtons.")]
        public float bumpMaxForce = 300000f;

        Collider[][] truckColliders = System.Array.Empty<Collider[]>();
        bool[] ignoringPair = System.Array.Empty<bool>();
        Vector3[] lastTruckPos = System.Array.Empty<Vector3>();

        void SoftBumps()
        {
            int n = trucks.Count;
            if (truckColliders.Length != n)
            {
                truckColliders = new Collider[n][];
                for (int i = 0; i < n; i++)
                {
                    var list = new List<Collider>();
                    foreach (var c in trucks[i].GetComponentsInChildren<Collider>())
                        if (!c.isTrigger && c is BoxCollider) list.Add(c);
                    truckColliders[i] = list.ToArray();
                }
                ignoringPair = new bool[n * n];
                lastTruckPos = new Vector3[n];
                for (int i = 0; i < n; i++) lastTruckPos[i] = trucks[i].Body.position;
            }
            float dt = Time.fixedDeltaTime;
            var vel = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = trucks[i].Body.position;
                vel[i] = (p - lastTruckPos[i]) / dt;
                lastTruckPos[i] = p;
            }

            for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                bool iLocal = !trucks[i].Remote, jLocal = !trucks[j].Remote;
                // Two trucks this PC simulates collide for real; two shown ones are another PC's business.
                bool soft = iLocal != jLocal;
                SetIgnore(i, j, soft);
                if (!soft) continue;
                int me = iLocal ? i : j, other = iLocal ? j : i;
                PushApart(me, other, vel[me], vel[other]);
            }
        }

        /// <summary>Offline: every truck collides for real again.</summary>
        void ClearBumps()
        {
            if (truckColliders.Length == 0) return;
            int n = truckColliders.Length;
            if (n == trucks.Count)
                for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++) SetIgnore(i, j, false);
            truckColliders = System.Array.Empty<Collider[]>();
            serverWinches.Clear();
        }

        void SetIgnore(int i, int j, bool ignore)
        {
            int k = i * trucks.Count + j;
            if (ignoringPair[k] == ignore) return;
            ignoringPair[k] = ignore;
            foreach (var a in truckColliders[i])
            foreach (var b in truckColliders[j])
                Physics.IgnoreCollision(a, b, ignore);
        }

        void PushApart(int me, int other, Vector3 vMe, Vector3 vOther)
        {
            var body = trucks[me].Body;
            // Quick reject: further apart than two truck lengths.
            if ((trucks[me].Body.position - trucks[other].Body.position).sqrMagnitude > 12f * 12f) return;
            foreach (var a in truckColliders[me])
            foreach (var b in truckColliders[other])
            {
                if (!Physics.ComputePenetration(a, a.transform.position, a.transform.rotation,
                                                b, b.transform.position, b.transform.rotation,
                                                out Vector3 normal, out float depth)) continue;
                // normal points the way to move "a" out of "b".
                float closing = Vector3.Dot(vOther - vMe, normal);   // > 0: they are coming together
                float f = Mathf.Clamp(bumpStiffness * depth + bumpDamping * Mathf.Max(0f, closing), 0f, bumpMaxForce);
                Vector3 at = a.ClosestPoint(b.bounds.center);
                body.AddForceAtPosition(normal * f, at);
            }
        }
    }
}
