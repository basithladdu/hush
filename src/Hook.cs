using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Hush
{
    /// Claude Code calls this at fixed moments. It tells each session about hush, and turns back a request
    /// for a key that would go through the chat or a terminal prompt.
    static class Hook
    {
        const string Secret = @"(?:api[ _-]?keys?|secret(?: key)?s?|(?:access |auth |bearer |bot )?tokens?|passwords?|passphrases?|credentials?|connection strings?)\b";
        static readonly Regex asks = new Regex(@"\b(?:paste|send|share|give|provide|enter|type|drop|supply|tell)\b[^.?!\n]{0,40}\b(?:your|the|an?|new|its|that|those|these)\b[^.?!\n]{0,40}\b" + Secret, RegexOptions.IgnoreCase);
        static readonly Regex[] prompts =
        {
            new Regex(@"(?<!\|\s*(?:npx\s+(?:--yes\s+|-y\s+)?)?)\bwrangler(?:@\S+)?\s+(?:pages\s+|versions\s+)?secret\s+put\b[^<|]*$", RegexOptions.Multiline),
            new Regex(@"(?<!\|\s*)\bgh\s+secret\s+set\b(?!.*(?:\s-b|--body|\s-f|--env-file|<))", RegexOptions.Multiline),
            new Regex(@"(?<!\|\s*)\bvercel\s+env\s+add\b[^<|]*$", RegexOptions.Multiline),
            new Regex(@"\bRead-Host\b.*(?:-AsSecureString|" + Secret + ")", RegexOptions.IgnoreCase),
            new Regex(@"\bGet-Credential\b", RegexOptions.IgnoreCase),
            new Regex(@"\bread\s+(?:-\w+\s+)*-\w*s\w*\b"),
        };

        static string Program { get { return Assembly.GetExecutingAssembly().Location.Replace('\\', '/'); } }

        static string Rule
        {
            get
            {
                return "On this PC, API keys, tokens and passwords come from the person through hush, a pop-up on their screen, never through the chat, a terminal prompt or a file they edit. "
                    + "Program: " + Program + "\n"
                    + "- Use them in a command: \"" + Program + "\" run KEY1 KEY2 --reason \"why\" --timeout 570 -- COMMAND\n"
                    + "- Put them in a Cloudflare Worker: \"" + Program + "\" cloudflare KEY1 KEY2 --reason \"why\" --timeout 570 (runs wrangler secret bulk in the current folder)\n"
                    + "- Put them in a dotenv file that git ignores: \"" + Program + "\" write .env KEY1 KEY2 --reason \"why\" --timeout 570\n"
                    + "Kept keys come back filled in, so the person only presses Enter. Call it in the foreground with a 600000 ms timeout. The hush skill has the details.";
            }
        }

        public static void Answer(string input)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var call = json.Deserialize<Dictionary<string, object>>(input);
            Dictionary<string, object> reply = null;
            switch (Text(call, "hook_event_name"))
            {
                case "SessionStart":
                case "SubagentStart":
                    reply = Output("additionalContext", Rule, Text(call, "hook_event_name"));
                    break;
                case "PreToolUse":
                    object raw;
                    call.TryGetValue("tool_input", out raw);
                    var tool = raw as Dictionary<string, object> ?? new Dictionary<string, object>();
                    string command = Text(tool, "command");
                    bool wrong = Text(call, "tool_name") == "AskUserQuestion" ? Strings(tool).Any(asks.IsMatch)
                        : command.IndexOf("hush", StringComparison.OrdinalIgnoreCase) < 0 && prompts.Any(p => p.IsMatch(command));
                    if (!wrong) return;
                    reply = Output("permissionDecision", "deny", "PreToolUse");
                    ((Dictionary<string, object>)reply["hookSpecificOutput"])["permissionDecisionReason"] = "This asks the person for a secret outside hush. " + Rule;
                    break;
                case "Stop":
                    object again;
                    if (call.TryGetValue("stop_hook_active", out again) && Equals(again, true)) return;
                    string said = Text(call, "last_assistant_message");
                    if (!asks.IsMatch(said) || said.IndexOf("hush", StringComparison.OrdinalIgnoreCase) >= 0) return;
                    reply = new Dictionary<string, object>
                    {
                        { "decision", "block" },
                        { "reason", "The last message seems to ask the person for a secret in the chat. If it does, ask with hush now instead. If it does not, simply finish.\n" + Rule },
                    };
                    break;
            }
            if (reply != null) Hush.Output.Print(json.Serialize(reply) + "\n");
        }

        /// The part of Claude Code's settings.json that switches this on.
        public static string Settings()
        {
            Func<string, string, string> on = (moment, matcher) => "    \"" + moment + "\": [{ " + (matcher == null ? "" : "\"matcher\": \"" + matcher + "\", ")
                + "\"hooks\": [{ \"type\": \"command\", \"command\": " + new JavaScriptSerializer().Serialize(Program) + ", \"args\": [\"hook\"], \"timeout\": 10 }] }]";
            return "{\n  \"hooks\": {\n" + string.Join(",\n", on("SessionStart", null), on("SubagentStart", null), on("PreToolUse", "Bash|PowerShell|AskUserQuestion"), on("Stop", null)) + "\n  }\n}\n";
        }

        static Dictionary<string, object> Output(string name, string value, string moment)
        {
            return new Dictionary<string, object> { { "hookSpecificOutput", new Dictionary<string, object> { { "hookEventName", moment }, { name, value } } } };
        }

        static string Text(Dictionary<string, object> from, string name)
        {
            object value;
            return from.TryGetValue(name, out value) ? value as string ?? "" : "";
        }

        static IEnumerable<string> Strings(object value)
        {
            if (value is string) return new[] { (string)value };
            var map = value as Dictionary<string, object>;
            var many = map != null ? map.Values : value as IEnumerable;
            return many == null ? new string[0] : many.Cast<object>().SelectMany(Strings);
        }
    }
}
