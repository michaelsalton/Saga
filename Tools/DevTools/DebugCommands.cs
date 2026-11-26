using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Saga.DevTools
{
    // explicit registration: a reflection scan for attributes is slow under IL2CPP, and its stripping deletes methods nothing visibly calls
    public static class DebugCommands
    {
        // returns the text to print, or null to print nothing
        public delegate string Handler(string[] arguments);

        readonly struct Command
        {
            public readonly string Usage;
            public readonly string Description;
            public readonly Handler Run;

            public Command(string usage, string description, Handler run)
            {
                Usage = usage;
                Description = description;
                Run = run;
            }
        }

        static readonly Dictionary<string, Command> commands = new(StringComparer.OrdinalIgnoreCase);

        // with domain reload off, last session's handlers would point at destroyed objects
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            commands.Clear();
            Register("help", "help", "List every command", _ => Help());
        }

        // register in BeforeSceneLoad or later, so the reset above has already run
        public static void Register(string name, string usage, string description, Handler run) => commands[name] = new Command(usage, description, run);

        public static void Unregister(string name) => commands.Remove(name);

        // for Tab completion; sorted so a list of several matches reads alphabetically
        public static IEnumerable<string> NamesStartingWith(string prefix) =>
            commands.Keys.Where(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).OrderBy(name => name, StringComparer.OrdinalIgnoreCase);

        public static string Execute(string line)
        {
            string[] words = Split(line);
            if (words.Length == 0) return null;
            if (!commands.TryGetValue(words[0], out Command command)) return $"Unknown command '{words[0]}'. Type help for a list.";
            try
            {
                return command.Run(words[1..]);
            }
            // a typo'd argument shouldn't take the console down with it
            catch (Exception exception)
            {
                return $"{exception.Message}\nUsage: {command.Usage}";
            }
        }

        // double quotes group words, so a scene or note name with spaces stays one argument
        static string[] Split(string line)
        {
            var words = new List<string>();
            var word = new StringBuilder();
            bool quoted = false;
            foreach (char character in line)
            {
                if (character == '"')
                {
                    quoted = !quoted;
                    continue;
                }
                if (char.IsWhiteSpace(character) && !quoted)
                {
                    if (word.Length > 0) words.Add(word.ToString());
                    word.Clear();
                    continue;
                }
                word.Append(character);
            }
            if (word.Length > 0) words.Add(word.ToString());
            return words.ToArray();
        }

        static string Help()
        {
            var text = new StringBuilder();
            foreach (var pair in commands.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                // the console font is proportional, so padding into columns wouldn't line up anyway
                text.Append(pair.Value.Usage).Append("  -  ").Append(pair.Value.Description).Append('\n');
            }
            return text.ToString().TrimEnd();
        }
    }
}
