namespace WtDeck
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Threading;

    // `wtdeck hook <EventName>`: the Claude Code hook. Records each terminal Claude Code session's
    // state for the keypad plugin.
    //
    // Claude Code pipes the hook's JSON to standard input. This writes
    // ~/.claude/termdeck/sessions/<session_id>.json, prints nothing, never waits and always succeeds:
    // permission prompts are answered in the terminal (the keypad sends plain arrow, Enter and Esc
    // keystrokes there).
    internal static class Hook
    {
        private static readonly HashSet<String> Wrappers = new HashSet<String>
        {
            "cmd", "powershell", "pwsh", "bash", "sh", "zsh", "dash", "env", "busybox", "conhost", "openconsole", "wtdeck",
        };

        public static void Run(String ev, Stream stdin)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var dir = Path.Combine(home, ".claude", "termdeck", "sessions");
            Directory.CreateDirectory(dir);

            String text;
            using (var reader = new StreamReader(stdin, new UTF8Encoding(false)))
            {
                text = reader.ReadToEnd();
            }
            if (!(Json.Parse(text) is JsonObject input))
            {
                return;
            }
            var sid = input.Str("session_id");
            if (String.IsNullOrEmpty(sid) || sid[0] == '.' || sid.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return;
            }
            var file = Path.Combine(dir, sid + ".json");
            if (ev == "SessionEnd")
            {
                Retry(() => File.Delete(file));
                return;
            }

            var prev = new JsonObject();
            try
            {
                if (File.Exists(file) && Json.Parse(ReadShared(file)) is JsonObject p)
                {
                    prev = p;
                }
            }
            catch
            {
            }

            var output = Next(ev, input, prev);
            var tmp = Path.Combine(dir, $".{sid}.{Native.GetCurrentProcessId()}.tmp");
            try
            {
                File.WriteAllText(tmp, Json.Write(output), new UTF8Encoding(false));
                // The plugin may be reading the file this very moment: try again briefly.
                Retry(() =>
                {
                    if (!Native.MoveFileExW(tmp, file, Native.MoveReplaceExisting))
                    {
                        throw new IOException("rename failed");
                    }
                });
            }
            finally
            {
                try
                {
                    File.Delete(tmp);
                }
                catch
                {
                }
            }
        }

        // The session's new record, from the event, its input and the previous record.
        internal static JsonObject Next(String ev, JsonObject input, JsonObject prev)
        {
            var now = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds / 1000.0;
            var prevState = prev.Str("state");
            var agent = input.Str("agent_id") ?? "";
            var toolName = input.Str("tool_name");

            // A tool event from a different agent (e.g. a subagent working in parallel) does not clear a
            // permission prompt that is still on screen.
            if (prevState == "permission" && (ev == "PreToolUse" || ev == "PostToolUse" || ev == "PostToolUseFailure")
                && agent != (prev.Str("perm_agent") ?? ""))
            {
                prev["updated"] = now;
                return prev;
            }

            var notification = input.Str("notification_type") ?? "";
            String state;
            switch (ev)
            {
                case "SessionStart":
                case "Stop":
                case "Interrupt":
                    state = "idle";
                    break;
                case "UserPromptSubmit":
                case "PostToolUse":
                case "PostToolUseFailure":
                    state = "working";
                    break;
                case "PreToolUse":
                    state = toolName == "AskUserQuestion" ? "question" : "working";
                    break;
                case "PermissionRequest":
                    state = "permission";
                    break;
                case "StopFailure":
                    state = "error";
                    break;
                case "Notification":
                    state = notification == "permission_prompt" ? "permission"
                        : notification == "idle_prompt" ? "idle"
                        : notification == "elicitation_dialog" || notification == "agent_needs_input" ? "question"
                        : prevState ?? "idle";
                    break;
                default:
                    state = prevState ?? "working";
                    break;
            }

            Object tool = null, detail = null;
            if (ev == "PermissionRequest" || (ev == "PreToolUse" && toolName == "AskUserQuestion"))
            {
                tool = toolName;
                detail = Clip(AskDetail(input.Obj("tool_input")), 200);
            }
            else if (state == "permission" || state == "question")
            {
                tool = prev["tool"];
                detail = prev["detail"];
            }

            var (claudePid, claudeStarted) = ClaudeProcess();
            var projectDir = Environment.GetEnvironmentVariable("CLAUDE_PROJECT_DIR");

            var o = new JsonObject();
            o["session_id"] = input.Str("session_id");
            o["state"] = state;
            o["event"] = ev;
            o["updated"] = now;
            o["started"] = Or(prev["started"], now);
            o["cwd"] = Or(input["cwd"], prev["cwd"]);
            o["project_dir"] = !String.IsNullOrEmpty(projectDir) ? projectDir : Or(prev["project_dir"], input["cwd"]);
            o["transcript"] = Or(input["transcript_path"], prev["transcript"]);
            o["permission_mode"] = Or(input["permission_mode"], prev["permission_mode"]);
            o["model"] = Or(input["model"] as String, prev["model"]);
            o["effort"] = Or(input.Obj("effort")?["level"], input["effort"] as String, prev["effort"]);
            o["perm_agent"] = ev == "PermissionRequest" ? agent : state == "permission" ? prev["perm_agent"] : null;
            o["tool"] = tool;
            o["detail"] = detail;
            o["request_id"] = ev == "PermissionRequest"
                ? $"{Native.GetCurrentProcessId()}.{(Int64)now}"
                : state == "permission" ? prev["request_id"] : null;
            o["can_always"] = ev == "PermissionRequest"
                ? (input.Arr("permission_suggestions")?.Count ?? 0) > 0
                : state == "permission" && JsonObject.Truthy(prev["can_always"]);
            o["message"] = ev == "Stop" ? Clip(input["last_assistant_message"], 300)
                : ev == "Notification" ? Clip(input["message"], 200)
                : state == "working" ? null
                : prev["message"];
            // The claude process that owns this session: the plugin types into its console.
            o["pid"] = claudePid > 0 ? (Object)claudePid : prev["pid"];
            o["pid_started"] = claudePid > 0 ? (Object)claudeStarted : prev["pid_started"];
            o["term"] = Or(Env("TERM_PROGRAM"), prev["term"]);
            o["wt_session"] = Or(Env("WT_SESSION"), prev["wt_session"]);
            o["entrypoint"] = Or(Env("CLAUDE_CODE_ENTRYPOINT"), prev["entrypoint"]);
            return o;
        }

        private static String Env(String name)
        {
            var v = Environment.GetEnvironmentVariable(name);
            return String.IsNullOrEmpty(v) ? null : v;
        }

        // jq's `a // b // c`.
        private static Object Or(params Object[] values)
        {
            foreach (var v in values)
            {
                if (JsonObject.Truthy(v))
                {
                    return v;
                }
            }
            return null;
        }

        private static Object Clip(Object value, Int32 max) =>
            value is String s && s.Length > max ? s.Substring(0, max) + "…" : value;

        // What a permission prompt or question is about.
        private static Object AskDetail(JsonObject toolInput)
        {
            if (toolInput == null)
            {
                return "";
            }
            var question = toolInput.Arr("questions") is List<Object> q && q.Count > 0 ? (q[0] as JsonObject)?["question"] : null;
            return Or(toolInput["command"], toolInput["file_path"], toolInput["url"], toolInput["description"], question) ?? "";
        }

        // The claude process that started this hook: CLAUDE_PID if it is set, else the nearest
        // ancestor called claude, else the nearest ancestor that is not a shell (Claude Code installed
        // through npm runs as node). With its start time, so a reused process id is not mistaken for it.
        internal static (Int32 Pid, Double StartedMs) ClaudeProcess()
        {
            var pid = 0;
            if (Int32.TryParse(Env("CLAUDE_PID"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fromEnv) && fromEnv > 0)
            {
                pid = fromEnv;
            }
            else
            {
                var all = Processes.Snapshot();
                var chain = new List<(Int32 Pid, String Name)>();
                var current = (Int32)Native.GetCurrentProcessId();
                for (var i = 0; i < 10; i++)
                {
                    if (!all.TryGetValue(current, out var e) || e.Parent <= 4 || !all.TryGetValue(e.Parent, out var parent))
                    {
                        break;
                    }
                    chain.Add((e.Parent, parent.Name ?? ""));
                    current = e.Parent;
                }
                foreach (var (p, name) in chain)
                {
                    if (name.Contains("claude"))
                    {
                        pid = p;
                        break;
                    }
                }
                if (pid == 0)
                {
                    foreach (var (p, name) in chain)
                    {
                        if (!Wrappers.Contains(name))
                        {
                            pid = p;
                            break;
                        }
                    }
                }
            }
            return pid > 0 ? (pid, Processes.Details(pid, false).StartedMs) : (0, 0);
        }

        // Reads a file that the plugin may have open (and lets the plugin replace it meanwhile).
        private static String ReadShared(String path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(f, new UTF8Encoding(false)))
            {
                return r.ReadToEnd();
            }
        }

        private static void Retry(Action action)
        {
            for (var i = 0; ; i++)
            {
                try
                {
                    action();
                    return;
                }
                catch (IOException) when (i < 20)
                {
                    Thread.Sleep(10);
                }
                catch (UnauthorizedAccessException) when (i < 20)
                {
                    Thread.Sleep(10);
                }
            }
        }
    }
}
