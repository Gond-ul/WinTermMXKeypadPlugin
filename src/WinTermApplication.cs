namespace Loupedeck.WinTermPlugin
{
    using System;

    // This class can be used to connect the Loupedeck plugin to an application. WinTerm is not tied to
    // one: its keys work whatever application is in front.

    public class WinTermApplication : ClientApplication
    {
        public WinTermApplication()
        {
        }

        // This method can be used to link the plugin to a Windows application.
        protected override String GetProcessName() => "";

        // This method can be used to link the plugin to a macOS application.
        protected override String GetBundleName() => "";

        // This method can be used to check whether the application is installed or not.
        public override ClientApplicationStatus GetApplicationStatus() => ClientApplicationStatus.Unknown;
    }
}
