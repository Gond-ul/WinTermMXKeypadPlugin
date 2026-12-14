namespace WtDeck
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;

    // `wtdeck key` and `wtdeck hold`: keystrokes for one pane, written into its console's input. They
    // reach the program in that pane and nothing else, whichever tab or window has the focus.
    internal static class Keys
    {
        // "shift+up", "alt+p", "ctrl+c", "enter", "q" ... -> virtual key, character and modifier state.
        private static Boolean Map(String key, out UInt16 vk, out UInt16 ch, out UInt32 state)
        {
            vk = 0;
            ch = 0;
            state = 0;
            var k = (key ?? "").ToLowerInvariant();
            while (true)
            {
                if (k.StartsWith("shift+", StringComparison.Ordinal))
                {
                    state |= Native.ShiftPressed;
                    k = k.Substring(6);
                }
                else if (k.StartsWith("ctrl+", StringComparison.Ordinal))
                {
                    state |= Native.LeftCtrlPressed;
                    k = k.Substring(5);
                }
                else if (k.StartsWith("alt+", StringComparison.Ordinal))
                {
                    state |= Native.LeftAltPressed;
                    k = k.Substring(4);
                }
                else
                {
                    break;
                }
            }
            switch (k)
            {
                case "enter": vk = 0x0D; ch = '\r'; break;
                case "escape": vk = 0x1B; ch = 0x1B; break;
                case "tab": vk = 0x09; ch = '\t'; break;
                case "space": vk = 0x20; ch = ' '; break;
                case "backspace": vk = 0x08; ch = '\b'; break;
                case "up": vk = 0x26; state |= Native.EnhancedKey; break;
                case "down": vk = 0x28; state |= Native.EnhancedKey; break;
                case "left": vk = 0x25; state |= Native.EnhancedKey; break;
                case "right": vk = 0x27; state |= Native.EnhancedKey; break;
                default:
                    if (k.Length != 1 || !((k[0] >= 'a' && k[0] <= 'z') || (k[0] >= '0' && k[0] <= '9')))
                    {
                        return false;
                    }
                    vk = (UInt16)Char.ToUpperInvariant(k[0]);
                    ch = k[0];
                    if ((state & Native.LeftCtrlPressed) != 0 && k[0] >= 'a')
                    {
                        ch = (UInt16)(k[0] - 'a' + 1);      // Ctrl+C is character 3
                    }
                    break;
            }
            return true;
        }

        private static Native.InputRecord Record(UInt16 vk, UInt16 ch, UInt32 state, Boolean down)
        {
            var r = new Native.InputRecord { EventType = 1 };       // KEY_EVENT
            r.Key.KeyDown = down ? 1 : 0;
            r.Key.RepeatCount = 1;
            r.Key.VirtualKeyCode = vk;
            r.Key.VirtualScanCode = (UInt16)Native.MapVirtualKeyW(vk, 0);
            r.Key.UnicodeChar = ch;
            r.Key.ControlKeyState = state;
            return r;
        }

        // key --pid N [--action tap|press|repeat|release] KEY...
        public static String Send(Int32 pid, String action, IList<String> keys)
        {
            if (keys.Count == 0)
            {
                throw new Fail("no key given");
            }
            var down = action == "tap" || action == "press" || action == "repeat";
            var up = action == "tap" || action == "release";
            if (!down && !up)
            {
                throw new Fail($"unknown action {action}");
            }
            var records = new List<Native.InputRecord>();
            var interrupt = false;
            foreach (var key in keys)
            {
                if (!Map(key, out var vk, out var ch, out var state))
                {
                    throw new Fail($"unsupported key {key}");
                }
                if (key.ToLowerInvariant() == "ctrl+c" && action == "tap")
                {
                    interrupt = true;
                }
                if (down)
                {
                    records.Add(Record(vk, ch, state, true));
                }
                if (up)
                {
                    records.Add(Record(vk, ch, state, false));
                }
            }
            return PaneConsole.With(pid, () =>
            {
                // While a program lets the console handle Ctrl+C for it (a dev server, ping...), the
                // keyboard's Ctrl+C never reaches its input: the console signals the programs. A key
                // written to the input would just sit there, so do what the console does.
                if (interrupt && keys.Count == 1 && (PaneConsole.InputMode & Native.EnableProcessedInput) != 0)
                {
                    if (!Native.GenerateConsoleCtrlEvent(Native.CtrlCEvent, 0))
                    {
                        throw new Fail("the console did not take Ctrl+C");
                    }
                    return "interrupted";
                }
                PaneConsole.WriteInput(records.ToArray());
                return $"{action} {String.Join(" ", keys)}";
            });
        }

        // hold --pid N [--max SECONDS] KEY: holds a key down the way a keyboard does (key down, then a
        // steady stream of repeats, 50 a second) until standard input closes or the time is up; then
        // releases it, always. Claude Code's push-to-talk recognises a held Space by that stream.
        public static String Hold(Int32 pid, String key, Int32 maxSeconds, Stream stdin)
        {
            if (!Map(key, out var vk, out var ch, out var state))
            {
                throw new Fail($"unsupported key {key}");
            }
            var stop = new ManualResetEventSlim(false);
            if (stdin != null)
            {
                var reader = new Thread(() =>
                {
                    try
                    {
                        var buffer = new Byte[64];
                        while (stdin.Read(buffer, 0, buffer.Length) > 0)
                        {
                        }
                    }
                    catch
                    {
                    }
                    stop.Set();     // the plugin closed the pipe (or went away): let go of the key
                })
                { IsBackground = true };
                reader.Start();
            }
            var down = new[] { Record(vk, ch, state, true) };
            var release = new[] { Record(vk, ch, state, false) };
            var started = DateTime.UtcNow;
            PaneConsole.Attach(pid);
            Native.timeBeginPeriod(1);      // waits are otherwise rounded up to 15.6 ms steps
            try
            {
                PaneConsole.WriteInput(down);
                try
                {
                    while (!stop.Wait(20) && (DateTime.UtcNow - started).TotalSeconds < maxSeconds)
                    {
                        PaneConsole.WriteInput(down);
                    }
                }
                finally
                {
                    PaneConsole.WriteInput(release);
                }
            }
            finally
            {
                Native.timeEndPeriod(1);
                PaneConsole.Detach();
            }
            return $"released after {(DateTime.UtcNow - started).TotalSeconds:0.0}s";
        }
    }
}
