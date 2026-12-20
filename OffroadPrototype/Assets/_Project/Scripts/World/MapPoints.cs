using System.Collections.Generic;
using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// Named places on the current map: teleport spots for the dev menu, and labelled areas the HUD
    /// shows while you drive through them. A map fills these in when it loads.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class MapPoints
    {
        public struct Teleport
        {
            public string group, name;
            public Vector3 position;
            /// <summary>Heading in degrees, 0 = north (+z), 90 = east.</summary>
            public float yaw;
        }

        public struct Area
        {
            public string name, note;
            public Rect rect;          // x,z in metres
            public int priority;       // higher wins where areas overlap
        }

        static readonly List<Teleport> teleports = new List<Teleport>();
        static readonly List<Area> areas = new List<Area>();

        public static IReadOnlyList<Teleport> Teleports => teleports;
        public static IReadOnlyList<Area> Areas => areas;

        public static void Clear() { teleports.Clear(); areas.Clear(); }

        public static void AddTeleport(string group, string name, float x, float z, float yaw) =>
            teleports.Add(new Teleport { group = group, name = name, position = new Vector3(x, 0f, z), yaw = yaw });

        public static void AddArea(string name, string note, float x0, float z0, float x1, float z1, int priority = 0) =>
            areas.Add(new Area { name = name, note = note, rect = Rect.MinMaxRect(x0, z0, x1, z1), priority = priority });

        public static void RemoveArea(string name) => areas.RemoveAll(a => a.name == name);

        /// <summary>The labelled area at a point, if any.</summary>
        public static bool AreaAt(Vector3 p, out Area found)
        {
            found = default;
            bool any = false;
            foreach (var a in areas)
            {
                if (!a.rect.Contains(new Vector2(p.x, p.z))) continue;
                if (!any || a.priority > found.priority) { found = a; any = true; }
            }
            return any;
        }
    }
}
