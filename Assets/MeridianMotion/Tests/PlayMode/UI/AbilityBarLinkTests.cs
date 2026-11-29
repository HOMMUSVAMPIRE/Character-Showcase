using System.Collections;
using System.Linq;
using MeridianMotion.Characters;
using MeridianMotion.CharacterUI;
using MeridianMotion.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeridianMotion.Tests.UI
{
    /// <summary>
    /// Tests of the ability bar's bridge (AbilityBarLink), with the package's UI Manager and Ability Bar: it makes the bar
    /// on the default canvas with a tile for each ability listed; a dash shows Active, then Cooling Down, draining, then
    /// Ready (its duration and cooldown read from the settings); turned off, an ability is Unavailable; and one the
    /// movement hasn't got is Unavailable too. Skipped without the package's UI content.
    /// </summary>
    [Category(TestArea.UI)]
    public class AbilityBarLinkTests : CharacterRigFixture
    {
        private const string ManagerGuid = "c7a565a23b671483b87cbdcbf55b7a3b", BarGuid = "5bdeba5b77e9743ac9669e127175db4b";
        private GameObject managerObject;
        private AbilityBarLink link;

        private static T Load<T>(string guid) where T : Object
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
#else
            return null;
#endif
        }

        // (Not a UnitySetUp: that runs before the rig's made, in the base fixture's SetUp.)
        private IEnumerator Ready()
        {
            var manager = Load<GameObject>(ManagerGuid);
            var bar = Load<AbilityBar>(BarGuid);
            if (manager == null || bar == null) { Assert.Ignore("There's no UI Manager or Ability Bar prefab (the package's UI content) here."); }
            managerObject = Object.Instantiate(manager);
            rig.Floor();
            yield return rig.SpawnSettled(new Vector3(0f, 0.05f, 0f));
            link = rig.Track(new GameObject("Ability Bar Link")).AddComponent<AbilityBarLink>();
            link.BarPrefab = bar;
            link.Character = rig.Controller;
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator RemoveTheUI()
        {
            if (managerObject != null) { Object.Destroy(managerObject); }
            yield return null;
        }

        private AbilityTile.State StateOf(string ability) => link.Bar.Tile(ability).CurrentState;

        [UnityTest]
        public IEnumerator ADash_ShowsActive_ThenCoolingDown_ThenReady()
        {
            yield return Ready();
            Assert.That(link.Bar, Is.Not.Null, "The bar should be made.");
            Assert.That(link.Bar.Tiles.Select(t => t.ID), Is.EqualTo(new[] { "Dashing", "Rolling" }));
            Assert.That(StateOf("Dashing"), Is.EqualTo(AbilityTile.State.Ready));
            yield return rig.Run(1, _ => CharacterTestRig.Dash(Vector3.forward));
            yield return null;
            Assert.That(StateOf("Dashing"), Is.EqualTo(AbilityTile.State.Active));
            yield return rig.Run(CharacterTestRig.StepsFor(rig.MovementSetting<float>("dashDuration")) + 1, _ => CharacterTestRig.Idle());
            yield return null;
            Assert.That(StateOf("Dashing"), Is.EqualTo(AbilityTile.State.CoolingDown));
            float left = rig.Component<Dashing>().CooldownLeft(rig.Movement);
            Assert.That(left, Is.GreaterThan(0f).And.LessThanOrEqualTo(1f));
            yield return rig.Run(2, _ => CharacterTestRig.Idle());
            Assert.That(rig.Component<Dashing>().CooldownLeft(rig.Movement), Is.LessThan(left), "It drains.");
            yield return rig.Run(CharacterTestRig.StepsFor(rig.MovementSetting<float>("dashCooldown")), _ => CharacterTestRig.Idle());
            yield return null;
            Assert.That(StateOf("Dashing"), Is.EqualTo(AbilityTile.State.Ready));
        }

        [UnityTest]
        public IEnumerator AnAbilityTurnedOff_OrNotThere_IsUnavailable()
        {
            yield return Ready();
            rig.Component<Rolling>().Enabled = false;
            link.Abilities.Add(new AbilityBarLink.Entry("No Such Ability", "help"));
            yield return null;
            yield return null;
            Assert.That(StateOf("Rolling"), Is.EqualTo(AbilityTile.State.Unavailable));
            Assert.That(StateOf("No Such Ability"), Is.EqualTo(AbilityTile.State.Unavailable));
            Assert.That(StateOf("Dashing"), Is.EqualTo(AbilityTile.State.Ready));
        }
    }
}
