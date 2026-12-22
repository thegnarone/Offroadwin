using FishNet.Broadcast;
using Offroad.Terrain;
using UnityEngine;

namespace Offroad.Net
{
    // Everything co-op sends. Each player's PC simulates the truck that player drives and tells the
    // others where it is; the host simulates the parked ones, decides who may drive what, and passes
    // every ground change on to everyone (and keeps them all, for people who join later).

    /// <summary>A player's PC, once connected: "I'm here".</summary>
    public struct HelloMsg : IBroadcast { public byte Version; }

    /// <summary>The host's answer to Hello: your player number, and how many ground changes are on their way.</summary>
    public struct WelcomeMsg : IBroadcast { public int YourId; public int GroundChanges; }

    /// <summary>One truck, from the PC that simulates it, about 30 times a second.</summary>
    public struct TruckStateMsg : IBroadcast
    {
        public byte Truck;
        /// <summary>The sender's physics clock, seconds.</summary>
        public float Time;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity;
        public Vector3 AngularVelocity;
        /// <summary>Suspension extension of the first four wheels (a stock truck: FL, FR, RL, RR), metres.</summary>
        public Vector4 Extension;
        /// <summary>Wheel spin of the first four wheels, rad/s.</summary>
        public Vector4 Spin;
        /// <summary>x: the steering angle, degrees (each PC points every steering wheel from it). y: unused.</summary>
        public Vector2 Steer;
        /// <summary>Wheels past the first four (a six-wheeler): extension and spin, in pairs. Null if it has four or fewer.</summary>
        public float[] More;
        /// <summary>Drive mode (bits 0-1) and rear locker (bit 2).</summary>
        public byte Flags;
        public byte TyreSize, TyreTread;
        public float TyrePressure;
        /// <summary>Engine rpm and throttle 0-255, for the engine sound on other PCs.</summary>
        public ushort Rpm;
        public byte Throttle;
    }

    /// <summary>Where a player is: on foot, or in which truck.</summary>
    public struct PlayerStateMsg : IBroadcast
    {
        /// <summary>Filled in by the host from the connection, so nobody can speak for someone else.</summary>
        public int Id;
        public bool OnFoot;
        public sbyte Truck;
        public Vector3 Position;
        public float Yaw;
        /// <summary>What they are doing on foot (PlayerLook.Action: carrying, working).</summary>
        public byte Action;
        public bool Grounded;
        /// <summary>Who they look like (Outfits number).</summary>
        public byte Outfit;
    }

    /// <summary>"May I drive this truck?" or "I got out".</summary>
    public struct DriveRequestMsg : IBroadcast { public byte Truck; public bool Enter; }

    /// <summary>The host's list of who drives each truck (player number, -1 = parked).</summary>
    public struct DriversMsg : IBroadcast { public int[] DriverOf; }

    /// <summary>Ground changes: ruts, digging, dumped soil.</summary>
    public struct StampsMsg : IBroadcast { public TerrainStamp[] Stamps; }

    /// <summary>The host put the ground back the way the map was built.</summary>
    public struct ResetGroundMsg : IBroadcast { public byte Unused; }

    public struct PlayerLeftMsg : IBroadcast { public int Id; }
}
