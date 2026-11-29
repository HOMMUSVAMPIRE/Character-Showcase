using System.Collections;
using MeridianMotion.Characters;
using MeridianMotion.CharacterUI;
using MeridianMotion.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeridianMotion.Tests.UI
{
    /// <summary>
    /// Tests of the interact prompt's bridge (InteractionPrompts), with the package's UI Manager: a crate in reach shows the
    /// prompt, saying what Pushing And Pulling offers, and walking away hides it; a rope near shows its hint only while
    /// Show Hints is on and nothing holds hints back (InteractPrompt.HoldBackHints); and a menu holding the game's input
    /// hides it. Skipped without the package's UI content.
    /// </summary>
    [Category(TestArea.UI)]
    public class InteractionPromptsTests : CharacterRigFixture
    {
        private const string ManagerGuid = "c7a565a23b671483b87cbdcbf55b7a3b";
        private GameObject managerObject;
        private InteractionPrompts prompts;

        // The UI Manager, the rig's character on a floor, and the bridge showing its offers. (Not a UnitySetUp: that runs
        // before the rig's made, in the base fixture's SetUp.)
        private IEnumerator Ready()
        {
            GameObject prefab = null;
#if UNITY_EDITOR
            prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(UnityEditor.AssetDatabase.GUIDToAssetPath(ManagerGuid));
#endif
            if (prefab == null) { Assert.Ignore("There's no UI Manager prefab (the package's UI content) here."); }
            managerObject = Object.Instantiate(prefab);
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, 0f));
            prompts = rig.Track(new GameObject("Interaction Prompts")).AddComponent<InteractionPrompts>();
            prompts.Character = rig.Controller;
        }

        [UnityTearDown]
        public IEnumerator RemoveTheUI()
        {
            InteractPrompt.HoldBackHints(this, false);
            if (managerObject != null) { Object.Destroy(managerObject); }
            yield return null;
        }

        private static IEnumerator Frames(int count = 2)
        {
            for (int i = 0; i < count; i++) { yield return null; }
        }

        private static InteractPrompt Prompt() => UIManager.instance != null ? Object.FindAnyObjectByType<InteractPrompt>() : null;

        [UnityTest]
        public IEnumerator ACrateInReach_ShowsThePrompt_AndWalkingAwayHidesIt()
        {
            yield return Ready();
            rig.PushableBox(new Vector3(0f, 0.5f, rig.Position.z + rig.FrontExtent + 0.6f), Vector3.one);
            yield return rig.Run(0.1f, _ => CharacterTestRig.Idle());
            yield return Frames();
            Assert.That(prompts.Showing, Is.True, "A crate in reach should be offered.");
            Assert.That(Prompt(), Is.Not.Null, "The prompt should be open.");
            Assert.That(Prompt().Showing, Is.True);
            Assert.That(Prompt().Label, Is.EqualTo(PushingAndPulling.PushLabel));
            Assert.That(prompts.Shown.kind, Is.EqualTo(OfferKind.Press));
            UIManager.instance.HandleBack();
            yield return Frames();
            Assert.That(UIManager.instance.GameInputBlocked, Is.True, "Test setup: Back opens the pause menu, which stops the game's input.");
            Assert.That(Prompt().Showing, Is.False, "Behind the pause menu, no prompt.");
            Object.FindAnyObjectByType<PauseMenu>().Resume();
            yield return Frames();
            Assert.That(Prompt().Showing, Is.True, "Back in the game, it shows again.");
            rig.Movement.Teleport(new Vector3(0f, 0.05f, -5f), Quaternion.identity);
            yield return rig.Run(0.1f, _ => CharacterTestRig.Idle());
            yield return Frames();
            Assert.That(Prompt().Showing, Is.False, "Out of reach, the prompt should hide.");
        }

        [UnityTest]
        public IEnumerator ARopesHint_ShowsOnlyWithShowHints_AndNothingHoldingThemBack()
        {
            yield return Ready();
            rig.Rope(new Vector3(-1.5f, 4f, 0f), 2.5f);
            yield return rig.Run(0.1f, _ => CharacterTestRig.Idle());
            yield return Frames();
            Assert.That(prompts.Showing, Is.True, "The rope's hint should show.");
            Assert.That(prompts.Shown.kind, Is.EqualTo(OfferKind.Hint));
            Assert.That(Prompt().Label, Is.EqualTo(RopeSwinging.HintLabel));

            prompts.ShowHints = false;
            yield return Frames();
            Assert.That(Prompt().Showing, Is.False, "With Show Hints off, no hint.");

            prompts.ShowHints = true;
            InteractPrompt.HoldBackHints(this, true);
            yield return Frames();
            Assert.That(Prompt().Showing, Is.False, "Held back (a lesson's prompt), no hint.");
            InteractPrompt.HoldBackHints(this, false);
            yield return Frames();
            Assert.That(Prompt().Showing, Is.True, "Let back, it shows again.");
        }
    }
}
