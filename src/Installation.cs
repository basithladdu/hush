using System;
using System.IO;
using System.Reflection;

namespace Hush
{
    /// Hush as one of Claude Code's personal skills: this program, its instructions for agents and the chosen character.
    static class Installation
    {
        public static string Folder
        {
            get
            {
                string home = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
                if (string.IsNullOrEmpty(home)) home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
                return Path.Combine(home, "skills", "hush");
            }
        }

        /// Whether this is the installed copy, not a downloaded one: only that one lies next to the choice of character.
        public static bool Running { get { return File.Exists(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "character.txt")); } }

        static string Choice { get { return Path.Combine(Folder, "character.txt"); } }

        /// The one chosen when installing. A missing or edited file must not stop the note from opening.
        public static string Character
        {
            get
            {
                try { string saved = File.ReadAllText(Choice).Trim(); if (saved == "dog" || saved == "none") return saved; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return "raccoon";
            }
        }

        public static void Install(string character)
        {
            string here = Assembly.GetExecutingAssembly().Location, there = Path.GetFullPath(Path.Combine(Folder, "hush.exe"));
            Directory.CreateDirectory(Folder);
            if (!string.Equals(here, there, StringComparison.OrdinalIgnoreCase)) File.WriteAllBytes(there, File.ReadAllBytes(here));
            foreach (var name in new[] { "SKILL.md", "LICENSE.query" })
                using (var from = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                using (var to = File.Create(Path.Combine(Folder, name))) from.CopyTo(to);
            File.WriteAllText(Choice, character);
            AddToStartMenu(there);
        }

        /// "Hush keys" in the Start menu. Windows makes shortcuts only through its script object.
        static void AddToStartMenu(string program)
        {
            var kind = Type.GetTypeFromProgID("WScript.Shell");
            if (kind == null) return;
            object shell = Activator.CreateInstance(kind);
            object link = kind.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Hush keys.lnk") });
            Action<string, string> set = (name, value) => link.GetType().InvokeMember(name, BindingFlags.SetProperty, null, link, new object[] { value });
            set("TargetPath", program);
            set("Arguments", "keys");
            set("Description", "The API keys hush keeps for your projects");
            link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
    }
}
