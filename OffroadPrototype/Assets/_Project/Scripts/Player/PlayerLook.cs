using UnityEngine;

namespace Offroad.Player
{
    /// <summary>
    /// What a person looks like, for you and for other players. Everything else (movement, salvage, co-op)
    /// only talks to this, so the body can be swapped without touching game code: today it is the Quaternius
    /// worker (<see cref="WorkerLook"/>), with the code-built <see cref="Mannequin"/> as the fallback.
    /// A look animates itself from how its root moves; set <see cref="action"/> and <see cref="grounded"/>.
    /// </summary>
    public abstract class PlayerLook : MonoBehaviour
    {
        public enum Action : byte { None, Carry, Work }

        public Action action;
        /// <summary>Set false while in the air.</summary>
        public bool grounded = true;

        /// <summary>Between the two hands, where a carried thing is held; null if this look has no hands to ask.</summary>
        public virtual Vector3? HoldPoint => null;

        /// <summary>Make person number `outfit` (see <see cref="Outfits"/>) under `parent`, feet at its origin, facing +Z.</summary>
        public static PlayerLook Build(Transform parent, int outfit)
        {
            var worker = WorkerLook.Build(parent, outfit);
            if (worker != null) return worker;
            return Mannequin.Build(parent, Outfits.Get(outfit).top);
        }

        /// <summary>Somebody who isn't a player (the people in town), dressed from their own outfit.</summary>
        public static PlayerLook Build(Transform parent, Outfits.Outfit o)
        {
            var worker = WorkerLook.Build(parent, o, -1);
            if (worker != null) return worker;
            return Mannequin.Build(parent, o.top);
        }
    }
}
