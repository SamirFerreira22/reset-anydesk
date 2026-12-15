[CmdletBinding()]
param([switch]$Preview)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Compilador .NET Framework nao encontrado.' }
$icon = Join-Path $PSScriptRoot 'assets\anydesk.ico'
if (-not (Test-Path -LiteralPath $icon -PathType Leaf)) {
    throw 'Icone assets\anydesk.ico nao encontrado.'
}
$animation = Join-Path $PSScriptRoot 'assets\Success.frames.gz'
if (-not (Test-Path -LiteralPath $animation -PathType Leaf)) {
    throw 'Animacao assets\Success.frames.gz nao encontrada.'
}
$dist = Join-Path $PSScriptRoot 'dist'
$sourceFiles = @('src\I18n.cs', 'src\ResetForm.cs', 'src\ResetTheme.cs', 'src\ResetResult.cs', 'src\SuccessAnimation.cs')
$options = @()
if ($Preview) {
    $dist = Join-Path $dist 'preview'
    $exeName = 'PreviewResetAnyDesk.exe'
    $sourceFiles += 'tools\FrontendPreview.cs'
} else {
    $exeName = 'ResetAnyDesk.exe'
    $sourceFiles += 'src\Program.cs', 'src\ElevationChannel.cs', 'src\ResetCleaner.cs'
    $options += '/reference:System.ServiceProcess.dll'
}
$sources = $sourceFiles | ForEach-Object { Join-Path $PSScriptRoot $_ }
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$exe = Join-Path $dist $exeName
& $compiler /nologo /codepage:65001 /warnaserror+ /optimize+ /target:winexe /platform:anycpu `
    "/resource:$PSScriptRoot\src\Strings.pt-BR.resx,Strings.pt-BR.resx" "/resource:$PSScriptRoot\src\Strings.en-GB.resx,Strings.en-GB.resx" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
    "/win32icon:$icon" "/win32manifest:$PSScriptRoot\app.manifest" "/resource:$animation,Success.frames.gz" "/out:$exe" `
    @options @sources
if ($LASTEXITCODE -ne 0) { throw 'Falha na compilacao.' }
Write-Output "Executavel gerado: $exe"
if ($Preview) { return }
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
[IO.File]::WriteAllText((Join-Path $dist 'SHA256.txt'), "$hash  ResetAnyDesk.exe`r`n", [Text.Encoding]::ASCII)
Write-Output "SHA256: $hash"
