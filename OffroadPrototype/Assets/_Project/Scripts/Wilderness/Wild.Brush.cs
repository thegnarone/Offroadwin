using System;
using System.Collections.Generic;
using Offroad.Player;
using Offroad.Vehicle;
using Offroad.World;
using UnityEngine;

namespace Offroad.Wilderness
{
    // Brush and saplings: too thick to ignore, too thin to stop you. A truck leans on them, loses speed, and lays them
    // flat for good, so the way you drive most turns into a trail. An axe clears them out by hand.
    //
    // There are thousands, so each one that changes is a single number (which one, and flat or gone) in co-op and in saves.
    public partial class Wild
    {
        /// <summary>Every brush laid flat or cleared: its number times 2, plus 1 if it's gone altogether.</summary>
        public readonly List<int> Laid = new List<int>();
        /// <summary>One was laid flat or cleared on this PC (co-op tells the others).</summary>
        public static event Action<int> BrushLaid;

        /// <summary>Newtons of brush pushing back at the truck you drive, now.</summary>
        public float BrushDrag { get; private set; }

        readonly List<WildThing> nearBrush = new List<WildThing>();

        public WildThing AddBrush(NatureView.Kind view, Vector3 pos, Quaternion rot, Vector3 scale, float size, bool sapling, bool dead)
        {
            var t = Add(WildKind.Brush, view, pos, rot, scale, size, pos.y, dead, null);
            t.sapling = sapling;
            return t;
        }

        /// <summary>How hard it pushes back while it bends. A 2 m bush about 1 kN, a 3.5 m sapling about 5.</summary>
        static float Stiffness(WildThing t) => (t.sapling ? 420f * t.size * t.size : 550f * t.size) * (t.dead ? 0.6f : 1f);

        void PushBrush(float dt)
        {
            BrushDrag = 0f;
            var sw = VehicleSwitcher.Instance;
            var truck = sw != null ? sw.Current : null;
            if (truck != null && !truck.Remote && truck.Body != null) PushThrough(truck, dt);
        }

        /// <summary>This truck against whatever brush it is touching, for one physics step.</summary>
        public void PushThrough(PickupTruck truck, float dt)
        {
            var body = truck.Body;
            Vector3 v = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            float speed = v.magnitude;
            if (speed < 0.05f) return;
            float halfW = Mathf.Max(truck.bodyWidth, 1.2f) * 0.5f + 0.1f, halfL = Mathf.Max(truck.bodyLength, 2f) * 0.5f + 0.1f, push = 0f;
            Near(truck.transform.position, halfL + 2f, nearBrush);
            foreach (var t in nearBrush)
            {
                if (t.kind != WildKind.Brush || t.flat) continue;
                Vector3 p = truck.transform.InverseTransformPoint(t.pos);
                float r = t.sapling ? 0.15f : 0.35f * t.size;
                if (Mathf.Abs(p.x) > halfW + r || Mathf.Abs(p.z) > halfL + r || p.y > 2f || p.y < -3f) continue;
                push += Stiffness(t);
                t.bend += speed * dt;
                float full = 0.4f + 0.2f * t.size;
                if (t.bend >= full) { Crush(truck, t, v / speed, speed); continue; }
                if (t.bend - t.shown > 0.12f) { t.shown = t.bend; Pose(t, v / speed, t.bend / full * 0.7f); }
            }
            if (push <= 0f) return;
            // It slows you but never holds a truck that still has drive: less the slower you go, and never more than a third of its weight.
            BrushDrag = Mathf.Min(push, 0.33f * body.mass * 9.81f) * Mathf.Clamp01(speed / 1.2f);
            body.AddForce(v / speed * -BrushDrag);
        }

        void Crush(PickupTruck truck, WildThing t, Vector3 dir, float speed)
        {
            Lay(t, dir, false, true);
            Vector3 at = t.pos + Vector3.up * 0.5f;
            Offroad.Audio.Sfx.At(t.sapling || t.dead ? "crack" : "step_grass", at, t.sapling ? 0.5f : 0.8f, UnityEngine.Random.Range(1.1f, 1.4f), 4f);
            Chips.Burst(at, t.dead ? Chips.Wood : Chips.Leaf, 8, 1.5f + speed * 0.25f);
            // A stout sapling taken fast leaves its mark on whatever is at the front.
            if (!t.sapling || speed < 8f || t.size < 2.5f) return;
            Vehicle.Parts.VehiclePart hit = null; float front = float.MinValue;
            Vector3 local = truck.transform.InverseTransformPoint(t.pos);
            foreach (var part in truck.GetComponentsInChildren<Vehicle.Parts.VehiclePart>())
            {
                Vector3 q = truck.transform.InverseTransformPoint(part.transform.position);
                float score = q.z * Mathf.Sign(local.z) - Mathf.Abs(q.x - local.x);
                if (score > front) { front = score; hit = part; }
            }
            if (hit != null) hit.condition = Mathf.Max(0.1f, hit.condition - 0.004f * (speed - 6f));
        }

        /// <summary>Lay it flat (or clear it away) for good.</summary>
        public void Lay(WildThing t, Vector3 dir, bool away, bool tell)
        {
            if (t == null || t.kind != WildKind.Brush || t.gone || t.flat && !away) return;
            t.flat = true;
            Laid.Add(t.number * 2 + (away ? 1 : 0));
            if (away) { t.gone = true; if (NatureView.Instance != null) NatureView.Instance.Hide(t.view, t.at); }
            else Pose(t, dir, 1f);
            if (tell) BrushLaid?.Invoke(t.number * 2 + (away ? 1 : 0));
        }

        /// <summary>From co-op or a saved game.</summary>
        public void LayFromList(IList<int> codes)
        {
            foreach (int c in codes)
            {
                var t = Get(c >> 1);
                if (t == null) continue;
                float a = Roll01(t, 3) * 6.283f;
                Lay(t, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), (c & 1) != 0, false);
            }
        }

        static void Pose(WildThing t, Vector3 dir, float down)
        {
            if (NatureView.Instance == null) return;
            // Saplings fold over at the ground; bushes squash.
            var tilt = Quaternion.AngleAxis(down * (t.sapling ? 83f : 30f), Vector3.Cross(Vector3.up, dir));
            Vector3 s = t.scale;
            if (!t.sapling) s.y *= 1f - 0.7f * down;
            NatureView.Instance.Move(t.view, t.at, Matrix4x4.TRS(t.pos, tilt * t.rot, s));
        }

        /// <summary>The nearest brush within `r` metres (flat ones too), or null.</summary>
        public WildThing BrushNear(Vector3 p, float r)
        {
            Near(p, r, nearBrush);
            WildThing best = null; float d = float.MaxValue;
            foreach (var t in nearBrush)
            {
                if (t.kind != WildKind.Brush) continue;
                float m = (t.pos - p).sqrMagnitude + (t.flat ? 4f : 0f);
                if (m < d) { d = m; best = t; }
            }
            return best;
        }
    }
}
