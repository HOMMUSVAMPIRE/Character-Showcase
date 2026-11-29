using System.Collections;
using System.Collections.Generic;
using MeridianMotion.Cameras;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace MeridianMotion.Tests.Cameras
{
    /// <summary>
    /// Tests of the camera rig's On Aiming Changed (what shows a reticle while aiming): aiming in (the aim button held, on
    /// the test's own gamepad) calls it with true once the camera's more than halfway in, and letting go calls it with
    /// false once it's back out: once each way.
    /// </summary>
    [Category(TestArea.Camera)]
    public class CameraAimEventTests : CameraRigTestsBase
    {
        [UnityTest]
        public IEnumerator AimingInAndOut_CallsOnAimingChanged_OnceEachWay()
        {
            var said = new List<bool>();
            rig.OnAimingChanged.AddListener(said.Add);
            using var gamepad = new VirtualGamepad();
            // The rig's own actions: a look, and an aim on the gamepad's left trigger (bound again, disabled and enabled).
            var actions = Track(ScriptableObject.CreateInstance<InputActionAsset>());
            InputActionMap map = actions.AddActionMap("Player");
            map.AddAction("Look", InputActionType.Value, "<Gamepad>/rightStick");
            map.AddAction("Aim", InputActionType.Button, "<Gamepad>/leftTrigger");
            yield return null;
            rig.InputSettings.actionsOverride = actions;
            rig.enabled = false;
            rig.enabled = true;
            yield return Frames(2);
            Assert.That(said, Is.Empty, "Not aiming, nothing's said.");

            // The left trigger, the aim action's on a gamepad: an axis, so its value, not a button.
            InputSystem.QueueStateEvent(gamepad.Device, new GamepadState { leftTrigger = 1f });
            float giveUp = Time.time + 2f + rig.Aim.blendTime;
            while (!rig.IsAiming && Time.time < giveUp) { yield return null; }
            Assert.That(rig.IsAiming, Is.True, "Test setup: holding the aim button should aim.");
            Assert.That(said, Is.EqualTo(new[] { true }));

            gamepad.Release();
            giveUp = Time.time + 2f + rig.Aim.blendTime;
            while (rig.IsAiming && Time.time < giveUp) { yield return null; }
            yield return Frames(2);
            Assert.That(said, Is.EqualTo(new[] { true, false }));
        }
    }
}
