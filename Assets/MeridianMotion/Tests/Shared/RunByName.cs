using System;
using NUnit.Framework;
using UnityEngine;

namespace MeridianMotion.Tests
{
    /// <summary>
    /// For a test marked Explicit (run only by name: a diagnostic, or one that writes files): Explicit isn't kept to by a
    /// category filter (-testCategory, run_tests.py --area) or by a test filter naming its fixture, so in batch mode,
    /// unless the test filter names the test itself, Require skips it (Assert.Ignore) and it never runs with a suite.
    /// </summary>
    public static class RunByName
    {
        /// <summary>Skips the test unless it's being run by name (the -testFilter argument holds name), in batch mode.</summary>
        public static void Require(string name)
        {
            if (!Application.isBatchMode) { return; }
            string[] arguments = Environment.GetCommandLineArgs();
            int filter = Array.IndexOf(arguments, "-testFilter");
            if (filter < 0 || filter + 1 >= arguments.Length || !arguments[filter + 1].Contains(name))
            {
                Assert.Ignore($"Run only by name (-testFilter {name}).");
            }
        }
    }
}
