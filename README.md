<p align="center"><img src="assets/winterm-icon.png" width="160" alt="WinTerm plugin icon"></p>

# WinTerm (Logi MX Creative Keypad plugin)

Shows every Windows Terminal tab on the MX Creative Keypad, with Claude Code sessions colored by what
they need from you, and lets you drive them like a keyboard: hold to dictate, Enter, Esc, arrows, model
picker, effort, plus keys for a new terminal tab, window or pane.

This is the Windows Terminal port of [GhostRex](https://github.com/Gond-ul/GhostRexLogiMXKeypadPlugin),
which does the same for the Rex terminal on macOS. See [What changed from GhostRex](#what-changed-from-ghostrex).

Requirements: Windows 11 (Windows 10 should work but has not been tried), an MX Creative Keypad with
Logi Options+, [Windows Terminal](https://aka.ms/terminal), and Claude Code for the Claude features.

## Install

1. Install the plugin: from the Logi Marketplace once it is listed, or build it yourself (see
   [Build](#build)).
2. For live Claude Code states, add the hook once. The plugin puts `wtdeck.exe` into
   `%USERPROFILE%\.claude\termdeck` every time it starts; tell Claude Code to run it:

       & "$HOME\.claude\termdeck\wtdeck.exe" register | Out-Host

   (from a checkout: `.\termdeck\install.ps1 -Register`). This adds one entry per event to the `hooks`
   of `~/.claude/settings.json`, after backing the file up, and leaves every other setting and hook as
   it is. To do it by hand instead, merge `termdeck/settings-hooks.json` (with your own user folder in
   the path). Without the hook, Claude tabs only show working / your turn, guessed from the tab title.
3. In Logi Options+, open Installed Plugins → WinTerm and drag the keys onto your keypad (below).

## Layout

Put **Terminal tab 1–9** on the 9 keys of a keypad page, and **Terminal tab 10–18 / 19–27** on further
pages if you have more tabs. Every Windows Terminal pane gets a key, window by window in the order they
were opened (key 1 = the first tab of the oldest window; a split tab has a key per pane); Claude
sessions in other terminals come after, oldest first.

Waiting tabs are never hidden past the main page: `~/.claude/termdeck/config.json` `"tab_keys"` (default
6) says how many tab keys are on it. If a tab further down needs permission or is your turn and is more
urgent than the tab on the last of those keys, it takes that key with a small ↑N mark (its real
position) until it isn't waiting any more; the tab it replaced moves to the next key.

Other tabs (shells, dev servers, btop...) show the icon of the program running in them, with a teal
frame while something runs and slate for an idle shell; their page swaps the Claude keys for CTRL+C,
QUIT (q), CLEAR (Ctrl+L) and TAB.

Each key shows the icon of what runs in the pane (taken from the program itself: Claude, PowerShell,
Node...), its name (for a Claude session the summary Claude Code puts in the tab title, otherwise the
project folder; for other tabs the tab title) and its state as a soft neon frame:

| Frame  | Meaning                                                    |
|--------|------------------------------------------------------------|
| red    | permission prompt waiting                                  |
| purple | your turn (finished, asked a question, or the turn failed) |
| orange | working                                                    |
| teal   | plain tab with something running (dev server, btop...)     |
| slate  | plain tab sitting at a shell prompt                        |

Press a tab's key to bring it to the front and open its page (Back is top-left, added by the device):

    [Back]    [Hold to talk] [Enter]
    [/model]  [Effort −]     [Effort +]
    [↑]       [↓]            [Esc]

On a permission prompt the keys stay plain keystrokes, as on a keyboard: pick an option with ↑/↓ and
press Enter (or Esc to cancel). Once the prompt is gone from the screen the key turns orange (running)
or purple (you said No / pressed Esc) right away instead of waiting for the tool to finish.

Three more keys live in the plugin's **Windows Terminal** group: **New terminal tab**, **New terminal
window** and **New terminal pane**. A tab or pane opens in the terminal window you used last; all three
bring the terminal to the front.

## How it works

Windows Terminal has no command that lists its tabs or types into one, so the plugin uses what Windows
itself offers. Every pane has its own console, shared by the shell and whatever runs in it. A program
can attach to another program's console by process id and then read its title and screen and write
keys into its input, exactly as if they had been typed there. So a key press reaches the pane of the
session it was meant for and no other, whichever tab or window has the focus; nothing is ever typed
"at whatever is in front".

- `helper/` → `wtdeck.exe`: a small C# program (.NET Framework 4.8, which is part of Windows, so there
  is nothing to install) that does everything that touches a terminal. The plugin runs it; Claude Code
  runs the same file as its hook.
  - `wtdeck hook <Event>` (`Hook.cs`): the Claude Code hook (SessionStart, UserPromptSubmit,
    Pre/PostToolUse, PostToolUseFailure, PermissionRequest, Notification, Stop, StopFailure, SessionEnd;
    see `termdeck/settings-hooks.json`). Writes `~/.claude/termdeck/sessions/<id>.json`, including the
    process id of the `claude` that owns the session, prints nothing and never waits.
  - `wtdeck list` (`Panes.cs`): every pane with its title and programs. Each pane's console keeps a
    hidden window owned by the terminal window it is in; those are found whatever desktop or state the
    window is in.
  - `wtdeck key` / `hold` / `capture` (`Keys.cs`, `PaneConsole.cs`): keystrokes into a pane, a held key, the
    text on its screen.
  - `wtdeck focus` (`Focus.cs`): raises the pane's window and selects its tab through UI Automation.
    The tab is found by its title; if several tabs carry the same title, the pane's title gets an
    invisible mark for a moment to see which tab follows it. A tab that cannot be told apart is left
    alone rather than guessed.
  - `wtdeck new tab|window|pane` (`Tools.cs`): through Windows Terminal's own `wt.exe`.
  - `wtdeck register` / `unregister` (`Settings.cs`): adds the hook to Claude Code's settings or takes
    it out again.
- `termdeck/config.json` → `~/.claude/termdeck/config.json`: `tab_keys` (see Layout).
- `src/`: the C# plugin (.NET 10, loaded by the Logi Plugin Service): reads the session files, asks the
  helper for the panes, draws the keys and sends the keystrokes.
  - `Termdeck/Entries.cs`: the list of panes and sessions in key order (a session is matched to its pane
    by process id), and the last-tab-key promotion.
  - `Termdeck/HookSessions.cs`: the hook's session files, and the stale-state check (Esc / "No" in the
    terminal send no hook event; the transcript shows what happened).
  - `Termdeck/Actions.cs`: keys, model picker, focus, new tab/window/pane, hold to talk.
  - `Termdeck/Shell.cs`: runs the helper; keeps the hook's copy of it up to date.
  - `Termdeck/SessionStore.cs`: rebuilds the list the moment the hook writes a session file (a file
    watcher), and every 3 s for tab changes.
  - What the keys show right now is written to `~/.claude/termdeck/entries.json`, for debugging.

Measured on one PC with 4 to 5 panes: a key press costs about 45 ms, nearly all of it starting the
helper; listing the panes about 70 ms, in the background; the hook adds about 55 ms to an event.

### Checked, and not yet checked

On one PC (Windows 11, Windows Terminal 1.25, Claude Code 2.1), so far:

- **From the keypad:** the tab keys with their names, icons and states, redrawn as tabs open and
  change; pressing a tab's key to bring it to the front; the keys of a tab's page, effort up and down
  among them; new tab and new window.
- **By running `wtdeck.exe` by hand** (the same commands the keys run): the pane list, also for a
  window on another virtual desktop; keys into a tab that is not selected and a window that is not in
  front (Enter, Esc, arrows, Tab, Shift+Tab, Space, Backspace, Shift+↑/↓, Alt+P, Ctrl+C, Ctrl+L,
  letters and digits); Ctrl+C stopping a running program; the model picker and effort up and down in a
  real Claude Code session; a permission prompt from request to approval; every hook state; selecting
  a tab, also with another program in front and with tabs that share a title; new tab, window and pane.
- **Not yet:** **hold to talk** with a
  microphone (the helper holds Space as a steady stream of repeats, 50 a second, which is how Claude
  Code recognises a held key; that stream was checked, the dictation was not); raising a classic
  console window (one that is not in Windows Terminal); sessions in the VS Code terminal; Windows 10.

## Limits

- **Administrator terminals** are not shown: Windows does not let a normal program attach to the
  console of an elevated one.
- **Claude Code inside WSL or over SSH** is seen as a plain `wsl` / `ssh` tab, with the plain-tab keys
  (CTRL+C, QUIT, CLEAR, TAB), because its hook would run in Linux where `wtdeck.exe` is not available.
- **Key order** follows when panes were opened, not where you dragged their tabs.
- **Split tabs**: pressing a pane's key selects its tab when that pane is the tab's active one;
  otherwise only the window is brought to the front (Windows Terminal does not say which tab holds
  which pane).
- **Other terminals**: a Claude Code session in another terminal (VS Code, a plain console window)
  appears after the tabs once the hook reports it, and keys reach it the same way; only Windows
  Terminal tabs can be selected.

## What changed from GhostRex

| GhostRex (macOS, Rex)                         | WinTerm (Windows Terminal)                                  |
|-----------------------------------------------|-------------------------------------------------------------|
| `rex` CLI: list tabs, `send-key`, `capture`   | `wtdeck.exe`: attaches to the pane's console                |
| `hook.sh` + `jq`                              | `wtdeck.exe hook` (same JSON, plus the claude process id)   |
| session ↔ tab by `REX_BLOCK`                  | session ↔ pane by process id                                |
| `posix_spawn` for speed                       | plain process start (no `fork` on Windows to avoid)         |
| Rex's tab icons from its asset catalog        | each program's own icon                                     |
| Ghostty through AppleScript                   | dropped                                                     |
| New Rex tab / window / **session**            | New terminal tab / window / **pane** (no sessions here)     |
| Option+P for the model picker                 | Alt+P                                                       |
| JetBrains Mono on the keys                    | Cascadia Mono (ships with Windows Terminal)                 |

The key artwork, the states and colours, the page layout, the last-tab-key promotion and the
`~/.claude/termdeck` files are the same.

## Build

Needs the .NET 10 SDK (which also builds the .NET Framework helper) and, for packages, LogiPluginTool
(`dotnet tool install -g LogiPluginTool`).

    cd src
    dotnet build

A Debug build also builds `wtdeck.exe`, writes
`%LOCALAPPDATA%\Logi\LogiPluginService\Plugins\WinTermPlugin.link` and reloads the plugin (add
`-p:LinkPlugin=false` to only build). Log:
`%LOCALAPPDATA%\Logi\LogiPluginService\Logs\plugin_logs\WinTerm.log`.

`marketplace\build-package.ps1` builds the Marketplace package `dist\WinTerm_<version>.lplug4` (Release
build, `logiplugintool pack` and `verify`) without touching a Debug link. The submission text and
checklist are in `marketplace/LISTING.md`. The icon is `assets/winterm-icon.svg`, rendered to
`assets/winterm-icon.png` and `src/package/metadata/Icon256x256.png`.

To see every key drawn without the device, create the empty file `~/.claude/termdeck/render-previews`
and reload the plugin: PNGs appear in `~/.claude/termdeck/previews`.

## Uninstall

1. Remove the hook: `& "$HOME\.claude\termdeck\wtdeck.exe" unregister | Out-Host`.
2. Uninstall WinTerm in Logi Options+ (or, for a Debug build, run `dotnet clean` in `src\`, which
   removes the `.link`, then restart Logi Plugin Service).
3. `Remove-Item -Recurse "$HOME\.claude\termdeck"`.

## License

MIT, see [LICENSE](LICENSE). End user license agreement: [EULA.md](EULA.md).
