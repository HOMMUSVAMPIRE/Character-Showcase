using System;
using System.Collections;
using MeridianMotion.Characters;
using MeridianMotion.Showcase.TutorialRing;
using MeridianMotion.Tests;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MeridianMotion.Showcase.Tests.TutorialRing
{
    /// <summary>
    /// The Tutorial Ring's built scene for tests that play it: loaded additively (silent: SilentScene; its prompts hidden
    /// if asked; stepping faster than real time if asked), its player's character waited for; and unloaded after,
    /// everything put back. What each such fixture once copied. Steps and Until wait on the game's physics steps.
    /// </summary>
    public sealed class TutorialRingScene
    {
        public const string ScenePath = "Assets/Showcase/Scenes/TutorialRing/TutorialRing.unity";
        public const string SceneName = "TutorialRing";

        public Scene Scene { get; private set; }
        public CharacterSpawner Spawner { get; private set; }
        public MMotionCharacter Player { get; private set; }
        public MMotionMotor Motor => Player != null ? Player.GetComponent<MMotionMotor>() : null;

        private FrameTimeLimit fasterThanRealTime;
        private float volumeWas = 1f;
        private bool promptsWereHidden, loaded;

        /// <summary>Loads it: silent, its prompts hidden if hidePrompts, faster than real time if fast; waits for the player's character.</summary>
        public IEnumerator Load(bool hidePrompts = false, bool fast = true)
        {
            loaded = true;
            promptsWereHidden = TutorialPromptPresenter.Hidden;
            if (hidePrompts) { TutorialPromptPresenter.Hidden = true; }
            volumeWas = SilentScene.Mute();
#if UNITY_EDITOR
            AsyncOperation loading = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#else
            AsyncOperation loading = SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
#endif
            while (!loading.isDone) { yield return null; }
            Scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(Scene);
            if (fast) { fasterThanRealTime = FrameTimeLimit.Start(CharacterTestRig.TimeScale, CharacterTestRig.MaxFrameTime); }
            Spawner = Object.FindAnyObjectByType<CharacterSpawner>();
            Assert.That(Spawner, Is.Not.Null, "The scene should be set up (Set Up Scene) with a spawner.");
            float giveUp = Time.realtimeSinceStartup + 20f;
            while (Spawner.PlayerCharacter == null && Time.realtimeSinceStartup < giveUp) { yield return null; }
            Assert.That(Spawner.PlayerCharacter, Is.Not.Null, "The player's character should spawn.");
            Player = Spawner.PlayerCharacter.GetComponent<MMotionCharacter>();
        }

        /// <summary>Unloads it (if it was loaded), and puts back the time scale, the prompts and the volume as they were.</summary>
        public IEnumerator Unload()
        {
            // Nothing to put back if it was never loaded (a test skipped before loading it).
            if (!loaded) { yield break; }
            loaded = false;
            if (fasterThanRealTime != null) { Object.Destroy(fasterThanRealTime.gameObject); }
            fasterThanRealTime = null;
            if (Scene.IsValid() && Scene.isLoaded)
            {
                AsyncOperation unloading = SceneManager.UnloadSceneAsync(Scene);
                while (unloading != null && !unloading.isDone) { yield return null; }
            }
            TutorialPromptPresenter.Hidden = promptsWereHidden;
            SilentScene.Restore(volumeWas);
        }

        /// <summary>The lessons' ghosts and their recording switched off (a test's falls would show them).</summary>
        public void WithoutGhosts()
        {
            foreach (LessonGhost ghost in Object.FindObjectsByType<LessonGhost>()) { ghost.enabled = false; }
            foreach (TutorialGhostRecorder recorder in Object.FindObjectsByType<TutorialGhostRecorder>()) { recorder.enabled = false; }
        }

        /// <summary>Waits steps of the game's physics.</summary>
        public static IEnumerator Steps(int steps)
        {
            for (int i = 0; i < steps; i++) { yield return new WaitForFixedUpdate(); }
        }

        /// <summary>Steps until done, or seconds of game time; passes whether done came true to result, if given.</summary>
        public static IEnumerator Until(Func<bool> done, float seconds, Action<bool> result = null)
        {
            int limit = CharacterTestRig.StepsFor(seconds);
            for (int i = 0; i < limit && !done(); i++) { yield return new WaitForFixedUpdate(); }
            result?.Invoke(done());
        }
    }
}
