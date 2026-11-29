using System.Collections;
using System.Collections.Generic;
using MeridianMotion.Characters;
using MeridianMotion.Levels;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeridianMotion.Tests.Traversal
{
    /// <summary>
    /// Tests of what the character's abilities offer a prompt (InteractionOffers): a crate in reach in front of it is a
    /// press of Interact, and one out of reach isn't; a rope, a zipline and a ladder within the hint reach are hints (of
    /// Jump, Jump and Move), and out of it or with no hint reach they aren't; a press is chosen over a hint; a level
    /// element's InteractionLabel changes what's said or hides it; a registered source adds its own; and gathering
    /// offers changes nothing the movement keeps. The character stands on a floor facing +Z.
    /// </summary>
    [Category(TestArea.Traversal)]
    public class InteractionOfferTests : CharacterRigFixture
    {
        // How near (m) hints are asked for, and how far off (m, across the floor) the things hinted at are put.
        private const float HintReach = 2.5f, Near = 2f, Far = 4f;
        private readonly List<InteractionOffer> offers = new();

        private IEnumerator Stand()
        {
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, 0f));
        }

        private List<InteractionOffer> Gather(float hintReach = HintReach)
        {
            InteractionOffers.Gather(rig.Movement, hintReach, offers);
            return offers;
        }

        private IEnumerator CrateAhead(float gap)
        {
            const float size = 1f;
            float near = rig.Position.z + rig.FrontExtent + gap;
            rig.PushableBox(new Vector3(0f, size / 2f, near + size / 2f), Vector3.one * size);
            yield return rig.Run(0.1f, _ => CharacterTestRig.Idle());
        }

        private static InteractionOffer Only(List<InteractionOffer> found, OfferKind kind)
        {
            List<InteractionOffer> of = found.FindAll(o => o.kind == kind);
            Assert.That(of.Count, Is.EqualTo(1), $"There should be one {kind} offer (found {found.Count}).");
            return of[0];
        }

        [UnityTest]
        public IEnumerator ACrateInReach_IsAPressOfInteract_AndOneOutOfReachIsnt()
        {
            yield return Stand();
            yield return CrateAhead(0.1f);
            InteractionOffer offer = Only(Gather(), OfferKind.Press);
            Assert.That(offer.action, Is.EqualTo(PushingAndPulling.PressAction));
            Assert.That(offer.label, Is.EqualTo(PushingAndPulling.PushLabel));
            Assert.That(offer.target, Is.InstanceOf<PushableBlock>());
            rig.Movement.Teleport(new Vector3(0f, 0.05f, -Far), Quaternion.identity);
            yield return rig.Run(0.1f, _ => CharacterTestRig.Idle());
            Assert.That(Gather().FindAll(o => o.kind == OfferKind.Press), Is.Empty, "A crate out of reach offers nothing.");
        }

        [UnityTest]
        public IEnumerator ARopeAZiplineAndALadderNear_AreHints_AndFarOrWithNoReachArent()
        {
            yield return Stand();
            rig.Rope(new Vector3(-Near, 4f, 0f), 2.5f);
            rig.Zipline(new Vector3(Near, 3f, -3f), new Vector3(Near, 2.5f, 3f));
            rig.Ladder(new Vector3(0f, 0f, Near), 3f);
            rig.Rope(new Vector3(-Far - 2f, 4f, 0f), 2.5f);
            yield return rig.Run(0.1f, _ => CharacterTestRig.Idle());
            List<InteractionOffer> found = Gather();
            Assert.That(found.FindAll(o => o.kind == OfferKind.Hint).Count, Is.EqualTo(3), "The near rope, the zipline and the ladder: not the far rope.");
            Assert.That(found.Exists(o => o.target is SwingRope && o.action == RopeSwinging.HintAction && o.distance <= HintReach), Is.True);
            Assert.That(found.Exists(o => o.target is ZiplineCable && o.action == Ziplines.HintAction), Is.True);
            Assert.That(found.Exists(o => o.target is ClimbableLadder && o.action == WallClimbing.HintAction), Is.True);
            Assert.That(Gather(Near - 0.5f), Is.Empty, "Nothing's within a shorter reach.");
            Assert.That(Gather(0f), Is.Empty, "With no hint reach, there are no hints.");
        }

        [UnityTest]
        public IEnumerator SomethingHighOverhead_OrAnAbilityTurnedOff_IsntHinted()
        {
            yield return Stand();
            float overhead = InteractionOffers.JumpHintRise * rig.Movement.Body.StandingHeight + 2f;
            rig.Zipline(new Vector3(Near, overhead, -3f), new Vector3(Near, overhead, 3f));
            rig.Rope(new Vector3(-Near, 4f, 0f), 2.5f);
            yield return rig.Run(0.1f, _ => CharacterTestRig.Idle());
            Assert.That(Gather().Exists(o => o.target is ZiplineCable), Is.False, "A cable higher than a jump isn't hinted at.");
            Assert.That(Gather().Exists(o => o.target is SwingRope), Is.True, "Test setup: the rope is.");
            rig.SetMovementSetting("ropeGrabReach", 0f);
            Assert.That(Gather().Exists(o => o.target is SwingRope), Is.False, "Rope swinging turned off (its reach 0): no hint.");
        }

        [UnityTest]
        public IEnumerator APress_IsChosenOverAHint()
        {
            yield return Stand();
            rig.Rope(new Vector3(0f, 4f, 0.5f), 2.5f);
            yield return CrateAhead(0.1f);
            Assert.That(InteractionOffers.Best(Gather(), out InteractionOffer best), Is.True);
            Assert.That(best.kind, Is.EqualTo(OfferKind.Press), "The crate's press, though the rope's nearer.");
        }

        [UnityTest]
        public IEnumerator AnInteractionLabel_ChangesWhatsSaid_OrHidesIt()
        {
            yield return Stand();
            yield return CrateAhead(0.1f);
            var offer = Only(Gather(), OfferKind.Press);
            var label = offer.target.gameObject.AddComponent<InteractionLabel>();
            label.PressLabel = "Shove the cart";
            label.Icon = "crate";
            offer = Only(Gather(), OfferKind.Press);
            Assert.That(offer.label, Is.EqualTo("Shove the cart"));
            Assert.That(offer.icon, Is.EqualTo("crate"));
            label.HidesPrompt = true;
            Assert.That(Gather(), Is.Empty, "Hidden, it offers nothing.");
        }

        private sealed class Lever : IInteractionOfferSource
        {
            public GameObject at;

            public void AddOffers(MMotionMotor motor, float hintReach, List<InteractionOffer> into) =>
                into.Add(new InteractionOffer(OfferKind.Press, "Interact", "Pull the lever", null, at.transform, at.transform.position, 1f));
        }

        [UnityTest]
        public IEnumerator ARegisteredSource_AddsItsOwnOffers()
        {
            yield return Stand();
            var lever = new Lever { at = rig.Track(new GameObject("Lever")) };
            InteractionOffers.Register(lever);
            try
            {
                Assert.That(Gather().Exists(o => o.label == "Pull the lever"), Is.True);
            }
            finally { InteractionOffers.Unregister(lever); }
            Assert.That(Gather(), Is.Empty, "Unregistered, it offers nothing.");
        }

        [UnityTest]
        public IEnumerator GatheringOffers_ChangesNothingTheMovementKeeps()
        {
            yield return Stand();
            yield return CrateAhead(0.1f);
            rig.Rope(new Vector3(-Near, 4f, 0f), 2.5f);
            MovementStateSummary before = rig.Movement.Summarize();
            Vector3 body = rig.Position;
            for (int i = 0; i < 5; i++) { Gather(); }
            Assert.That(rig.Movement.Summarize(), Is.EqualTo(before));
            Assert.That(rig.Position, Is.EqualTo(body));
            Assert.That(rig.Movement.pushPull.IsGrabbing, Is.False, "Offering a crate doesn't take hold of it.");
        }
    }
}
