# Builds the Marketplace package dist\WinTerm_<version>.lplug4: a Release build into a temporary folder
# (so a plugin you run from this checkout keeps pointing at the Debug build), then logiplugintool pack
# and verify. Needs the .NET 10 SDK and LogiPluginTool (dotnet tool install -g LogiPluginTool).
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (Test-Path "$HOME\.dotnet\dotnet.exe") {
    $env:PATH = "$HOME\.dotnet;$HOME\.dotnet\tools;$env:PATH"
}
$version = ((Select-String -Path "$repo\src\package\metadata\LoupedeckPackage.yaml" -Pattern '^version:\s*(\S+)').Matches[0].Groups[1].Value) -replace '\.', '_'
$work = Join-Path ([IO.Path]::GetTempPath()) ("winterm-package-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force "$work\out", "$repo\dist" | Out-Null
try {
    $out = ($work -replace '\\', '/') + '/out/'
    dotnet build "$repo\src\WinTermPlugin.csproj" -c Release "-p:BaseOutputPath=$out" -p:LinkPlugin=false -nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'build failed' }
    $package = "$repo\dist\WinTerm_$version.lplug4"
    Remove-Item $package -ErrorAction SilentlyContinue
    logiplugintool pack "$work\out\Release" $package
    if ($LASTEXITCODE -ne 0) { throw 'pack failed' }
    logiplugintool verify $package
    if ($LASTEXITCODE -ne 0) { throw 'verify failed' }
    Write-Host "Package: $package"
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
