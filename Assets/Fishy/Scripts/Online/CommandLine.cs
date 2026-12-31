using System;
using System.IO;
using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Launch options for testing co-op, e.g. two copies on one PC:
    ///   Fishy.exe -host            host through Relay (the join code is also saved for -join)
    ///   Fishy.exe -join [CODE]     join; with no code, uses the code the last -host on this PC saved
    ///   add -local                 skip Relay and connect straight to this PC (port 7777, no internet needed)
    ///   -join 192.168.1.20         connect straight to a PC on your home network (that PC runs -host -local)
    ///   -profile NAME              separate sign-in and save slot (-join uses "join" unless you set one)
    /// </summary>
    public static class CommandLine
    {
        public static bool Host { get; private set; }
        public static bool Join { get; private set; }
        public static bool Local { get; private set; }
        public static string Code { get; private set; }
        public static string Profile { get; private set; }

        /// <summary>A -host or -join option was given, so skip the title screen.</summary>
        public static bool AutoNet => Host || Join;

        /// <summary>Added to the save key so a second copy on the same PC keeps its own progress.</summary>
        public static string SaveSuffix => string.IsNullOrEmpty(Profile) ? "" : "." + Profile;

        static bool parsed;

        static CommandLine() => Parse();

        public static void Parse()
        {
            if (parsed) return;
            parsed = true;
            string[] args;
            try { args = Environment.GetCommandLineArgs(); }
            catch { return; }
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                string next = i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : null;
                switch (a)
                {
                    case "-host": Host = true; break;
                    case "-local": Local = true; break;
                    case "-join":
                        Join = true;
                        if (next != null) { Code = next; i++; }
                        break;
                    case "-profile":
                        if (next != null) { Profile = Clean(next); i++; }
                        break;
                }
            }
            if (Join && string.IsNullOrEmpty(Profile)) Profile = "join";
        }

        static string Clean(string s)
        {
            var b = new System.Text.StringBuilder();
            foreach (char c in s)
                if ((char.IsLetterOrDigit(c) || c == '-' || c == '_') && b.Length < 30) b.Append(c);
            return b.Length > 0 ? b.ToString() : null;
        }

        static string CodeFile => Path.Combine(Application.persistentDataPath, "last-join-code.txt");

        /// <summary>The host saves its code so a -join on the same PC can find it.</summary>
        public static void SaveCode(string code)
        {
            try { File.WriteAllText(CodeFile, code ?? ""); } catch { }
        }

        public static string SavedCode()
        {
            try { return File.Exists(CodeFile) ? File.ReadAllText(CodeFile).Trim() : null; } catch { return null; }
        }
    }
}
