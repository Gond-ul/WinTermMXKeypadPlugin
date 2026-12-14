<#
.SYNOPSIS
  Installs the WinTerm Claude Code hook.

.DESCRIPTION
  Copies wtdeck.exe into ~/.claude/termdeck, where the plugin and Claude Code expect it, and keeps an
  existing config.json. With -Register it also adds the hook to ~/.claude/settings.json: the file is
  backed up first and only wtdeck's own entries are touched. -Unregister takes them out again.

  The plugin copies wtdeck.exe there itself every time it starts, so with the plugin installed all you
  need is:   & "$HOME\.claude\termdeck\wtdeck.exe" register | Out-Host

.EXAMPLE
  .\termdeck\install.ps1 -Register
#>
param(
    [switch]$Register,
    [switch]$Unregister
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$dest = Join-Path $HOME '.claude\termdeck'
$helper = Join-Path $dest 'wtdeck.exe'
New-Item -ItemType Directory -Force $dest | Out-Null

# wtdeck.exe is a Windows program without a console: pipe its output to see it (and to wait for it).
function Invoke-Helper {
    & $helper @args 2>&1 | ForEach-Object { "$_" } | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "wtdeck $($args[0]) failed" }
}

if ($Unregister) {
    if (Test-Path $helper) { Invoke-Helper unregister }
    return
}

# The newest wtdeck.exe built in this checkout.
$built = @(
    "$here\..\helper\bin\Release\wtdeck.exe", "$here\..\helper\bin\Debug\wtdeck.exe",
    "$here\..\bin\Release\bin\wtdeck.exe", "$here\..\bin\Debug\bin\wtdeck.exe"
) | Where-Object { Test-Path $_ } | Sort-Object { (Get-Item $_).LastWriteTimeUtc } -Descending | Select-Object -First 1

if ($built) {
    Copy-Item $built $helper -Force
    Write-Host "Installed wtdeck.exe into $dest"
}
elseif (Test-Path $helper) {
    Write-Host "Using the wtdeck.exe already in $dest (no build found in this checkout)"
}
else {
    throw "wtdeck.exe is not built yet. Run 'dotnet build' in src\ first (see the README), or install the plugin."
}
if (-not (Test-Path (Join-Path $dest 'config.json'))) {
    Copy-Item (Join-Path $here 'config.json') $dest
}

if ($Register) {
    Invoke-Helper register
}
elseif ((Test-Path "$HOME\.claude\settings.json") -and (Select-String -Path "$HOME\.claude\settings.json" -Pattern 'wtdeck\.exe' -Quiet)) {
    Write-Host 'Hooks already registered in ~/.claude/settings.json'
}
else {
    Write-Host 'Next: run this script again with -Register (or merge termdeck\settings-hooks.json into the "hooks" of ~/.claude/settings.json yourself).'
}
