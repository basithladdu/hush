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

            var command = request.Mode == Mode.Run ? Output.Prepare(request.Command) : null;
            Process child = null;
            int status = 0;
            string names = string.Join(", ", request.Keys.Select(k => k.Name));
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
                    if (remember && request.Mode < Mode.Demo) Remember(values);
                    if (request.Mode == Mode.Run)
                    {
                        Say("got " + names);
                        // Ctrl+C goes to the command, which decides when to stop.
                        Console.CancelKeyPress += (s, e) => e.Cancel = true;
                        child = Output.Start(command, values);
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
            if (child == null) return status;
            child.WaitForExit();
            Native.Untie();
            return child.ExitCode;
        }
    }
}
