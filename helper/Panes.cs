namespace WtDeck
{
    using System;
    using System.Collections.Generic;

    // `wtdeck list`: every Windows Terminal pane, with its title and the programs running in it.
    //
    // Windows Terminal has no command that lists its tabs, but each pane's console keeps a hidden
    // window (class PseudoConsoleWindow) owned by the terminal window the pane is in. Those are found
    // here whatever desktop or state the terminal window is in; attaching to each console then gives
    // the pane's title and programs.
    internal static class Panes
    {
        public static JsonObject List()
        {
            var processes = Processes.Snapshot();
            var self = (Int32)Native.GetCurrentProcessId();

            var consoles = new List<(IntPtr Console, IntPtr Terminal)>();
            var seen = new HashSet<IntPtr>();
            foreach (var console in Win.OfClass(Win.PseudoConsoleClass))
            {
                var terminal = Win.TerminalOf(console);
                if (terminal != IntPtr.Zero && seen.Add(console))
                {
                    consoles.Add((console, terminal));
                }
            }
            var terminals = Win.Terminals();
            foreach (var terminal in terminals)     // builds that make the console window a child window
            {
                foreach (var console in Win.OfClass(Win.PseudoConsoleClass, terminal))
                {
                    if (seen.Add(console))
                    {
                        consoles.Add((console, terminal));
                    }
                }
            }

            var panes = new List<Object>();
            foreach (var (console, terminal) in consoles)
            {
                // The console window reports the program it belongs to (the pane's shell).
                Native.GetWindowThreadProcessId(console, out var owner);
                if (owner == 0 || owner == self)
                {
                    continue;
                }
                String title;
                List<Int32> pids;
                UInt32 mode;
                try
                {
                    PaneConsole.Attach((Int32)owner);
                }
                catch (Fail)
                {
                    continue;       // gone, or running as administrator
                }
                try
                {
                    if (PaneConsole.Window != console)
                    {
                        continue;   // that process id now belongs to something else
                    }
                    title = PaneConsole.Title;
                    pids = PaneConsole.Processes;
                    mode = PaneConsole.InputMode;
                }
                catch (Fail)
                {
                    continue;
                }
                finally
                {
                    PaneConsole.Detach();
                }

                var procs = new List<Object>();
                foreach (var pid in pids)
                {
                    processes.TryGetValue(pid, out var entry);
                    if (entry.Name == "wtdeck")
                    {
                        continue;   // another copy of this helper, holding a key
                    }
                    var (started, path) = Processes.Details(pid);
                    var p = new JsonObject();
                    p["pid"] = pid;
                    p["parent"] = entry.Parent;
                    p["name"] = entry.Name ?? Processes.Short(path);
                    p["path"] = path;
                    p["started"] = started;
                    procs.Add(p);
                }
                if (procs.Count == 0)
                {
                    continue;
                }
                var pane = new JsonObject();
                pane["console"] = console.ToInt64();
                pane["window"] = terminal.ToInt64();
                pane["pid"] = (Int32)owner;
                pane["started"] = Processes.Details((Int32)owner, false).StartedMs;
                pane["title"] = title;
                pane["raw_input"] = (mode & Native.EnableProcessedInput) == 0;
                pane["processes"] = procs;
                panes.Add(pane);
            }

            var windows = new List<Object>();
            var front = Native.GetForegroundWindow();
            foreach (var terminal in terminals)
            {
                Native.GetWindowThreadProcessId(terminal, out var pid);
                var w = new JsonObject();
                w["window"] = terminal.ToInt64();
                w["title"] = Win.Text(terminal);
                w["front"] = terminal == front;
                w["program"] = Processes.Details((Int32)pid).Path;
                windows.Add(w);
            }

            var result = new JsonObject();
            result["panes"] = panes;
            result["windows"] = windows;
            return result;
        }
    }
}
