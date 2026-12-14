# Logi Marketplace submission: WinTerm

Everything the submission form at https://marketplace.logi.com/contribute should need, checked against
the [Plugin Approval Guidelines](https://logitech.github.io/actions-sdk-docs/plugin-approval-guidelines.md).

## Package

- File: `WinTerm_1_0_0.lplug4`, built with `marketplace\build-package.ps1` (Release build, then
  `logiplugintool pack` and `logiplugintool verify`).
- Plugin ID (`name`, permanent): `WinTerm`. Display name: `WinTerm`. Version: `1.0.0`.
- Platform: Windows only (the package has no macOS folder). Device: MX Creative Keypad.
- Contents besides the plugin: `bin\wtdeck.exe`, the plugin's helper program (source in `helper/`,
  .NET Framework 4.8, no dependencies).
- Icon: `src/package/metadata/Icon256x256.png`, 256x256 PNG, transparent outside the centred 192x192
  area, original artwork (`assets/winterm-icon.svg`).
- License: MIT (`LICENSE`). Developer EULA: `EULA.md`.
- Support: https://github.com/Gond-ul/WinTermLogiMXKeypadPlugin/issues
- Home page: https://github.com/Gond-ul/WinTermLogiMXKeypadPlugin

## Short description (104 of 120 characters)

Every Windows Terminal tab on your keypad, with Claude Code sessions glowing by what they need from you.

## Long description (475 of 500 characters)

WinTerm puts every Windows Terminal tab on your MX Creative Keypad. Claude Code sessions glow red when a permission prompt waits, purple when it is your turn and orange while working. Press a key to jump to that tab and open its controls: hold to dictate, Enter, Esc, arrows, model picker and effort. More keys open a new terminal tab, window or pane. Requires Windows 11, Windows Terminal and Claude Code. Live Claude states need the free WinTerm hook from the project page.

## Prerequisites and FAQ

**What do I need?** A Windows 11 PC (Windows 10 is untried), an MX Creative Keypad with Logi Options+, Windows Terminal,
and Claude Code for the Claude features. Plain tabs (shells, dev servers) work without Claude Code.

**How do I set it up?** Install WinTerm, then in Logi Options+ drag "Terminal tab 1" to "Terminal tab 9"
onto a keypad page (more pages for more tabs) and, if you like, the New terminal tab / window / pane
keys.

**How do I get live Claude Code states?** Add the WinTerm hook once: in PowerShell run
`& "$HOME\.claude\termdeck\wtdeck.exe" register | Out-Host`. It adds the hook entries to
`~/.claude/settings.json` (the file is backed up first; `unregister` takes them out again). Without the
hook, Claude tabs only show working / your turn.

**Why does a tab on the last key have a small arrow and number?** You keep, say, six tab keys on a page
(`tab_keys` in `~/.claude/termdeck/config.json`); when a tab further down needs you, it takes the last
key until you have dealt with it. The number is its real position in the list.

**Why is a terminal missing?** Terminals started as administrator cannot be reached by a normal
program, so they are not shown.

**Does it collect data?** No. Nothing leaves your PC; see the EULA.

## Screenshots to take (real device, current version)

1. The keypad's main page with several terminal tabs, one red (permission) and one purple (your turn).
2. A tab's page: Back, Hold to talk, Enter, model, Effort, arrows, Esc.
3. The New terminal tab / window / pane keys.
4. Logi Options+ with the WinTerm actions listed, to show setup.

## Before submitting

- Work through the "Not yet" list under "Checked, and not yet checked" in the README: the page keys
  pressed on the keypad, and hold to talk with a microphone.

## Declarations

- Third-party names (Windows Terminal, Claude Code) are used only to say what the plugin works with; no
  permission from those brands is claimed. Logitech product names are used as their official names.
- No obfuscated code; the full source is public under MIT.
- No personal or usage data is collected.
- Built with AI assistance (allowed by the guidelines); the developer is responsible for the submission.
