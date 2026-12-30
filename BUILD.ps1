# Run from a clean copy of the source. This script never writes to the game.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Game,
    [string]$Core,
    [string]$Bep5,
    [string]$Bep6,
    [string]$FrameworkReferences,
    [switch]$PluginOnly,
    [switch]$RunTests
)
$ErrorActionPreference = 'Stop'
$gamePath = (Resolve-Path -LiteralPath $Game).ProviderPath.TrimEnd('\')
$managed = Join-Path $gamePath 'Citizen Sleeper 2_Data\Managed'
$build = Join-Path $PSScriptRoot 'build'
if (($PSScriptRoot + '\').StartsWith($gamePath + '\',[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Extract the source outside the game folder.'
}
if (Test-Path -LiteralPath $build) { throw 'Move the previous build folder aside before rebuilding.' }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw '.NET Framework 4.x x64 compiler missing.' }
if ($RunTests -and ($PluginOnly -or !$Bep5 -or !$Bep6)) { throw 'Tests require a full build and both official archives.' }
if (!$PluginOnly -and !$Bep6) { throw 'Full installer requires -Bep6 path-to-official.zip' }
function Test-PackageHash([string]$file,[string]$hash) {
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $hash) { throw "SHA256 mismatch: $file" }
}
function Invoke-LocalCompile([string[]]$options) {
    & $csc /nologo /noconfig /langversion:5 /optimize+ /codepage:65001 @options
    if ($LASTEXITCODE -ne 0) { throw 'Compiler failed.' }
}
if ($Bep5) {
    $Bep5 = (Resolve-Path -LiteralPath $Bep5).ProviderPath
    Test-PackageHash $Bep5 '82f9878551030f54657792c0740d9d51a09500eeae1fba21106b0c441e6732c4'
}
if ($Bep6) {
    $Bep6 = (Resolve-Path -LiteralPath $Bep6).ProviderPath
    Test-PackageHash $Bep6 '6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755'
}
$dest = Join-Path $build 'CS2Ukrainian'
$null = New-Item -ItemType Directory -Path (Join-Path $dest 'translations')
$codeLicense = Join-Path $build 'LICENSE.md'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE.md') -Destination $codeLicense
if ($Bep5 -or (!$Core -and $Bep6)) {
    $refs = Join-Path $build 'local-references'
    $archive = if ($Bep5) { $Bep5 } else { $Bep6 }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($archive,$refs)
    $Core = Join-Path $refs 'BepInEx\core'
} elseif (!$Core) {
    $Core = Join-Path $gamePath 'BepInEx\core'
}
$Core = (Resolve-Path -LiteralPath $Core).ProviderPath
$plugin = Join-Path $dest 'CS2Ukrainian.dll'
$libs = @('mscorlib','System','System.Core','System.Runtime','System.Runtime.Serialization','System.Numerics','System.Xml','netstandard',
    'UnityEngine','UnityEngine.CoreModule','UnityEngine.UIModule','UnityEngine.UI','Unity.TextMeshPro',
    'UnityEngine.TextRenderingModule','UnityEngine.TextCoreTextEngineModule','UnityEngine.TextCoreFontEngineModule',
    'Newtonsoft.Json','Assembly-CSharp','Assembly-CSharp-firstpass','Ink-Libraries')
$flags = @('/target:library','/nostdlib+',"/out:$plugin","/r:$Core\BepInEx.dll","/r:$Core\0Harmony.dll")
foreach ($lib in $libs) { $flags += "/r:$managed\$lib.dll" }
$flags += @("$PSScriptRoot\Plugin\CS2Ukrainian.cs","$PSScriptRoot\Plugin\TranslationData.cs")
Invoke-LocalCompile $flags
foreach ($file in @('story.uk.json','ui.uk.json')) {
    Copy-Item -LiteralPath "$PSScriptRoot\translations\$file" -Destination "$dest\translations"
}
Write-Host "Plugin: $dest"
if ($PluginOnly) { return }
Test-PackageHash "$dest\translations\story.uk.json" 'b414c507734b39eaea05b9d8cf093f4262062ef3af75e0c9c5e3de11c9342b54'
Test-PackageHash "$dest\translations\ui.uk.json" 'd492b02a72a2eae646db4d65a76372b2e505fc01fe8e8a7319746b1afb8715b9'
Test-PackageHash "$PSScriptRoot\Dependencies\UnityDoorstop-4.6.0-source.zip" '95a3d62f5cb2fc792f1dfc61e6b09f78e685e0966401e6f9e6fa58540249e0ea'
$sha = (Get-FileHash -LiteralPath $plugin -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$build\plugin.sha",$sha,[Text.Encoding]::ASCII)
# Use explicit paths so another runtime cannot provide newer overloads.
$framework = if ($FrameworkReferences) { (Resolve-Path -LiteralPath $FrameworkReferences).ProviderPath } else { Split-Path -Parent $csc }
$flags = @('/platform:x64','/nostdlib+',
    "/r:$framework\mscorlib.dll","/r:$framework\System.dll","/r:$framework\System.Core.dll",
    "/r:$framework\System.Drawing.dll","/r:$framework\System.Windows.Forms.dll","/r:$framework\System.IO.Compression.dll",
    "/res:$build\plugin.sha,PluginSHA","/res:$plugin,Plugin","/res:$Bep6,Loader",
    "/res:$dest\translations\story.uk.json,Story","/res:$dest\translations\ui.uk.json,UI",
    "/res:$PSScriptRoot\Dependencies\UnityDoorstop-4.6.0-source.zip,DoorstopSource",
    "/res:$PSScriptRoot\Licenses\THIRD-PARTY.txt,Licenses")
foreach ($unit in @('Editions','Legacy','Package','Paths','Plan','Transaction','Window')) { $flags += "$PSScriptRoot\Installer\$unit.cs" }
$setup = Join-Path $build 'CS2-UA-Setup-0.60.0-beta.7-x64.exe'
Invoke-LocalCompile ($flags + @('/target:winexe',"/win32manifest:$PSScriptRoot\Installer\app.manifest","/out:$setup"))
Get-FileHash -LiteralPath $setup -Algorithm SHA256
if ($RunTests) {
    $checker = Join-Path $build 'FrameworkCheck.exe'
    Copy-Item -LiteralPath "$Core\Mono.Cecil.dll" -Destination $build
    Invoke-LocalCompile @('/target:exe','/r:System.dll,System.Core.dll',"/r:$build\Mono.Cecil.dll","/out:$checker","$PSScriptRoot\Tests\FrameworkCheck.cs")
    & $checker $framework $setup $plugin
    if ($LASTEXITCODE -ne 0) { throw 'Missing .NET Framework references in the release binaries.' }
    $test = Join-Path $build 'Test.exe'
    Invoke-LocalCompile ($flags + @('/target:exe','/main:InstallerTests',"/out:$test","$PSScriptRoot\Tests\InstallerTests.cs"))
    & $test $managed "$gamePath\Citizen Sleeper 2_Data\sharedassets0.assets" $Bep5 $Bep6
    if ($LASTEXITCODE -ne 0) { throw 'Installer tests failed.' }
}
$pack = Join-Path $build 'PackFull.exe'
$full = Join-Path $build 'CS2-UA-Full-0.60.0-beta.7-x64.zip'
Invoke-LocalCompile ($flags + @('/target:exe','/main:PackFull',"/out:$pack","$PSScriptRoot\Tools\PackFull.cs"))
& $pack "$PSScriptRoot\README-Full-UA.txt" $full $codeLicense
if ($LASTEXITCODE -ne 0) { throw 'Failed to prepare full ZIP.' }
Get-FileHash -LiteralPath $full -Algorithm SHA256
