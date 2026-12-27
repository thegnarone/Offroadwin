using System;
using System.Collections.Generic;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    /// <summary>
    /// A part lying loose in the world: a wheel or an engine you unbolted from a wreck. It's a real physics
    /// object: pick it up and carry it (E), drop it in a truck bed or on a trailer deck, and strap it down
    /// (hold left click) or it slides about and can fall out. Put it on the parts shelf in
    /// the garage to keep it (material goes on the rack).
    /// </summary>
    public class LoosePart : MonoBehaviour
    {
        public static readonly List<LoosePart> All = new List<LoosePart>();
        /// <summary>Something about a part changed that the other players need: spawned, held, strapped, delivered.</summary>
        public static event Action<LoosePart> Changed;

        public int id;
        public string partId;
        public float condition;
        public Rigidbody Body { get; private set; }
        /// <summary>Kilograms in a material bundle (0 for a part).</summary>
        public float amount;
        /// <summary>Stuck in the ground (BuriedScrap): can't be picked up or moved until it's pulled free.</summary>
        public bool Stuck;
        public bool IsBundle => Offroad.Garage.Scrap.IsBundle(partId);
        /// <summary>A bundle with its own name ("Steel beam, 2 m").</summary>
        public string label;
        PartSpec bundleSpec;
        /// <summary>Its own name, weight and make-up, for things that come in every size (logs, stones).</summary>
        public PartSpec own;
        /// <summary>What it counts as in your stock when it's delivered whole (logs, stone).</summary>
        public Offroad.Garage.MatKind? stockAs;
        /// <summary>Too heavy to lift: you can only drag or roll it.</summary>
        public bool DragOnly => own != null && own.massKg > 70f;
        /// <summary>What it is. A material bundle gets a made-up one (its name and weight) so carrying it works the same.</summary>
        public PartSpec Spec => own != null ? own : IsBundle ? (bundleSpec ??= new PartSpec { id = partId, kind = PartKind.Material, massKg = amount,
            name = label ?? $"{Offroad.Garage.MaterialStock.Name(Offroad.Garage.Scrap.BundleMat(partId) ?? Offroad.Garage.MatKind.Steel)} bundle, {amount:0} kg" }) : PartCatalog.Get(partId);
        /// <summary>"like new", "worn"... for a part; "scrap" for a bundle.</summary>
        public string Describe => IsBundle ? "raw material" : own != null ? $"{own.massKg:0} kg" : VehiclePart.Describe(condition);

        /// <summary>Who's carrying it (a player id), or -1.</summary>
        public int HeldBy { get; private set; } = -1;
        /// <summary>The vehicle it's strapped to, or null.</summary>
        public PickupTruck StrappedTo { get; private set; }
        /// <summary>Strapping or unstrapping takes a moment: 0..1 towards the other state.</summary>
        public float strapProgress;
        /// <summary>The player whose PC moves it (who unbolted it, or last picked it up).</summary>
        public int owner;
        /// <summary>Another PC moves it: it follows that PC's reports.</summary>
        public bool Remote => owner != SalvageHands.LocalPlayer();
        /// <summary>Where it sits on the vehicle it's strapped to, in that vehicle's space.</summary>
        public Vector3 strapPos;
        public Quaternion strapRot = Quaternion.identity;
        Vector3 netPos; Quaternion netRot = Quaternion.identity; bool hasNet;

        /// <summary>A report from the PC that moves it.</summary>
        public void SetNetPose(Vector3 pos, Quaternion rot) { netPos = pos; netRot = rot; hasNet = true; }
        public bool Delivered { get; private set; }

        bool tied;
        /// <summary>It has a tie point for a winch hook.</summary>
        public void SetTied() => tied = true;

        FixedJoint strapJoint;
        GameObject straps;
        float restTime;

        // ------------------------------------------------------------------ on a handcart

        /// <summary>The handcart it's riding on, or null. Its place there is strapPos and strapRot, in the cart's space.</summary>
        public Offroad.Crafting.Handcart Cart { get; private set; }
        bool boarded;
        public float Kg => Spec != null ? Spec.massKg : Body != null ? Body.mass : 30f;
        public Vector3 LocalCentre => localBounds.center;
        /// <summary>Where you look to use it: a cart by its handles, anything else by its middle.</summary>
        public Vector3 AimPoint { get { var c = cartSelf; return c != null ? c.HandlePoint : Centre; } }
        Offroad.Crafting.Handcart cartSelf { get { if (!Offroad.Crafting.Crafted.Is(partId)) return null; TryGetComponent(out Offroad.Crafting.Handcart c); return c; } }

        public void Board(Offroad.Crafting.Handcart cart, Vector3 pos, Quaternion rot, bool fromNetwork = false)
        {
            if (cart == null || cart.Part == this) return;
            if (Cart == cart && fromNetwork) { strapPos = pos; strapRot = rot; transform.localPosition = pos; transform.localRotation = rot; return; }
            if (boarded) Unboard(true);
            Unstrap(true);
            HeldBy = -1;
            untouched = false;
            Cart = cart; boarded = true;
            strapPos = pos; strapRot = rot;
            if (!fromNetwork) owner = SalvageHands.LocalPlayer();
            // Part of the cart from here on: it goes where the cart goes and touches nothing.
            Body.isKinematic = true;
            Body.detectCollisions = false;
            Body.interpolation = RigidbodyInterpolation.None;
            transform.SetParent(cart.transform, true);
            transform.localPosition = pos; transform.localRotation = rot;
            restTime = 0f;
            cart.Cargo.Add(this);
            cart.Balance();
            if (!fromNetwork) Changed?.Invoke(this);
        }

        public void Unboard(bool fromNetwork = false)
        {
            if (!boarded) return;
            var cart = Cart;
            boarded = false; Cart = null;
            transform.SetParent(null, true);
            Body.detectCollisions = true;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            netPos = transform.position; netRot = transform.rotation;
            if (cart != null) { cart.Cargo.Remove(this); cart.Balance(); }
            if (!fromNetwork) { owner = SalvageHands.LocalPlayer(); Body.isKinematic = false; Changed?.Invoke(this); }
        }

        /// <summary>Riding along. Parked in the garage (or, for junk, by the grinder), the cart gets unloaded from the top, one thing at a time.</summary>
        void RideCart()
        {
            if (Cart == null) { Unboard(true); return; }
            if (Remote || Delivered || Keep || !Cart.Parked) { restTime = 0f; return; }
            var gr = Grinder.Instance;
            bool grind = !Stows && gr != null && (gr.transform.position - Cart.transform.position).sqrMagnitude < 16f;
            bool sell = ScrapDealer.OnScale(Cart.transform.position);
            if (sell) grind = false;
            if (!sell && !grind && !(Stows && InDropZone(Cart.transform.position))) { restTime = 0f; return; }
            if (grind && (gr.Grinding != null || Time.time - Cart.lastOut < 2f)) return;
            restTime += Time.fixedDeltaTime;
            if (restTime < 0.9f || Time.time - Cart.lastOut < 0.35f || !IsMine(this)) return;
            for (int i = Cart.Cargo.Count - 1; i >= 0; i--) { var c = Cart.Cargo[i]; if (c == this) break; if (c != null && !c.Remote && !c.Delivered && !c.Keep && (sell || c.Stows == Stows)) return; }
            Cart.lastOut = Time.time;
            if (sell) { Unboard(); Sell(); } else if (grind) { Unboard(); gr.ThrowIn(this); } else Deliver();
        }

        /// <summary>Made at the workbench to be used out in the world: the garage doesn't take it in.</summary>
        public bool Keep => Offroad.Crafting.Crafted.Is(partId) || IsJobItem;
        /// <summary>Somebody else's, out in the world for a job (Doreen's wagon): not yours to sell, grind or shelve.</summary>
        public bool IsJobItem => partId != null && partId.StartsWith("job.");
        Bounds localBounds;
        public Bounds LocalBox => localBounds;

        public static int NextId = 1;

        public static LoosePart Spawn(string partId, float condition, GameObject look, Vector3 pos, Quaternion rot, int id = 0)
        {
            var spec = PartCatalog.Get(partId);
            look.name = "Loose: " + (spec != null ? spec.name : partId);
            look.transform.SetParent(null, true);
            look.transform.SetPositionAndRotation(pos, rot);
            var lp = look.AddComponent<LoosePart>();
            lp.id = id > 0 ? id : (SalvageHands.LocalPlayer() + 1) * 100000 + NextId++;
            lp.partId = partId;
            lp.owner = SalvageHands.LocalPlayer();
            lp.condition = condition;
            lp.Body = look.GetComponent<Rigidbody>();
            if (lp.Body == null) lp.Body = look.AddComponent<Rigidbody>();
            lp.Body.mass = spec != null ? spec.massKg : 30f;
            lp.Body.interpolation = RigidbodyInterpolation.Interpolate;
            lp.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            lp.Body.linearDamping = 0.05f;
            lp.Body.angularDamping = 0.3f;
            lp.Body.maxDepenetrationVelocity = 1.2f;   // things packed together ease apart instead of springing
            lp.localBounds = LocalBounds(look);
            ItemMesh.HideFarAway(look, 0.006f);
            return lp;
        }

        /// <summary>Lies where it was put, costing nothing, until something touches it.</summary>
        public void LieStill() { if (!Body.isKinematic) { Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero; Body.Sleep(); } spawnPos = transform.position; untouched = true; }
        Vector3 spawnPos; bool untouched;
        /// <summary>Still where the map put it: every PC knows where that is, so co-op has nothing to send.</summary>
        public bool Untouched { get { if (untouched && (HeldBy >= 0 || StrappedTo != null || (transform.position - spawnPos).sqrMagnitude > 0.0025f)) untouched = false; return untouched; } }

        /// <summary>This PC moves it from now on (its truck hit it, or its winch is pulling it).</summary>
        void Claim()
        {
            owner = SalvageHands.LocalPlayer();
            untouched = false;
            Changed?.Invoke(this);
        }

        bool MayClaim => Remote && !Stuck && !Delivered && !boarded && HeldBy < 0 && StrappedTo == null;

        /// <summary>Another PC's part is a wall to our truck: take it over when we hit it, so it gets knocked away.</summary>
        void OnCollisionEnter(Collision c)
        {
            if (!MayClaim || c.rigidbody == null || c.rigidbody.isKinematic) return;
            if (c.rigidbody.GetComponent<PickupTruck>() != null) Claim();
        }

        bool MyWinchPulls()
        {
            foreach (var w in Winch.All)
                if (w.Hooked && w.Tension > 50f && w.IsOwner() && ((w.TargetAnchor != null && w.TargetAnchor.transform.IsChildOf(transform)) || (w.hand && w.transform.IsChildOf(transform)))) return true;
            return false;
        }

        void OnEnable() => All.Add(this);
        void OnDisable()
        {
            All.Remove(this);
            if (boarded && Cart != null && Cart.isActiveAndEnabled) { Cart.Cargo.Remove(this); Cart.Balance(); }
        }

        static Bounds LocalBounds(GameObject g)
        {
            var b = new Bounds(Vector3.zero, Vector3.zero);
            bool any = false;
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                foreach (var c in Corners(r.bounds))
                {
                    var p = g.transform.InverseTransformPoint(c);
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++)
                yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
        }

        /// <summary>The middle of the part, for aiming at it.</summary>
        public Vector3 Centre => transform.TransformPoint(localBounds.center);
        public float Size => localBounds.extents.magnitude;
        /// <summary>Half its size along its own axes.</summary>
        public Vector3 Extents => localBounds.extents;

        // ------------------------------------------------------------------ carrying

        public void PickUp(int player, bool fromNetwork = false)
        {
            if (StrappedTo != null) return;
            if (boarded) Unboard(true);
            HeldBy = player;
            untouched = false;   // (or, set down, it would go back to lying still and never be taken in)
            if (!fromNetwork) owner = player;
            if (!fromNetwork) Changed?.Invoke(this);
        }

        public void Drop(bool fromNetwork = false)
        {
            HeldBy = -1;
            if (!fromNetwork) Changed?.Invoke(this);
        }

        /// <summary>Carried: chase the point in front of the player, keep upright-ish, don't spin.</summary>
        public void Carry(Vector3 target, Quaternion facing, float dt)
        {
            if (Remote || Body.isKinematic) return;
            Vector3 v = (target - Centre) / Mathf.Max(dt, 0.005f) * 0.5f;
            Body.linearVelocity = Vector3.ClampMagnitude(v, 8f);
            Quaternion want = facing * Quaternion.Inverse(CarryPose);
            Quaternion delta = want * Quaternion.Inverse(Body.rotation);
            delta.ToAngleAxis(out float ang, out Vector3 axis);
            if (ang > 180f) ang -= 360f;
            Body.angularVelocity = float.IsNaN(axis.x) ? Vector3.zero : axis * (ang * Mathf.Deg2Rad * 6f);
        }

        /// <summary>Dragged along by hand: pulled towards a point, as hard as a person can and no harder.</summary>
        public void Drag(Vector3 target, float newtons)
        {
            if (Remote || Body.isKinematic) return;
            Vector3 gap = target - Centre;
            gap.y = Mathf.Clamp(gap.y, 0f, 0.5f);
            Vector3 f = gap * 2200f - Body.linearVelocity * 260f;
            Body.WakeUp();
            Body.AddForce(Vector3.ClampMagnitude(f, newtons));
        }

        /// <summary>How it's held: a wheel upright like you'd roll it, other things flat.</summary>
        public Quaternion CarryPose => Spec != null && Spec.kind == PartKind.Wheel ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;

        // ------------------------------------------------------------------ straps

        /// <summary>The vehicle under the part (in a bed or on a deck), if any.</summary>
        public PickupTruck VehicleUnder()
        {
            var hits = Physics.RaycastAll(Centre + Vector3.up * 0.2f, Vector3.down, localBounds.extents.y + 1.2f, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                var rb = h.collider.attachedRigidbody;
                return rb != null ? rb.GetComponent<PickupTruck>() : null;
            }
            return null;
        }

        public void Strap(PickupTruck truck, bool fromNetwork = false)
        {
            if (truck == null || StrappedTo == truck) return;
            if (boarded) Unboard(true);
            Unstrap(true);
            StrappedTo = truck;
            HeldBy = -1;
            if (!fromNetwork)
            {
                owner = SalvageHands.LocalPlayer();
                strapPos = truck.transform.InverseTransformPoint(transform.position);
                strapRot = Quaternion.Inverse(truck.transform.rotation) * transform.rotation;
            }
            MakeStrapJoint();
            ShowStraps(true);
            if (!fromNetwork) Changed?.Invoke(this);
        }

        public void Unstrap(bool fromNetwork = false)
        {
            if (StrappedTo == null) return;
            StrappedTo = null;
            if (!fromNetwork) owner = SalvageHands.LocalPlayer();
            if (strapJoint != null) Destroy(strapJoint);
            strapJoint = null;
            ShowStraps(false);
            if (!fromNetwork) Changed?.Invoke(this);
        }

        void MakeStrapJoint()
        {
            if (StrappedTo == null || Body.isKinematic || strapJoint != null) return;
            strapJoint = gameObject.AddComponent<FixedJoint>();
            strapJoint.connectedBody = StrappedTo.Body;
            strapJoint.breakForce = Mathf.Infinity;
            strapJoint.enableCollision = false;
        }

        /// <summary>
        /// Two yellow ratchet straps lined up with the vehicle, not the part: each runs across the bed from side
        /// to side, over the top of the load and down to the bed floor, however the part landed.
        /// </summary>
        void ShowStraps(bool on)
        {
            if (straps != null) Destroy(straps);
            straps = null;
            if (!on || StrappedTo == null) return;
            straps = new GameObject("Straps");
            straps.transform.SetParent(transform, false);

            // The load's box as seen from the truck (its width, length and height in the truck's own directions).
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r.transform.IsChildOf(straps.transform)) continue;
                var mf = r.GetComponent<MeshFilter>();
                Bounds b = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one * 0.1f);
                for (int c = 0; c < 8; c++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    // Through where it is strapped on (the same on every PC), not where it happens to be this frame.
                    var p = strapPos + strapRot * transform.InverseTransformPoint(r.transform.TransformPoint(corner));
                    min = Vector3.Min(min, p); max = Vector3.Max(max, p);
                }
            }
            if (min.x > max.x) return;
            var mat = StrapMaterial;
            const float pad = 0.015f, width = 0.05f, thick = 0.012f;
            float lenZ = max.z - min.z;
            for (int i = 0; i < 2; i++)
            {
                // Two straps a third of the way in from each end (one strap in the middle for a short load).
                float z = lenZ < 0.35f ? (min.z + max.z) * 0.5f + (i == 0 ? -0.04f : 0.04f) : Mathf.Lerp(min.z, max.z, i == 0 ? 0.3f : 0.7f);
                float h = max.y - min.y + pad;
                float w = max.x - min.x + pad * 2f;
                Strip(new Vector3((min.x + max.x) * 0.5f, max.y + pad, z), new Vector3(w, thick, width));        // over the top
                Strip(new Vector3(min.x - pad, (min.y + max.y) * 0.5f, z), new Vector3(thick, h, width));         // down one side
                Strip(new Vector3(max.x + pad, (min.y + max.y) * 0.5f, z), new Vector3(thick, h, width));         // and the other
                Strip(new Vector3(min.x - pad - 0.03f, min.y + 0.03f, z), new Vector3(0.06f, 0.05f, width * 1.4f)); // ratchet buckle
            }

            void Strip(Vector3 truckLocal, Vector3 size)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(s.GetComponent<Collider>());
                s.transform.SetParent(straps.transform, false);
                var back = Quaternion.Inverse(strapRot);
                s.transform.localPosition = back * (truckLocal - strapPos);
                s.transform.localRotation = back;
                s.transform.localScale = size;
                s.GetComponent<Renderer>().sharedMaterial = mat;
            }
        }

        static Material strapMat;
        static Material StrapMaterial
        {
            get
            {
                if (strapMat != null) return strapMat;
                var sh = Shader.Find("HDRP/Lit"); if (sh == null) sh = Shader.Find("Standard");
                strapMat = new Material(sh) { name = "Strap" };
                strapMat.SetColor("_BaseColor", new Color(0.95f, 0.72f, 0.1f));
                strapMat.SetFloat("_Smoothness", 0.25f);
                return strapMat;
            }
        }

        // ------------------------------------------------------------------ delivery

        /// <summary>The garage floor.</summary>
        public static bool InDropZone(Vector3 p) => SandboxTown.GarageFloor.Contains(new Vector2(p.x, p.z));

        /// <summary>Material as it is (bundles, planks, logs, stone): it goes on the rack.</summary>
        public bool IsMaterial => IsBundle || stockAs.HasValue || partId == Junk.Planks;
        /// <summary>Something the garage keeps: material, or a part worth having. Junk has to go through the grinder first.</summary>
        public bool Stows => !Keep && (IsMaterial || !Junk.Is(partId));

        /// <summary>Left to lie on the garage floor, material goes into your stock. Parts and junk stay where you put them.</summary>
        public bool GoesInAt(Vector3 p) => InDropZone(p) && Stows && !Offroad.Building.BuildRules.Goes(PartCatalog.Get(partId));

        /// <summary>Just made by the grinder: it lies there a moment, then it is in your stock.</summary>
        public void StowSoon(float seconds) => stowAt = Time.fixedTime + seconds;
        float stowAt;

        /// <summary>Set by the game: true if this PC's player should be the one to take a delivered part.</summary>
        public static Func<LoosePart, bool> IsMine = _ => true;
        public static event Action<LoosePart> DeliveredHere;
        /// <summary>This one is gone for good, on any PC (a saved game remembers it by its id).</summary>
        public static event Action<int> Gone;

        void FixedUpdate()
        {
            if (Body == null) return;
            // Half buried: it doesn't move until something pulls it free (BuriedScrap).
            if (Stuck) { if (!Body.isKinematic) Body.isKinematic = true; return; }
            if (boarded) { RideCart(); return; }
            if (stowAt > 0f && Time.fixedTime > stowAt && HeldBy < 0 && StrappedTo == null && !Remote && !Delivered) { Deliver(); return; }
            // Lying where the map put it, asleep: nothing to do. (There are hundreds of these.)
            if (Untouched && !hasNet && Body.IsSleeping()) return;
            // Strapped to a truck another PC moves (or one up on the lift): ride along exactly.
            if (StrappedTo != null && (StrappedTo.Remote || StrappedTo.Body.isKinematic))
            {
                if (strapJoint != null) { Destroy(strapJoint); strapJoint = null; }
                Body.isKinematic = true;
                Body.MovePosition(StrappedTo.transform.TransformPoint(strapPos));
                Body.MoveRotation(StrappedTo.transform.rotation * strapRot);
                return;
            }
            if (MayClaim && tied && MyWinchPulls()) Claim();
            // Someone else's: follow their reports.
            if (Remote)
            {
                Body.isKinematic = true;
                if (hasNet)
                {
                    Body.MovePosition(Vector3.Lerp(Body.position, netPos, 0.35f));
                    Body.MoveRotation(Quaternion.Slerp(Body.rotation, netRot, 0.35f));
                }
                return;
            }
            if (Body.isKinematic) { Body.isKinematic = false; Body.linearVelocity = Vector3.zero; }
            if (StrappedTo != null && strapJoint == null) MakeStrapJoint();
            if (Body.IsSleeping()) { if (HeldBy < 0 && StrappedTo == null && (Keep || !GoesInAt(Centre)) && !ScrapDealer.OnScale(Centre)) return; }
            // Ended up under the ground (filled over, or squeezed through): back on top.
            else if (HeldBy < 0 && StrappedTo == null && GetComponent<BuriedScrap>() == null)
            {
                float ground = ScrapPiles.HeightAt(Centre);
                if (Centre.y < ground - 1f - localBounds.extents.magnitude) { Body.position += Vector3.up * (ground - Centre.y + 0.5f); Body.linearVelocity = Vector3.zero; }
            }
            // Fell through the world: put it back on the ground.
            if (transform.position.y < -50f) { Body.position += Vector3.up * 80f; Body.linearVelocity = Vector3.zero; }
            if (!Keep && HeldBy < 0 && StrappedTo == null && !Delivered && GoesInAt(Centre) && Body.linearVelocity.sqrMagnitude < 0.09f)
            {
                restTime += Time.fixedDeltaTime;
                if (restTime > 1f && IsMine(this)) Deliver();
            }
            else restTime = 0f;
            // On the dealer's scale (lying there, or riding in a truck parked on it): weighed and bought.
            if (!Keep && HeldBy < 0 && StrappedTo == null && !Delivered && ScrapDealer.OnScale(Centre) && Body.linearVelocity.sqrMagnitude < 0.09f)
            {
                sellTime += Time.fixedDeltaTime;
                if (sellTime > 1f && IsMine(this)) Sell();
            }
            else sellTime = 0f;
        }
        float sellTime;

        /// <summary>Weighed and bought by the scrap dealer: cash in your pocket (this PC's), and gone from the world.</summary>
        public void Sell()
        {
            if (Delivered) return;
            float price = ScrapDealer.Price(this);
            if (price <= 0f) return;
            Delivered = true;
            Offroad.Garage.Wallet.Add(price);
            var bm = Offroad.Garage.Scrap.BundleMat(partId);
            string what = bm.HasValue ? $"{amount:0} kg of {Offroad.Garage.MaterialStock.Name(bm.Value).ToLowerInvariant()}" : Spec?.name ?? partId;
            Notice.Show($"Sold {what} for {Offroad.Garage.Wallet.Text(price)}. Cash {Offroad.Garage.Wallet.Text(Offroad.Garage.Wallet.Cash)}");
            Debug.Log($"[Scrap] sold {partId} ({what}) for {price:0.00}, cash {Offroad.Garage.Wallet.Cash:0.00}");
            Sold?.Invoke(this, price);
            Gone?.Invoke(id);
            Changed?.Invoke(this);
            Destroy(gameObject);
        }
        public static event Action<LoosePart, float> Sold;

        /// <summary>Into the parts bin (this PC's), and gone from the world.</summary>
        public void Deliver()
        {
            if (Delivered) return;
            Delivered = true;
            var mat = Offroad.Garage.Scrap.BundleMat(partId);
            if (mat.HasValue)
            {
                Offroad.Garage.MaterialStock.Add(mat.Value, amount);
                Notice.Show($"+{amount:0} kg {Offroad.Garage.MaterialStock.Name(mat.Value).ToLowerInvariant()} in your stock ({Offroad.Garage.MaterialStock.Kg(mat.Value):0} kg)");
            }
            else if (stockAs.HasValue)
            {
                Offroad.Garage.MaterialStock.Add(stockAs.Value, Spec.massKg);
                Notice.Show($"+{Spec.massKg:0} kg {Offroad.Garage.MaterialStock.Name(stockAs.Value).ToLowerInvariant()} in your stock ({Offroad.Garage.MaterialStock.Kg(stockAs.Value):0} kg)");
            }
            else if (Junk.Is(partId))
            {
                // Planks: ready to use as they are.
                var got = new List<string>();
                foreach (var (m, kg) in Offroad.Garage.Scrap.Yield(Spec, condition))
                {
                    Offroad.Garage.MaterialStock.Add(m, kg);
                    got.Add($"+{kg:0.#} kg {Offroad.Garage.MaterialStock.Name(m).ToLowerInvariant()}");
                }
                Notice.Show($"{Spec?.name}: {string.Join(", ", got)}, good enough to build with");
            }
            else
            {
                Offroad.Garage.PartsBin.Put(partId, condition);
                Notice.Show($"{Spec?.name ?? partId} ({VehiclePart.Describe(condition)}) is on the parts shelf");
            }
            DeliveredHere?.Invoke(this);
            Gone?.Invoke(id);
            Changed?.Invoke(this);
            Destroy(gameObject);
        }

        /// <summary>Eaten by the grinder: gone for everyone, nothing in the bin.</summary>
        public void Consume()
        {
            if (Delivered) return;
            Delivered = true;
            Gone?.Invoke(id);
            Changed?.Invoke(this);
            Destroy(gameObject);
        }

        /// <summary>Put exactly here, at rest (a loaded game).</summary>
        public void Settle(Vector3 pos, Quaternion rot)
        {
            // A felled tree is no longer hinged to its stump.
            foreach (var j in GetComponents<HingeJoint>()) Destroy(j);
            untouched = false;
            transform.SetPositionAndRotation(pos, rot);
            Body.position = pos; Body.rotation = rot;
            netPos = pos; netRot = rot;
            if (Body.isKinematic) return;
            Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero;
            Body.Sleep();
        }

        /// <summary>Another PC delivered it: just take it away.</summary>
        public void Vanish()
        {
            Delivered = true;
            Gone?.Invoke(id);
            Destroy(gameObject);
        }
    }
}
