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
        }
    }
}
