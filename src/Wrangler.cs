using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Hush
{
    /// Secrets for a Cloudflare Worker, set by the person's own wrangler and its sign-in.
    static class Wrangler
    {
        /// `wrangler secret bulk` with no file reads JSON from its input, so the values never touch the disk or a command line.
        public static string[] Command(string[] options, bool pages)
        {
            return Program().Concat(pages ? new[] { "pages", "secret", "bulk" } : new[] { "secret", "bulk" }).Concat(options).ToArray();
        }

        /// The project's own wrangler first, as npx would.
        static string[] Program()
        {
            for (var at = new DirectoryInfo(Directory.GetCurrentDirectory()); at != null; at = at.Parent)
            {
                string local = Path.Combine(at.FullName, @"node_modules\.bin\wrangler.cmd");
                if (File.Exists(local)) return new[] { local };
            }
            try { return new[] { Output.Resolve("wrangler") }; }
            catch (ExitException) { return new[] { "npx", "wrangler" }; }
        }

        /// Names the Worker when that is certain, and shows the options otherwise.
        public static string Describe(string[] options, bool pages)
        {
            string kind = pages ? "Cloudflare Pages" : "Cloudflare Worker", flag = pages ? "--project-name" : "--name", name = null;
            int at = Array.IndexOf(options, flag);
            if (at >= 0 && at + 1 < options.Length) name = options[at + 1];
            else if (options.Length == 0)
                foreach (var file in new[] { "wrangler.json", "wrangler.jsonc", "wrangler.toml" }.Where(File.Exists).Take(1))
                {
                    var found = Regex.Match(File.ReadAllText(file), @"^\s*""?name""?\s*[=:]\s*[""']([^""']+)[""']", RegexOptions.Multiline);
                    if (found.Success) name = found.Groups[1].Value;
                }
            bool plain = options.Length == 0 || (options.Length == 2 && at == 0);
            return kind + (name == null ? "" : " " + name) + (plain ? "" : " (" + string.Join(" ", options.Select(Output.QuoteArgument)) + ")") + (pages ? "" : ", live at once");
        }
    }
}
