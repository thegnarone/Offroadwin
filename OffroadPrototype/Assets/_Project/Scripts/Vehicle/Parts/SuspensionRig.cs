using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    /// <summary>
    /// The suspension you can see: struts and coil springs, control arms, a solid axle on leaf springs,
    /// shock absorbers and driveshafts, all following the wheels every frame. Looks only: the physics is
    /// in RaycastWheel. Works the same for a truck shown from another PC (its wheels report where they are).
    /// </summary>
    public class SuspensionRig : MonoBehaviour
    {
        class Corner
        {
            public RaycastWheel wheel;
            public AxleStats axle;
            public bool front, left;
        }

        class Piece
        {
            public Transform t;
            public float thickX, thickY;
            public bool cylinder, coil;
        }

        /// <summary>
        /// For a drawn frame: where each axle (by its z) clamps to the beams above it, in the vehicle's space, and whether
        /// it is a plain rod strapped straight up (no leaf springs). Without it the springs hang where a micro truck's are.
        /// </summary>
        public readonly List<(float z, List<Vector3> clamps, bool rod)> FrameClamps = new List<(float z, List<Vector3> clamps, bool rod)>();

        readonly List<Corner> corners = new List<Corner>();
        readonly List<System.Action> steps = new List<System.Action>();
        static Mesh coilMesh;
        Transform holder;

        /// <summary>Length of each front spring and rear shock right now, for tests (to check they move).</summary>
        public float FrontSpringLength { get; private set; }
        public float RearAxleRollDeg { get; private set; }

        public void Add(RaycastWheel wheel, AxleStats axle, bool front, bool left) =>
            corners.Add(new Corner { wheel = wheel, axle = axle, front = front, left = left });

        Corner Get(bool front, bool left) => corners.Find(c => c.front == front && c.left == left);

        public void Build(Material paint)
        {
            holder = new GameObject("Suspension (looks)").transform;
            holder.SetParent(transform, false);
            var assembly = GetComponent<VehicleAssembly>();
            var engine = assembly != null ? assembly.Find(PartKind.Engine) : null;
            Vector3 transfer = engine != null ? engine.transform.localPosition + new Vector3(0.05f, -0.09f, -0.6f) : new Vector3(0f, 0.3f, -0.3f);
            float frameY = MicroDims.FrameY;

            // One axle at a time (any number of them): its left and right corner.
            var done = new List<int>();
            foreach (var c in corners)
            {
                int ax = c.wheel != null ? c.wheel.axle : 0;
                if (done.Contains(ax)) continue;
                done.Add(ax);
                var l = corners.Find(x => x.wheel != null && x.wheel.axle == ax && x.left);
                var r = corners.Find(x => x.wheel != null && x.wheel.axle == ax && !x.left);
                if (l == null || r == null) { var one = l ?? r; if (one != null && one.axle.single) BuildFork(one); continue; }
                if (l.axle.type == SuspensionType.Struts) BuildStruts(l, r, transfer);
                else BuildLiveAxle(l, r, transfer, frameY);
            }
        }

        // ------------------------------------------------------------------ a fork: one wheel in the middle
        void BuildFork(Corner c)
        {
            var w = c.wheel;
            float z = w.transform.parent.localPosition.z, x = w.transform.parent.localPosition.x;
            var fc = FrameClamps.Find(f => Mathf.Abs(f.z - z) < 0.25f);
            Vector3 top = new Vector3(x, MicroDims.FrameY, z);
            if (fc.clamps != null && fc.clamps.Count > 0)
            {
                float bd = float.MaxValue;
                foreach (var k in fc.clamps) { float d = Mathf.Abs(k.x - x); if (d < bd) { bd = d; top = new Vector3(x, k.y - 0.02f, z); } }
            }
            var legL = NewPiece("ForkLeg", true, 0.03f, 0.03f, PartMaterials.Steel);
            var legR = NewPiece("ForkLeg", true, 0.03f, 0.03f, PartMaterials.Steel);
            var crown = NewPiece("ForkCrown", true, 0.04f, 0.04f, PartMaterials.Steel);
            var stem = NewPiece("ForkStem", true, 0.035f, 0.035f, PartMaterials.Steel);
            steps.Add(() =>
            {
                Vector3 hub = w.visual.position, side = w.visual.right * (w.width * 0.5f + 0.04f);
                Vector3 up = transform.up, head = L(top);
                Vector3 crownMid = Vector3.Lerp(hub, head, 0.75f);
                Stretch(legL, hub - side, crownMid - side);
                Stretch(legR, hub + side, crownMid + side);
                Stretch(crown, crownMid - side, crownMid + side);
                Stretch(stem, crownMid, head + up * 0.06f);
            });
        }

        // ------------------------------------------------------------------ front: struts

        void BuildStruts(Corner l, Corner r, Vector3 transfer)
        {
            float z = l.wheel.transform.parent.localPosition.z;
            float hubRest = l.wheel.transform.localPosition.y + l.wheel.transform.parent.localPosition.y - l.wheel.travel * 0.5f;
            Vector3 diff = new Vector3(0f, 0.3f, z);
            Fixed("FrontDiff", diff, new Vector3(0.24f, 0.2f, 0.2f), PartMaterials.Metal);
            var shaft = NewPiece("FrontDriveshaft", true, 0.045f, 0.045f, PartMaterials.Steel);
            steps.Add(() => Stretch(shaft, L(transfer), L(diff + new Vector3(0f, 0f, -0.1f))));

            foreach (var c in new[] { l, r })
            {
                var w = c.wheel;
                float s = c.left ? -1f : 1f;
                Vector3 top = new Vector3(s * 0.46f, 0.72f, z - 0.03f);
                // A drawn frame: the strut tops bolt under the beam the axle clamps to on that side.
                var sfc = FrameClamps.Find(fc => Mathf.Abs(fc.z - z) < 0.25f);
                if (sfc.clamps != null)
                {
                    Vector3 pick = default; float bd = float.MaxValue;
                    foreach (var cl in sfc.clamps) { float d = Mathf.Abs(cl.x - s * 0.46f); if (d < bd) { bd = d; pick = cl; } }
                    if (bd < float.MaxValue) top = new Vector3(pick.x, pick.y - 0.03f, z - 0.03f);
                }
                Vector3 armPivot = new Vector3(s * 0.2f, hubRest - 0.07f, z);
                Vector3 rackEnd = new Vector3(s * 0.22f, hubRest + 0.03f, z - 0.14f);
                Vector3 diffSide = diff + new Vector3(s * 0.12f, 0f, 0f);
                var damper = NewPiece("StrutBody", true, 0.065f, 0.065f, PartMaterials.Shock);
                var rod = NewPiece("StrutRod", true, 0.024f, 0.024f, PartMaterials.Steel);
                var spring = NewCoil("CoilSpring", 0.11f);
                var arm = NewPiece("LowerArm", false, 0.05f, 0.03f, PartMaterials.Metal);
                var tie = NewPiece("TieRod", true, 0.02f, 0.02f, PartMaterials.Metal);
                var cv = NewPiece("HalfShaft", true, 0.035f, 0.035f, PartMaterials.Steel);
                var knuckle = NewPiece("Knuckle", false, 0.07f, 0.07f, PartMaterials.Metal);
                bool isLeft = c.left;
                steps.Add(() =>
                {
                    Vector3 hub = w.visual.position;
                    Vector3 up = transform.up, outward = transform.right * s;
                    Vector3 kTop = hub + up * 0.08f - outward * 0.1f;
                    Vector3 kLow = hub - up * 0.09f - outward * 0.08f;
                    Vector3 tp = L(top);
                    Vector3 dir = (tp - kTop).normalized;
                    Stretch(knuckle, kLow, kTop);
                    Stretch(damper, kTop, kTop + dir * 0.16f);
                    Stretch(rod, kTop, tp);
                    Vector3 seat = kTop + dir * 0.1f;
                    Stretch(spring, seat, tp - dir * 0.015f);
                    Stretch(arm, L(armPivot), kLow);
                    Stretch(tie, L(rackEnd), hub - outward * 0.09f - transform.forward * 0.12f);
                    Stretch(cv, L(diffSide), hub - outward * 0.07f);
                    if (isLeft) FrontSpringLength = Vector3.Distance(seat, tp);
                });
            }
            Fixed("SteeringRack", new Vector3(0f, hubRest + 0.03f, z - 0.14f), new Vector3(0.45f, 0.05f, 0.05f), PartMaterials.Metal);
        }

        // ------------------------------------------------------------------ rear: solid axle on leaf springs

        void BuildLiveAxle(Corner l, Corner r, Vector3 transfer, float frameY)
        {
            float z = l.wheel.transform.parent.localPosition.z;
            float halfTrack = Mathf.Abs(r.wheel.transform.parent.localPosition.x);
            var tube = NewPiece("AxleTube", true, 0.075f, 0.075f, PartMaterials.Metal);
            var pumpkin = NewPiece("Diff", false, 0.26f, 0.24f, PartMaterials.Metal);
            var shaft = NewPiece("RearDriveshaft", true, 0.05f, 0.05f, PartMaterials.Steel);
            if (!l.axle.driven) { pumpkin.t.gameObject.SetActive(false); shaft.t.gameObject.SetActive(false); } // trailer axle: nothing drives it
            // A drawn frame: hang the springs (or straps) under the beams the axle really clamps to.
            var fc = FrameClamps.Find(c => Mathf.Abs(c.z - z) < 0.25f);
            bool drawn = fc.clamps != null && fc.clamps.Count > 0, rod = drawn && fc.rod;
            Vector3 ClampFor(float s)
            {
                Vector3 best = default; float bd = float.MaxValue;
                foreach (var c in fc.clamps) { float d = Mathf.Sign(c.x) == s && Mathf.Abs(c.x) > 0.15f ? Mathf.Abs(c.x - s * 0.45f) : 10f + Mathf.Abs(c.x); if (d < bd) { bd = d; best = c; } }
                return best;
            }
            float[] railX = { -0.45f, 0.45f }, railY = { frameY, frameY };
            if (drawn) for (int side = 0; side < 2; side++) { var c = ClampFor(side == 0 ? -1f : 1f); railX[side] = c.x; railY[side] = c.y - 0.04f; }
            var leaves = new List<(Piece a, Piece b, float frac, float drop)>();
            var shocks = new List<Piece>();
            var clamps = new List<Piece>();
            for (int side = 0; side < 2; side++)
            {
                for (int k = 0; k < 3; k++)
                {
                    float frac = k * 0.28f, drop = k * 0.022f;
                    leaves.Add((NewPiece("Leaf", false, 0.055f, 0.016f, PartMaterials.Steel), NewPiece("Leaf", false, 0.055f, 0.016f, PartMaterials.Steel), frac, drop));
                }
                shocks.Add(NewPiece("Shock", true, 0.045f, 0.045f, PartMaterials.Shock));
                clamps.Add(NewPiece("UBolts", false, 0.08f, 0.09f, PartMaterials.Black));
            }
            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? -1f : 1f;
                if (rod) continue;
                Fixed("Hanger", new Vector3(railX[side], railY[side] - 0.07f, z + 0.52f), new Vector3(0.04f, 0.08f, 0.05f), PartMaterials.Black);
                Fixed("Shackle", new Vector3(railX[side], railY[side] - 0.1f, z - 0.52f), new Vector3(0.04f, 0.12f, 0.04f), PartMaterials.Black);
            }
            var wl = l.wheel; var wr = r.wheel;
            steps.Add(() =>
            {
                Vector3 hl = wl.visual.position, hr = wr.visual.position;
                Vector3 across = (hr - hl).normalized;
                Vector3 axleUp = Vector3.Cross(Vector3.Cross(across, transform.up), across).normalized;
                if (Vector3.Dot(axleUp, transform.up) < 0f) axleUp = -axleUp;
                Stretch(tube, hl + across * 0.06f, hr - across * 0.06f);
                Vector3 mid = (hl + hr) * 0.5f;
                Vector3 fwd = Vector3.Cross(across, axleUp);
                if (Vector3.Dot(fwd, transform.forward) < 0f) fwd = -fwd;
                pumpkin.t.SetPositionAndRotation(mid + fwd * 0.05f, Quaternion.LookRotation(fwd, axleUp));
                pumpkin.t.localScale = new Vector3(0.26f, 0.24f, 0.22f);
                Stretch(shaft, L(transfer), mid + fwd * 0.16f);
                RearAxleRollDeg = Vector3.SignedAngle(transform.right, across, transform.forward);

                for (int side = 0; side < 2; side++)
                {
                    float s = side == 0 ? -1f : 1f;
                    float t = Mathf.Clamp01((railX[side] + halfTrack) / (2f * halfTrack));
                    Vector3 seat = Vector3.Lerp(hl, hr, t) + axleUp * 0.05f;
                    Vector3 eye = L(new Vector3(railX[side], railY[side] - 0.1f, z + 0.52f));
                    Vector3 shackle = L(new Vector3(railX[side], railY[side] - 0.15f, z - 0.52f));
                    if (rod)
                    {
                        // A plain rod: a steel strap from the axle straight up round the beam, nothing springy.
                        for (int k = 0; k < 3; k++) { var (a0, b0, _, _) = leaves[side * 3 + k]; a0.t.gameObject.SetActive(k == 0); b0.t.gameObject.SetActive(false); }
                        Stretch(leaves[side * 3].a, seat - axleUp * 0.03f, L(new Vector3(railX[side], railY[side] + 0.08f, z)), transform.forward);
                        clamps[side].t.SetPositionAndRotation(seat - axleUp * 0.04f, Quaternion.LookRotation(fwd, axleUp));
                        clamps[side].t.localScale = new Vector3(0.08f, 0.12f, 0.09f);
                        shocks[side].t.gameObject.SetActive(false);
                        continue;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        var (a, b, frac, drop) = leaves[side * 3 + k];
                        Vector3 down = -axleUp * drop;
                        Stretch(a, Vector3.Lerp(eye, seat, frac) + down, seat + down, transform.up);
                        Stretch(b, seat + down, Vector3.Lerp(shackle, seat, frac) + down, transform.up);
                    }
                    clamps[side].t.SetPositionAndRotation(seat - axleUp * 0.04f, Quaternion.LookRotation(fwd, axleUp));
                    clamps[side].t.localScale = new Vector3(0.08f, 0.12f, 0.09f);
                    Vector3 shockLow = Vector3.Lerp(hl, hr, (s * 0.33f + halfTrack) / (2f * halfTrack)) - fwd * 0.1f;
                    Stretch(shocks[side], shockLow, L(new Vector3(railX[side] * 0.8f, railY[side] - 0.02f, z - 0.3f)));
                }
            });
        }

        // ------------------------------------------------------------------ helpers

        void LateUpdate() => Pose();

        /// <summary>Put every piece where the wheels are now.</summary>
        public void Pose()
        {
            for (int i = 0; i < steps.Count; i++) steps[i]();
        }

        Vector3 L(Vector3 local) => transform.TransformPoint(local);

        Piece NewPiece(string name, bool cylinder, float x, float y, Material mat)
        {
            var t = VehicleFactory.Prim(holder, name, cylinder ? PrimitiveType.Cylinder : PrimitiveType.Cube, Vector3.zero, Vector3.one, mat, Vector3.zero);
            return new Piece { t = t, cylinder = cylinder, thickX = x, thickY = y };
        }

        Piece NewCoil(string name, float diameter)
        {
            var go = new GameObject(name);
            go.transform.SetParent(holder, false);
            go.AddComponent<MeshFilter>().sharedMesh = CoilMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = PartMaterials.Spring;
            return new Piece { t = go.transform, coil = true, thickX = diameter, thickY = diameter };
        }

        void Fixed(string name, Vector3 local, Vector3 size, Material mat) =>
            VehicleFactory.Prim(holder, name, PrimitiveType.Cube, local, size, mat, Vector3.zero);

        void Stretch(Piece p, Vector3 a, Vector3 b) => Stretch(p, a, b, transform.up);

        void Stretch(Piece p, Vector3 a, Vector3 b, Vector3 upHint)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            Vector3 dir = d / len;
            if (p.coil)
            {
                p.t.SetPositionAndRotation(a, Quaternion.FromToRotation(Vector3.up, dir));
                p.t.localScale = new Vector3(p.thickX, len, p.thickY);
            }
            else if (p.cylinder)
            {
                p.t.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, dir));
                p.t.localScale = new Vector3(p.thickX, len * 0.5f, p.thickY);
            }
            else
            {
                if (Mathf.Abs(Vector3.Dot(dir, upHint)) > 0.99f) upHint = transform.forward;
                p.t.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(dir, upHint));
                p.t.localScale = new Vector3(p.thickX, p.thickY, len);
            }
        }

        /// <summary>A coil spring one unit tall and one unit wide, stretched to fit each frame.</summary>
        static Mesh CoilMesh()
        {
            if (coilMesh != null) return coilMesh;
            const int turns = 6, perTurn = 18, sides = 6;
            const float wire = 0.09f;   // as a share of the coil's width
            int rings = turns * perTurn + 1;
            var verts = new Vector3[rings * sides];
            var normals = new Vector3[verts.Length];
            var tris = new List<int>();
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)(rings - 1);
                float ang = t * turns * Mathf.PI * 2f;
                Vector3 centre = new Vector3(Mathf.Cos(ang) * 0.5f, t, Mathf.Sin(ang) * 0.5f);
                Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                for (int k = 0; k < sides; k++)
                {
                    float a = k / (float)sides * Mathf.PI * 2f;
                    Vector3 n = radial * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                    verts[i * sides + k] = centre + n * wire * 0.5f;
                    normals[i * sides + k] = n;
                }
                if (i == 0) continue;
                for (int k = 0; k < sides; k++)
                {
                    int a0 = (i - 1) * sides + k, a1 = (i - 1) * sides + (k + 1) % sides;
                    int b0 = i * sides + k, b1 = i * sides + (k + 1) % sides;
                    tris.Add(a0); tris.Add(b0); tris.Add(a1);
                    tris.Add(a1); tris.Add(b0); tris.Add(b1);
                    // Both faces, so it shows whichever way round the triangles face.
                    tris.Add(a0); tris.Add(a1); tris.Add(b0);
                    tris.Add(a1); tris.Add(b1); tris.Add(b0);
                }
            }
            coilMesh = new Mesh { name = "Coil spring" };
            coilMesh.vertices = verts;
            coilMesh.normals = normals;
            coilMesh.SetTriangles(tris, 0);
            coilMesh.RecalculateBounds();
            return coilMesh;
        }
    }
}
