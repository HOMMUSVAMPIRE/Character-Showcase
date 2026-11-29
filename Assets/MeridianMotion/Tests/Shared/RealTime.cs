using System;
using System.Collections;
using UnityEngine;

namespace MeridianMotion.Tests
{
    /// <summary>
    /// Waiting in real time for something that goes by it (a sound's clip, a fade on the unscaled clock): until it's
    /// done, with a timeout only as a guard, rather than a fixed wait that's a race on a loaded machine.
    /// </summary>
    public static class RealTime
    {
        /// <summary>Frames until done, or seconds of real time.</summary>
        public static IEnumerator Until(Func<bool> done, float seconds)
        {
            float giveUp = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < giveUp) { yield return null; }
        }
    }
}
