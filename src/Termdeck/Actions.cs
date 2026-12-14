namespace Loupedeck.WinTermPlugin
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Text.Json.Nodes;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;

    // What the keys do to a terminal: keystrokes, the model picker, bringing a tab to the front, opening
    // Windows Terminal tabs, windows and panes. All of it through the wtdeck helper, which writes into
    // the console of the session's own process: a key press reaches that pane and no other, whichever
    // tab or window has the focus.
    internal static class Actions
    {
        private static readonly HashSet<String> Keys = new HashSet<String>
        {
            "escape", "enter", "up", "down", "left", "right", "tab", "shift+tab", "ctrl+c", "ctrl+l", "q", "space", "s",
            "shift+up", "shift+down", "1", "2", "3", "4", "5", "6", "7", "8", "9", "y", "n", "backspace",
        };

        private static readonly HashSet<String> New = new HashSet<String> { "tab", "window", "pane" };

        private static readonly Regex PromptMarks = new Regex(@"(?m)^\s*(❯\s*)?1\.\s+Yes\b|Do you want to |esc to cancel");

        // Runs an action in the background, logs the outcome, then calls done (e.g. to refresh).
        public static void Run(Action done, params String[] args)
        {
            Task.Run(() =>
            {
                var what = String.Join(' ', args);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var result = args[0] switch
                    {
                        "key" => Key(Find(args[1]), args[2]),
                        "model" => Model(Find(args[1])),
                        "focus" => Focus(Find(args[1])),
                        "new" => Open(args[1]),
                        _ => throw new Fail($"unknown action {args[0]}"),
                    };
                    PluginLog.Info($"{what}: {result} ({clock.ElapsedMilliseconds} ms)");
                }
                catch (Fail f)
                {
                    PluginLog.Warning($"{what}: {f.Message}");
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, what);
                }
                try
                {
                    done?.Invoke();
                }
                catch (Exception ex)
                {
                    PluginLog.Verbose(ex, "after action");
                }
            });
        }

        // The session as it is right now: a Claude session from its hook file (read at press time),
        // a plain pane from the current list.
        public static SessionInfo Find(String id)
        {
            if (!id.StartsWith("wt:") && !id.StartsWith("tab:"))
            {
                var s = HookSessions.Load(prune: false).FirstOrDefault(x => Shell.Str(x, "session_id") == id);
                if (s != null)
                {
                    return Entries.FromHook(s);
                }
            }
            return SessionStore.Instance.Get(id) ?? throw new Fail($"no live session {id}");
        }

        // The process whose console the helper attaches to.
        internal static String Target(SessionInfo s)
        {
            if (s.Pid <= 0)
            {
                throw new Fail("this session's process is unknown (the hook has not reported it yet)");
            }
            if (!Shell.PidAlive(s.Pid, s.PidStarted))
            {
                throw new Fail("this session's process has ended");
            }
            return s.Pid.ToString(CultureInfo.InvariantCulture);
        }

        public static void Press(SessionInfo s, String key)
        {
            key = key.ToLowerInvariant();
            if (!Keys.Contains(key))
            {
                throw new Fail($"unsupported key {key}");
            }
            Shell.Wt("key", "--pid", Target(s), key);
        }

        private static String Key(SessionInfo s, String key)
        {
            Press(s, key);
            key = key.ToLowerInvariant();
            if (s.NeedsPermission && (key == "enter" || key == "escape"))
            {
                SettlePermission(s, key);
            }
            return $"pressed {key}";
        }

        // After Enter/Esc on a permission prompt, Claude Code sends no hook event until the tool finishes
        // (or none at all for No/Esc), so the tab would stay red. If the prompt is gone from the screen,
        // record what happened: Enter = the tool is running (the stale-state check turns it to idle if
        // that was "No"), Esc = back to you.
        private static void SettlePermission(SessionInfo s, String key)
        {
            var t0 = Shell.Now;
            Thread.Sleep(500);
            var lines = Shell.Wt("capture", "--pid", Target(s)).Split('\n');
            var tail = String.Join("\n", lines.TakeLast(40).Where(l => l.Trim().Length > 0).TakeLast(15));
            if (PromptMarks.IsMatch(tail))
            {
                return;                     // still asking (moved within the prompt, or a second step)
            }
            var interrupted = HookSessions.LastTranscriptLine(s.Transcript ?? "").Contains("[Request interrupted by user");
            var change = key == "escape" || interrupted
                ? new JsonObject { ["state"] = "idle", ["tool"] = null, ["detail"] = null, ["message"] = "Answered in the terminal." }
                : new JsonObject { ["state"] = "working", ["message"] = null };
            change["request_id"] = null;
            change["can_always"] = false;
            change["updated"] = t0 - 2;     // a little before the key press, so an interrupt written after it still counts
            HookSessions.Update(Path.Combine(Shell.SessionsDir, s.Id + ".json"),
                cur => Shell.Str(cur, "state") == "permission" && Shell.Str(cur, "request_id") == s.RequestId, change);
        }

        // Alt+P (chat:modelPicker) opens the model picker without touching what is in the prompt.
        private static String Model(SessionInfo s)
        {
            if (s.State == "permission" || s.State == "question")
            {
                throw new Fail($"{s.Project} is showing a {s.State}; not opening the model picker");
            }
            Shell.Wt("key", "--pid", Target(s), "alt+p");
            return "model picker";
        }

        // Brings the session's terminal window to the front and selects its tab.
        private static String Focus(SessionInfo s) => Shell.Wt("focus", "--pid", Target(s));

        // Opens a new Windows Terminal tab or pane (in the window used last) or a new window.
        private static String Open(String what)
        {
            if (!New.Contains(what))
            {
                throw new Fail("new what? tab, window or pane");
            }
            return Shell.Wt("new", what);
        }
    }

    // Hold to talk: holds Space (Claude Code's push-to-talk) until Stop. Claude Code recognises a held key
    // by its stream of auto-repeats, so one helper sends the press, a steady stream of repeats, then the
    // release (always: it lets go when its input closes, even if the plugin is gone). A hard cap stops
    // it if the key-up is ever lost.
    internal sealed class Talk
    {
        private const Int32 MaxSeconds = 120;
        private static readonly ConcurrentDictionary<Talk, Byte> Live = new ConcurrentDictionary<Talk, Byte>();

        private readonly CancellationTokenSource _stop = new CancellationTokenSource();

        public event Action Exited;

        public Boolean HasExited { get; private set; }

        public static Talk Start(String sessionId)
        {
            var t = new Talk();
            Live[t] = 0;
            Task.Run(() =>
            {
                try
                {
                    PluginLog.Info($"talk {sessionId}: {t.Hold(sessionId)}");
                }
                catch (Fail f)
                {
                    PluginLog.Warning($"talk {sessionId}: {f.Message}");
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, $"talk {sessionId}");
                }
                finally
                {
                    t.HasExited = true;
                    Live.TryRemove(t, out _);
                    try { t.Exited?.Invoke(); } catch { }
                }
            });
            return t;
        }

        public void Stop()
        {
            try { this._stop.Cancel(); } catch { }
        }

        public static void StopAll()
        {
            foreach (var t in Live.Keys)
            {
                t.Stop();
            }
        }

        private String Hold(String sessionId)
        {
            var s = Actions.Find(sessionId);
            // Space selects options in permission prompts and questions, so never hold it there.
            if (s.State != "idle" && s.State != "error" && s.State != "working")
            {
                throw new Fail($"{s.Project} is {s.State}; not dictating into it");
            }
            var args = new[] { "hold", "--pid", Actions.Target(s), "--max", MaxSeconds.ToString(CultureInfo.InvariantCulture), "space" };
            using var p = Shell.Start(Shell.Helper, args, input: true);
            var outTask = p.StandardOutput.ReadToEndAsync();
            var errTask = p.StandardError.ReadToEndAsync();
            try
            {
                while (!this._stop.IsCancellationRequested && !p.HasExited)
                {
                    this._stop.Token.WaitHandle.WaitOne(50);
                }
            }
            finally
            {
                try { p.StandardInput.Close(); } catch { }      // the helper releases the key and ends
                if (!p.WaitForExit(3000))
                {
                    try { p.Kill(true); } catch { }
                }
            }
            if (p.HasExited && p.ExitCode != 0)
            {
                var msg = errTask.Result.Trim();
                throw new Fail($"hold failed: {(msg.Length > 300 ? msg[..300] : msg)}");
            }
            return outTask.Result.Trim();
        }
    }
}
