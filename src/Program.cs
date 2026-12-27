using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;

[assembly: AssemblyMetadata("Based on", "query by Ryan Vogel (MIT)")]

namespace Hush
{
    static class Program
    {
        static void Say(string message) { Console.Error.WriteLine("hush: " + message); }

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                if (args.Length == 0)
                {
                    // Double-clicked in Explorer: this console holds nobody else, so it can go.
                    if (Native.GetConsoleProcessList(new int[2], 2) != 1) { Console.Error.Write(Request.Usage); return 2; }
                    Native.FreeConsole();
                    return Ask(Request.Welcome());
                }
                if (args[0] == "install") { Say("added to Claude Code: " + Install()); return 0; }
                if (args[0] == "-h" || args[0] == "--help" || args[0] == "help") { Output.Print(Request.Usage); return 0; }
                return Ask(Request.Parse(args));
            }
            catch (ExitException e) { Say(e.Message); return e.Status; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Say(e.Message); return 1; }
        }

        /// Puts this program and its instructions for agents in Claude Code's folder of personal skills.
        static string Install()
        {
            string home = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            if (string.IsNullOrEmpty(home)) home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
            string folder = Path.Combine(home, "skills", "hush"), here = Assembly.GetExecutingAssembly().Location, there = Path.Combine(folder, "hush.exe");
            Directory.CreateDirectory(folder);
            if (!string.Equals(here, Path.GetFullPath(there), StringComparison.OrdinalIgnoreCase)) File.WriteAllBytes(there, File.ReadAllBytes(here));
            foreach (var name in new[] { "SKILL.md", "LICENSE.query" })
                using (var from = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                using (var to = File.Create(Path.Combine(folder, name))) from.CopyTo(to);
            return folder;
        }

        static void Remember(List<KeyValuePair<string, string>> values)
        {
            foreach (var value in values)
            {
                try { Native.SaveSecret(value.Key, value.Value); }
                catch (Win32Exception e) { Say("could not remember " + value.Key + ": " + e.Message); }
            }
        }

        static int Ask(Request request)
        {
            if (!Environment.UserInteractive) throw new ExitException(1, "no desktop to show the pop-up on. Set the variables yourself instead.");

            Process child = null;
            int status = 0;
            string names = string.Join(", ", request.Keys.Select(k => k.Name));
            var prompt = new Prompt(request);
            // Runs the moment the person presses Enter, while the character is still leaving.
            prompt.Provided += (values, remember) =>
            {
                try
                {
                    if (request.Mode == Mode.Welcome) { if (remember) Install(); }
                    else if (remember) Remember(values);
                    if (request.Mode == Mode.Run)
                    {
                        Say("got " + names);
                        // Ctrl+C goes to the command, which decides when to stop.
                        Console.CancelKeyPress += (s, e) => e.Cancel = true;
                        child = Output.Start(request.Command, values);
                        Native.Tie(child);
                    }
                    else if (request.Mode == Mode.Write)
                    {
                        Output.MergeDotenv(values, request.File);
                        Say("wrote " + names + " to " + request.File);
                    }
                    else if (request.Mode == Mode.Get) Output.Print(Output.Render(values, request.Format));
                }
                catch (ExitException e) { Say(e.Message); status = e.Status; }
                catch (Win32Exception e) { Say(e.Message); status = request.Mode == Mode.Run ? 126 : 1; }
                catch (IOException e) { Say(e.Message); status = 1; }
                catch (UnauthorizedAccessException e) { Say(e.Message); status = 1; }
            };
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }.Run(prompt);

            if (prompt.Outcome == Outcome.Canceled) throw new ExitException(1, "canceled");
            if (prompt.Outcome == Outcome.TimedOut) throw new ExitException(124, "timed out after " + request.Timeout + "s");
            if (request.Mode == Mode.Welcome && prompt.Remember)
                MessageBox.Show(status == 0
                    ? "Hush is now part of Claude Code on this PC.\n\nNext time it needs a key, it will ask you this way. You can delete the file you downloaded."
                    : "Hush could not copy itself into Claude Code's folder. Close any other hush note and try again.", "Hush");
            if (child == null) return status;
            child.WaitForExit();
            Native.Untie();
            return child.ExitCode;
        }
    }
}
