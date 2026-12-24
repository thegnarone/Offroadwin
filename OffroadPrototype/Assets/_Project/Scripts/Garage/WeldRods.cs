using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// Welding rods: the one thing welding uses up. Bolting and tacking stay free, so running out never stops you
    /// building or test driving; welding a frame for good costs rods, and cutting a weld apart gives all the steel
    /// back. One rod does several joints. You start with a pack in the garage; more are cheap at the parts counter.
    /// Each player has their own, like cash.
    /// </summary>
    public static class WeldRods
    {
        public const int JointsPerRod = 4;
        public const int StarterPack = 20, ShopPack = 20;
        public const float PackPrice = 4f;

        public static float Rods { get; private set; } = StarterPack;

        /// <summary>Rods to weld this many joints.</summary>
        public static float For(int joints) => joints / (float)JointsPerRod;
        public static bool Have(int joints) => Rods + 0.001f >= For(joints);
        /// <summary>Use the rods for this many joints. False (nothing used) if there aren't enough.</summary>
        public static bool Use(int joints) { if (!Have(joints)) return false; Rods = Mathf.Max(0f, Rods - For(joints)); return true; }
        public static void Give(float rods) { if (rods > 0f) Rods += rods; }
        public static void Restore(float rods) => Rods = rods < 0f ? StarterPack : rods;
        public static void Reset() => Rods = StarterPack;

        /// <summary>"13 rods" (whole rods: a part-used one still counts).</summary>
        public static string Text(float rods) { int n = Mathf.CeilToInt(rods - 0.001f); return n == 1 ? "1 rod" : $"{n} rods"; }

        /// <summary>Buy a pack at the parts counter with cash. Says how it went.</summary>
        public static bool BuyPack()
        {
            if (!Wallet.Spend(PackPrice))
            {
                Offroad.UI.Notice.Show($"A pack is {Wallet.Text(PackPrice)} and you have {Wallet.Text(Wallet.Cash)}. The scrap dealer next door pays cash");
                return false;
            }
            Give(ShopPack);
            Offroad.UI.Notice.Show($"Bought {ShopPack} welding rods for {Wallet.Text(PackPrice)}: {Text(Rods)} now");
            Offroad.Audio.Sfx.At("clink", Offroad.World.SandboxTown.Counter, 0.6f, 1.2f, 3f);
            return true;
        }
    }
}
