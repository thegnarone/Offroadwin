using Offroad.Player;
using Offroad.Vehicle;
using UnityEngine;

namespace Offroad.Audio
{
    /// <summary>
    /// Gives everything its sound without scenes needing setup: every so often it looks for trucks, winches and
    /// people that have no sound yet (trucks get rebuilt in the garage, players join) and adds it, and keeps the
    /// wind and birds on whatever is listening.
    /// </summary>
    public class AudioDirector : MonoBehaviour
    {
        /// <summary>Tests can turn the automatic sound off.</summary>
        public static bool Enabled = true;
        float wait;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<AudioDirector>() != null) return;
            var go = new GameObject("Audio director");
            DontDestroyOnLoad(go);
            go.AddComponent<AudioDirector>();
        }

        void Update()
        {
            if (!Enabled) return;
            wait -= Time.unscaledDeltaTime;
            if (wait > 0f) return;
            wait = 0.5f;
            foreach (var t in FindObjectsByType<PickupTruck>(FindObjectsSortMode.None)) TruckAudio.Attach(t);
            foreach (var w in FindObjectsByType<Winch>(FindObjectsSortMode.None)) WinchAudio.Attach(w);
            foreach (var l in FindObjectsByType<PlayerLook>(FindObjectsSortMode.None)) PersonAudio.Attach(l);
            var listener = FindAnyObjectByType<AudioListener>();
            if (listener != null && listener.GetComponent<Ambience>() == null) listener.gameObject.AddComponent<Ambience>();
        }
    }
}
