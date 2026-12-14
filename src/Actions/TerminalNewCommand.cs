namespace Loupedeck.WinTermPlugin
{
    using System;

    // Keys that open a new Windows Terminal tab, window or pane. A tab or pane opens in the terminal
    // window you used last. Three separate actions (not one action with parameters) so Options+ lists
    // each as its own key.
    public abstract class TerminalNewCommand : PluginDynamicCommand
    {
        private readonly String _what;

        protected TerminalNewCommand(String what, String displayName, String description)
            : base(displayName: displayName, description: description, groupName: "Windows Terminal") => this._what = what;

        protected override void RunCommand(String actionParameter)
        {
            PluginLog.Info($"new terminal {this._what}");
            Actions.Run(() => SessionStore.Instance.Poke(layout: true), "new", this._what);
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize) =>
            KeyArt.RenderNew(this._what, imageSize);
    }

    public class NewTerminalTabCommand : TerminalNewCommand
    {
        public NewTerminalTabCommand() : base("tab", "New terminal tab", "Open a new tab in the Windows Terminal window you used last") { }
    }

    public class NewTerminalWindowCommand : TerminalNewCommand
    {
        public NewTerminalWindowCommand() : base("window", "New terminal window", "Open a new Windows Terminal window") { }
    }

    public class NewTerminalPaneCommand : TerminalNewCommand
    {
        public NewTerminalPaneCommand() : base("pane", "New terminal pane", "Split the current tab of the Windows Terminal window you used last") { }
    }
}
