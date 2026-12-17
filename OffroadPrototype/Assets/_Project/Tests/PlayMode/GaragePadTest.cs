using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Garage;
using Offroad.Player;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Vehicle.Parts;
using Offroad.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Offroad.Tests
{
    /// <summary>The garage on a (virtual) controller: hold A on a wheel to unbolt it, B to step back and leave.</summary>
    public class GaragePadTest
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator ControllerWorksTheGarage()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true;   // other tests turn it off; the garage needs the player set up
            yield return SceneManager.LoadSceneAsync("Sandbox");
            yield return null;
            yield return null;
            Assert.That(InputReader.Instance, Is.Not.Null, "input reader");
            var pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                var truck = VehicleFactory.Build(Blueprints.MicroTruck("Micro 8", "Pad micro"), new Vector3(SandboxTown.LiftX, SandboxTown.Ground + 0.4f, 521f), Quaternion.identity, seed: 4);
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                GarageBuilder.EnsureExists();
                var gb = GarageBuilder.Instance;
                gb.OpenOn(truck, truck);
                Assert.That(GarageBuilder.Open, Is.True);

                // Touch the stick (inside its dead zone) so the game knows a controller is in use.
                InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = new Vector2(0.14f, 0f) });
                yield return null; yield return null;
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return null; yield return null;
                Assert.That(InputReader.Instance.UsingPad, Is.True, "controller in use");

                var slot = gb.Slots.First(s => s.name == "Wheels (set of 4)");
                var wheel = gb.CurrentBlueprint.parts.FindAll(slot.Holds)[0];
                // Let the camera settle, then aim at the wheel.
                for (int i = 0; i < 30; i++) yield return null;
                GarageBuilder.HidePanels = true;   // the test screen is small: the panels would cover the truck
                var at = gb.ScreenPointOf(wheel);
                Assert.That(at.HasValue, Is.True, "the wheel is on screen");
                gb.PadCursor = at.Value;
                Debug.Log($"[PadTest] aiming at {at.Value} on a {Screen.width}x{Screen.height} screen");

                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.South));
                float t0 = Time.time;
                while (Time.time - t0 < 1.2f) yield return null;
                float held = gb.Progress(wheel);
                InputSystem.QueueStateEvent(pad, new GamepadState());
                for (int i = 0; i < 5; i++) yield return null;
                Debug.Log($"[PadTest] wheel bolts after holding A 1.2 s: {held:0.00}");
                Assert.That(held, Is.LessThan(0.9f), "holding A on a wheel unbolts it");
                float after = gb.Progress(wheel);
                yield return new WaitForSeconds(0.5f);
                Assert.That(gb.Progress(wheel), Is.EqualTo(after).Within(0.001f), "letting go of A stops");

                // Hold X to bolt it back on (it can't be driven with a loose wheel).
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.West));
                t0 = Time.time;
                while (Time.time - t0 < 2.5f && gb.Progress(wheel) < 1f) yield return null;
                InputSystem.QueueStateEvent(pad, new GamepadState());
                for (int i = 0; i < 5; i++) yield return null;
                Assert.That(gb.Progress(wheel), Is.EqualTo(1f).Within(0.001f), "holding X bolts it back on");

                // B steps back (clears the selection), B again leaves.
                for (int n = 0; n < 2 && GarageBuilder.Open; n++)
                {
                    InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.East));
                    yield return null; yield return null;
                    InputSystem.QueueStateEvent(pad, new GamepadState());
                    yield return null; yield return null;
                }
                Assert.That(GarageBuilder.Open, Is.False, "B leaves the garage");
            }
            finally { InputSystem.RemoveDevice(pad); }
        }
    }
}
