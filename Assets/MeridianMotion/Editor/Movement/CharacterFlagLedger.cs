using System.Collections.Generic;
using System.Linq;
using System;
using MeridianMotion.Characters;
using UnityEditor;
using UnityEngine;

namespace MeridianMotion.EditorTools
{
    /// <summary>
    /// The project's ledger of its own flags' bits (Character Flags.json, beside the abilities New Ability makes in the
    /// project): every CharacterState and MovementEvents bit it has given out, by name. New Ability gives an ability's
    /// flags the next bits past every one in it (and every one the project's code declares, [MovementFlags]), and never
    /// takes one out, so an ability deleted later doesn't free its bits for the next: a bit is saved data (in
    /// recordings, and an Animator Parameter Translator's triggers), and a trigger saved for the old ability would fire on
    /// the new one's event. Plain JSON, so it diffs and merges as text.
    /// </summary>
    [Serializable]
    public sealed class CharacterFlagLedger
    {
        /// <summary>A flag given out: its name ([Class].[Field]) and its bit.</summary>
        [Serializable]
        public struct Entry
        {
            public string name;
            public int bit;
        }

        public string note = "The bits New Ability has given this project's own flags (see MeridianMotion.Characters.MovementFlagsAttribute). " +
                             "Never remove or renumber one: a bit is saved data, so New Ability doesn't give one out twice.";
        public List<Entry> states = new();
        public List<Entry> events = new();

        /// <summary>The ledger in this text (an empty one for null or empty). Throws ArgumentException for text that isn't one.</summary>
        public static CharacterFlagLedger Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) { return new CharacterFlagLedger(); }
            CharacterFlagLedger ledger;
            try { ledger = JsonUtility.FromJson<CharacterFlagLedger>(json); }
            catch (Exception exception) { throw new ArgumentException($"It isn't a flag ledger: {exception.Message}", exception); }
            if (ledger == null) { throw new ArgumentException("It isn't a flag ledger."); }
            ledger.states ??= new List<Entry>();
            ledger.events ??= new List<Entry>();
            return ledger;
        }

        /// <summary>The ledger as text, to save.</summary>
        public string ToJson() => JsonUtility.ToJson(this, prettyPrint: true).Replace("\r\n", "\n") + "\n";

        /// <summary>
        /// The next bit for a project's state: past every state bit in the ledger and every one the project's code
        /// declares, and never below Flags256.UserFirstBit. Flags256.Size if none is left.
        /// </summary>
        public int NextStateBit() => Next(states, HighestProjectBit(CharacterState.Named, flag => flag.SingleBit));

        /// <summary>The next bit for a project's movement event, as NextStateBit.</summary>
        public int NextEventBit() => Next(events, HighestProjectBit(MovementEvents.Named, flag => flag.SingleBit));

        /// <summary>Records a state and the bit given to it.</summary>
        public void AddState(string name, int bit) => states.Add(new Entry { name = name, bit = bit });

        /// <summary>Records a movement event and the bit given to it.</summary>
        public void AddEvent(string name, int bit) => events.Add(new Entry { name = name, bit = bit });

        /// <summary>
        /// What's wrong between the flags the project's code declares and the ledger, if anything: two with one bit, one the
        /// ledger has given no bit to, or one whose bit isn't the one it was given. (A flag in the ledger that the code no
        /// longer declares is right: its bit's never given again.)
        /// </summary>
        public List<string> Problems(IEnumerable<(string name, int bit)> declaredStates, IEnumerable<(string name, int bit)> declaredEvents)
        {
            var problems = new List<string>();
            Check("state", declaredStates, states, problems);
            Check("event", declaredEvents, events, problems);
            return problems;
        }

        private static void Check(string kind, IEnumerable<(string name, int bit)> declared, List<Entry> given, List<string> problems)
        {
            var byBit = new Dictionary<int, string>();
            foreach ((string name, int bit) in declared)
            {
                if (byBit.TryGetValue(bit, out string other)) { problems.Add($"{name} and {other} are both {kind} bit {bit}."); }
                else { byBit[bit] = name; }
                int index = given.FindIndex(e => e.name == name);
                if (index < 0) { problems.Add($"{name} ({kind} bit {bit}) isn't in the ledger: add it with New Ability's Add A Flag, and use the bit it gives."); }
                else if (given[index].bit != bit) { problems.Add($"{name} is {kind} bit {bit}, but the ledger gave it {given[index].bit}: put that back."); }
            }
        }

        /// <summary>Checks the project's own flags against its ledger each time the code's compiled, and logs what's wrong.</summary>
        [InitializeOnLoadMethod]
        private static void CheckOnLoad()
        {
            var declaredStates = new List<(string, int)>();
            var declaredEvents = new List<(string, int)>();
            foreach (Type type in TypeCache.GetTypesWithAttribute<MovementFlagsAttribute>())
            {
                // A test's own flags aren't the project's.
                if (type.Assembly.GetReferencedAssemblies().Any(a => a.Name == "nunit.framework")) { continue; }
                foreach (System.Reflection.FieldInfo field in type.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    // What the name registry takes for a flag (FlagNames): a public readonly of one bit, not a mask of several.
                    if (!field.IsInitOnly || (field.FieldType != typeof(CharacterState) && field.FieldType != typeof(MovementEvents))) { continue; }
                    object value;
                    try { value = field.GetValue(null); }
                    catch (TypeInitializationException) { continue; }
                    bool isState = value is CharacterState;
                    int bit = isState ? ((CharacterState)value).SingleBit : ((MovementEvents)value).SingleBit;
                    if (bit >= 0) { (isState ? declaredStates : declaredEvents).Add(($"{type.Name}.{field.Name}", bit)); }
                }
            }
            if (declaredStates.Count + declaredEvents.Count == 0) { return; }
            string path = AbilityScaffold.LedgerPath(new AbilityScaffold.Answers());
            try
            {
                foreach (string problem in Parse(NewAbilityWindow.ReadProjectFile(path)).Problems(declaredStates, declaredEvents))
                {
                    Debug.LogError($"[Character Flags] {problem} (A bit is saved data: see {path}.)");
                }
            }
            catch (ArgumentException exception) { Debug.LogError($"[Character Flags] {path} can't be read: {exception.Message}"); }
        }

        private static int Next(List<Entry> given, int declared)
        {
            int highest = Math.Max(declared, Flags256.UserFirstBit - 1);
            foreach (Entry entry in given) { highest = Math.Max(highest, entry.bit); }
            return Math.Min(highest + 1, Flags256.Size);
        }

        private static int HighestProjectBit<T>(IReadOnlyList<(string name, T flag)> named, Func<T, int> bitOf)
        {
            int highest = -1;
            // A project's own are named [Class].[Field]; the package's are bare.
            foreach ((string name, T flag) in named)
            {
                if (name.Contains(".")) { highest = Math.Max(highest, bitOf(flag)); }
            }
            return highest;
        }
    }
}
