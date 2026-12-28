using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Hush
{
    using Values = List<KeyValuePair<string, string>>;

    static class Output
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        /// Double-quoted dotenv value, readable by dotenv, Bun, Node and docker compose.
        static string DotenvQuote(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n")
                .Replace("\r", "\\r").Replace("$", "\\$") + "\"";
        }

        public static string Render(Values values, string format)
        {
            switch (format)
            {
                case "export": return string.Concat(values.Select(v => "export " + v.Key + "='" + v.Value.Replace("'", "'\\''") + "'\n"));
                case "powershell": return string.Concat(values.Select(v => "$env:" + v.Key + " = '" + v.Value.Replace("'", "''") + "'\n"));
                case "json": return new JavaScriptSerializer().Serialize(values.ToDictionary(v => v.Key, v => v.Value)) + "\n";
                default: return string.Concat(values.Select(v => v.Key + "=" + DotenvQuote(v.Value) + "\n"));
            }
        }

        public static void Print(string text)
        {
            var bytes = Utf8.GetBytes(text);
            using (var stdout = Console.OpenStandardOutput()) stdout.Write(bytes, 0, bytes.Length);
        }

        /// Replaces existing `KEY=` and `export KEY=` lines, appends new ones and keeps every other line.
        /// The file is swapped in whole, readable only by this user and SYSTEM.
        public static void MergeDotenv(Values values, string path)
        {
            path = Path.GetFullPath(path);
            string existing = "";
            Encoding encoding = Utf8;
            if (File.Exists(path))
            {
                var strict = new UTF8Encoding(false, true);
                try { existing = Read(path, strict, out encoding); }
                catch (DecoderFallbackException) { existing = Read(path, Encoding.Default, out encoding); }
                if (encoding == strict) encoding = Utf8;
            }
            // Match whole assignments so a line inside a quoted value can't be mistaken for a key.
            var replacements = values.ToDictionary(v => v.Key, v => DotenvQuote(v.Value));
            var found = new HashSet<string>();
            string merged = Regex.Replace(existing,
                @"(?ms)(?:^|(?<=\r))(?<prefix>[ \t]*(?:export[ \t]+)?(?<name>[\w.-]+)[ \t]*=[ \t]*)" +
                @"(?:""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|`(?:\\.|[^`\\])*`|[^\r\n]*?)(?=[ \t]+#|[ \t]*(?:\r|\n|\z))",
                match =>
                {
                    string name = match.Groups["name"].Value, replacement;
                    if (!replacements.TryGetValue(name, out replacement)) return match.Value;
                    found.Add(name);
                    return match.Groups["prefix"].Value + replacement;
                });
            string newline = Regex.Match(existing, @"\r\n?|\n").Value;
            if (newline == "") newline = "\n";
            foreach (var value in values)
            {
                if (found.Contains(value.Key)) continue;
                if (merged.Length > 0 && !merged.EndsWith("\n") && !merged.EndsWith("\r")) merged += newline;
                merged += value.Key + "=" + replacements[value.Key] + newline;
            }

            var access = new FileSecurity();
            access.SetAccessRuleProtection(true, false);
            foreach (var who in new IdentityReference[] { WindowsIdentity.GetCurrent().User, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
                access.AddAccessRule(new FileSystemAccessRule(who, FileSystemRights.FullControl, AccessControlType.Allow));

            string temporary = path + ".hush-" + Process.GetCurrentProcess().Id;
            try
            {
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileSystemRights.Write, FileShare.None, 4096, FileOptions.None, access))
                {
                    var bom = encoding.GetPreamble();
                    file.Write(bom, 0, bom.Length);
                    var bytes = encoding.GetBytes(merged);
                    file.Write(bytes, 0, bytes.Length);
                }
                if (!Native.MoveFileEx(temporary, path, Native.MOVEFILE_REPLACE_EXISTING)) throw new Win32Exception();
            }
            finally { File.Delete(temporary); }
        }

        static string Read(string path, Encoding otherwise, out Encoding used)
        {
            using (var reader = new StreamReader(path, otherwise, true))
            {
                string text = reader.ReadToEnd();
                used = reader.CurrentEncoding;
                return text;
            }
        }

        /// Finds out how to start the command, so a mistake in it shows before the person is asked for anything.
        public static ProcessStartInfo Prepare(string[] command)
        {
            string file = Resolve(command[0]);
            string extension = Path.GetExtension(file).ToLowerInvariant();
            var info = new ProcessStartInfo { UseShellExecute = false };
            if (extension == ".cmd" || extension == ".bat")
            {
                info.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
                info.Arguments = BatchArguments(file, command.Skip(1));
            }
            else if (extension == ".exe" || extension == ".com")
            {
                info.FileName = file;
                info.Arguments = string.Join(" ", command.Skip(1).Select(QuoteArgument));
            }
            else
            {
                throw new ExitException(126, "Windows can't start " + command[0] + " by itself. Name the program that runs it, such as: -- "
                    + (extension == ".ps1" ? "powershell -File " : extension == ".py" ? "python " : "bash ") + command[0]);
            }
            return info;
        }

        /// Starts the command with the values in its environment. It shares this console and its input and output.
        public static Process Start(ProcessStartInfo info, Values values)
        {
            foreach (var value in values) info.EnvironmentVariables[value.Key] = value.Value;
            return Process.Start(info);
        }

        /// Starts the command and gives it the values as JSON on its input.
        public static Process Feed(ProcessStartInfo info, Values values)
        {
            info.RedirectStandardInput = true;
            // .NET greets the command with the byte order mark of the console's encoding. In UTF-8 that would spoil the JSON.
            var before = Console.InputEncoding;
            bool marked = before.GetPreamble().Length > 0;
            if (marked) Console.InputEncoding = Utf8;
            var child = Process.Start(info);
            if (marked) Console.InputEncoding = before;
            var bytes = Utf8.GetBytes(Render(values, "json"));
            using (var input = child.StandardInput.BaseStream) input.Write(bytes, 0, bytes.Length);
            return child;
        }

        /// Finds the file the way the command prompt would: a path as given, or a name on PATH, with each PATHEXT ending.
        public static string Resolve(string name)
        {
            var endings = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD").Split(';').Where(e => e != "").ToList();
            // A file with no ending, such as the npm script for Unix shells, comes last.
            if (Path.HasExtension(name)) endings.Insert(0, ""); else endings.Add("");
            bool hasFolder = name.IndexOfAny(new[] { '\\', '/' }) >= 0;
            var folders = hasFolder ? new[] { "" } : (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Select(f => f.Trim('"', ' ')).Where(f => f != "");
            foreach (var ending in new[] { true, false })
                foreach (var folder in folders)
                    foreach (var e in endings.Where(x => (x != "" || Path.HasExtension(name)) == ending))
                    {
                        string candidate;
                        try { candidate = Path.GetFullPath(Path.Combine(folder, name + e)); }
                        catch (ArgumentException) { continue; }
                        if (File.Exists(candidate)) return candidate;
                    }
            throw new ExitException(127, name + ": command not found");
        }

        /// Quotes one argument the way Windows programs split their command line.
        public static string QuoteArgument(string argument)
        {
            if (argument != "" && argument.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) return argument;
            var quoted = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in argument)
            {
                if (c == '\\') { slashes++; continue; }
                quoted.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
                slashes = 0;
            }
            return quoted.Append('\\', slashes * 2).Append('"').ToString();
        }

        /// cmd.exe reads batch arguments by its own rules, so quote everything and defuse % signs.
        /// Same approach as Rust's standard library.
        static string BatchArguments(string file, IEnumerable<string> arguments)
        {
            var line = new StringBuilder("/e:ON /v:OFF /d /c \"\"" + file.Replace("%", "%%cd:~,%") + "\"");
            foreach (var argument in arguments)
            {
                if (argument.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0) throw new ExitException(2, "a batch file can't take an argument with a line break");
                string trailing = new string('\\', argument.Length - argument.TrimEnd('\\').Length);
                line.Append(" \"").Append(argument.Replace("\"", "\"\"").Replace("%", "%%cd:~,%")).Append(trailing).Append('"');
            }
            return line.Append('"').ToString();
        }
    }
}
