using UnityEngine;

namespace Offroad.World
{
    /// <summary>
    /// A lamp made from code is set back to a feeble default the first time it comes into view, whatever brightness
    /// it was given. This remembers the brightness asked for and puts it back when that happens.
    /// </summary>
    public class LampWake : MonoBehaviour
    {
        Light lamp;
        float wanted;

        public static void On(Light lamp)
        {
            var w = lamp.gameObject.AddComponent<LampWake>();
            w.lamp = lamp;
            w.wanted = lamp.intensity;
        }

        void Update()
        {
            if (lamp.intensity < wanted * 0.5f) lamp.intensity = wanted;
        }
    }
}
