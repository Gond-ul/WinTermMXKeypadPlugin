namespace WtDeck
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text;

    // Names, parents, start times and program files of running processes.
    internal static class Processes
    {
        internal struct Entry
        {
            public Int32 Parent;
            public String Name;      // without ".exe", lower case
        }

        // Every running process: its parent and name.
        public static Dictionary<Int32, Entry> Snapshot()
        {
            var map = new Dictionary<Int32, Entry>();
            var snap = Native.CreateToolhelp32Snapshot(Native.SnapProcess, 0);
            if (snap == Native.InvalidHandle)
            {
                return map;
            }
            try
            {
                var e = new Native.ProcessEntry { Size = (UInt32)Marshal.SizeOf(typeof(Native.ProcessEntry)) };
                if (Native.Process32FirstW(snap, ref e))
                {
                    do
                    {
                        map[(Int32)e.ProcessId] = new Entry { Parent = (Int32)e.ParentProcessId, Name = Short(e.ExeFile) };
                    }
                    while (Native.Process32NextW(snap, ref e));
                }
            }
            finally
            {
                Native.CloseHandle(snap);
            }
            return map;
        }

        public static String Short(String exe)
        {
            var name = Path.GetFileName(exe ?? "") ?? "";
            return (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name).ToLowerInvariant();
        }

        // When the process started, in milliseconds since 1970 (0 if it cannot be asked), and its
        // program file. The start time tells a process from a later one that got the same id.
        public static (Double StartedMs, String Path) Details(Int32 pid, Boolean wantPath = true)
        {
            var h = Native.OpenProcess(Native.QueryLimitedInformation, false, (UInt32)pid);
            if (h == IntPtr.Zero)
            {
                return (0, null);
            }
            try
            {
                Double started = 0;
                if (Native.GetProcessTimes(h, out var creation, out _, out _, out _))
                {
                    started = (creation - 116444736000000000L) / 10000;      // FILETIME: 100 ns since 1601
                }
                String path = null;
                if (wantPath)
                {
                    var sb = new StringBuilder(1024);
                    var size = (UInt32)sb.Capacity;
                    if (Native.QueryFullProcessImageNameW(h, 0, sb, ref size))
                    {
                        path = sb.ToString();
                    }
                }
                return (started, path);
            }
            finally
            {
                Native.CloseHandle(h);
            }
        }
    }
}
