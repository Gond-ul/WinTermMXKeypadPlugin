namespace WtDeck
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Drawing.Imaging;
    using System.IO;
    using System.Threading;

    // `wtdeck new` and `wtdeck icon`.
    internal static class Tools
    {
        // Opens a new tab or pane in the Windows Terminal window used last, or a new window, through
        // Windows Terminal's own command line (wt.exe), and brings that window to the front.
        public static String New(String what)
        {
            String arguments;
            switch (what)
            {
                case "tab": arguments = "-w last new-tab"; break;
                case "pane": arguments = "-w last split-pane"; break;
                case "window": arguments = "-w new new-tab"; break;
                default: throw new Fail("new what? tab, window or pane");
            }
            var before = Win.Terminals();
            if (what != "window" && before.Count > 0)
            {
                // Top-level windows come front to back, so the first is the one used last; with it in
                // front, "last" is certainly that window.
                Win.Raise(before[0]);
            }

            var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe");
            var start = new ProcessStartInfo(File.Exists(alias) ? alias : "wt.exe", arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            };
            try
            {
                using (Process.Start(start))
                {
                }
            }
            catch (Exception ex)
            {
                throw new Fail($"cannot start Windows Terminal (wt.exe): {ex.Message}");
            }

            if (what == "window" || before.Count == 0)
            {
                // Wait for the new window and bring it to the front.
                var known = new HashSet<IntPtr>(before);
                for (var i = 0; i < 60; i++)
                {
                    Thread.Sleep(50);
                    foreach (var w in Win.Terminals())
                    {
                        if (!known.Contains(w))
                        {
                            Win.Raise(w);
                            return $"opened a new {what}";
                        }
                    }
                }
                return $"asked for a new {what}";
            }
            return $"opened a new {what}";
        }

        // Saves a program's own icon as a PNG (for the keys: each pane shows the icon of what runs in it).
        public static String Icon(String program, String png, Int32 size)
        {
            if (!File.Exists(program))
            {
                throw new Fail($"no such program: {program}");
            }
            var icons = new IntPtr[1];
            var ids = new UInt32[1];
            var n = Native.PrivateExtractIconsW(program, 0, size, size, icons, ids, 1, 0);
            if (n == 0 || n == UInt32.MaxValue || icons[0] == IntPtr.Zero)
            {
                throw new Fail("this program has no icon");
            }
            try
            {
                using (var icon = System.Drawing.Icon.FromHandle(icons[0]))
                using (var bitmap = icon.ToBitmap())
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(png)));
                    var tmp = png + ".tmp";
                    bitmap.Save(tmp, ImageFormat.Png);
                    if (!Native.MoveFileExW(tmp, png, Native.MoveReplaceExisting))
                    {
                        File.Delete(tmp);
                        throw new Fail("cannot write the icon file");
                    }
                }
            }
            finally
            {
                Native.DestroyIcon(icons[0]);
            }
            return "ok";
        }
    }
}
