using MeridianMotion.Levels;
using MeridianMotion.Showcase.Levels;
using MeridianMotion.Tests;
using NUnit.Framework;
using UnityEngine;

namespace MeridianMotion.Showcase.Tests.Levels
{
    /// <summary>
    /// Tests of a level's map (LevelMapBaker, LevelMap): the ground it covers is a square round the level's colliders,
    /// with the baker's margin, leaving out triggers and a ground wider than its Most Footprint; the picture's path is
    /// beside the scene, in its Environment folder; and a known spot falls where it should on the picture.
    /// </summary>
    [Category(TestArea.Levels)]
    [TestTiming]
    public class LevelMapTests
    {
        private GameObject level;

        [SetUp]
        public void NewLevel() => level = new GameObject("Level");

        [TearDown]
        public void RemoveLevel() => Object.DestroyImmediate(level);

        private GameObject Box(Vector3 centre, Vector3 size, bool trigger = false)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.SetParent(level.transform, false);
            box.transform.position = centre;
            box.transform.localScale = size;
            box.GetComponent<Collider>().isTrigger = trigger;
            return box;
        }

        [Test]
        public void ItsGround_IsASquareRoundTheLevel_LeavingOutTriggersAndAGroundToTheHorizon()
        {
            Box(new Vector3(-10f, 0f, 0f), new Vector3(2f, 2f, 2f));
            Box(new Vector3(30f, 5f, 4f), new Vector3(2f, 2f, 2f));
            Box(new Vector3(500f, 0f, 500f), Vector3.one, trigger: true);
            Box(Vector3.zero, new Vector3(LevelMapBaker.MostFootprint * 3f, 1f, LevelMapBaker.MostFootprint * 3f));

            Assert.That(LevelMapBaker.GroundOf(new[] { level }, out Rect ground, out float top), Is.True);
            float across = 42f + 2f * LevelMapBaker.Margin;  // -11 to 31 in x, the wider way.
            Assert.That(ground.width, Is.EqualTo(across).Within(1e-3f));
            Assert.That(ground.height, Is.EqualTo(ground.width).Within(1e-3f), "It's square.");
            Assert.That(ground.center.x, Is.EqualTo(10f).Within(1e-3f));
            Assert.That(ground.center.y, Is.EqualTo(2f).Within(1e-3f), "Its y is world z: the middle of -1 to 5.");
            Assert.That(top, Is.EqualTo(6f).Within(1e-3f));
        }

        [Test]
        public void AnEmptyScene_HasNothingToMap()
        {
            Box(Vector3.zero, Vector3.one, trigger: true);
            Assert.That(LevelMapBaker.GroundOf(new[] { level }, out _, out _), Is.False);
        }

        [Test]
        public void ThePicture_IsBesideTheScene_InItsEnvironmentFolder() =>
            Assert.That(LevelMapBaker.PicturePath("Assets/Showcase/Scenes/TutorialRing/TutorialRing.unity"),
                Is.EqualTo("Assets/Showcase/Scenes/TutorialRing/Environment/TutorialRing_Map.png"));

        [Test]
        public void AKnownSpot_FallsWhereItShouldOnThePicture()
        {
            var map = new GameObject("Level Map").AddComponent<LevelMap>();
            try
            {
                map.Ground = new Rect(-50f, 10f, 100f, 200f);
                Assert.That(map.PictureSpot(new Vector3(-50f, 3f, 10f)), Is.EqualTo(Vector2.zero), "Its bottom left corner.");
                Assert.That(map.PictureSpot(new Vector3(0f, 0f, 160f)), Is.EqualTo(new Vector2(0.5f, 0.75f)));
            }
            finally { Object.DestroyImmediate(map.gameObject); }
        }
    }
}
