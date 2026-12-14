namespace Loupedeck.WinTermPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Text.Json.Nodes;
    using System.Threading;

    // Paths, child processes and the wtdeck helper. Windows Terminal has no command that lists its tabs
    // or types into one, so everything the plugin does to a terminal goes through wtdeck.exe (helper/),
    // which ships next to the plugin and is also the Claude Code hook.
    internal static class Shell
    {
        public const String HelperName = "wtdeck.exe";

        public static readonly String Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static readonly String BaseDir = Path.Combine(Home, ".claude", "termdeck");
        public static readonly String SessionsDir = Path.Combine(BaseDir, "sessions");

        // The copy of the helper that Claude Code runs as its hook (see termdeck/settings-hooks.json).
        public static readonly String HookHelper = Path.Combine(BaseDir, HelperName);

        // Pane listings run in the background, but not too many helpers at once.
        private static readonly SemaphoreSlim Slots = new SemaphoreSlim(4);

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public static String Helper { get; private set; } = HelperName;

        // Finds the helper next to the plugin and keeps the hook's copy in step with it, so a plugin
        // update also updates the hook. False if there is no helper at all.
        public static Boolean Init(String pluginFolder)
        {
            var shipped = String.IsNullOrEmpty(pluginFolder) ? null : Path.Combine(pluginFolder, HelperName);
            if (shipped != null && File.Exists(shipped))
            {
                Helper = shipped;
                try
                {
                    Directory.CreateDirectory(BaseDir);
                    var a = new FileInfo(shipped);
                    var b = new FileInfo(HookHelper);
                    if (!b.Exists || b.Length != a.Length || b.LastWriteTimeUtc != a.LastWriteTimeUtc)
                    {
                        File.Copy(shipped, HookHelper, true);
                        PluginLog.Info($"hook helper installed: {HookHelper}");
                    }
                }
                catch (Exception ex)
                {
                    // In use by a hook this very moment: the next start copies it.
                    PluginLog.Warning(ex, "could not update the hook helper");
                }
            }
            else if (File.Exists(HookHelper))
            {
                Helper = HookHelper;
            }
            else
            {
                PluginLog.Warning($"{HelperName} not found next to the plugin ({pluginFolder}) or in {BaseDir}");
                return false;
            }
            PluginLog.Info($"helper: {Helper}");
            return true;
        }

        // Runs a program and waits for it (killed after timeoutMs). Never throws. Unless limited is false,
        // it waits for one of the slots shared by all background queries.
        public static (Int32 Code, String Out, String Err) Run(String exe, IEnumerable<String> args, Int32 timeoutMs = 15000, Boolean limited = true)
        {
            if (limited)
            {
                Slots.Wait();
            }
            try
            {
                using var p = Start(exe, args, input: false);
                var outTask = p.StandardOutput.ReadToEndAsync();
                var errTask = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(true); } catch { }
                    return (-1, "", "timed out");
                }
                p.WaitForExit();
                return (p.ExitCode, outTask.Result, errTask.Result);
            }
            catch (Exception ex)
            {
                return (-1, "", ex.Message);
            }
            finally
            {
                if (limited)
                {
                    Slots.Release();
                }
            }
        }

        // Starts a program without a window, with its output (and, if asked, its input) piped.
        public static Process Start(String exe, IEnumerable<String> args, Boolean input)
        {
            var psi = new ProcessStartInfo(exe)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = input,
                StandardOutputEncoding = Utf8,
                StandardErrorEncoding = Utf8,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Home,
            };
            foreach (var a in args)
            {
                psi.ArgumentList.Add(a);
            }
            return Process.Start(psi);
        }

        // A helper command for a key press (never waits behind background queries): throws Fail with
        // the helper's message if it does not work. Returns what it printed.
        public static String Wt(params String[] args)
        {
            var (code, stdout, stderr) = Run(Helper, args, limited: false);
            if (code != 0)
            {
                var msg = (String.IsNullOrWhiteSpace(stderr) ? stdout : stderr).Trim();
                throw new Fail($"{args[0]} failed: {(msg.Length > 300 ? msg[..300] : msg)}");
            }
            return stdout.TrimEnd('\r', '\n');
        }

        // A helper query: its JSON output, or null if it failed or timed out.
        public static JsonNode WtJson(Int32 timeoutMs, params String[] args)
        {
            var (code, stdout, _) = Run(Helper, args, timeoutMs);
            if (code != 0 || String.IsNullOrWhiteSpace(stdout))
            {
                return null;
            }
            try
            {
                return JsonNode.Parse(stdout);
            }
            catch
            {
                return null;
            }
        }

        // Reads a file the hook may be replacing this very moment (and lets it).
        public static String ReadText(String path)
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(f, Utf8);
            return r.ReadToEnd();
        }

        // Replaces a file with new text in one step; the hook may be reading or replacing it too.
        public static void WriteText(String path, String text)
        {
            var tmp = path + ".tmp" + Environment.CurrentManagedThreadId;
            File.WriteAllText(tmp, text, Utf8);
            for (var i = 0; ; i++)
            {
                try
                {
                    File.Move(tmp, path, true);
                    return;
                }
                catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && i < 10)
                {
                    Thread.Sleep(10);
                }
                catch
                {
                    try { File.Delete(tmp); } catch { }
                    throw;
                }
            }
        }

        // ---- small JSON helpers -------------------------------------------------------------------

        public static String Str(JsonNode n, String key)
        {
            try
            {
                var v = n?[key];
                return v is JsonValue jv && jv.TryGetValue<String>(out var s) ? s : null;
            }
            catch
            {
                return null;
            }
        }

        public static Double Num(JsonNode n, String key)
        {
            try
            {
                var v = n?[key];
                if (v is JsonValue jv)
                {
                    if (jv.TryGetValue<Double>(out var d))
                    {
                        return d;
                    }
                    if (jv.TryGetValue<String>(out var s) && Double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d))
                    {
                        return d;
                    }
                }
            }
            catch
            {
            }
            return 0;
        }

        public static Boolean Bool(JsonNode n, String key)
        {
            try
            {
                return n?[key] is JsonValue jv && jv.TryGetValue<Boolean>(out var b) && b;
            }
            catch
            {
                return false;
            }
        }

        public static IEnumerable<JsonNode> Items(JsonNode n, String key) =>
            n?[key] is JsonArray a ? a.Where(x => x != null) : Enumerable.Empty<JsonNode>();

        // ---- windows and processes ----------------------------------------------------------------

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, String className, String title);

        // True if Windows Terminal has a window open (otherwise there are no panes to ask the helper for).
        public static Boolean TerminalRunning =>
            FindWindowExW(IntPtr.Zero, IntPtr.Zero, "CASCADIA_HOSTING_WINDOW_CLASS", null) != IntPtr.Zero;

        private const UInt32 QueryLimitedInformation = 0x1000;
        private const UInt32 StillActive = 259;
        private const Int32 ErrorInvalidParameter = 87;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(UInt32 access, Boolean inherit, UInt32 processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern Boolean CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern Boolean GetExitCodeProcess(IntPtr process, out UInt32 code);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern Boolean GetProcessTimes(IntPtr process, out Int64 creation, out Int64 exit, out Int64 kernel, out Int64 user);

        // False only when the process is certainly gone (or its id now belongs to a process that
        // started at another time, when startedMs is known); unknown or not ours counts as alive.
        public static Boolean PidAlive(Double pid, Double startedMs = 0)
        {
            if (pid <= 0)
            {
                return true;
            }
            try
            {
                var h = OpenProcess(QueryLimitedInformation, false, (UInt32)pid);
                if (h == IntPtr.Zero)
                {
                    return Marshal.GetLastPInvokeError() != ErrorInvalidParameter;
                }
                try
                {
                    if (GetExitCodeProcess(h, out var code) && code != StillActive)
                    {
                        return false;
                    }
                    if (startedMs > 0 && GetProcessTimes(h, out var creation, out _, out _, out _))
                    {
                        var started = (Double)((creation - 116444736000000000L) / 10000);
                        return Math.Abs(started - startedMs) < 2;
                    }
                    return true;
                }
                finally
                {
                    CloseHandle(h);
                }
            }
            catch
            {
                return true;
            }
        }

        public static Double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
    }

    // An action that cannot be done (shown in the log, never thrown at the device).
    internal sealed class Fail : Exception
    {
        public Fail(String message) : base(message) { }
    }
}
