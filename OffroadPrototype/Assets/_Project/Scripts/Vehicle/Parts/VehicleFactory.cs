using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace Offroad.Vehicle.Parts
{
    /// <summary>Handed to a part's Build(): where it is and helpers to make its shapes and colliders.</summary>
    public class PartBuild
    {
        public Transform root, part;
        public PartSpec spec;
        public PartPlacement placement;
        public float condition;
        public Material Paint;
        /// <summary>Set by a winch: where its rope leaves, in the vehicle's own space.</summary>
        public Vector3? WinchHook;
        /// <summary>Set by a hook: where ropes tie on, in the vehicle's own space.</summary>
        public Vector3? TowPoint;
        /// <summary>Set by a trailer frame: where its coupler drops onto a tow hook, in the vehicle's own space.</summary>
        public Vector3? Coupler;
        /// <summary>Set by an earth anchor: the spike that drives into the ground.</summary>
        public Transform Anchor;
        public PhysicsMaterial bodyMaterial;

        public Vector3 ToVehicle(Vector3 local) => part.localPosition + local;

        public Transform Box(string name, Vector3 pos, Vector3 size, Material mat, Vector3 euler = default)
            => Shape(name, PrimitiveType.Cube, pos, size, mat, euler);

        /// <summary>A cylinder: size.x and .z are the diameter, size.y the full length along its own axis.</summary>
        public Transform Cylinder(string name, Vector3 pos, Vector3 size, Material mat, Vector3 euler = default)
            => Shape(name, PrimitiveType.Cylinder, pos, new Vector3(size.x, size.y * 0.5f, size.z), mat, euler);

        Transform Shape(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Vector3 euler)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(part, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        /// <summary>A solid box the world can bump into (part of the vehicle's one physics body).</summary>
        public BoxCollider Solid(string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject("Collider " + name);
            go.transform.SetParent(part, false);
            var c = go.AddComponent<BoxCollider>();
            c.center = center;
            c.size = size;
            c.sharedMaterial = bodyMaterial;
            return c;
        }
    }

    /// <summary>
    /// Builds a working vehicle from a blueprint: every part becomes a child object with its shapes and
    /// colliders, the whole thing is one physics body whose weight and balance are added up from the parts,
    /// and the parts' numbers (engine, axles, tyres) are handed to the driving code.
    /// Same blueprint and seed = same vehicle on every PC.
    /// </summary>
    public static class VehicleFactory
    {
        static PhysicsMaterial bodyMaterial;

        public static PickupTruck Build(Blueprint bp, Vector3 position, Quaternion rotation, int seed = 0)
        {
            var root = new GameObject(bp.name);
            root.SetActive(false);
            root.transform.SetPositionAndRotation(position, rotation);
            root.AddComponent<Rigidbody>();
            var truck = Assemble(root, bp, seed, null);
            if (truck == null) { Object.Destroy(root); return null; }
            root.SetActive(true);
            // Land on its springs rather than drop onto them.
            truck.SetDownOnFirstStep();
            return truck;
        }

        /// <summary>
        /// Garage: rebuild a vehicle that already exists from a changed blueprint, keeping the same object,
        /// name and driving component, so everything that knows it (co-op, the camera, the player) still does.
        /// Returns false (and leaves the vehicle as it was) if the blueprint can't make a vehicle.
        /// </summary>
        public static bool Rebuild(PickupTruck truck, Blueprint bp)
        {
            if (truck == null || bp == null) return false;
            if (!CanBuild(bp, out string why)) { Debug.LogWarning($"[Parts] {truck.name}: can't rebuild: {why}"); return false; }
            var root = truck.gameObject;
            var assembly = root.GetComponent<VehicleAssembly>();
            int seed = assembly != null ? assembly.seed : 0;
            root.GetComponent<Winch>()?.Release();
            if (root.TryGetComponent(out FuelSystem fuel)) fuel.Keep();
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                var child = root.transform.GetChild(i).gameObject;
                child.SetActive(false);
                child.transform.SetParent(null);
                Object.Destroy(child);
            }
            foreach (var rig in root.GetComponents<SuspensionRig>()) Object.DestroyImmediate(rig);
            foreach (var a in root.GetComponents<EarthAnchor>()) Object.DestroyImmediate(a);
            foreach (var h in root.GetComponents<TrailerHitch>()) h.Strip();
            if (assembly != null) assembly.parts.Clear();
            Assemble(root, bp, seed, truck);
            truck.Reinit();
            return true;
        }


        /// <summary>
        /// A change that only touched beams (one laid, one taken off, one stretched, a joint welded or bolted): make
        /// just those beams again and leave the rest alone, so a hooked winch rope, the wheels and whatever is riding
        /// along are not disturbed. False (nothing changed) if anything else differs: then Rebuild.
        /// </summary>
        public static bool Patch(PickupTruck truck, Blueprint before, Blueprint after)
        {
            if (truck == null || before == null || after == null) return false;
            var assembly = truck.GetComponent<VehicleAssembly>();
            if (assembly == null) return false;
            if (HasDolly(before) != HasDolly(after) || RunsOnDolly(before) != RunsOnDolly(after) || before.paint != after.paint) return false;
            // Everything but the beams must be exactly as it was.
            var others = before.parts.Where(p => !p.IsTube).ToList();
            var othersNow = after.parts.Where(p => !p.IsTube).ToList();
            if (others.Count != othersNow.Count) return false;
            for (int i = 0; i < others.Count; i++)
            {
                PartPlacement a = others[i], b = othersNow[i];
                if (a.id != b.id || a.part != b.part || a.position != b.position || a.turn != b.turn) return false;
            }
            bool Same(PartPlacement a, PartPlacement b) => a.position == b.position && a.end == b.end && a.size == b.size && a.material == b.material && a.welded == b.welded && a.condition == b.condition;
            var gone = before.parts.Where(p => p.IsTube && !after.parts.Exists(q => q.id == p.id && Same(p, q))).Select(p => p.id).ToList();
            var come = after.parts.Where(p => p.IsTube && !before.parts.Exists(q => q.id == p.id && Same(p, q))).ToList();
            if (gone.Exists(id => !assembly.parts.Exists(v => v != null && v.placementId == id))) return false;

            foreach (var id in gone)
            {
                var v = assembly.parts.Find(x => x != null && x.placementId == id);
                assembly.parts.Remove(v);
                v.gameObject.SetActive(false);
                v.transform.SetParent(null);
                Object.Destroy(v.gameObject);
            }
            bodyMaterial ??= new PhysicsMaterial("TruckBody") { dynamicFriction = 0.4f, staticFriction = 0.5f };
            Material paint = PartMaterials.Paint(after.paint);
            foreach (var pl in come)
            {
                var spec = PartCatalog.Get(pl.part);
                var go = new GameObject($"Part: {spec.name}");
                go.transform.SetParent(truck.transform, false);
                go.transform.localPosition = pl.position;
                var vp = go.AddComponent<VehiclePart>();
                vp.partId = spec.id;
                vp.condition = pl.condition >= 0f ? Mathf.Clamp01(pl.condition) : 1f;
                vp.placementId = pl.id;
                Vector3 d = pl.end - pl.position;
                float dia = pl.Diameter;
                vp.wood = pl.IsWood ? dia : 0f;
                vp.massOverride = pl.TubeKg;
                vp.centerOverride = d * 0.5f;
                vp.sizeOverride = new Vector3(Mathf.Abs(d.x) + dia, Mathf.Abs(d.y) + dia, Mathf.Abs(d.z) + dia);
                assembly.parts.Add(vp);
                spec.build?.Invoke(new PartBuild { root = truck.transform, part = go.transform, spec = spec, placement = pl, condition = vp.condition, Paint = paint, bodyMaterial = bodyMaterial });
                Looks.Weathering.Apply(go, vp.condition);
            }
            foreach (var v in assembly.parts) if (v != null) { int i = after.parts.FindIndex(x => x.id == v.placementId); if (i >= 0) v.index = i; }
            assembly.blueprintJson = after.ToJson();
            assembly.ComputeMass(out float mass, out Vector3 com, out Vector3 inertia, out _);
            truck.mass = mass; truck.centerOfMass = com; truck.inertia = inertia;
            truck.ApplyBody();
            if (assembly.parts.Exists(p => p != null && p.IsWood)) { if (!truck.TryGetComponent<WoodStress>(out var ws)) ws = truck.gameObject.AddComponent<WoodStress>(); ws.Forget(); }
            if (assembly.parts.Exists(p => p != null && p.partId == PartIds.Tube)) { if (!truck.TryGetComponent<TackStress>(out var ts)) ts = truck.gameObject.AddComponent<TackStress>(); ts.Forget(); }
            if (RunsOnDolly(after) && after.parts.Exists(p => p.IsTube)) Jig.Under(truck.gameObject, after); else Jig.Remove(truck.gameObject);
            return true;
        }
        /// <summary>A build on the garage dolly: it rolls on the dolly's castors until it has its own two axles and four wheels.</summary>
        public static bool HasDolly(Blueprint bp) => bp.parts.Exists(p => PartIds.IsDolly(p.part));
        /// <summary>The dolly that holds a build up until it has wheels is hidden: you start from an empty stand, not a yellow frame.</summary>
        public static bool HiddenDolly = true;

        /// <summary>
        /// Its own running gear (not the dolly's) is complete: every axle has a wheel at each end, and there are two or
        /// more axles, or one with a tow tongue (a one-axle trailer, which rests on its tongue when it's unhitched).
        /// </summary>
        public static bool OwnGearComplete(Blueprint bp) => GearOf(bp, false, out _);

        /// <summary>Count one set of running gear (its own, or the dolly's) and say what's missing, or null.</summary>
        static bool GearOf(Blueprint bp, bool dolly, out string why)
        {
            int axles = 0, wheels = 0, ends = 0; bool tongue = false;
            foreach (var p in bp.parts)
            {
                var s = PartCatalog.Get(p.part);
                if (s == null) continue;
                if (s.id == PartIds.TowTongue) tongue = true;
                if (PartIds.IsDolly(p.part) != dolly) continue;
                if (s.kind == PartKind.Axle) { axles++; ends += s.axle != null && s.axle.single ? 1 : 2; }
                if (s.kind == PartKind.Wheel) wheels++;
            }
            why = axles == 0 ? "needs an axle" : axles == 1 && !tongue && !dolly ? "needs a second axle (or a tow tongue, for a one-axle trailer)"
                : wheels < ends ? $"needs a wheel on each axle end ({wheels} of {ends})"
                : ends < (tongue ? 2 : 3) && !dolly ? "needs a third wheel to stand up" : null;
            return why == null;
        }

        /// <summary>Still sitting on the dolly: its own axles and wheels are only along for the ride.</summary>
        public static bool RunsOnDolly(Blueprint bp) => HasDolly(bp) && !OwnGearComplete(bp);

        /// <summary>A finished machine: nothing left to add and no wheels of its own, so it sits on its frame (see PickupTruck.Skids).</summary>
        public static bool OnSkids(Blueprint bp) => HasDolly(bp) && bp.parts.Exists(p => p.IsTube)
            && Offroad.Building.BuildGuide.Purpose(bp) == Offroad.Building.BuildPurpose.Machine && Offroad.Building.BuildGuide.Next(bp) == null;

        /// <summary>Whether a blueprint makes something that can stand on its wheels.</summary>
        public static bool CanBuild(Blueprint bp, out string why) => GearOf(bp, RunsOnDolly(bp), out why);

        static PickupTruck Assemble(GameObject root, Blueprint bp, int seed, PickupTruck truck)
        {
            bodyMaterial ??= new PhysicsMaterial("TruckBody") { dynamicFriction = 0.4f, staticFriction = 0.5f };
            var assembly = root.GetComponent<VehicleAssembly>() ?? root.AddComponent<VehicleAssembly>();
            assembly.blueprintJson = bp.ToJson();
            assembly.seed = seed;
            Material paint = PartMaterials.Paint(bp.paint);

            var placedAxles = new List<(PartSpec spec, VehiclePart part)>();
            var placedWheels = new List<(PartSpec spec, VehiclePart part)>();
            float ridingLow = float.PositiveInfinity;   // the lowest point of wheels just along for the ride on the dolly
            var placedSprings = new List<(PartSpec spec, VehiclePart part)>();
            EngineStats engine = null;
            VehiclePart enginePart = null;
            Vector3? winchHook = null, towPoint = null, coupler = null;
            Transform anchorSpike = null;
            uint rng = Hash((uint)seed ^ Hash(bp.name));
            bool hasDolly = HasDolly(bp), onDolly = RunsOnDolly(bp);
            bool skids = onDolly && OnSkids(bp);

            for (int i = 0; i < bp.parts.Count; i++)
            {
                var pl = bp.parts[i];
                var spec = PartCatalog.Get(pl.part);
                if (spec == null) { Debug.LogWarning($"[Parts] {bp.name}: unknown part '{pl.part}', left off"); continue; }
                // On the garage dolly: once its own wheels are all on, the dolly is gone; until then its own
                // axles, wheels and springs just sit on it (shown, weighed, not used).
                if (hasDolly && !onDolly && PartIds.IsDolly(pl.part)) continue;
                bool riding = onDolly && !PartIds.IsDolly(pl.part) && (spec.kind == PartKind.Axle || spec.kind == PartKind.Wheel || spec.kind == PartKind.Springs);
                if (riding && spec.kind == PartKind.Wheel && spec.wheel != null) ridingLow = Mathf.Min(ridingLow, pl.position.y);   // a wheel part's origin is its tyre's bottom
                rng = Hash(rng + (uint)i * 7919u);
                float condition = pl.condition >= 0f ? Mathf.Clamp01(pl.condition)
                                  : Mathf.Lerp(bp.wornMin, bp.wornMax, (rng & 0xFFFF) / 65535f);

                var go = new GameObject($"Part: {spec.name}");
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = pl.position;
                if (!pl.IsTube && pl.turn != Vector3.zero) go.transform.localRotation = Quaternion.Euler(pl.turn);
                var vp = go.AddComponent<VehiclePart>();
                vp.partId = spec.id;
                vp.condition = condition;
                vp.index = i;
                vp.placementId = pl.id;
                if (pl.IsTube)
                {
                    Vector3 d = pl.end - pl.position;
                    float dia = pl.Diameter;
                    vp.wood = pl.IsWood ? dia : 0f;
                    vp.massOverride = pl.TubeKg;
                    vp.centerOverride = d * 0.5f;
                    vp.sizeOverride = new Vector3(Mathf.Abs(d.x) + dia, Mathf.Abs(d.y) + dia, Mathf.Abs(d.z) + dia);
                }
                assembly.parts.Add(vp);

                if (riding)
                {
                    var look = Offroad.Salvage.PartLooks.Make(spec.id, condition);
                    foreach (var c in look.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                    look.transform.SetParent(go.transform, false);
                    look.transform.localPosition = Vector3.zero;
                    continue;
                }
                var build = new PartBuild { root = root.transform, part = go.transform, spec = spec, placement = pl, condition = condition, Paint = paint, bodyMaterial = bodyMaterial };
                spec.build?.Invoke(build);
                // On skids the hidden stand isn't under it any more: it rests on its own frame.
                if (skids && PartIds.IsDolly(pl.part)) foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                // An axle fitted to its frame is drawn at its own width (its look is made at the catalogue width).
                if (spec.kind == PartKind.Axle && pl.size > 0f && spec.axle != null && spec.axle.track > 0f) go.transform.localScale = new Vector3(pl.size / spec.axle.track, 1f, 1f);
                Looks.Weathering.Apply(go, condition);
                if (build.WinchHook.HasValue) winchHook = build.WinchHook;
                if (build.TowPoint.HasValue) towPoint = build.TowPoint;
                if (build.Coupler.HasValue) coupler = build.Coupler;
                if (build.Anchor != null) anchorSpike = build.Anchor;

                switch (spec.kind)
                {
                    case PartKind.Axle: placedAxles.Add((spec, vp)); break;
                    case PartKind.Wheel: placedWheels.Add((spec, vp)); break;
                    case PartKind.Springs: placedSprings.Add((spec, vp)); break;
                    case PartKind.Engine: engine = spec.engine; enginePart = vp; break;
                }
            }

            bool fresh = truck == null;
            if (fresh) truck = root.AddComponent<PickupTruck>();
            truck.frontLeft = truck.frontRight = truck.rearLeft = truck.rearRight = null; truck.builtWheels = null; truck.handbrakeTorque = 0f;
            truck.displayName = bp.displayName;
            truck.isTrailer = coupler.HasValue;
            truck.tuningKey = truck.isTrailer ? "trailer." : "micro.";
            truck.bodyWidth = 0f; truck.bodyLength = 0f;

            // ---- Wheels: each one goes on the axle nearest it; any number of axles, any number of wheels ----
            // Front and back go by which axle is further forward, not which side of the middle it sits on: two axles both
            // towards the back are still a front and a rear.
            float zHi = float.MinValue, zLo = float.MaxValue;
            foreach (var a in placedAxles) { float z = a.part.transform.localPosition.z; zHi = Mathf.Max(zHi, z); zLo = Mathf.Min(zLo, z); }
            float zMid = (zHi + zLo) * 0.5f;
            // What steers and drives comes from the axles themselves. A steering axle that's also driven is driven in 4x4
            // only (like a part-time front axle); a plain driven one always. With nothing marked (a dolly, a trailer), the
            // front-most axle steers and the rear-most is "driven" (it has no engine to turn it anyway).
            bool anySteer = placedAxles.Exists(a => a.spec.axle.steering), anyDrive = placedAxles.Exists(a => a.spec.axle.driven && !a.spec.axle.steering);
            bool anyDriveAtAll = placedAxles.Exists(a => a.spec.axle.driven);
            var rig = root.AddComponent<SuspensionRig>();
            var built = new List<RaycastWheel>();
            float frontBrake = 0f, rearBrake = 0f;
            foreach (var (wspec, wpart) in placedWheels)
            {
                (PartSpec spec, VehiclePart part) axle = default;
                int axleNo = -1;
                float best = float.MaxValue;
                for (int ai = 0; ai < placedAxles.Count; ai++)
                {
                    var a = placedAxles[ai];
                    float d = Mathf.Abs(a.part.transform.localPosition.z - wpart.transform.localPosition.z);
                    if (d < best) { best = d; axle = a; axleNo = ai; }
                }
                if (axle.spec == null) { Debug.LogWarning($"[Parts] {bp.name}: a wheel has no axle to sit on"); continue; }
                AxleStats sprung = WithSprings(axle.spec.axle, axle.part.transform.localPosition.z, placedSprings);
                var wheel = MakeWheel(root.transform, wspec, wpart, sprung, axle.part.condition);
                float az = axle.part.transform.localPosition.z;
                bool front = zHi > zLo ? az > zMid : az > 0f;
                bool left = wpart.transform.localPosition.x < 0f;
                var st = axle.spec.axle;
                wheel.front = front; wheel.left = left; wheel.axle = axleNo;
                wheel.steers = anySteer ? st.steering : az >= zHi - 0.01f;
                if (anyDrive) { wheel.driven = st.driven && !st.steering; wheel.fourWdDriven = st.driven && st.steering; }
                else if (anyDriveAtAll) { wheel.driven = st.driven; wheel.fourWdDriven = false; }
                else { wheel.driven = az <= zLo + 0.01f; wheel.fourWdDriven = !wheel.driven; }
                built.Add(wheel);
                if (front && left && truck.frontLeft == null) truck.frontLeft = wheel;
                else if (front && !left && truck.frontRight == null) truck.frontRight = wheel;
                else if (!front && left && truck.rearLeft == null) truck.rearLeft = wheel;
                else if (!front && !left && truck.rearRight == null) truck.rearRight = wheel;
                if (!PartIds.IsDolly(axle.spec.id)) rig.Add(wheel, sprung, front, left);   // the hidden dolly shows nothing
                if (front) { truck.frontAntiRoll = st.antiRoll; frontBrake = wheel.maxBrakeTorque; }
                else { truck.rearAntiRoll = st.antiRoll; rearBrake = wheel.maxBrakeTorque; if (st.handbrake) truck.handbrakeTorque = st.brakeTorque * 1.4f; }
                truck.stockTyreSize = truck.tyreSize = wspec.wheel.tyreSize;
                truck.tyreTread = wspec.wheel.tyreTread;
                wheel.ownTread = wspec.wheel.tyreTread; truck.ownTyres = true;
                truck.tyrePressureKPa = wspec.wheel.pressureKPa;
            }
            if (built.Count < 2)
            {
                Debug.LogError($"[Parts] {bp.name}: needs at least one axle with two wheels to roll");
                return null;
            }
            // The four named wheels stay filled (the dev menu and old code read them), with whatever's nearest.
            truck.frontLeft ??= truck.frontRight ?? built[0]; truck.frontRight ??= truck.frontLeft;
            truck.rearLeft ??= truck.rearRight ?? truck.frontLeft; truck.rearRight ??= truck.rearLeft;
            truck.builtWheels = built.ToArray();
            // On the (hidden) dolly, its own wheels must never hang below what holds it up, or they sink into the
            // ground: the dolly's castors stand tall enough to keep them clear.
            if (onDolly && !float.IsPositiveInfinity(ridingLow))
                foreach (var w in built)
                {
                    float bottom = w.transform.parent.localPosition.y + w.transform.localPosition.y - w.travel - w.radius;
                    float drop = bottom - (ridingLow - 0.06f);
                    if (drop > 0f) w.transform.localPosition += Vector3.down * drop;
                }
            float fb = frontBrake > 0f ? frontBrake : rearBrake, rbk = rearBrake > 0f ? rearBrake : frontBrake;
            truck.brakeFrontShare = fb + rbk > 0f ? fb / (fb + rbk) : 0.5f;

            // ---- Engine and gearbox ----
            // The power source. Today that is a petrol engine; other kinds (air, hydraulic, wind) are meant
            // to plug in here later as their own part kinds feeding the same drive numbers.
            truck.engineTorqueScale = 1f;
            if (engine != null)
            {
                float worn = Mathf.Lerp(engine.wornPowerMin, 1f, enginePart.condition);
                truck.torqueRpm = (float[])engine.torqueRpm.Clone();
                truck.torqueNm = (float[])engine.torqueNm.Clone();
                for (int i = 0; i < truck.torqueNm.Length; i++) truck.torqueNm[i] *= worn;
                truck.idleRpm = engine.idleRpm;
                truck.redlineRpm = engine.redlineRpm;
                truck.stallRpm = engine.stallRpm;
                truck.stallTorqueRatio = engine.stallTorqueRatio;
                truck.engineBraking = engine.engineBraking;
                truck.gearRatios = (float[])engine.gearRatios.Clone();
                truck.reverseRatio = engine.reverseRatio;
                truck.finalDrive = engine.finalDrive;
                truck.lowRangeRatio = engine.lowRangeRatio;
                truck.drivelineEfficiency = engine.drivelineEfficiency;
                truck.maxGearInLow = Mathf.Min(truck.maxGearInLow, truck.gearRatios.Length);
            }
            else { truck.engineTorqueScale = 0f; truck.engineBraking = 0f; }   // no engine: it rolls, nothing more

            // ---- Weight and balance, added up from the parts ----
            assembly.ComputeMass(out float mass, out Vector3 com, out Vector3 inertia, out Bounds box);
            truck.mass = mass;
            truck.centerOfMass = com;
            truck.inertia = inertia;
            truck.bodyWidth = box.size.x;
            truck.bodyLength = box.size.z;
            truck.dragArea = 0.5f * box.size.x * Mathf.Max(1f, box.max.y - 0.3f);
            if (!onDolly && bp.parts.Exists(p => p.IsTube)) FitSprings(root.transform, built, mass, com);

            if (assembly.parts.Exists(p => p.IsWood))
            {
                if (!root.TryGetComponent<WoodStress>(out var stress)) stress = root.AddComponent<WoodStress>();
                stress.Forget();
            }

            if (assembly.parts.Exists(p => p.partId == PartIds.Tube))
            {
                if (!root.TryGetComponent<TackStress>(out var tacks)) tacks = root.AddComponent<TackStress>();
                tacks.Forget();
            }

            FuelSystem.On(truck);

            // ---- Winch and tow point ----
            // Every vehicle has a winch component (it is also how ropes find things to tie to); without a
            // winch part its own rope is 0 m long.
            {
                var w = root.GetComponent<Winch>() ?? root.AddComponent<Winch>();
                w.hookPoint = winchHook ?? coupler ?? new Vector3(0f, 0.45f, box.max.z);
                w.maxLength = winchHook.HasValue ? 40f : 0f;
                w.rearTiePoint = towPoint ?? new Vector3(0f, 0.45f, box.min.z);
            }

            // ---- Trailer coupler and earth anchor ----
            var hitch = root.GetComponent<TrailerHitch>();
            if (coupler.HasValue) { if (hitch == null) hitch = root.AddComponent<TrailerHitch>(); hitch.coupler = coupler.Value; }
            else if (hitch != null) Object.DestroyImmediate(hitch);
            if (anchorSpike != null) root.AddComponent<EarthAnchor>().spike = anchorSpike;

            // A finished machine (a winch or tool, no wheels of its own) comes off the jig and rests on its frame.
            truck.Skids = skids;
            truck.Locked = onDolly && !truck.Skids;
            // On the jig, you can see what holds it up: stands under the corners of its frame. Off it, they go.
            if (onDolly && !truck.Skids && bp.parts.Exists(p => p.IsTube)) Jig.Under(root, bp); else Jig.Remove(root);
            // A drawn frame: tell the rig where each axle really clamps, so springs and straps hang from those beams.
            if (bp.parts.Exists(p => p.IsTube))
                foreach (var ax in bp.parts)
                    if (!PartIds.IsDolly(ax.part) && PartCatalog.Get(ax.part)?.kind == PartKind.Axle)
                        rig.FrameClamps.Add((ax.position.z, Offroad.Building.BuildRules.Rails(bp, ax.position.z), ax.part.StartsWith("axle.rod")));
            rig.Build(paint);
            Debug.Log($"[Parts] built {bp.name}: {assembly.parts.Count} parts, {mass:0} kg, balance {com.z:0.00} m forward, {com.y:0.00} m up");
            Offroad.Look.VehicleDirt.On(truck);
            return truck;
        }

        /// <summary>
        /// A hand-built frame is often light at one end (an engine at the back, nothing at the front). Springs made for
        /// a heavier load then hardly sag at that end, so the wheels there skip off the ground at every lean and the
        /// buggy skitters and won't steer. Soften any corner that sags less than about half its travel under its share
        /// of the weight, and its shocks with it, so every wheel stays on the ground. Only ever softer, never stiffer.
        /// </summary>
        static void FitSprings(Transform root, List<RaycastWheel> wheels, float mass, Vector3 com)
        {
            if (wheels.Count < 2 || mass <= 0f) return;
            float zHi = float.MinValue, zLo = float.MaxValue;
            foreach (var w in wheels) { float z = root.InverseTransformPoint(w.transform.position).z; zHi = Mathf.Max(zHi, z); zLo = Mathf.Min(zLo, z); }
            float mid = (zHi + zLo) * 0.5f;
            int nFront = 0, nRear = 0;
            foreach (var w in wheels) if (zHi - zLo < 0.1f || root.InverseTransformPoint(w.transform.position).z >= mid) nFront++; else nRear++;
            float frontShare = zHi - zLo < 0.1f || nRear == 0 ? 1f : Mathf.Clamp((com.z - zLo) / (zHi - zLo), 0.15f, 0.85f);
            float weight = mass * -Physics.gravity.y;
            foreach (var w in wheels)
            {
                bool front = zHi - zLo < 0.1f || nRear == 0 || root.InverseTransformPoint(w.transform.position).z >= mid;
                float load = weight * (front ? frontShare / Mathf.Max(1, nFront) : (1f - frontShare) / Mathf.Max(1, nRear));
                float want = load / (0.45f * Mathf.Max(w.travel, 0.02f));
                if (w.springRate > want)
                {
                    float k = Mathf.Sqrt(want / w.springRate);
                    w.springRate = want;
                    w.bumpDamping *= k;
                    w.reboundDamping *= k;
                }
                // Shocks no firmer than this corner's weight can work: past about critical damping a light corner can't
                // push its wheel back down fast enough after each lean, and it hops (a factory truck sits near 0.5).
                float critical = 2f * Mathf.Sqrt(w.springRate * load / -Physics.gravity.y);
                w.bumpDamping = Mathf.Min(w.bumpDamping, 0.6f * critical);
                w.reboundDamping = Mathf.Min(w.reboundDamping, 0.9f * critical);
            }
        }

        /// <summary>The axle as its springs make it: an axle with no springs sits low and stiff on its bump stops.</summary>
        static AxleStats WithSprings(AxleStats axle, float axleZ, List<(PartSpec spec, VehiclePart part)> springs)
        {
            SpringStats s = null;
            foreach (var (spec, part) in springs)
                if (Mathf.Abs(part.transform.localPosition.z - axleZ) < 0.3f) s = spec.springs;
            var a = axle.Copy();
            if (s == null)
            {
                // No springs: only the tyres and the frame give, but never so little that a wheel skips off every bump.
                a.springRate *= 0.3f; a.travel = Mathf.Max(a.travel * 0.35f, 0.08f); a.mountY -= 0.05f;   // the rod rocks in its mounts: enough give that a lean doesn't lift a wheel
                return a;
            }
            a.springRate *= s.rateScale;
            a.travel *= s.travelScale;
            a.bumpDamping *= s.dampingScale;
            a.reboundDamping *= s.dampingScale;
            a.mountY += s.lift;
            return a;
        }

        static RaycastWheel MakeWheel(Transform root, PartSpec wspec, VehiclePart wpart, AxleStats axle, float axleCondition)
        {
            var size = TyreCatalog.Sizes[Mathf.Clamp(wspec.wheel.tyreSize, 0, TyreCatalog.Sizes.Length - 1)];
            float r = size.Radius, width = size.Width;
            Vector3 hub = wpart.transform.localPosition;
            var mount = new GameObject(hub.z > 0f ? (hub.x < 0f ? "WheelFL" : "WheelFR") : (hub.x < 0f ? "WheelRL" : "WheelRR"));
            mount.transform.SetParent(wpart.transform, false);
            mount.transform.localPosition = new Vector3(0f, axle.mountY, 0f);
            var w = mount.AddComponent<RaycastWheel>();
            w.radius = r;
            w.width = width;
            w.inertia = wspec.wheel.spinInertia;
            w.travel = axle.travel;
            w.springRate = axle.springRate;
            float damp = Mathf.Lerp(axle.wornDampingMin, 1f, axleCondition);
            w.bumpDamping = axle.bumpDamping * damp;
            w.reboundDamping = axle.reboundDamping * damp;
            w.maxBrakeTorque = axle.brakeTorque;
            w.hasHandbrake = axle.handbrake;
            w.flatPatchLength = 0.11f;

            var pivot = new GameObject("Visual");
            pivot.transform.SetParent(mount.transform, false);
            w.visual = pivot.transform;
            float outward = Mathf.Sign(hub.x);
            if (wspec.id == PartIds.WheelWood)
            {
                w.outOfRound = Mathf.Lerp(0.022f, 0.011f, wpart.condition);
                var look = Offroad.Salvage.PartLooks.Make(wspec.id, wpart.condition);
                foreach (var c in look.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                look.transform.SetParent(pivot.transform, false);
                look.transform.localPosition = new Vector3(0f, -r, 0f);
                return w;
            }
            // Real wheels get the same tyre and rim as the loose one (tread, sidewall, nuts); the dolly's castors stay plain.
            if (!PartIds.IsDolly(wspec.id)) { Looks.WheelLooks.Fit(pivot.transform, wspec, wpart.condition, outward); return w; }
            if (HiddenDolly) return w;   // a new build starts from nothing: what holds it up is out of sight
            Prim(pivot.transform, "Tyre", PrimitiveType.Cylinder, Vector3.zero, new Vector3(r * 2f, width * 0.5f, r * 2f), PartMaterials.Rubber, new Vector3(0, 0, 90f));
            Prim(pivot.transform, "Rim", PrimitiveType.Cylinder, new Vector3(outward * 0.012f, 0, 0), new Vector3(r * 1.25f, width * 0.5f + 0.004f, r * 1.25f), PartMaterials.SteelWheel, new Vector3(0, 0, 90f));
            Prim(pivot.transform, "Cap", PrimitiveType.Cylinder, new Vector3(outward * 0.02f, 0, 0), new Vector3(r * 0.45f, width * 0.5f + 0.008f, r * 0.45f), PartMaterials.Metal, new Vector3(0, 0, 90f));
            for (int i = 0; i < 4; i++)
                Prim(pivot.transform, "Hole" + i, PrimitiveType.Cube, Quaternion.Euler(i * 90f, 0, 0) * new Vector3(outward * (width * 0.5f + 0.006f), 0, r * 0.42f),
                     new Vector3(0.01f, r * 0.18f, r * 0.12f), PartMaterials.Black, Vector3.zero);
            return w;
        }

        internal static Transform Prim(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Vector3 euler)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        /// <summary>A small integer hash: same input, same output on every PC (unlike some random number generators).</summary>
        internal static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16;
            return x;
        }

        internal static uint Hash(string s)
        {
            uint h = 2166136261u;
            foreach (char c in s) { h ^= c; h *= 16777619u; }
            return h;
        }
    }
}
