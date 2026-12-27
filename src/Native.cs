using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Hush
{
    static class Native
    {
        // Windows on screen

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public int Flags; }

        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT point, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr window, int key, byte alpha, int flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateWindowEx(int extended, string kind, string title, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);

        /// A black sheet over one screen that lets clicks through. A plain window, because fading it costs WPF nothing.
        public static IntPtr CreateShade(RECT screen)
        {
            const int layered = 0x80000, transparent = 0x20, toolWindow = 0x80, topmost = 8, noActivate = 0x8000000;
            const int popup = unchecked((int)0x80000000), blackRectangle = 4;
            return CreateWindowEx(layered | transparent | toolWindow | topmost | noActivate, "Static", "", popup | blackRectangle,
                screen.Left, screen.Top, screen.Right - screen.Left, screen.Bottom - screen.Top, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }

        public static void Shade(IntPtr shade, double darkness)
        {
            SetLayeredWindowAttributes(shade, 0, (byte)(255 * Math.Max(0, Math.Min(1, darkness))), 2);
            ShowWindow(shade, darkness > 0.004 ? 4 : 0);
        }

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, IntPtr process);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(int from, int to, bool attach);
        [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();

        /// Windows lets only the program in front hand over the keyboard, so join its input for a moment.
        public static void TakeKeyboard(IntPtr window)
        {
            int front = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero), here = GetCurrentThreadId();
            bool joined = front != 0 && front != here && AttachThreadInput(here, front, true);
            SetForegroundWindow(window);
            if (joined) AttachThreadInput(here, front, false);
        }

        public static void MoveTo(IntPtr window, int x, int y) { SetWindowPos(window, IntPtr.Zero, x, y, 0, 0, 1 | 4 | 16); }

        /// The screen the mouse is on, in real pixels.
        public static RECT ScreenWithMouse()
        {
            POINT mouse;
            GetCursorPos(out mouse);
            var info = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
            GetMonitorInfo(MonitorFromPoint(mouse, 2), ref info);
            return info.Monitor;
        }

        // Files

        public const int MOVEFILE_REPLACE_EXISTING = 1;
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool MoveFileEx(string from, string to, int flags);

        [DllImport("kernel32.dll")] public static extern int GetConsoleProcessList(int[] ids, int count);
        [DllImport("kernel32.dll")] public static extern bool FreeConsole();

        // Who is asking

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32
        {
            public int Size, Usage, Id; public IntPtr Heap; public int Module, Threads, ParentId, Priority, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
        }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(int flags, int id);
        [DllImport("kernel32.dll", EntryPoint = "Process32FirstW", CharSet = CharSet.Unicode)] static extern bool Process32First(IntPtr snapshot, ref PROCESSENTRY32 entry);
        [DllImport("kernel32.dll", EntryPoint = "Process32NextW", CharSet = CharSet.Unicode)] static extern bool Process32Next(IntPtr snapshot, ref PROCESSENTRY32 entry);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        static readonly Dictionary<string, string> KnownAgents = new Dictionary<string, string>
        {
            { "claude", "Claude" }, { "codex", "Codex" }, { "cursor", "Cursor" }, { "code", "VS Code" },
            { "windsurf", "Windsurf" }, { "opencode", "OpenCode" }, { "gemini", "Gemini" },
        };

        /// The first known agent among the programs that started this one.
        public static string Requester()
        {
            var parents = new Dictionary<int, PROCESSENTRY32>();
            var entry = new PROCESSENTRY32 { Size = Marshal.SizeOf(typeof(PROCESSENTRY32)) };
            IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
            for (bool more = Process32First(snapshot, ref entry); more; more = Process32Next(snapshot, ref entry)) parents[entry.Id] = entry;
            CloseHandle(snapshot);

            int id = Process.GetCurrentProcess().Id;
            for (int i = 0; i < 12 && parents.TryGetValue(id, out entry); i++, id = entry.ParentId)
            {
                string agent;
                if (KnownAgents.TryGetValue(System.IO.Path.GetFileNameWithoutExtension(entry.File).ToLowerInvariant(), out agent)) return agent;
            }
            return "An agent";
        }

        // Saved secrets, in Windows Credential Manager

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CREDENTIAL
        {
            public int Flags, Type; public string TargetName, Comment; public long LastWritten;
            public int BlobSize; public IntPtr Blob; public int Persist, AttributeCount; public IntPtr Attributes; public string Alias, UserName;
        }
        [DllImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CredWrite(ref CREDENTIAL credential, int flags);
        [DllImport("advapi32.dll", EntryPoint = "CredReadW", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CredRead(string target, int type, int flags, out IntPtr credential);
        [DllImport("advapi32.dll")] static extern void CredFree(IntPtr credential);

        public static void SaveSecret(string name, string value)
        {
            var bytes = Encoding.Unicode.GetBytes(value);
            IntPtr blob = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, blob, bytes.Length);
                var credential = new CREDENTIAL { Type = 1, TargetName = "hush:" + name, UserName = name, Blob = blob, BlobSize = bytes.Length, Persist = 2 };
                if (!CredWrite(ref credential, 0)) throw new Win32Exception();
            }
            finally { Marshal.FreeHGlobal(blob); }
        }

        public static string SavedSecret(string name)
        {
            IntPtr found;
            if (!CredRead("hush:" + name, 1, 0, out found)) return null;
            try
            {
                var credential = (CREDENTIAL)Marshal.PtrToStructure(found, typeof(CREDENTIAL));
                return Marshal.PtrToStringUni(credential.Blob, credential.BlobSize / 2);
            }
            finally { CredFree(found); }
        }

        // Stopping hush stops the command it started

        [StructLayout(LayoutKind.Sequential)]
        struct JOBLIMITS
        {
            public long ProcessTime, JobTime; public int LimitFlags; public UIntPtr MinWorkingSet, MaxWorkingSet; public int ActiveProcesses;
            public UIntPtr Affinity; public int Priority, Scheduling; public ulong Io1, Io2, Io3, Io4, Io5, Io6; public UIntPtr Memory1, Memory2, Memory3, Memory4;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr security, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int kind, ref JOBLIMITS limits, int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        static IntPtr job;

        static void KillWithHush(bool on)
        {
            var limits = new JOBLIMITS { LimitFlags = on ? 0x2000 : 0 };
            SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf(typeof(JOBLIMITS)));
        }

        public static void Tie(Process child)
        {
            job = CreateJobObject(IntPtr.Zero, null);
            KillWithHush(true);
            AssignProcessToJobObject(job, child.Handle);
        }

        /// After the command ends normally, anything it left running, such as a server, may stay.
        public static void Untie() { KillWithHush(false); }
    }
}
