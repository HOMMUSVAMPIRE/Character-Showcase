using UnityEngine;

namespace MeridianMotion.Showcase.Tests.TutorialRing
{
    /// <summary>
    /// The tests that play the Tutorial Ring's real scene play it silent: its music and sounds (the showcase's audio, at
    /// full volume) are loud and distracting while tests run, and nothing the tests check is in what's heard. Mute before
    /// loading the scene, Restore after unloading it.
    /// </summary>
    public static class SilentScene
    {
        /// <summary>Silences everything heard (AudioListener.volume), giving back the volume it had, for Restore.</summary>
        public static float Mute()
        {
            float was = AudioListener.volume;
            AudioListener.volume = 0f;
            return was;
        }

        /// <summary>Puts the volume back as Mute found it.</summary>
        public static void Restore(float volume) => AudioListener.volume = volume;
    }
}
