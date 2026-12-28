using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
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
                    return Installation.Running ? Keys() : Ask(Request.Welcome());
                }
                switch (args.Length == 1 ? args[0] : "")
                {
                    case "keys":
                        if (Native.GetConsoleProcessList(new int[2], 2) == 1) Native.FreeConsole();
                        return Keys();
                    case "list":
                        Output.Print(string.Concat(Vault.All().Select(e => e.Project + "\t" + e.Name + "\n")));
                        return 0;
                    case "hooks": Output.Print(Hook.Settings()); return 0;
                    case "hook":
                        // Whatever goes wrong here must not get in the way of the agent's own work.
                        try { using (var input = new StreamReader(Console.OpenStandardInput())) Hook.Answer(input.ReadToEnd()); }
                        catch (Exception e) { Say("hook: " + e.GetType().Name); }
                        return 0;
                }
                if (args[0] == "-h" || args[0] == "--help" || args[0] == "help") { Output.Print(Request.Usage); return 0; }
                var request = Request.Parse(args);
                if (request.Mode != Mode.Install) return Ask(request);
                Installation.Install(request.Character);
                Say("added to Claude Code: " + Installation.Folder);
                return 0;
            }
            catch (ExitException e) { Say(e.Message); return e.Status; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Say(e.Message); return 1; }
        }

        static int Keys() { new Application().Run(new KeysWindow()); return 0; }

        static void Keep(string project, List<KeyValuePair<string, string>> values)
        {
            foreach (var value in values)
            {
                try { Vault.Keep(project, value.Key, value.Value); }
                catch (Win32Exception e) { Say("could not keep " + value.Key + ": " + e.Message); }
            }
        }

        static int Ask(Request request)
        {
            if (!Environment.UserInteractive) throw new ExitException(1, "no desktop to show the pop-up on. Set the variables yourself instead.");

            var command = request.Mode <= Mode.Cloudflare ? Output.Prepare(request.Command) : null;
            Process child = null;
            int status = 0;
            string names = string.Join(", ", request.Keys.Select(k => k.Name));
            // Several agents may ask at once. Their notes come one after the other.
            var turn = new Mutex(false, @"Local\hush-note");
            var waited = Stopwatch.StartNew();
            try
            {
                if (!turn.WaitOne(request.Timeout == null ? -1 : (int)(request.Timeout.Value * 1000))) throw new ExitException(124, "timed out behind another note");
            }
            catch (AbandonedMutexException) { }
            if (request.Timeout != null) request.Timeout = Math.Max(1, request.Timeout.Value - waited.Elapsed.TotalSeconds);
            var prompt = new Prompt(request);
            if (request.Mode == Mode.Welcome) prompt.Install = character =>
            {
                try { Installation.Install(character); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    return "Almost!\nI could not copy myself into Claude Code's folder. Close any other hush note and open this file again.\n\n" + e.Message;
                }
                return "I'm in!\nNext time Claude Code needs a key, I'll climb down and ask you here, so it stays out of the chat.\n\nTo see it, tell Claude Code: \u201CUse hush to ask me for TEST_KEY.\u201D\n\nYou can delete the file you downloaded.";
            };
            // Runs the moment the person presses Enter, while the character is still leaving.
            prompt.Provided += (values, remember) =>
            {
                try
                {
                    if (remember && request.Mode < Mode.Get) Keep(request.Project, values);
                    if (request.Mode <= Mode.Cloudflare)
                    {
                        Say("got " + names);
                        // Ctrl+C goes to the command, which decides when to stop.
                        Console.CancelKeyPress += (s, e) => e.Cancel = true;
                        child = request.Mode == Mode.Run ? Output.Start(command, values) : Output.Feed(command, values);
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
                catch (Win32Exception e) { Say(e.Message); status = request.Mode <= Mode.Cloudflare ? 126 : 1; }
                catch (IOException e) { Say(e.Message); status = 1; }
                catch (UnauthorizedAccessException e) { Say(e.Message); status = 1; }
            };
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }.Run(prompt);
            turn.ReleaseMutex();

            if (prompt.Outcome == Outcome.Canceled) throw new ExitException(1, "canceled");
            if (prompt.Outcome == Outcome.TimedOut) throw new ExitException(124, "timed out");
            if (child == null) return status;
            child.WaitForExit();
            Native.Untie();
            return child.ExitCode;
        }
    }
}
