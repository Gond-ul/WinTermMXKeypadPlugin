namespace WtDeck
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Reflection;
    using System.Text;

    // `wtdeck register` and `wtdeck unregister`: adds the hook to Claude Code's settings
    // (~/.claude/settings.json, or the file given with --settings), or takes it out again.
    //
    // Only this helper's own entries are touched; every other setting and hook stays as it is, in the
    // same order. The file is backed up first, written in one step, and read back to check it.
    internal static class Settings
    {
        private const String HelperName = "wtdeck.exe";

        private static readonly String[] Events =
        {
            "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "PostToolUseFailure",
            "Notification", "Stop", "StopFailure", "SessionEnd", "PermissionRequest",
        };

        private static readonly HashSet<String> ToolEvents = new HashSet<String> { "PreToolUse", "PostToolUse", "PostToolUseFailure", "PermissionRequest" };

        private static String Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        private static String DefaultFile => Path.Combine(Home, ".claude", "settings.json");

        // The copy of this helper that hooks run: ~/.claude/termdeck/wtdeck.exe. Put there (from the
        // copy that is running) if it is missing.
        private static String InstalledHelper()
        {
            var installed = Path.Combine(Home, ".claude", "termdeck", HelperName);
            var running = Assembly.GetExecutingAssembly().Location;
            if (!String.Equals(Path.GetFullPath(running), Path.GetFullPath(installed), StringComparison.OrdinalIgnoreCase))
            {
                var a = new FileInfo(running);
                var b = new FileInfo(installed);
                if (!b.Exists || b.Length != a.Length || b.LastWriteTimeUtc != a.LastWriteTimeUtc)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(installed));
                    File.Copy(running, installed, true);
                }
            }
            return installed.Replace('\\', '/');
        }

        public static String Register(String file)
        {
            file = String.IsNullOrEmpty(file) ? DefaultFile : Path.GetFullPath(file);
            var helper = InstalledHelper();
            var (root, original) = Read(file);
            if (!(root["hooks"] is JsonObject hooks))
            {
                if (root["hooks"] != null)
                {
                    throw new Fail($"\"hooks\" in {file} is not an object; not touching it");
                }
                hooks = new JsonObject();
                root["hooks"] = hooks;
            }
            foreach (var ev in Events)
            {
                if (!(hooks[ev] is List<Object> groups))
                {
                    if (hooks[ev] != null)
                    {
                        throw new Fail($"\"hooks.{ev}\" in {file} is not a list; not touching it");
                    }
                    groups = new List<Object>();
                    hooks[ev] = groups;
                }
                RemoveOurs(groups);

                // Run directly, without a shell in between: no quoting rules, and it starts faster.
                var hook = new JsonObject();
                hook["type"] = "command";
                hook["command"] = helper;
                hook["args"] = new List<Object> { "hook", ev };
                hook["timeout"] = 5.0;
                var group = new JsonObject();
                if (ToolEvents.Contains(ev))
                {
                    group["matcher"] = "*";
                }
                group["hooks"] = new List<Object> { hook };
                groups.Add(group);
            }
            var backup = Save(file, root, original);
            return $"registered the hook for {Events.Length} events in {file}" + (backup == null ? "" : $"\nbackup: {backup}")
                + "\nClaude Code sessions started from now on report their state; in a running session, review the change with /hooks.";
        }

        public static String Unregister(String file)
        {
            file = String.IsNullOrEmpty(file) ? DefaultFile : Path.GetFullPath(file);
            if (!File.Exists(file))
            {
                return $"nothing to do: {file} does not exist";
            }
            var (root, original) = Read(file);
            var removed = 0;
            if (root["hooks"] is JsonObject hooks)
            {
                foreach (var ev in new List<String>(hooks.Keys))
                {
                    if (hooks[ev] is List<Object> groups)
                    {
                        removed += RemoveOurs(groups);
                        if (groups.Count == 0)
                        {
                            hooks.Remove(ev);
                        }
                    }
                }
                if (hooks.Count == 0)
                {
                    root.Remove("hooks");
                }
            }
            if (removed == 0)
            {
                return $"nothing to do: no {HelperName} hooks in {file}";
            }
            var backup = Save(file, root, original);
            return $"removed {removed} hook entries from {file}\nbackup: {backup}";
        }

        private static Boolean Ours(Object hook) =>
            hook is JsonObject h && (h.Str("command") ?? "").IndexOf(HelperName, StringComparison.OrdinalIgnoreCase) >= 0;

        // Takes this helper's entries out of an event's list; a group left without hooks goes too.
        private static Int32 RemoveOurs(List<Object> groups)
        {
            var removed = 0;
            for (var g = groups.Count - 1; g >= 0; g--)
            {
                if (groups[g] is JsonObject group && group["hooks"] is List<Object> list)
                {
                    removed += list.RemoveAll(Ours);
                    if (list.Count == 0)
                    {
                        groups.RemoveAt(g);
                    }
                }
            }
            return removed;
        }

        private static (JsonObject Root, String Original) Read(String file)
        {
            if (!File.Exists(file))
            {
                return (new JsonObject(), null);
            }
            var text = File.ReadAllText(file, new UTF8Encoding(false));
            if (text.Trim().Length == 0)
            {
                return (new JsonObject(), text);
            }
            try
            {
                if (Json.Parse(text) is JsonObject root)
                {
                    return (root, text);
                }
            }
            catch (FormatException ex)
            {
                throw new Fail($"{file} is not plain JSON ({ex.Message}); not touching it");
            }
            throw new Fail($"{file} does not hold a JSON object; not touching it");
        }

        // Backs the file up, replaces it in one step, and reads it back; puts the old text back if what
        // was written does not read as the same settings.
        private static String Save(String file, JsonObject root, String original)
        {
            var text = Json.Write(root, pretty: true) + "\n";
            if (Json.Write(Json.Parse(text)) != Json.Write(root))
            {
                throw new Fail("internal error: the new settings do not read back the same; nothing written");
            }
            if (text == original)
            {
                return null;        // already exactly so: nothing to write or back up
            }
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            String backup = null;
            if (original != null)
            {
                backup = $"{file}.wtdeck-backup-{DateTime.Now:yyyyMMdd-HHmmss}";
                File.WriteAllText(backup, original, new UTF8Encoding(false));
            }
            var tmp = file + ".wtdeck-tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (!Native.MoveFileExW(tmp, file, Native.MoveReplaceExisting))
            {
                File.Delete(tmp);
                throw new Fail($"cannot replace {file}; nothing changed");
            }
            try
            {
                if (Json.Write(Json.Parse(File.ReadAllText(file, new UTF8Encoding(false)))) != Json.Write(root))
                {
                    throw new FormatException("differs");
                }
            }
            catch (Exception)
            {
                if (original != null)
                {
                    File.WriteAllText(file, original, new UTF8Encoding(false));
                }
                throw new Fail($"{file} did not read back correctly; the old settings were restored");
            }
            return backup;
        }
    }
}
