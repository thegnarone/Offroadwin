using System.Collections.Generic;
using Offroad.Audio;
using Offroad.Crafting;
using Offroad.Player;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;

namespace Offroad.Salvage
{
    // Petrol by hand. Carry a jerry can and hold the button: at the town pump it fills, beside a vehicle it pours in, beside a
    // wreck you suck out whatever was left in it (now and then you get a mouthful). The other button draws fuel back out of a
    // vehicle into the can. With empty hands, hold the button by a leak and you plug it with a stick.
    public partial class SalvageHands
    {
        const float PumpRate = 2.2f, PourRate = 1.1f, SiphonRate = 0.6f, PlugSeconds = 2f;

        /// <summary>Petrol taken out of each wreck so far, litres (saved).</summary>
        public static readonly Dictionary<int, float> Drained = new Dictionary<int, float>();

        enum FuelJob { None, Fill, Pour, Siphon, Draw, Plug }
        FuelJob fuelJob;
        Wreck fuelWreck; PickupTruck fuelTruck;
        FuelSystem.Hole fuelHole; FuelSystem leaky; Vector3 leakAt;
        float plug, cough, glug;
        bool siphoning;

        static bool IsCan(LoosePart lp) => lp != null && lp.partId == Crafted.Can;

        /// <summary>What a wreck still had in its tank when you found it: the same on every PC. 0 for piles of scrap.</summary>
        public static float LeftIn(Wreck w)
        {
            bool car = false;
            foreach (var p in w.points) { var k = PartCatalog.Get(p.partId)?.kind; if (k == PartKind.Wheel || k == PartKind.Engine) { car = true; break; } }
            if (!car) return 0f;
            float had = VehicleFactory.Hash((uint)w.index * 977u + 13u) % 100 / 100f * 9f;
            Drained.TryGetValue(w.index, out float gone);
            return Mathf.Max(0f, (had < 1.5f ? 0f : had) - gone);
        }

        static bool AtPump(Vector3 p)
        {
            foreach (var at in SandboxTown.Pumps) if (Vector3.Distance(p, at) < 2.2f) return true;
            return false;
        }

        /// <summary>What petrol job there is here, for what's in your hands.</summary>
        void AimFuel(OnFootPlayer me)
        {
            fuelJob = FuelJob.None; fuelWreck = null; fuelTruck = null; fuelHole = null;
            if (!FuelSystem.Needed) return;
            Vector3 at = me.transform.position + Vector3.up * 0.8f;
            if (Carrying == null)
            {
                float reach = 1.5f;
                var sw = VehicleSwitcher.Instance;
                foreach (var v in sw.Vehicles)
                {
                    if (v == null || !v.TryGetComponent(out FuelSystem f) || !f.Leaking) continue;
                    var h = f.HoleNear(at, reach, out Vector3 where);
                    if (h != null) { fuelHole = h; leaky = f; leakAt = where; reach = Vector3.Distance(where, at); fuelJob = FuelJob.Plug; }
                }
                return;
            }
            if (!IsCan(Carrying)) return;
            if (AtPump(at)) { fuelJob = FuelJob.Fill; return; }
            float best = 1.7f;
            foreach (var v in VehicleSwitcher.Instance.Vehicles)
            {
                if (v == null || !v.gameObject.activeInHierarchy) continue;
                float d = Vector3.Distance(at, VehicleSwitcher.VehicleBounds(v).ClosestPoint(at));
                if (d < best && FuelSystem.On(v).Capacity > 0f) { best = d; fuelTruck = v; fuelJob = FuelJob.Pour; }
            }
            if (fuelTruck != null) return;
            best = 3.2f;
            foreach (var w in Wreck.All)
            {
                float d = Vector3.Distance(at, w.transform.position);
                if (d < best && LeftIn(w) > 0f) { best = d; fuelWreck = w; fuelJob = FuelJob.Siphon; }
            }
        }

        /// <summary>Petrol work this frame. True if the button was used here.</summary>
        bool FuelUpdate(OnFootPlayer me, InputReader input, float dt)
        {
            AimFuel(me);
            cough -= dt;
            bool go = input.Primary, back = input.Secondary;
            if (fuelJob == FuelJob.None || (!go && !(back && fuelTruck != null))) { plug = 0f; siphoning = false; return false; }
            if (cough > 0f) return true;
            working = true;
            if (fuelJob == FuelJob.Plug)
            {
                plug += dt / PlugSeconds;
                if (plug < 1f) return true;
                plug = 0f;
                fuelHole.plugged = true;
                FuelSystem.TellState(leaky.GetComponent<PickupTruck>());
                Sfx.At("thud", leakAt, 0.5f, 1.5f);
                Notice.Show("Plugged it with a stick. It'll do");
                return true;
            }
            var can = Carrying;
            float room = Crafted.CanLitres - can.amount, moved = 0f;
            switch (fuelJob)
            {
                case FuelJob.Fill: moved = Mathf.Min(room, PumpRate * dt); can.amount += moved; break;
                case FuelJob.Pour:
                    var f = FuelSystem.On(fuelTruck);
                    if (go) { moved = Mathf.Min(can.amount, PourRate * dt, f.Capacity - f.Litres); can.amount -= moved; FuelSystem.Change(fuelTruck, moved); }
                    else { moved = Mathf.Min(room, SiphonRate * dt, f.Litres); can.amount += moved; FuelSystem.Change(fuelTruck, -moved); }
                    break;
                case FuelJob.Siphon:
                    if (!siphoning)
                    {
                        siphoning = true;
                        if (Random.value < 0.25f) { cough = 2.2f; Sfx.At("splash", me.transform.position + Vector3.up * 1.6f, 0.6f, 1.6f); Notice.Show("Bleurgh! A mouthful of petrol"); return true; }
                    }
                    moved = Mathf.Min(room, SiphonRate * dt, LeftIn(fuelWreck));
                    can.amount += moved;
                    Drained.TryGetValue(fuelWreck.index, out float gone);
                    Drained[fuelWreck.index] = gone + moved;
                    break;
            }
            if (moved <= 0f) { working = false; return true; }
            Crafted.WeighCan(can);
            glug -= dt;
            if (glug <= 0f) { glug = 0.45f; Sfx.At("splash", can.Centre, 0.3f, Random.Range(1.5f, 1.8f)); FuelSystem.TellCan(can); }
            return true;
        }

        string FuelText(out float bar)
        {
            bar = -1f;
            if (fuelJob == FuelJob.Plug) { if (plug > 0f) bar = plug; return $"The fuel tank is leaking\nHold {Hold}: plug it with a stick"; }
            if (!IsCan(Carrying)) return null;
            string can = $"Jerry can, {Carrying.amount:0.0} of {Crafted.CanLitres:0} litres";
            string other = InputReader.Button("right click", "LB", "L");
            switch (fuelJob)
            {
                case FuelJob.Fill: bar = Carrying.amount / Crafted.CanLitres; return $"{can}\nHold {Hold}: fill it up";
                case FuelJob.Pour:
                    var f = FuelSystem.On(fuelTruck);
                    bar = f.Litres / Mathf.Max(f.Capacity, 0.01f);
                    return $"{can}.   {fuelTruck.displayName}: {f.Litres:0.0} of {f.Capacity:0} litres\nHold {Hold}: pour it in.   Hold {other}: draw some out.   {Use}  put it down";
                case FuelJob.Siphon: bar = Carrying.amount / Crafted.CanLitres; return $"{can}.   There's about {Mathf.Ceil(LeftIn(fuelWreck)):0} litres in this old tank\nHold {Hold}: suck it out with a hose";
            }
            return $"{can}\nHold {Hold} beside a vehicle to pour.   {Use}  put it down";
        }
    }
}
