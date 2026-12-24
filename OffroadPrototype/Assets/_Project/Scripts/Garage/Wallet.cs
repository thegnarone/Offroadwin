namespace Offroad.Garage
{
    /// <summary>
    /// Your cash, in dollars: what the scrap dealer in town pays you. Lives on this PC, like your material stock
    /// (the one who drops a load on the scale gets paid). Nothing to spend it on yet.
    /// </summary>
    public static class Wallet
    {
        public static float Cash { get; private set; }
        /// <summary>Ever been paid anything (the cash line shows from then on).</summary>
        public static bool Earned { get; private set; }
        public static void Add(float dollars) { if (dollars <= 0f) return; Cash += dollars; Earned = true; }
        /// <summary>Spend it if there is that much. False (and nothing spent) if not.</summary>
        public static bool Spend(float dollars) { if (dollars > Cash + 0.001f) return false; Cash -= dollars; return true; }
        public static void Restore(float cash, bool earned) { Cash = cash; Earned = earned || cash > 0f; }
        public static void Reset() { Cash = 0f; Earned = false; }
        public static string Text(float dollars) => "$" + dollars.ToString(dollars < 10f ? "0.00" : "0");
    }
}
