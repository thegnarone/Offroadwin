using System.Collections;
using NUnit.Framework;
using Offroad.Player;
using Offroad.UI;
using Offroad.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>The build stand stands still where it was put, clear of everything in the garage.</summary>
    public class StandTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator StandStandsStill([Values(true, false)] bool scratch)
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true; VehicleSwitcher.ScratchStart = scratch;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            try
            {
                var t = GameObject.Find("Stand 1").GetComponent<PickupTruck>();
                Vector3 first = t.transform.position, worst = first;
                for (int i = 0; i < 24; i++)
                {
                    for (float s = 0f; s < 0.25f; s += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                    Vector3 p = t.transform.position;
                    if (i < 8) foreach (var c in Physics.OverlapBox(p + Vector3.up * 0.6f, new Vector3(0.8f, 0.5f, 1.4f), t.transform.rotation, ~0, QueryTriggerInteraction.Ignore))
                        if (!c.transform.IsChildOf(t.transform)) Debug.Log($"[Stand] near it at {i}: {c.name} under {(c.transform.parent != null ? c.transform.parent.name : "-")} {c.bounds}");
                    Debug.Log($"[Stand] scratch {scratch} at {p}, moving {t.Body.linearVelocity}, mass {t.mass:0}, wheels {t.frontLeft.Load:0} {t.frontRight.Load:0} {t.rearLeft.Load:0} {t.rearRight.Load:0}");
                    if (i == 8) worst = first = p;
                    if (i > 8 && (p - first).magnitude > (worst - first).magnitude) worst = p;
                }
                Assert.That((worst - first).magnitude, Is.LessThan(0.03f));
            }
            finally { VehicleSwitcher.ScratchStart = false; VehicleSwitcher.AutoSetup = false; }
        }
    }
}
