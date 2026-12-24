using System;
using System.Collections.Generic;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Wilderness;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// One end of a come-along strap, said the same way on every PC: what it's hooked to and where.
    /// kind: 1 a vehicle (by name), 2 a fixed anchor (post; numbered the same everywhere), 3 a loose part (its id),
    /// 4 a tree, stump or boulder (its number in Wild). local: a point in a vehicle's own space (others use their tie).
    /// </summary>
    public struct RopeEnd
    {
        public byte kind;
        public int target;
        public string vehicle;
        public Vector3 local;
        /// <summary>Doesn't move: a post, a tree, a stump, a boulder.</summary>
        public bool Solid => kind == 2 || kind == 4;
        public bool Same(RopeEnd o) => kind == o.kind && (kind == 1 ? vehicle == o.vehicle : target == o.target);
    }

    /// <summary>
    /// The come-along: a hand-cranked strap winch you carry. Hook one end on what you want to move and the other on
    /// something solid (a stump, a tree, a post, a truck), then crank. It pulls slowly but hard enough to drag a
    /// half-buried piece out of the ground or a light build out of a ditch, with no truck needed.
    ///
    /// It is a small <see cref="Winch"/> riding on the thing being pulled, so the rope physics, buried scrap and
    /// salvage all treat it like any winch. One each: the player who hooked it cranks it (their PC sets the strap's
    /// length), and every PC shows it and pulls whatever it simulates.
    /// </summary>
    public class ComeAlong : MonoBehaviour
    {
        public const float Strap = 12f, MaxPull = 22000f, CrankSpeed = 0.2f;

        static readonly Dictionary<int, ComeAlong> byPlayer = new Dictionary<int, ComeAlong>();
        public static ComeAlong Of(int player) => byPlayer.TryGetValue(player, out var c) && c != null ? c : null;
        public static ComeAlong Mine => Of(SalvageHands.LocalPlayer());
        /// <summary>This PC's come-along changed (true: hooked or unhooked; false: just cranked). Co-op passes it on.</summary>
        public static event Action<ComeAlong, bool> Changed;
        /// <summary>This PC's player unhooked theirs.</summary>
        public static event Action<int> Unhooked;

        public int Player { get; private set; }
        public RopeEnd Pulled { get; private set; }
        public RopeEnd Anchor { get; private set; }
        public Winch Winch { get; private set; }
        public bool IsMine => Player == SalvageHands.LocalPlayer();
        public bool Cranking { get; private set; }
        float clickedAt, sentLength, sendTimer;

        // ------------------------------------------------------------------ ends

        /// <summary>What the strap would hook onto here, if anything.</summary>
        public static bool Describe(Collider c, Vector3 point, out RopeEnd end, out string name)
        {
            end = default; name = null;
            if (c == null) return false;
            var wild = Wild.Instance != null ? Wild.Instance.Of(c) : null;
            if (wild != null && !wild.gone && wild.kind != WildKind.Brush) { end = new RopeEnd { kind = 4, target = wild.number }; name = wild.Name; return true; }
            var lp = c.GetComponentInParent<LoosePart>();
            if (lp != null && !lp.Delivered) { end = new RopeEnd { kind = 3, target = lp.id }; name = lp.Spec?.name ?? "Scrap"; return true; }
            var truck = c.GetComponentInParent<PickupTruck>();
            if (truck != null) { end = new RopeEnd { kind = 1, vehicle = truck.name, local = truck.transform.InverseTransformPoint(point) }; name = string.IsNullOrEmpty(truck.displayName) ? truck.name : truck.displayName; return true; }
            var an = c.GetComponentInParent<WinchAnchor>();
            if (an == null && c.transform.parent != null) an = c.transform.parent.GetComponentInChildren<WinchAnchor>();
            if (an != null && !an.loose && an.wildNumber < 0)
            {
                int k = FixedIndex(an);
                if (k >= 0) { end = new RopeEnd { kind = 2, target = k }; name = an.name.Replace("Anchor: ", ""); name = char.ToUpperInvariant(name[0]) + name.Substring(1); return true; }
            }
            return false;
        }

        static int FixedIndex(WinchAnchor an)
        {
            int k = 0;
            foreach (var a in WinchAnchor.All) { if (a.loose || a.wildNumber >= 0) continue; if (a == an) return k; k++; }
            return -1;
        }

        static PickupTruck Truck(string name)
        {
            foreach (var w in Winch.All) if (w != null && !w.hand && w.name == name && w.TryGetComponent(out PickupTruck t)) return t;
            return null;
        }

        /// <summary>The thing at this end: its transform, and the winch or anchor the strap ties to there.</summary>
        public static Transform Resolve(RopeEnd e, out Winch winch, out WinchAnchor anchor)
        {
            winch = null; anchor = null;
            switch (e.kind)
            {
                case 1:
                    var t = Truck(e.vehicle);
                    if (t == null) return null;
                    winch = t.GetComponent<Winch>();
                    return winch != null ? t.transform : null;
                case 2:
                    int k = 0;
                    foreach (var a in WinchAnchor.All) { if (a.loose || a.wildNumber >= 0) continue; if (k++ == e.target) { anchor = a; return a.transform; } }
                    return null;
                case 3:
                    var lp = LoosePart.All.Find(p => p != null && p.id == e.target && !p.Delivered);
                    if (lp == null) return null;
                    anchor = TieOf(lp);
                    return lp.transform;
                case 4:
                    if (Wild.Instance == null) return null;
                    anchor = Wild.Instance.AnchorFor(Wild.Instance.Get(e.target));
                    return anchor != null ? anchor.transform : null;
            }
            return null;
        }

        static WinchAnchor TieOf(LoosePart lp)
        {
            foreach (var a in lp.GetComponentsInChildren<WinchAnchor>()) if (a.transform.parent == lp.transform) return a;
            ScrapPiles.AddTie(lp, PartLooks.Bounds(lp.gameObject), always: true);
            foreach (var a in lp.GetComponentsInChildren<WinchAnchor>()) if (a.transform.parent == lp.transform) return a;
            return null;
        }

        /// <summary>Where this end is in the world right now.</summary>
        public static Vector3? WorldPoint(RopeEnd e)
        {
            var tr = Resolve(e, out var w, out var a);
            if (tr == null) return null;
            if (w != null) return tr.TransformPoint(e.local);
            return a != null ? a.TiePointWorld : tr.position;
        }

        static float MassOf(RopeEnd e)
        {
            var tr = Resolve(e, out _, out _);
            var rb = tr != null ? tr.GetComponentInParent<Rigidbody>() : null;
            return rb != null ? rb.mass : float.MaxValue;
        }

        // ------------------------------------------------------------------ hooking

        /// <summary>Hook between these two ends: whichever can move is pulled towards the other. Null (and why) if it can't be.</summary>
        public static ComeAlong Make(int player, RopeEnd x, RopeEnd y, out string why)
        {
            why = null;
            if (x.Same(y)) { why = "Both ends on the same thing won't do much"; return null; }
            if (x.Solid && y.Solid) { why = "Hook one end on what you want to move"; return null; }
            RopeEnd pulled, anchor;
            if (x.Solid) { pulled = y; anchor = x; }
            else if (y.Solid) { pulled = x; anchor = y; }
            else if (x.kind == 3 && y.kind == 1) { pulled = x; anchor = y; }
            else if (y.kind == 3 && x.kind == 1) { pulled = y; anchor = x; }
            else if (MassOf(x) <= MassOf(y)) { pulled = x; anchor = y; }
            else { pulled = y; anchor = x; }
            var c = Apply(player, pulled, anchor, -1f, false);
            if (c == null) why = "It won't hook on there";
            return c;
        }

        /// <summary>Put the strap on (co-op uses this for other players' come-alongs). length below 0: just taut.</summary>
        public static ComeAlong Apply(int player, RopeEnd pulled, RopeEnd anchor, float length, bool fromNetwork)
        {
            Remove(player, false);
            var pt = Resolve(pulled, out var pw, out var pa);
            var at = Resolve(anchor, out var aw, out var aa);
            if (pt == null || at == null || (aw == null && aa == null)) return null;
            Vector3 local = pw != null ? pulled.local : pa != null ? pa.tiePoint : Vector3.zero;
            if (pt.TryGetComponent(out LoosePart plp)) plp.SetTied();   // so the one who cranks takes it over and moves it
            var go = new GameObject("Come-along");
            go.transform.SetParent(pt, false);
            go.transform.localPosition = local;
            var w = go.AddComponent<Winch>();
            w.hand = true;
            w.hookPoint = Vector3.zero; w.rearTiePoint = Vector3.zero;
            w.maxLength = Strap; w.minLength = 0.5f;
            w.maxPull = MaxPull; w.reelSpeed = CrankSpeed; w.slackSpeed = 1.5f;
            w.stiffness = 90000f; w.damping = 8000f;
            var c = go.AddComponent<ComeAlong>();
            c.Player = player; c.Pulled = pulled; c.Anchor = anchor; c.Winch = w;
            w.IsOwner = () => c != null && c.IsMine;
            byPlayer[player] = c;
            Vector3 b = aw != null ? at.TransformPoint(anchor.local) : aa.TiePointWorld;
            float len = length > 0f ? length : Vector3.Distance(go.transform.position, b) + 0.15f;
            if (aw != null) w.HookTo(aw, null, anchor.local, len); else w.HookTo(null, aa, aa.tiePoint, len);
            c.sentLength = w.Length;
            Offroad.Audio.Sfx.At("clink", go.transform.position, 0.6f, 0.8f);
            if (!fromNetwork) Changed?.Invoke(c, true);
            return c;
        }

        /// <summary>Take this player's come-along off.</summary>
        public static void Remove(int player, bool tell)
        {
            if (!byPlayer.TryGetValue(player, out var c)) return;
            byPlayer.Remove(player);
            if (c != null) { if (c.Winch != null) c.Winch.Release(); Destroy(c.gameObject); }
            if (tell) Unhooked?.Invoke(player);
        }

        // ------------------------------------------------------------------ cranking

        /// <summary>Held: the ratchet takes in strap (only on the hooker's PC).</summary>
        public void Crank(bool on)
        {
            if (!IsMine || Winch == null) return;
            Cranking = on;
            Winch.SetFromNetwork(Winch.Length, on ? 1 : 0);
        }

        /// <summary>Another PC's strap length.</summary>
        public void SetFromNetwork(float length, int reel)
        {
            if (Winch != null) Winch.SetFromNetwork(length, reel);
            Cranking = reel > 0;
        }

        /// <summary>How far `p` is from the strap (where you'd stand to work the ratchet).</summary>
        public float DistanceTo(Vector3 p)
        {
            if (Winch == null) return float.MaxValue;
            Vector3 a = Winch.HookWorld, b = Winch.TargetWorld, ab = b - a;
            float s = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            return Vector3.Distance(p, a + ab * s);
        }

        /// <summary>Stuck in the ground at the pulled end, if it is.</summary>
        public BuriedScrap Buried => GetComponentInParent<BuriedScrap>();

        void Update()
        {
            if (Winch == null || !Winch.Hooked)
            {
                if (byPlayer.TryGetValue(Player, out var c) && c == this) { byPlayer.Remove(Player); if (IsMine) { Notice.Show("The come-along came off"); Unhooked?.Invoke(Player); } }
                Destroy(gameObject);
                return;
            }
            // A click of the ratchet each few centimetres it takes in, on every PC.
            if (Winch.Length < clickedAt - 0.05f || clickedAt <= 0f || Winch.Length > clickedAt + 0.5f)
            {
                if (clickedAt > 0f && Winch.Length < clickedAt) Offroad.Audio.Sfx.At("ratchet", Winch.HookWorld, 0.55f, Winch.Tension > MaxPull * 0.8f ? 0.75f : 0.95f);
                clickedAt = Winch.Length;
            }
            if (!IsMine) return;
            sendTimer += Time.deltaTime;
            if (sendTimer > 0.15f && Mathf.Abs(sentLength - Winch.Length) > 0.04f) { sendTimer = 0f; sentLength = Winch.Length; Changed?.Invoke(this, false); }
        }

        void OnDestroy()
        {
            if (byPlayer.TryGetValue(Player, out var c) && c == this) byPlayer.Remove(Player);
        }
    }
}
