using System;
using System.Collections.Generic;
using Offroad.Wilderness;
using UnityEngine;

namespace Offroad.Saving
{
    /// <summary>
    /// Everything about your game except the ground itself (that's packed separately, see GroundSave). The map builds
    /// itself the same way every time, so this only lists what's different from a fresh one.
    /// </summary>
    [Serializable]
    public class SaveData
    {
        /// <summary>The layout of this file.</summary>
        public int version = 2;
        /// <summary>Which map it was played on (SaveGame.World). A newer map keeps your garage but not your holes.</summary>
        public int world;
        public string savedAt;
        public float hours;

        // ---- you and your garage
        public Vector3 you;
        public float facing;
        public string driving;
        public int tools, hands;
        public float cash;
        /// <summary>Welding rods left (-1 in saves from before rods: a starter pack).</summary>
        public float weldRods = -1f;
        public bool earned;
        /// <summary>Which of the yard's jobs are done (YardJobs.Job).</summary>
        public int jobs;
        /// <summary>How far through the first steps you are (UI.FirstSteps.Step).</summary>
        public int steps;
        /// <summary>Town jobs: which steps of each are done (the creek pull's bits).</summary>
        public int townJobs;
        public List<Stock> stock = new List<Stock>();
        public List<Bin> bin = new List<Bin>();
        public List<Car> cars = new List<Car>();

        // ---- the world
        /// <summary>Tools still lying where they were left.</summary>
        public List<int> lying = new List<int>();
        public List<Strip> stripped = new List<Strip>();
        /// <summary>Buried scrap that's been pulled free.</summary>
        public List<int> freed = new List<int>();
        public List<WildEvent> wild = new List<WildEvent>();
        /// <summary>Brush laid flat or cleared (Wild.Laid).</summary>
        public List<int> brush = new List<int>();
        /// <summary>Loose things that are gone for good: delivered, ground up.</summary>
        public List<int> gone = new List<int>();
        public List<Piece> pieces = new List<Piece>();
        public int nextId;
        /// <summary>Petrol taken out of wrecks.</summary>
        public List<Drain> drained = new List<Drain>();

        [Serializable] public class Stock { public string what; public float kg; }
        [Serializable] public class Bin { public string part; public List<float> worn; }
        [Serializable] public class Car { public string name, blueprint; public int seed; public Vector3 pos; public Quaternion rot; public float[] fuel; }
        [Serializable] public class Drain { public int wreck; public float litres; }
        [Serializable] public class Strip { public int wreck, point, id; }

        /// <summary>A loose thing that has been moved or made.</summary>
        [Serializable]
        public class Piece
        {
            public int id;
            public string part, label;
            public float condition, amount;
            public Vector3 pos;
            public Quaternion rot;
            /// <summary>Strapped to this vehicle, or riding on this cart, at `onPos` and `onRot`.</summary>
            public string strap;
            public int cart;
            public Vector3 onPos;
            public Quaternion onRot;
        }
    }
}
