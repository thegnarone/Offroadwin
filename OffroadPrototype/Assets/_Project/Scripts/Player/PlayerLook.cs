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

        /// <summary>Make the current player look under `parent` (feet at its origin, facing +Z), in this overall colour.</summary>
        public static PlayerLook Build(Transform parent, Color overalls)
        {
            var worker = WorkerLook.Build(parent, overalls);
            if (worker != null) return worker;
            return Mannequin.Build(parent, overalls);
        }
    }
}
