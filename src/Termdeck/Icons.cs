namespace Loupedeck.WinTermPlugin
{
    using System;
    using System.Collections.Concurrent;
    using System.IO;

    // Program icons, taken from the installed programs themselves (so they are the official, current
    // icons: Claude's, PowerShell's, Node's, Windows Terminal's...) and converted once to PNG in the
    // plugin's data folder.
    internal static class Icons
    {
        private static readonly ConcurrentDictionary<String, BitmapImage> Cache = new();
        private static String _dir;

        public static void Init(String dataDirectory)
        {
            _dir = Path.Combine(dataDirectory, "icons");
            try
            {
                Directory.CreateDirectory(_dir);
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "icon folder");
            }
        }

        // The icon of a program file. Null if it has none (the caller falls back).
        public static BitmapImage ForProgram(String program)
        {
            if (String.IsNullOrEmpty(program) || _dir == null)
            {
                return null;
            }
            return Cache.GetOrAdd(program.ToLowerInvariant(), _ => Load(program));
        }

        private static BitmapImage Load(String program)
        {
            try
            {
                if (!File.Exists(program))
                {
                    return null;
                }
                var png = Path.Combine(_dir, FileKey(program) + ".png");
                if (!File.Exists(png))
                {
                    var (code, _, err) = Shell.Run(Shell.Helper, new[] { "icon", program, png, "160" }, 10000, limited: false);
                    if (code != 0)
                    {
                        PluginLog.Info($"no icon for {program}: {err.Trim()}");
                    }
                }
                return File.Exists(png) && BitmapImage.TryCreateFromFile(png, out var img) ? img : null;
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"no icon for {program}");
                return null;
            }
        }

        // A file name for a program's icon that stays the same between runs and changes when the
        // program is updated: its name plus a hash of its path and modification time.
        private static String FileKey(String program)
        {
            var text = program.ToLowerInvariant() + "|" + File.GetLastWriteTimeUtc(program).Ticks;
            var hash = 2166136261u;                     // FNV-1a
            foreach (var c in text)
            {
                hash = (hash ^ c) * 16777619u;
            }
            var name = Path.GetFileNameWithoutExtension(program);
            foreach (var bad in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(bad, '_');
            }
            return $"{(name.Length > 40 ? name[..40] : name)}-{hash:x8}";
        }
    }
}
