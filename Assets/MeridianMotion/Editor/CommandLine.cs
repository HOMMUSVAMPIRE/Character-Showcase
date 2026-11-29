using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MeridianMotion.EditorTools
{
    /// <summary>
    /// For the tools run with -executeMethod: reading their arguments, running the tool, and finishing the run. Every
    /// editor assembly that references this one uses it; the level builders, which can't, have a copy of their own.
    /// </summary>
    public static class CommandLine
    {
        /// <summary>The value given after name on Unity's command line (-scene [path], say), or null if it isn't there.</summary>
        public static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        /// <summary>Every value given after name on Unity's command line (each -scene [path], say), in order.</summary>
        public static List<string> All(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            var values = new List<string>();
            for (int i = 0; i < args.Length - 1; i++) { if (args[i] == name) { values.Add(args[i + 1]); } }
            return values;
        }

        /// <summary>Whether name (-force, say) is on Unity's command line.</summary>
        public static bool Has(string name) => Environment.GetCommandLineArgs().Contains(name);

        /// <summary>
        /// Ends a command-line run: in batch mode, Unity exits, with code 0 if it went well and 1 if not, so a batch-mode
        /// Unity started without -quit doesn't stay open, idle, once the tool is done, and a failure shows in its exit
        /// code. Outside batch mode (the method called from a script in an open editor), the editor stays open.
        /// </summary>
        public static void Finish(bool succeeded)
        {
            if (Application.isBatchMode) { EditorApplication.Exit(succeeded ? 0 : 1); }
        }

        /// <summary>
        /// Runs a command-line tool (its work returning whether it went well), logging what it throws as a failure, then
        /// Finish: what an -executeMethod entry point does.
        /// </summary>
        public static void Run(Func<bool> work)
        {
            bool succeeded;
            try { succeeded = work(); }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                succeeded = false;
            }
            Finish(succeeded);
        }

        /// <summary>Runs a command-line tool that succeeds unless it throws (see Run).</summary>
        public static void Run(Action work) => Run(() => { work(); return true; });
    }
}
