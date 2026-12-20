using System.Collections.Generic;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Transporting;
using Offroad.Salvage;
using UnityEngine;

namespace Offroad.Net
{
    /// <summary>A part came off a wreck: which wreck, which part, and the id of the loose part it became.</summary>
    public struct SalvageMsg : IBroadcast
    {
        public byte Wreck;
        public byte Point;
        public int Id;
        public sbyte Owner;
    }

    /// <summary>Where a loose part is and what's happening to it.</summary>
    public struct PartMsg : IBroadcast
    {
        public int Id;
        public sbyte Owner;
        public sbyte HeldBy;
        /// <summary>Truck number it's strapped to, -1 = none.</summary>
        public sbyte Strap;
        public bool Gone;
        /// <summary>The handcart it's riding on (a loose-part id), 0 = none. Its place there is StrapPos and StrapRot.</summary>
        public int Cart;
        public Vector3 Pos;
        public Quaternion Rot;
        /// <summary>Its place on the truck while strapped (the truck's own space).</summary>
        public Vector3 StrapPos;
        public Quaternion StrapRot;
    }

    /// <summary>Buried scrap broke free on someone's PC: its loose-part id and who has it now.</summary>
    public struct FreedMsg : IBroadcast { public int Id; public sbyte Owner; }

    /// <summary>The grinder made a bundle: which material, how heavy, where, and its loose-part id.</summary>
    public struct BundleMsg : IBroadcast
    {
        public int Id;
        public byte Mat;
        public float Kg;
        public sbyte Owner;
        public Vector3 Pos;
        public Quaternion Rot;
    }

    // Salvage in co-op.
    //
    // Every PC builds the same wrecks with the same wear, so a part coming off is just "wreck w, part p,
    // it's loose part id n now". A loose part is moved by one PC at a time (its owner: whoever unbolted it
    // or last picked it up), which reports where it is ten times a second; everyone else shows it there.
    // Strapped to a truck, it rides that truck exactly on every PC. A part delivered at the garage goes
    // into its owner's parts bin and disappears for everyone. The host remembers all of it for late joiners.
    public partial class CoopSession
    {
        readonly List<SalvageMsg> serverSalvage = new List<SalvageMsg>();
        readonly List<BundleMsg> serverBundles = new List<BundleMsg>();
        readonly List<FreedMsg> serverFreed = new List<FreedMsg>();
        readonly Dictionary<int, PartMsg> serverParts = new Dictionary<int, PartMsg>();
        readonly Dictionary<int, PartMsg> lastSent = new Dictionary<int, PartMsg>();
        bool applyingPart;
        public int PartsSent, PartsGot, PartsRelayed;
        int partTick;

        void SetUpSalvageSync(FishNet.Managing.Server.ServerManager server, FishNet.Managing.Client.ClientManager client)
        {
            server.RegisterBroadcast<SalvageMsg>(ServerSalvage);
            server.RegisterBroadcast<PartMsg>(ServerPart);
            client.RegisterBroadcast<SalvageMsg>(ClientSalvage);
            client.RegisterBroadcast<PartMsg>(ClientPart);
            server.RegisterBroadcast<BundleMsg>(ServerBundle);
            client.RegisterBroadcast<BundleMsg>(ClientBundle);
            Grinder.BundleSpawned -= OnBundle;
            Grinder.BundleSpawned += OnBundle;
            server.RegisterBroadcast<FreedMsg>(ServerFreed);
            client.RegisterBroadcast<FreedMsg>(ClientFreed);
            BuriedScrap.Freed -= OnFreed;
            BuriedScrap.Freed += OnFreed;
            SetUpWildSync(server, client);
            SetUpBrushSync(server, client);
            SetUpMadeSync(server, client);
            SetUpFuelSync(server, client);
            SetUpLiveBuildSync(server, client);
            SalvageHands.LocalPlayer = () => myId >= 0 ? myId : 0;
            Wreck.PartRemoved -= OnWreckPart;
            Wreck.PartRemoved += OnWreckPart;
            LoosePart.Changed -= OnPartChanged;
            LoosePart.Changed += OnPartChanged;
        }

        void TearDownSalvageSync()
        {
            Wreck.PartRemoved -= OnWreckPart;
            Wilderness.Wild.Happened -= OnWild;
            Wilderness.Wild.BrushLaid -= OnBrush;
            Crafting.Crafted.Made -= OnMade;
            BuriedScrap.Freed -= OnFreed;
            Grinder.BundleSpawned -= OnBundle;
            LoosePart.Changed -= OnPartChanged;
            SalvageHands.LocalPlayer = () => 0;
        }

        static LoosePart PartById(int id) => LoosePart.All.Find(p => p.id == id);

        // ------------------------------------------------------------------ parts off wrecks

        void OnWreckPart(Wreck w, int point)
        {
            if (!Connected) return;
            var lp = LoosePart.All.FindLast(p => p != null && p.partId == w.points[point].partId);
            net.ClientManager.Broadcast(new SalvageMsg { Wreck = (byte)w.index, Point = (byte)point, Id = lp != null ? lp.id : 0, Owner = (sbyte)myId });
            if (lp != null) SendPart(lp);
        }

        void ServerSalvage(NetworkConnection conn, SalvageMsg msg, Channel channel)
        {
            if (serverSalvage.Exists(m => m.Wreck == msg.Wreck && m.Point == msg.Point)) return;   // two players finished together: first wins
            serverSalvage.Add(msg);
            net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ClientSalvage(SalvageMsg msg, Channel channel)
        {
            var w = Wreck.All.Find(x => x.index == msg.Wreck);
            if (w == null || msg.Point >= w.points.Count) return;
            w.RemoveFromNetwork(msg.Point, msg.Id, msg.Owner);
        }

        // ------------------------------------------------------------------ buried scrap

        void OnFreed(LoosePart lp)
        {
            if (!Connected || lp == null) return;
            net.ClientManager.Broadcast(new FreedMsg { Id = lp.id, Owner = (sbyte)myId });
            SendPart(lp);
        }

        void ServerFreed(NetworkConnection conn, FreedMsg msg, Channel channel)
        {
            if (serverFreed.Exists(m => m.Id == msg.Id)) return;   // two pulled it at once: first wins
            serverFreed.Add(msg);
            net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ClientFreed(FreedMsg msg, Channel channel)
        {
            var lp = PartById(msg.Id);
            var b = lp != null ? lp.GetComponent<BuriedScrap>() : null;
            if (b != null) b.Free(msg.Owner, fromNetwork: true);
        }

        // ------------------------------------------------------------------ grinder bundles

        void OnBundle(LoosePart lp)
        {
            if (!Connected || lp == null) return;
            var mat = Offroad.Garage.Scrap.BundleMat(lp.partId);
            if (!mat.HasValue) return;
            net.ClientManager.Broadcast(new BundleMsg { Id = lp.id, Mat = (byte)mat.Value, Kg = lp.amount, Owner = (sbyte)myId, Pos = lp.transform.position, Rot = lp.transform.rotation });
            SendPart(lp);
        }

        void ServerBundle(NetworkConnection conn, BundleMsg msg, Channel channel)
        {
            serverBundles.Add(msg);
            net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ClientBundle(BundleMsg msg, Channel channel)
        {
            if (PartById(msg.Id) != null) return;
            var lp = Bundles.Spawn((Offroad.Garage.MatKind)msg.Mat, msg.Kg, msg.Pos, msg.Rot, msg.Id);
            lp.owner = msg.Owner;
            lp.Body.isKinematic = lp.Remote;
        }

        // ------------------------------------------------------------------ loose parts

        PartMsg PartState(LoosePart lp, bool gone = false) => new PartMsg
        {
            Id = lp.id,
            Owner = (sbyte)lp.owner,
            HeldBy = (sbyte)lp.HeldBy,
            Strap = (sbyte)(lp.StrappedTo != null ? trucks.IndexOf(lp.StrappedTo) : -1),
            Gone = gone || lp.Delivered,
            Cart = lp.Cart != null ? lp.Cart.Part.id : 0,
            Pos = lp.transform.position,
            Rot = lp.transform.rotation,
            StrapPos = lp.strapPos,
            StrapRot = lp.strapRot,
        };

        void SendPart(LoosePart lp, bool reliable = true)
        {
            if (!Connected || applyingPart || lp == null) return;
            var m = PartState(lp);
            lastSent[lp.id] = m;
            PartsSent++;
            net.ClientManager.Broadcast(m, reliable ? Channel.Reliable : Channel.Unreliable);
        }

        void OnPartChanged(LoosePart lp) => SendPart(lp);

        /// <summary>Ten times a second: where our parts are, if they moved (and now and then anyway).</summary>
        void SendPartPoses()
        {
            if (++partTick % 5 != 0) return;
            bool slow = partTick % 100 == 0;
            foreach (var lp in LoosePart.All)
            {
                if (lp == null || lp.Remote || lp.Delivered || lp.Stuck || lp.Untouched || lp.StrappedTo != null || lp.Cart != null) continue;
                bool moved = !lastSent.TryGetValue(lp.id, out var last) || (last.Pos - lp.transform.position).sqrMagnitude > 0.0004f
                             || Quaternion.Angle(last.Rot, lp.transform.rotation) > 1f;
                if (moved || (slow && !lp.Body.IsSleeping())) SendPart(lp, reliable: false);
            }
        }

        void ServerPart(NetworkConnection conn, PartMsg msg, Channel channel)
        {
            PartsRelayed++;
            serverParts[msg.Id] = msg;
            net.ServerManager.BroadcastExcept(conn, msg, true);
        }

        void ClientPart(PartMsg msg, Channel channel)
        {
            PartsGot++;
            var lp = PartById(msg.Id);
            if (lp == null) return;
            applyingPart = true;
            try
            {
                if (msg.Gone) { lp.Vanish(); return; }
                // Someone else took it over (picked it up): theirs now, unless we're holding it.
                lp.owner = msg.Owner;   // the latest report wins
                if (msg.HeldBy >= 0) lp.PickUp(msg.HeldBy, fromNetwork: true); else if (lp.HeldBy >= 0 && lp.HeldBy != myId) lp.Drop(fromNetwork: true);
                var cart = msg.Cart != 0 ? PartById(msg.Cart) : null;
                if (cart != null && cart.TryGetComponent(out Offroad.Crafting.Handcart hc)) { lp.Board(hc, msg.StrapPos, msg.StrapRot, fromNetwork: true); return; }
                lp.Unboard(fromNetwork: true);
                if (msg.Strap >= 0 && msg.Strap < trucks.Count)
                {
                    lp.strapPos = msg.StrapPos; lp.strapRot = msg.StrapRot;
                    lp.Strap(trucks[msg.Strap], fromNetwork: true);
                }
                else lp.Unstrap(fromNetwork: true);
                lp.SetNetPose(msg.Pos, msg.Rot);
                if (SalvageHands.Instance != null && SalvageHands.Instance.Carrying == lp && lp.owner != myId) SalvageHands.Instance.PutDown();
            }
            finally { applyingPart = false; }
        }

        /// <summary>Host: a player who just joined gets every stripped part and where every loose part is.</summary>
        void SendSalvageTo(NetworkConnection conn)
        {
            foreach (var m in serverSalvage) net.ServerManager.Broadcast(conn, m);
            foreach (var m in serverBundles) net.ServerManager.Broadcast(conn, m);
            foreach (var m in serverFreed) net.ServerManager.Broadcast(conn, m);
            foreach (var m in serverWild) net.ServerManager.Broadcast(conn, m);
            SendBrushTo(conn);
            foreach (var m in serverMade) net.ServerManager.Broadcast(conn, m);
            SendFuelTo(conn);
            foreach (var m in serverParts.Values) net.ServerManager.Broadcast(conn, m);
        }
    }
}
