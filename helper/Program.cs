namespace WtDeck
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Reflection;
    using System.Text;
    using Microsoft.Win32.SafeHandles;

    // wtdeck.exe: what the WinTerm keypad plugin runs to see and drive Windows Terminal panes, and what
    // Claude Code runs as its hook.
    //
    //   wtdeck hook <EventName>                         Claude Code hook (JSON on standard input)
    //   wtdeck list                                     every Windows Terminal pane, as JSON
    //   wtdeck key --pid N [--action A] KEY...          keystrokes into the pane of process N
    //   wtdeck hold --pid N [--max SECONDS] KEY         hold a key until standard input closes
    //   wtdeck capture --pid N                          the text on that pane's screen
    //   wtdeck focus --pid N                            bring that pane's window and tab to the front
    //   wtdeck new tab|window|pane                      open one in Windows Terminal
    //   wtdeck icon PROGRAM PNG [SIZE]                  save a program's icon
    //   wtdeck register [--settings FILE]               add the hook to Claude Code's settings
    //   wtdeck unregister [--settings FILE]             take it out again
    //   wtdeck version
    //
    // It is a Windows program without a console of its own, so it can attach to a pane's console.
    // Output is collected and written at the end to the standard output it was started with (run it
    // from a terminal as `wtdeck list | more` to see it).
    internal static class Program
    {
        private static Int32 Main(String[] args)
        {
            // Take the standard handles first: attaching to a console replaces them.
            var stdin = Std(Native.StdInput, FileAccess.Read);
            var stdout = Std(Native.StdOutput, FileAccess.Write);
            var stderr = Std(Native.StdError, FileAccess.Write);

            if (args.Length >= 1 && args[0] == "hook")
            {
                // Whatever happens, a hook prints nothing and succeeds: it must never get in Claude's way.
                try
                {
                    if (args.Length >= 2 && stdin != null)
                    {
                        Hook.Run(args[1], stdin);
                    }
                }
                catch
                {
                }
                return 0;
            }

            String result;
            String error = null;
            var code = 0;
            try
            {
                result = Run(args, stdin);
            }
            catch (Fail f)
            {
                result = null;
                error = f.Message;
                code = 1;
            }
            catch (Exception ex)
            {
                result = null;
                error = ex.ToString();
                code = 2;
            }
            Print(stdout, result);
            Print(stderr, error);
            return code;
        }

        private static String Run(String[] args, Stream stdin)
        {
            if (args.Length == 0)
            {
                throw new Fail("usage: wtdeck hook|list|key|hold|capture|focus|new|icon|register|unregister|version (see the README)");
            }
            var pid = 0;
            var action = "tap";
            var max = 120;
            String settings = null;
            var rest = new List<String>();
            for (var i = 1; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--pid" when i + 1 < args.Length:
                        if (!Int32.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out pid) || pid <= 0)
                        {
                            throw new Fail("--pid needs a process id");
                        }
                        break;
                    case "--action" when i + 1 < args.Length:
                        action = args[++i];
                        break;
                    case "--settings" when i + 1 < args.Length:
                        settings = args[++i];
                        break;
                    case "--max" when i + 1 < args.Length:
                        if (!Int32.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out max) || max <= 0)
                        {
                            throw new Fail("--max needs a number of seconds");
                        }
                        break;
                    default:
                        rest.Add(args[i]);
                        break;
                }
            }
            Int32 Pid() => pid > 0 ? pid : throw new Fail($"{args[0]} needs --pid");

            switch (args[0])
            {
                case "list":
                    return Json.Write(Panes.List());
                case "key":
                    return Keys.Send(Pid(), action, rest);
                case "hold":
                    return Keys.Hold(Pid(), rest.Count == 1 ? rest[0] : throw new Fail("hold needs one key"), max, stdin);
                case "capture":
                    return PaneConsole.With(Pid(), () => String.Join("\n", PaneConsole.Screen()));
                case "focus":
                    return Focus.Run(Pid());
                case "new":
                    return Tools.New(rest.Count == 1 ? rest[0] : "");
                case "icon":
                    if (rest.Count < 2)
                    {
                        throw new Fail("icon needs a program file and a PNG file");
                    }
                    var size = rest.Count >= 3 && Int32.TryParse(rest[2], out var s) && s >= 16 && s <= 512 ? s : 128;
                    return Tools.Icon(rest[0], rest[1], size);
                case "register":
                    return Settings.Register(settings);
                case "unregister":
                    return Settings.Unregister(settings);
                case "version":
                    return Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
                default:
                    throw new Fail($"unknown command {args[0]}");
            }
        }

        // A standard handle if this program was given one that is a pipe or a file; a console handle
        // is of no use to a program without a console.
        private static Stream Std(Int32 which, FileAccess access)
        {
            try
            {
                var h = Native.GetStdHandle(which);
                if (h == IntPtr.Zero || h == Native.InvalidHandle)
                {
                    return null;
                }
                var type = Native.GetFileType(h) & 0xF;
                if (type != Native.FileTypeDisk && type != Native.FileTypePipe)
                {
                    return null;
                }
                return new FileStream(new SafeFileHandle(h, false), access, 1, false);
            }
            catch
            {
                return null;
            }
        }

        private static void Print(Stream stream, String text)
        {
            if (text == null)
            {
                return;
            }
            try
            {
                if (stream != null)
                {
                    var bytes = new UTF8Encoding(false).GetBytes(text + "\n");
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                    return;
                }
                // Started from a terminal without a pipe: write to that terminal.
                Native.FreeConsole();
                if (Native.AttachConsole(Native.AttachParentProcess))
                {
                    var h = Native.CreateFileW("CONOUT$", Native.GenericRead | Native.GenericWrite, Native.ShareReadWrite, IntPtr.Zero, Native.OpenExisting, 0, IntPtr.Zero);
                    if (h != Native.InvalidHandle && h != IntPtr.Zero)
                    {
                        var line = "\n" + text + "\n";
                        Native.WriteConsoleW(h, line, (UInt32)line.Length, out _, IntPtr.Zero);
                        Native.CloseHandle(h);
                    }
                    Native.FreeConsole();
                }
            }
            catch
            {
            }
        }
    }
}
