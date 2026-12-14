namespace WtDeck
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.InteropServices;
    using System.Text;

    // The console of another program. Every terminal pane has its own console, shared by the shell
    // and whatever runs in it, so attaching to it by process id reaches exactly that pane whether or
    // not its tab is selected or its window is in front. A program has one console at a time: attach,
    // do one thing, detach.
    internal static class PaneConsole
    {
        public static void Attach(Int32 pid)
        {
            Native.FreeConsole();
            if (!Native.AttachConsole((UInt32)pid))
            {
                var error = Marshal.GetLastWin32Error();
                throw new Fail(error switch
                {
                    5 => $"no access to the console of process {pid} (is it running as administrator?)",
                    6 => $"process {pid} has no console",
                    31 or 87 => $"process {pid} is not running",
                    _ => $"cannot attach to the console of process {pid}: error {error}",
                });
            }
            // A Ctrl+C sent to that console goes to every program attached to it, this one included.
            Native.SetConsoleCtrlHandler(IntPtr.Zero, true);
        }

        public static void Detach() => Native.FreeConsole();

        // Runs `work` attached to the console of `pid`.
        public static T With<T>(Int32 pid, Func<T> work)
        {
            Attach(pid);
            try
            {
                return work();
            }
            finally
            {
                Detach();
            }
        }

        public static IntPtr Window => Native.GetConsoleWindow();

        public static String Title
        {
            get
            {
                var sb = new StringBuilder(4096);
                var n = Native.GetConsoleTitleW(sb, (UInt32)sb.Capacity);
                return n == 0 ? "" : sb.ToString();
            }
        }

        public static Boolean SetTitle(String title) => Native.SetConsoleTitleW(title);

        // The programs attached to this console, newest first, without this helper.
        public static List<Int32> Processes
        {
            get
            {
                var buffer = new UInt32[64];
                var n = Native.GetConsoleProcessList(buffer, (UInt32)buffer.Length);
                if (n > buffer.Length)
                {
                    buffer = new UInt32[n + 16];
                    n = Native.GetConsoleProcessList(buffer, (UInt32)buffer.Length);
                }
                var self = Native.GetCurrentProcessId();
                var list = new List<Int32>();
                for (var i = 0; i < n && i < buffer.Length; i++)
                {
                    if (buffer[i] != self && buffer[i] != 0)
                    {
                        list.Add((Int32)buffer[i]);
                    }
                }
                return list;
            }
        }

        private static IntPtr Open(String name)
        {
            var h = Native.CreateFileW(name, Native.GenericRead | Native.GenericWrite, Native.ShareReadWrite, IntPtr.Zero, Native.OpenExisting, 0, IntPtr.Zero);
            if (h == Native.InvalidHandle || h == IntPtr.Zero)
            {
                throw new Fail($"cannot open {name}: error {Marshal.GetLastWin32Error()}");
            }
            return h;
        }

        public static UInt32 InputMode
        {
            get
            {
                var h = Open("CONIN$");
                try
                {
                    return Native.GetConsoleMode(h, out var mode) ? mode : 0;
                }
                finally
                {
                    Native.CloseHandle(h);
                }
            }
        }

        public static void WriteInput(Native.InputRecord[] records)
        {
            if (records.Length == 0)
            {
                return;
            }
            var h = Open("CONIN$");
            try
            {
                if (!Native.WriteConsoleInputW(h, records, (UInt32)records.Length, out var written) || written != records.Length)
                {
                    throw new Fail($"the console did not take the keys: error {Marshal.GetLastWin32Error()}");
                }
            }
            finally
            {
                Native.CloseHandle(h);
            }
        }

        // What is on the screen right now, one string per line, without trailing spaces.
        public static List<String> Screen()
        {
            var lines = new List<String>();
            var h = Open("CONOUT$");
            try
            {
                if (!Native.GetConsoleScreenBufferInfo(h, out var info))
                {
                    throw new Fail($"cannot read the screen: error {Marshal.GetLastWin32Error()}");
                }
                var width = Math.Max(1, (Int32)info.Size.X);
                var buffer = new Char[width];
                for (Int32 y = info.Window.Top; y <= info.Window.Bottom; y++)
                {
                    var from = new Native.Coord { X = 0, Y = (Int16)y };
                    if (!Native.ReadConsoleOutputCharacterW(h, buffer, (UInt32)width, from, out var read))
                    {
                        read = 0;
                    }
                    lines.Add(new String(buffer, 0, (Int32)read).TrimEnd(' ', '\0'));
                }
            }
            finally
            {
                Native.CloseHandle(h);
            }
            return lines;
        }
    }
}
