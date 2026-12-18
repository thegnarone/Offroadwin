using System.Collections.Generic;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// The build card's words: how the build will do, in plain language, and a checklist of what stops it
    /// working ("won't work because") or will make it hard work ("watch out"). It only ever warns: Test still
    /// works on a bad build, so you can watch it fail.
    /// </summary>
    public static class BuildCard
    {
        public struct Check
        {
            /// <summary>True: it won't work at all. False: it works, but badly.</summary>
            public bool blocking;
            public string text;
            public Check(bool blocking, string text) { this.blocking = blocking; this.text = text; }
            public override string ToString() => (blocking ? "won't work: " : "watch out: ") + text;
        }

        /// <summary>Grip in words: on hard ground and in soft ground.</summary>
        public static string Grip(TyreTread t)
        {
            if (t == null) return "none";
            string road = t.dryGrip >= 1.05f ? "great" : t.dryGrip >= 0.95f ? "good" : "fair";
            string soft = t.softBite >= 1.3f ? "great" : t.softBite >= 1.1f ? "good" : t.softBite >= 0.9f ? "fair" : "poor";
            return $"road {road}, mud {soft}";
        }

        /// <summary>Share of the weight on the front wheels, 0..1.</summary>
        public static float FrontShare(PickupTruck t)
        {
            if (t == null || t.frontLeft == null) return 0.5f;
            float az = Mathf.Abs(t.frontLeft.transform.parent.localPosition.z);
            return az < 0.01f ? 0.5f : Mathf.Clamp01((t.centerOfMass.z + az) / (2f * az));
        }

        /// <summary>
        /// What's wrong with the build. `loose` is how many parts aren't fully bolted down, `wheelsOff` how many
        /// wheels are off their hubs (both come from the garage, which tracks the bolting).
        /// </summary>
        public static List<Check> Problems(PickupTruck t, Blueprint b, int loose, int wheelsOff, float peakHp)
        {
            var list = new List<Check>();
            if (b == null) return list;
            bool trailer = t != null && t.isTrailer;
            int wheels = 0, engines = 0, seats = 0, shafts = 0;
            var worn = new List<string>();
            foreach (var p in b.parts)
            {
                var s = PartCatalog.Get(p.part);
                if (s == null) continue;
                switch (s.kind)
                {
                    case PartKind.Wheel: wheels++; break;
                    case PartKind.Engine: engines++; break;
                    case PartKind.Seat: seats++; break;
                    case PartKind.Driveshaft: shafts++; break;
                }
                if (p.condition >= 0f && p.condition < 0.3f && !worn.Contains(s.name)) worn.Add(s.name);
            }

            if (!trailer)
            {
                if (engines == 0) list.Add(new Check(true, "No engine: nothing turns the wheels"));
                else if (shafts == 0) list.Add(new Check(true, "No driveshaft: the engine can't reach the wheels"));
                if (seats == 0) list.Add(new Check(true, "No seat: nowhere to drive it from"));
            }
            if (wheels < 4) list.Add(new Check(true, $"Needs 4 wheels, has {wheels}"));
            else if (wheelsOff > 0) list.Add(new Check(true, wheelsOff == 1 ? "A wheel is off its hub" : $"{wheelsOff} wheels are off their hubs"));
            int otherLoose = Mathf.Max(0, loose - wheelsOff);
            if (otherLoose > 0) list.Add(new Check(true, otherLoose == 1 ? "A part isn't bolted down (orange)" : $"{otherLoose} parts aren't bolted down (orange)"));

            if (t != null)
            {
                float perTonne = peakHp / Mathf.Max(0.1f, t.mass / 1000f);
                if (!trailer && engines > 0 && peakHp > 1f && perTonne < 40f) list.Add(new Check(false, "Heavy for its engine: slow up hills"));
                float front = FrontShare(t);
                if (front > 0.7f) list.Add(new Check(false, "Nose-heavy: digs in on soft ground"));
                else if (front < 0.3f) list.Add(new Check(false, "Tail-heavy: the front lifts on climbs"));
            }
            foreach (var n in worn) list.Add(new Check(false, $"{n} is junk: it won't last"));
            return list;
        }
    }
}
