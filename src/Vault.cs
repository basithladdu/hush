using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Hush
{
    /// Keys kept per project in Windows Credential Manager, which encrypts them for this Windows user.
    static class Vault
    {
        const string Ours = "hush:";
        /// What Windows allows for one credential, in bytes.
        const int Longest = 2560;

        public sealed class Entry { public string Project, Name; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CREDENTIAL
        {
            public int Flags, Type; public string TargetName, Comment; public long LastWritten;
            public int BlobSize; public IntPtr Blob; public int Persist, AttributeCount; public IntPtr Attributes; public string Alias, UserName;
        }
        [DllImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CredWrite(ref CREDENTIAL credential, int flags);
        [DllImport("advapi32.dll", EntryPoint = "CredReadW", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CredRead(string target, int type, int flags, out IntPtr credential);
        [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CredDelete(string target, int type, int flags);
        [DllImport("advapi32.dll", EntryPoint = "CredEnumerateW", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CredEnumerate(string filter, int flags, out int count, out IntPtr credentials);
        [DllImport("advapi32.dll")] static extern void CredFree(IntPtr credential);

        static string Target(string project, string name) { return Ours + project + "/" + name; }

        public static void Keep(string project, string name, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            if (bytes.Length > Longest) throw new Win32Exception("it is longer than the " + Longest + " bytes Windows can keep");
            IntPtr blob = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, blob, bytes.Length);
                // Persist 2: stays on this PC, for this user.
                var credential = new CREDENTIAL { Type = 1, TargetName = Target(project, name), UserName = name, Blob = blob, BlobSize = bytes.Length, Persist = 2 };
                if (!CredWrite(ref credential, 0)) throw new Win32Exception();
            }
            finally { Marshal.FreeHGlobal(blob); }
        }

        /// The kept value, or null.
        public static string Find(string project, string name)
        {
            IntPtr found;
            if (!CredRead(Target(project, name), 1, 0, out found)) return null;
            try
            {
                var credential = (CREDENTIAL)Marshal.PtrToStructure(found, typeof(CREDENTIAL));
                var bytes = new byte[credential.BlobSize];
                if (bytes.Length > 0) Marshal.Copy(credential.Blob, bytes, 0, bytes.Length);
                return Encoding.UTF8.GetString(bytes);
            }
            finally { CredFree(found); }
        }

        public static void Delete(string project, string name) { CredDelete(Target(project, name), 1, 0); }

        /// Every kept key, without its value.
        public static List<Entry> All()
        {
            var entries = new List<Entry>();
            int count;
            IntPtr found;
            if (!CredEnumerate(Ours + "*", 0, out count, out found)) return entries;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    string target = ((CREDENTIAL)Marshal.PtrToStructure(Marshal.ReadIntPtr(found, i * IntPtr.Size), typeof(CREDENTIAL))).TargetName;
                    int slash = target.LastIndexOf('/');
                    if (slash > Ours.Length) entries.Add(new Entry { Project = target.Substring(Ours.Length, slash - Ours.Length), Name = target.Substring(slash + 1) });
                }
            }
            finally { CredFree(found); }
            return entries.OrderBy(e => e.Project, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// The project a folder belongs to: the name of its git repository, also from a worktree, or else of the folder.
        public static string ProjectOf(string folder)
        {
            for (var at = new DirectoryInfo(folder); at != null; at = at.Parent)
            {
                string git = Path.Combine(at.FullName, ".git");
                if (Directory.Exists(git)) return NameOf(at.FullName);
                if (!File.Exists(git)) continue;
                var main = Regex.Match(File.ReadAllText(git), @"gitdir:\s*(.+?)[\\/]\.git[\\/]worktrees[\\/]");
                return NameOf(main.Success ? main.Groups[1].Value : at.FullName);
            }
            return NameOf(folder);
        }

        static string NameOf(string folder)
        {
            string name = folder.Replace('/', '\\').TrimEnd('\\').Split('\\').Last().TrimEnd(':');
            return name == "" ? "this PC" : name;
        }
    }
}
