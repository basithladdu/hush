using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Hush
{
    sealed class KeySpec
    {
        public string Name;
        public string Hint;
    }

    /// The order matters: up to Write values may be kept, from Demo on nothing is real.
    enum Mode { Run, Cloudflare, Write, Get, Demo, Welcome, Install }

    /// A message for the person at the command line, and the exit status that goes with it.
    sealed class ExitException : Exception
    {
        public readonly int Status;
        public ExitException(int status, string message) : base(message) { Status = status; }
    }

    sealed class Request
    {
        public Mode Mode;
        public List<KeySpec> Keys;
        public string[] Command = new string[0];
        public string File;
        public string Format = "env";
        public string Reason;
        /// Kept keys belong to a project.
        public string Project;
        /// For Cloudflare: Pages instead of Workers, and what the note says about it.
        public bool Pages;
        public string Destination;
        public string Character;
        public double? Timeout;

        static readonly string[] Characters = { "raccoon", "dog", "none" };
        static readonly string[] Formats = { "env", "export", "powershell", "json" };

        public const string Usage = @"hush: ask a person for secrets in a pop-up, not in chat

  hush run KEY... [options] -- COMMAND [ARGS...]
      Run COMMAND with the values set as environment variables.
      hush never prints the values. Use this from agents.

  hush cloudflare KEY... [--pages] [options] [-- WRANGLER OPTIONS]
      Set the values as secrets of the Cloudflare Worker in this folder, with
      your own wrangler. Options such as --name or --env go after the --.

  hush write FILE KEY... [options]
      Merge the values into a dotenv FILE that only you can read.

  hush get KEY... [options] [--format env|export|powershell|json]
      Print the values. Whoever reads the output sees them.

  hush demo [--character NAME]
      Show the pop-up. Whatever you type is thrown away.

  hush keys
      Open the window with the kept keys: add, replace or delete them.

  hush list
      Print project and name of each kept key, never a value.

  hush hooks
      Print the Claude Code settings that make every session ask this way.

  hush install [--character NAME]
      Add hush to Claude Code for this user, so it asks this way by itself,
      and keep the character you choose.

A KEY may carry a hint after a colon:
  hush run ""STRIPE_KEY:Restricted key, test mode"" -- npm test

Options:
  --reason TEXT       Why the values are needed, shown on the note
  --project NAME      Whose kept keys to use. Defaults to the git repository
                      or folder you are in.
  --timeout SECONDS   Give up with exit status 124 if nobody answers
  --character NAME    raccoon, dog or none. Defaults to HUSH_CHARACTER,
                      then the one you installed with, then raccoon.

Exit status: 0 provided, 1 canceled, 2 usage error, 124 timed out.
For run, the exit status is the command's own.
";

        /// Double-clicked in Explorer: a try-out that also offers to install.
        public static Request Welcome()
        {
            var request = Parse(new[] { "demo", "ANY_KEY:type whatever you like", "--reason", "Hi! Try handing me a pretend key." });
            request.Mode = Mode.Welcome;
            if (request.Character == "none") request.Character = "raccoon";
            return request;
        }

        static ExitException Bad(string message) { return new ExitException(2, message); }

        public static Request Parse(string[] argv)
        {
            var args = argv.Skip(1).ToList();
            var request = new Request();
            int dash = args.IndexOf("--");
            if (dash >= 0)
            {
                request.Command = args.Skip(dash + 1).ToArray();
                args = args.Take(dash).ToList();
            }

            var positionals = new List<string>();
            string character = Environment.GetEnvironmentVariable("HUSH_CHARACTER");
            for (int i = 0; i < args.Count; i++)
            {
                string arg = args[i];
                Func<string> value = () =>
                {
                    if (++i >= args.Count) throw Bad(arg + " needs a value");
                    return args[i];
                };
                switch (arg)
                {
                    case "--reason": request.Reason = value(); break;
                    case "--pages": request.Pages = true; break;
                    case "--project":
                        request.Project = value().Trim();
                        if (request.Project == "" || request.Project.Contains("/")) throw Bad("a project name has no slash and is not empty");
                        break;
                    case "--character": character = value(); break;
                    case "--format":
                        request.Format = value();
                        if (!Formats.Contains(request.Format)) throw Bad("unknown format " + request.Format);
                        break;
                    case "--timeout":
                        string raw = value();
                        double seconds;
                        if (!double.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out seconds)
                            || seconds <= 0 || seconds > 86400) throw Bad("invalid timeout " + raw);
                        request.Timeout = seconds;
                        break;
                    default:
                        if (arg.StartsWith("--")) throw Bad("unknown option " + arg);
                        positionals.Add(arg);
                        break;
                }
            }
            if (string.IsNullOrEmpty(character)) character = Installation.Character;
            if (!Characters.Contains(character)) throw Bad("unknown character " + character + "; use " + string.Join(", ", Characters));
            request.Character = character;

            switch (argv[0])
            {
                case "run":
                    request.Mode = Mode.Run;
                    if (request.Command.Length == 0) throw Bad("run needs a command after --");
                    break;
                case "cloudflare":
                    request.Mode = Mode.Cloudflare;
                    var wrangler = request.Command;
                    request.Destination = Wrangler.Describe(wrangler, request.Pages);
                    request.Command = Wrangler.Command(wrangler, request.Pages);
                    break;
                case "write":
                    request.Mode = Mode.Write;
                    if (positionals.Count == 0) throw Bad("write needs a FILE");
                    request.File = positionals[0];
                    positionals.RemoveAt(0);
                    string full;
                    try { full = Path.GetFullPath(request.File); }
                    catch (Exception e) when (e is ArgumentException || e is NotSupportedException) { throw Bad("not a file name: " + request.File); }
                    if (Directory.Exists(full)) throw Bad(request.File + " is a folder");
                    if (!Directory.Exists(Path.GetDirectoryName(full))) throw Bad("no such folder: " + Path.GetDirectoryName(full));
                    break;
                case "get":
                    request.Mode = Mode.Get;
                    break;
                case "demo":
                    request.Mode = Mode.Demo;
                    request.Reason = request.Reason ?? "Run the billing tests against the sandbox";
                    if (positionals.Count == 0) positionals.AddRange(new[] { "OPENAI_API_KEY", "STRIPE_SECRET_KEY:test mode" });
                    break;
                case "install":
                    if (positionals.Count > 0 || dash >= 0) throw Bad("install takes no names");
                    request.Mode = Mode.Install;
                    return request;
                default:
                    throw Bad("unknown command " + argv[0] + "\n\n" + Usage);
            }
            if (request.Pages && request.Mode != Mode.Cloudflare) throw Bad("--pages is for cloudflare");
            if (request.Mode > Mode.Cloudflare && dash >= 0) throw Bad(argv[0] + " does not take a command");
            if (positionals.Count == 0) throw Bad("name at least one KEY");

            request.Project = request.Project ?? Vault.ProjectOf(Directory.GetCurrentDirectory());
            request.Keys = positionals.Select(spec =>
            {
                var parts = spec.Split(new[] { ':' }, 2);
                if (!Regex.IsMatch(parts[0], @"\A[A-Za-z_][A-Za-z0-9_]*\z")) throw Bad("invalid KEY name \"" + parts[0] + "\"");
                return new KeySpec { Name = parts[0], Hint = parts.Length > 1 ? parts[1].Trim() : "" };
            }).ToList();
            // Windows treats Path and PATH as one variable, so compare the names that way too.
            var twice = request.Keys.GroupBy(k => k.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (twice != null) throw Bad(twice.Key + " is listed twice");
            return request;
        }
    }
}
