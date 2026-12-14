namespace WtDeck
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using System.Threading;

    // Windows Terminal's windows, and bringing a window to the front.
    internal static class Win
    {
        public const String TerminalClass = "CASCADIA_HOSTING_WINDOW_CLASS";   // a Windows Terminal window
        public const String PseudoConsoleClass = "PseudoConsoleWindow";        // one per pane, owned by its window
        public const String ClassicConsoleClass = "ConsoleWindowClass";        // a console that is its own window

        public static String Class(IntPtr window)
        {
            if (window == IntPtr.Zero)
            {
                return "";
            }
            var sb = new StringBuilder(256);
            Native.GetClassNameW(window, sb, sb.Capacity);
            return sb.ToString();
        }

        public static String Text(IntPtr window)
        {
            var sb = new StringBuilder(1024);
            Native.GetWindowTextW(window, sb, sb.Capacity);
            return sb.ToString();
        }

        // The windows of a class under `parent` (zero: top-level windows, front to back).
        public static List<IntPtr> OfClass(String className, IntPtr parent = default)
        {
            var list = new List<IntPtr>();
            var h = IntPtr.Zero;
            while (list.Count < 4096 && (h = Native.FindWindowExW(parent, h, className, null)) != IntPtr.Zero)
            {
                list.Add(h);
            }
            return list;
        }

        public static List<IntPtr> Terminals() => OfClass(TerminalClass);

        // The Windows Terminal window a pane's console window belongs to, or zero.
        public static IntPtr TerminalOf(IntPtr consoleWindow)
        {
            foreach (var candidate in new[] { Native.GetWindow(consoleWindow, Native.GwOwner), Native.GetAncestor(consoleWindow, Native.GaParent) })
            {
                if (candidate != IntPtr.Zero && Class(candidate) == TerminalClass)
                {
                    return candidate;
                }
            }
            return IntPtr.Zero;
        }

        // Brings a window to the front (and to the current virtual desktop's view, restoring it if
        // minimized). Windows only lets the program that got the last input do that, and the helper
        // is started by a keypad press, not a keyboard one; so if the plain request is refused it
        // sends a key that means nothing (a key code no keyboard has) to become that program.
        public static Boolean Raise(IntPtr window)
        {
            if (!Native.IsWindow(window))
            {
                return false;
            }
            if (Native.IsIconic(window))
            {
                Native.ShowWindow(window, Native.SwRestore);
            }
            if (Front(window))
            {
                return true;
            }
            const Byte NoKey = 0xE8;        // unassigned virtual key
            Native.keybd_event(NoKey, 0, 0, UIntPtr.Zero);
            Native.keybd_event(NoKey, 0, Native.KeyEventKeyUp, UIntPtr.Zero);
            if (Front(window))
            {
                return true;
            }
            // Last resort: share the input state of the window that is in front now.
            var front = Native.GetForegroundWindow();
            var frontThread = front == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(front, out _);
            var self = Native.GetCurrentThreadId();
            if (frontThread != 0 && frontThread != self && Native.AttachThreadInput(self, frontThread, true))
            {
                try
                {
                    Native.BringWindowToTop(window);
                    if (Front(window))
                    {
                        return true;
                    }
                }
                finally
                {
                    Native.AttachThreadInput(self, frontThread, false);
                }
            }
            return Native.GetForegroundWindow() == window;
        }

        private static Boolean Front(IntPtr window)
        {
            Native.SetForegroundWindow(window);
            for (var i = 0; i < 6; i++)
            {
                if (Native.GetForegroundWindow() == window)
                {
                    return true;
                }
                Thread.Sleep(15);
            }
            return false;
        }
    }
}
