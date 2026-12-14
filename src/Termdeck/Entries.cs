namespace Loupedeck.WinTermPlugin
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json.Nodes;

    // Builds the list the keys show: every Windows Terminal pane plus every other terminal Claude
    // session, in the order the panes were opened (key 1 = the first tab), with one waiting tab moved
    // onto the last main-page tab key.
    //   kind "claude": a Claude Code session (hook state, or a guess from its title until the hook hears from it)
    //   kind "tab":    any other pane (a shell, a dev server, btop...)
    internal static class Entries
    {
        private const Double LayoutTtl = 3;      // seconds the pane list is reused
        private const Int32 DefaultTabKeys = 6;

        private static readonly HashSet<String> Shells = new HashSet<String>(StringComparer.OrdinalIgnoreCase)
        {
            "powershell", "pwsh", "cmd", "bash", "sh", "zsh", "fish", "nu", "dash", "ksh", "tcsh", "elvish", "xonsh",
            "wsl", "wslhost", "ubuntu", "debian", "git-bash", "busybox", "clink", "conhost", "openconsole",
        };

        private static readonly String ConfigFile = Path.Combine(Shell.BaseDir, "config.json");
        private static readonly String DumpFile = Path.Combine(Shell.BaseDir, "entries.json");

        private sealed class Proc
        {
            public Int32 Pid, Parent;
            public String Name, Path;
            public Double Started;
        }

        private sealed class Pane
        {
            public Int64 Console, Window;
            public Int32 Pid;
            public Double Started;
            public String Title;
            public List<Proc> Procs = new List<Proc>();
        }

        private static readonly Object CacheLock = new Object();
        private static List<Pane> _panes = new List<Pane>();
        private static Double _panesAt;
        private static Dictionary<Int64, Double> _order = new Dictionary<Int64, Double>();
        private static readonly Dictionary<Int32, String> ProgramByPid = new Dictionary<Int32, String>();
        private static String _lastDump;

        // Windows Terminal's own program file, for its icon.
        public static String TerminalProgram { get; private set; }

        // Forget the pane list so the next build reads it again (after opening a tab, window or pane).
        public static void InvalidateLayout()
        {
            lock (CacheLock)
            {
                _panesAt = 0;
            }
        }

        public static List<SessionInfo> Build()
        {
            // One session per claude process: after /clear or /resume the newest record is the live one.
            var sessions = HookSessions.Load()
                .GroupBy(s => Shell.Num(s, "pid") > 0 ? Shell.Num(s, "pid").ToString() : "id:" + Shell.Str(s, "session_id"))
                .Select(g => g.OrderByDescending(s => Shell.Num(s, "updated")).First())
                .ToList();
            var panes = WtPanes();
            var inPanes = new HashSet<Int32>(panes.SelectMany(p => p.Procs).Select(q => q.Pid));
            if (sessions.Any(s => !String.IsNullOrEmpty(Shell.Str(s, "wt_session")) && !inPanes.Contains((Int32)Shell.Num(s, "pid"))))
            {
                panes = WtPanes(newerThan: 0.5);    // a session in a tab opened a moment ago
            }

            var byPid = new Dictionary<Int32, JsonObject>();
            foreach (var s in sessions)
            {
                var pid = (Int32)Shell.Num(s, "pid");
                if (pid > 0)
                {
                    byPid[pid] = s;
                }
            }

            var output = new List<SessionInfo>();
            var seen = new HashSet<String>();
            foreach (var p in panes)
            {
                var title = CleanTitle(p.Title);
                var hooked = p.Procs.Where(q => byPid.ContainsKey(q.Pid)).ToList();
                var claude = p.Procs.FirstOrDefault(q => IsClaude(q.Name));
                if (hooked.Count > 0)
                {
                    foreach (var q in hooked)
                    {
                        var e = FromHook(byPid[q.Pid]);
                        e.Kind = "claude";
                        e.Glyph = "claude";
                        e.Terminal = "wt";
                        e.App = "claude-code";
                        e.Console = p.Console;
                        e.Window = p.Window;
                        e.Program = q.Path;
                        e.Title = title;
                        e.Name = Or(ClaudeTitle(p.Title), e.Project, title);
                        output.Add(e);
                        seen.Add(e.Id);
                    }
                }
                else if (claude != null)
                {
                    output.Add(new SessionInfo
                    {
                        Id = "wt:" + p.Console, Kind = "claude", Terminal = "wt", Glyph = "claude", App = "claude-code",
                        State = TitleState(p.Title), Name = Or(ClaudeTitle(p.Title), "claude"), Project = "?",
                        Pid = claude.Pid, PidStarted = claude.Started, Console = p.Console, Window = p.Window,
                        Program = claude.Path, Title = title,
                    });
                }
                else
                {
                    var prog = Foreground(p);
                    var shell = Shells.Contains(prog.Name ?? "");
                    output.Add(new SessionInfo
                    {
                        Id = "tab:" + p.Console, Kind = "tab", Terminal = "wt", Glyph = prog.Name, App = prog.Name,
                        State = shell ? "shell" : "running", Name = Or(TabName(title), prog.Name, "shell"), Project = "?",
                        Pid = p.Pid, PidStarted = p.Started, Console = p.Console, Window = p.Window,
                        Program = prog.Path, Title = title,
                    });
                }
            }
            // Claude sessions in other terminals (VS Code, a plain console window...), after the tabs,
            // oldest first.
            foreach (var s in sessions.Where(s => !seen.Contains(Shell.Str(s, "session_id"))).OrderBy(s => Shell.Num(s, "started")))
            {
                var e = FromHook(s);
                e.Kind = "claude";
                e.Glyph = "claude";
                e.App = "claude-code";
                e.Name = e.Project;
                e.Program = ProgramOf(e.Pid);
                output.Add(e);
            }

            var arranged = Arrange(output, TabKeys());
            Dump(arranged);
            return arranged;
        }

        public static SessionInfo FromHook(JsonObject s) => new SessionInfo
        {
            Id = Shell.Str(s, "session_id"),
            Project = Shell.Str(s, "project") ?? "?",
            Terminal = Shell.Str(s, "terminal"),
            State = Shell.Str(s, "state"),
            Tool = Shell.Str(s, "tool"),
            Detail = Shell.Str(s, "detail"),
            Message = Shell.Str(s, "message"),
            Model = Shell.Str(s, "model"),
            Effort = Shell.Str(s, "effort"),
            CanAlways = Shell.Bool(s, "can_always"),
            Updated = Shell.Num(s, "updated"),
            Started = Shell.Num(s, "started"),
            Pid = (Int32)Shell.Num(s, "pid"),
            PidStarted = Shell.Num(s, "pid_started"),
            Transcript = Shell.Str(s, "transcript"),
            RequestId = Shell.Str(s, "request_id"),
            Cwd = Shell.Str(s, "cwd"),
            Kind = "claude",
        };

        private static String Or(params String[] values) => values.FirstOrDefault(v => !String.IsNullOrEmpty(v));

        private static Boolean IsClaude(String name) => (name ?? "").StartsWith("claude", StringComparison.OrdinalIgnoreCase);

        // ---- the last tab key ---------------------------------------------------------------------

        private static Int32 TabKeys()
        {
            try
            {
                var n = JsonNode.Parse(Shell.ReadText(ConfigFile))?["tab_keys"];
                return n == null ? DefaultTabKeys : Math.Max(0, n.GetValue<Int32>());
            }
            catch
            {
                return DefaultTabKeys;
            }
        }

        // Lower is more urgent: permission, question, error, idle (your turn); everything else last.
        private static Int32 Urgency(SessionInfo e) =>
            HookSessions.Waiting.Contains(e.State) && HookSessions.Order.TryGetValue(e.State, out var o) ? o : 99;

        // Keep the tab order, but if a tab past the last tab key is waiting for you and is more urgent
        // than the tab on that key, it takes that key; the tab it replaces moves to the next key.
        public static List<SessionInfo> Arrange(List<SessionInfo> entries, Int32 keys)
        {
            if (keys <= 0 || entries.Count <= keys)
            {
                return entries;
            }
            var (cand, i) = entries.Select((e, idx) => (e, idx)).Skip(keys)
                .OrderBy(p => Urgency(p.e)).ThenByDescending(p => p.e.Updated).ThenBy(p => p.idx).First();
            if (Urgency(cand) >= Urgency(entries[keys - 1]))
            {
                return entries;
            }
            cand.Promoted = i + 1;
            var result = entries.Take(keys - 1).ToList();
            result.Add(cand);
            result.AddRange(entries.Skip(keys - 1).Take(i - (keys - 1)));
            result.AddRange(entries.Skip(i + 1));
            return result;
        }

        // ---- Windows Terminal ---------------------------------------------------------------------

        // Every pane of every Windows Terminal window, window by window in the order they were opened.
        // Cached for a few seconds. A failed read keeps the last good list, so a Claude pane never
        // turns into a plain tab (whose keys send Ctrl+C) because of one slow query.
        private static List<Pane> WtPanes(Double newerThan = LayoutTtl)
        {
            var now = Shell.Now;
            lock (CacheLock)
            {
                if (_panesAt > 0 && now - _panesAt <= newerThan)
                {
                    return _panes;
                }
            }
            if (!Shell.TerminalRunning)
            {
                lock (CacheLock)
                {
                    _panes = new List<Pane>();
                    _order = new Dictionary<Int64, Double>();
                    _panesAt = now;
                    return _panes;
                }
            }
            var json = Shell.WtJson(5000, "list");
            lock (CacheLock)
            {
                if (json == null)
                {
                    _panesAt = Math.Max(_panesAt, now - LayoutTtl + 1);     // try again in a second
                    return _panes;
                }
                var fresh = new List<Pane>();
                foreach (var p in Shell.Items(json, "panes"))
                {
                    var pane = new Pane
                    {
                        Console = (Int64)Shell.Num(p, "console"),
                        Window = (Int64)Shell.Num(p, "window"),
                        Pid = (Int32)Shell.Num(p, "pid"),
                        Started = Shell.Num(p, "started"),
                        Title = Shell.Str(p, "title") ?? "",
                    };
                    foreach (var q in Shell.Items(p, "processes"))
                    {
                        pane.Procs.Add(new Proc
                        {
                            Pid = (Int32)Shell.Num(q, "pid"),
                            Parent = (Int32)Shell.Num(q, "parent"),
                            Name = Shell.Str(q, "name") ?? "",
                            Path = Shell.Str(q, "path"),
                            Started = Shell.Num(q, "started"),
                        });
                    }
                    if (pane.Console != 0 && pane.Procs.Count > 0)
                    {
                        fresh.Add(pane);
                    }
                }
                TerminalProgram = Shell.Items(json, "windows").Select(w => Shell.Str(w, "program")).FirstOrDefault(v => !String.IsNullOrEmpty(v)) ?? TerminalProgram;

                // A pane keeps the place it had when first seen (its shell's start time), so keys do not
                // move when a pane's first program ends and another takes over its console.
                var order = new Dictionary<Int64, Double>();
                foreach (var p in fresh)
                {
                    order[p.Console] = _order.TryGetValue(p.Console, out var known) ? known : (p.Started > 0 ? p.Started : now * 1000);
                }
                _order = order;
                var windowOrder = fresh.GroupBy(p => p.Window).ToDictionary(g => g.Key, g => g.Min(p => order[p.Console]));
                _panes = fresh.OrderBy(p => windowOrder[p.Window]).ThenBy(p => p.Window).ThenBy(p => order[p.Console]).ThenBy(p => p.Console).ToList();
                _panesAt = now;
                return _panes;
            }
        }

        // What runs in a pane right now: from the pane's shell, follow the newest program it started
        // while that is a shell too ("powershell > cmd > node" is node). A pane started with a program
        // instead of a shell is that program.
        private static Proc Foreground(Pane p)
        {
            var cur = p.Procs.FirstOrDefault(q => q.Pid == p.Pid) ?? p.Procs.OrderBy(q => q.Started).First();
            for (var depth = 0; depth < 16 && Shells.Contains(cur.Name ?? ""); depth++)
            {
                var child = p.Procs.Where(q => q.Parent == cur.Pid && q.Pid != cur.Pid && q.Started >= cur.Started)
                    .OrderByDescending(q => q.Started).FirstOrDefault();
                if (child == null)
                {
                    break;
                }
                cur = child;
            }
            return cur;
        }

        // Claude Code prefixes its terminal title with a spinner or status glyph; drop it.
        private static String CleanTitle(String t)
        {
            t = (t ?? "").Trim();
            while (t.Length > 0 && !Char.IsLetterOrDigit(t[0]))
            {
                t = t[1..].TrimStart();
            }
            return t;
        }

        // A Claude session the hook has not heard from yet: its title starts with a mark that turns
        // while it works and rests as ✳ when it is your turn.
        private static String TitleState(String title)
        {
            var t = (title ?? "").Trim();
            return t.Length > 0 && !Char.IsLetterOrDigit(t[0]) && t[0] != '✳' ? "working" : "idle";
        }

        // The name Claude Code gave the session: it sets the pane's title to a status mark and a short
        // summary of the work ("✳ Fix the login test"). A title without the mark is the shell's or the
        // terminal profile's ("Windows PowerShell"), which says nothing about the session: null.
        private static String ClaudeTitle(String raw)
        {
            var t = (raw ?? "").Trim();
            if (t.Length == 0 || Char.IsLetterOrDigit(t[0]))
            {
                return null;
            }
            var name = CleanTitle(t);
            return name.Length == 0 || name.Equals("Claude Code", StringComparison.OrdinalIgnoreCase)
                || name.Equals("claude", StringComparison.OrdinalIgnoreCase) ? null : name;
        }

        // A plain pane's name: its title, or the program's name when the title is just the program's file.
        private static String TabName(String title)
        {
            if (String.IsNullOrEmpty(title))
            {
                return null;
            }
            if (title.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && title.IndexOfAny(new[] { '\\', '/' }) >= 0)
            {
                return Path.GetFileNameWithoutExtension(title);
            }
            return title;
        }

        // The program file of a session that is not in a Windows Terminal pane, for its icon.
        private static String ProgramOf(Int32 pid)
        {
            if (pid <= 0)
            {
                return null;
            }
            lock (ProgramByPid)
            {
                if (ProgramByPid.TryGetValue(pid, out var known))
                {
                    return known;
                }
                String path = null;
                try
                {
                    using var p = System.Diagnostics.Process.GetProcessById(pid);
                    path = p.MainModule?.FileName;
                }
                catch
                {
                }
                if (ProgramByPid.Count > 256)
                {
                    ProgramByPid.Clear();
                }
                ProgramByPid[pid] = path;
                return path;
            }
        }

        // ---- debugging ----------------------------------------------------------------------------

        // ~/.claude/termdeck/entries.json: what the keys show right now, in key order.
        private static void Dump(List<SessionInfo> entries)
        {
            var arr = new JsonArray();
            foreach (var e in entries)
            {
                arr.Add(new JsonObject
                {
                    ["session_id"] = e.Id, ["kind"] = e.Kind, ["project"] = e.Project, ["name"] = e.Name,
                    ["title"] = e.Title, ["app"] = e.App, ["glyph"] = e.Glyph, ["program"] = e.Program,
                    ["terminal"] = e.Terminal, ["state"] = e.State, ["tool"] = e.Tool, ["detail"] = e.Detail,
                    ["message"] = e.Message, ["model"] = e.Model, ["effort"] = e.Effort, ["can_always"] = e.CanAlways,
                    ["cwd"] = e.Cwd, ["pid"] = e.Pid > 0 ? e.Pid : null, ["console"] = e.Console != 0 ? e.Console : null,
                    ["window"] = e.Window != 0 ? e.Window : null, ["updated"] = e.Updated,
                    ["promoted"] = e.Promoted > 0 ? e.Promoted : null,
                });
            }
            var text = arr.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            if (text == _lastDump)
            {
                return;
            }
            try
            {
                Shell.WriteText(DumpFile, text);
                _lastDump = text;
            }
            catch
            {
            }
        }
    }
}
