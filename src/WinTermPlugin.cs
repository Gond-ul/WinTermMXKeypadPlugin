namespace Loupedeck.WinTermPlugin
{
    using System;

    // WinTerm: shows every Windows Terminal pane and terminal Claude Code session on the keypad and lets
    // you drive them. Claude session state comes from ~/.claude/termdeck/sessions, written by the hook
    // (wtdeck.exe hook); everything done to a terminal goes through the same helper (see Shell).
    public class WinTermPlugin : Plugin
    {
        public override Boolean UsesApplicationApiOnly => true;

        public override Boolean HasNoApplication => true;

        public WinTermPlugin()
        {
            PluginLog.Init(this.Log);
            PluginResources.Init(this.Assembly);
        }

        public override void Load()
        {
            if (!Shell.Init(this.PluginFolder()))
            {
                this.OnPluginStatusChanged(Loupedeck.PluginStatus.Error, $"{Shell.HelperName} is missing. Reinstall the plugin.");
            }
            else if (!HookSessions.HookRegistered())
            {
                // Tabs still show; Claude sessions only get live states once the hook is registered.
                PluginLog.Warning($"the Claude Code hook is not in ~/.claude/settings.json ({Shell.HookHelper} hook <Event>)");
                this.OnPluginStatusChanged(Loupedeck.PluginStatus.Warning, "Add the Claude Code hook (termdeck/install.ps1) to see Claude session states.");
            }
            Icons.Init(this.GetPluginDataDirectory());
            var flag = System.IO.Path.Combine(Shell.BaseDir, "render-previews");
            if (System.IO.File.Exists(flag))
            {
                try
                {
                    Tiles.RenderPreviews(System.IO.Path.Combine(Shell.BaseDir, "previews"));
                    PluginLog.Info("tile previews written");
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, "tile previews failed");
                }
            }
            SessionStore.Instance.Start();
            PluginLog.Info("WinTerm started");
        }

        // The folder the plugin's files are in (the service loads the plugin from memory, so the
        // assembly itself has no location).
        private String PluginFolder()
        {
            try
            {
                var file = this.AssemblyFilePath;
                if (!String.IsNullOrEmpty(file))
                {
                    return System.IO.Path.GetDirectoryName(file);
                }
                var package = this.PluginPackage?.PluginPackageDirectoryPath;
                return String.IsNullOrEmpty(package) ? null : System.IO.Path.Combine(package, "bin");
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "plugin folder");
                return null;
            }
        }

        public override void Unload()
        {
            SessionStore.Instance.Dispose();
            PluginLog.Info("WinTerm stopped");
        }
    }
}
