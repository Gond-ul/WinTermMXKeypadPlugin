namespace WtDeck
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Windows.Automation;

    // `wtdeck focus`: brings a pane's terminal window to the front and selects its tab.
    //
    // The window is known for certain (it owns the pane's console window). The tab is not: Windows
    // Terminal does not say which tab holds which pane. A tab shows the title of its pane, so the tab
    // is found by that title; when several tabs carry the same title, the pane's title is given an
    // invisible mark for a moment to see which tab follows it. If the tab still cannot be told apart
    // (a pane that is not the active one of a split tab, a renamed tab), only the window is raised:
    // nothing is guessed.
    internal static class Focus
    {
        private const String Mark = "​‌​";       // zero-width characters: nothing to see

        public static String Run(Int32 pid)
        {
            var (console, title) = PaneConsole.With(pid, () => (PaneConsole.Window, PaneConsole.Title));
            if (console == IntPtr.Zero)
            {
                throw new Fail("this session has no console window");
            }
            if (Win.Class(console) == Win.ClassicConsoleClass)
            {
                return Win.Raise(console) ? "raised the console window" : throw new Fail("Windows did not let the console window come to the front");
            }
            var terminal = Win.TerminalOf(console);
            if (terminal == IntPtr.Zero)
            {
                throw new Fail("this session is not in a Windows Terminal window");
            }
            var raised = Win.Raise(terminal);
            String tab;
            try
            {
                tab = SelectTab(terminal, pid, title);
            }
            catch (Fail)
            {
                throw;
            }
            catch (Exception ex)
            {
                tab = $"tab not selected ({ex.GetType().Name}: {ex.Message})";
            }
            return (raised ? "window raised" : "window not raised (Windows refused)") + ", " + tab;
        }

        private static List<AutomationElement> TabItems(IntPtr terminal)
        {
            var root = AutomationElement.FromHandle(terminal);
            var found = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
            var list = new List<AutomationElement>();
            foreach (AutomationElement e in found)
            {
                list.Add(e);
            }
            return list;
        }

        private static String Name(AutomationElement e)
        {
            try
            {
                return e.Current.Name ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static String SelectTab(IntPtr terminal, Int32 pid, String title)
        {
            // A window that was on another desktop or minimized shows its tabs a moment after it appears.
            var tabs = TabItems(terminal);
            for (var i = 0; i < 8 && tabs.Count == 0; i++)
            {
                Thread.Sleep(60);
                tabs = TabItems(terminal);
            }
            if (tabs.Count <= 1)
            {
                return "only tab";
            }
            var matches = tabs.FindAll(t => Name(t) == title);
            if (matches.Count == 1)
            {
                return Select(matches[0]);
            }

            // None or several: mark this pane's title and see which tab shows the mark.
            var marked = title + Mark;
            PaneConsole.With(pid, () => PaneConsole.SetTitle(marked));
            AutomationElement hit = null;
            try
            {
                for (var i = 0; i < 20 && hit == null; i++)
                {
                    Thread.Sleep(30);
                    hit = tabs.Find(t => Name(t) == marked);
                }
            }
            finally
            {
                // Put the title back, unless the program has set a new one meanwhile.
                PaneConsole.With(pid, () => PaneConsole.Title == marked && PaneConsole.SetTitle(title));
            }
            return hit != null ? Select(hit) : "tab not identified (left as it was)";
        }

        private static String Select(AutomationElement tab)
        {
            if (!tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var pattern))
            {
                return "tab cannot be selected";
            }
            var item = (SelectionItemPattern)pattern;
            if (item.Current.IsSelected)
            {
                return "tab already selected";
            }
            item.Select();
            return "tab selected";
        }
    }
}
