using Offroad.Player;
using Offroad.Tools;
using Offroad.UI;
using UnityEngine;

namespace Offroad.Salvage
{
    // The come-along in your hands: hook one end, hook the other, hold the button to crank, right click to unhook.
    public partial class SalvageHands
    {
        RopeEnd? strapFirst;
        RopeEnd aimStrap; string aimStrapName; bool aimStrapOk;
        bool strapSecondWas;
        const float StrapReach = 4.5f, CrankReach = 3.5f;

        /// <summary>What the crosshair would hook the strap onto.</summary>
        void AimStrap(OnFootPlayer me)
        {
            aimStrapOk = false; aimStrapName = null;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 body = me.transform.position + Vector3.up;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            float skip = Mathf.Max(0f, Vector3.Dot(body - ray.origin, ray.direction) - 0.5f);
            int n = Physics.RaycastNonAlloc(ray, toolHits, 30f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; int pick = -1;
            for (int i = 0; i < n; i++)
            {
                var h = toolHits[i];
                if (h.distance < skip || h.distance >= best || h.collider.transform.IsChildOf(me.transform)) continue;
                best = h.distance; pick = i;
            }
            if (pick < 0) return;
            var hit = toolHits[pick];
            if (Vector3.Distance(hit.point, body) > StrapReach) return;
            aimStrapOk = ComeAlong.Describe(hit.collider, hit.point, out aimStrap, out aimStrapName);
        }

        bool ComeAlongUpdate(OnFootPlayer me, InputReader input, Hotbar bar, bool press)
        {
            bool second = input.Secondary && !strapSecondWas; strapSecondWas = input.Secondary;
            var mine = ComeAlong.Mine;
            if (mine != null)
            {
                strapFirst = null;
                if (second) { ComeAlong.Remove(LocalPlayer(), true); Notice.Show("Come-along unhooked"); return true; }
                bool near = mine.DistanceTo(me.transform.position + Vector3.up) < CrankReach;
                mine.Crank(input.Primary && near);
                if (input.Primary && near) bar.Working = true;
                else if (press && !near) Notice.Show("Walk up to the strap to crank it");
                return input.Primary;
            }
            AimStrap(me);
            if (second && strapFirst.HasValue) { strapFirst = null; Notice.Show("Let go of the hook"); return true; }
            if (!press) return input.Primary;
            if (!aimStrapOk) { Notice.Show("Hook it on a stump, a tree, a post, a truck or a piece of scrap"); return true; }
            if (!strapFirst.HasValue)
            {
                strapFirst = aimStrap;
                Offroad.Audio.Sfx.At("clink", me.transform.position + Vector3.up, 0.5f, 1.1f);
                Notice.Show($"Hooked on {(aimStrapName.Contains("'s ") ? aimStrapName : "the " + aimStrapName.ToLowerInvariant())}. Now hook the other end, within {ComeAlong.Strap:0} m");
                return true;
            }
            var a = ComeAlong.WorldPoint(strapFirst.Value);
            var b = ComeAlong.WorldPoint(aimStrap);
            if (a == null) { strapFirst = null; Notice.Show("What you hooked first has gone"); return true; }
            if (b != null && Vector3.Distance(a.Value, b.Value) > ComeAlong.Strap) { Notice.Show($"Too far: the strap is {ComeAlong.Strap:0} m"); return true; }
            var made = ComeAlong.Make(LocalPlayer(), strapFirst.Value, aimStrap, out string why);
            strapFirst = null;
            Notice.Show(made != null ? $"Strap on. Hold {Hold} by the strap to crank it in" : why);
            return true;
        }

        /// <summary>The come-along's line on screen, or null when it's not in your hands.</summary>
        string ComeAlongText(out float bar)
        {
            bar = -1f;
            string right = InputReader.Button("right click", "LB", "L");
            var mine = ComeAlong.Mine;
            if (mine != null && mine.Winch != null)
            {
                var w = mine.Winch;
                bar = Mathf.Clamp01(w.Tension / ComeAlong.MaxPull);
                string line = $"Come-along: {w.Distance:0.0} m of strap, pulling {w.Tension / 1000f:0.0} kN";
                var buried = mine.Buried;
                if (buried != null && buried.Stuck) line += $"   (it needs {buried.Breakout / 1000f:0.0} kN to come out of the ground: dig round it to loosen it)";
                return line + $"\nHold {Hold} by the strap: crank it in.   {right}: unhook";
            }
            if (strapFirst.HasValue)
                return aimStrapOk ? $"{aimStrapName}\n{Hold}: hook the other end here.   {right}: let go of the first hook" : $"Come-along: one end hooked\nHook the other end on something within {ComeAlong.Strap:0} m.   {right}: let go";
            if (aimStrapOk) return $"{aimStrapName}\n{Hold}: hook the come-along on. One end on what you want to move, the other on something solid";
            return "Come-along\nLook at a stump, a tree, a post, a truck or a piece of scrap to hook it on";
        }
    }
}
