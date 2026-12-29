param([string]$OutputFileName = 'PDF Page Counter.exe')

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$metadata = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\App Certification Kit\winmds\windows81\Windows.winmd'
if (-not (Test-Path -LiteralPath $metadata)) { throw 'Install the Windows SDK with the Windows App Certification Kit to build the app.' }
$references = @(
    'System.Windows.Forms.dll'
    'System.Drawing.dll'
    'System.Net.Http.dll'
    'System.Runtime.Serialization.dll'
    (Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Runtime\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Runtime.dll')
    (Join-Path $framework 'System.Runtime.WindowsRuntime.dll')
    $metadata
)
$compilerArgs = $references | ForEach-Object { "/reference:$_" }
$icon = Join-Path $PSScriptRoot 'Res\pdf-cal.ico'
& (Join-Path $framework 'csc.exe') /nologo /target:winexe /optimize+ /codepage:65001 `
    "/out:$(Join-Path $PSScriptRoot $OutputFileName)" "/win32icon:$icon" "/resource:$icon,AppIcon.ico" `
    @compilerArgs "$PSScriptRoot\Program.cs" "$PSScriptRoot\AppAppearance.cs" "$PSScriptRoot\PrintQueueCleanup.cs" "$PSScriptRoot\ReleaseUpdates.cs" "$PSScriptRoot\FolderPicker.cs"
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
