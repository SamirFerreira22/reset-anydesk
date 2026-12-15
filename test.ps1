$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$output = Join-Path $PSScriptRoot '.test-output'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$engine = Join-Path $PSScriptRoot 'src\ResetCleaner.cs'
if (-not (Test-Path -LiteralPath $engine)) {
    throw 'FAIL: o motor ResetCleaner ainda não existe.'
}
$result = Join-Path $PSScriptRoot 'src\ResetResult.cs'
$i18n = @('/codepage:65001', '/reference:System.Windows.Forms.dll',
    "/resource:$PSScriptRoot\src\Strings.pt-BR.resx,Strings.pt-BR.resx", "/resource:$PSScriptRoot\src\Strings.en-GB.resx,Strings.en-GB.resx")
$translations = Join-Path $PSScriptRoot 'src\I18n.cs'
& $compiler /nologo /warnaserror+ /target:exe @i18n "/out:$output\ResetCleanerTests.exe" $translations $engine $result (Join-Path $PSScriptRoot 'tests\ResetCleanerTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Falha compilando testes.' }
$fixture = Join-Path $output ([Guid]::NewGuid().ToString('N'))
$outside = Join-Path $fixture 'outside'
New-Item -ItemType Directory -Path $outside -Force | Out-Null
Set-Content -LiteralPath (Join-Path $outside 'keep.txt') -Value 'preservar' -NoNewline
New-Item -ItemType Directory -Path (Join-Path $outside 'AnyDesk') -Force | Out-Null
Set-Content -LiteralPath (Join-Path $outside 'AnyDesk\keep.txt') -Value 'preservar' -NoNewline
$nested = Join-Path $fixture 'nested-link\AnyDesk'
New-Item -ItemType Directory -Path $nested -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $fixture 'root-link') -Force | Out-Null
New-Item -ItemType Junction -Path (Join-Path $nested 'link') -Target $outside | Out-Null
New-Item -ItemType Junction -Path (Join-Path $fixture 'root-link\AnyDesk') -Target $outside | Out-Null
New-Item -ItemType Junction -Path (Join-Path $fixture 'ancestor-link') -Target $outside | Out-Null
& (Join-Path $output 'ResetCleanerTests.exe') $fixture
if ($LASTEXITCODE -ne 0) { throw 'Falha nos testes.' }
$ui = Join-Path $output 'UiSmokeTests.exe'
& $compiler /nologo /warnaserror+ /target:exe /main:UiSmokeTests `
    @i18n /reference:System.Drawing.dll `
    "/win32icon:$PSScriptRoot\assets\anydesk.ico" "/win32manifest:$PSScriptRoot\app.manifest" "/resource:$PSScriptRoot\assets\Success.frames.gz,Success.frames.gz" "/out:$ui" `
    $translations $result (Join-Path $PSScriptRoot 'src\ResetForm.cs') (Join-Path $PSScriptRoot 'src\ResetTheme.cs') (Join-Path $PSScriptRoot 'src\ElevationChannel.cs') (Join-Path $PSScriptRoot 'src\SuccessAnimation.cs') `
    (Join-Path $PSScriptRoot 'tools\FrontendPreview.cs') (Join-Path $PSScriptRoot 'tests\UiSmokeTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Falha compilando teste de interface.' }
$startupLanguages = [ordered]@{ 'pt-BR' = 'BR'; 'pt-PT' = 'BR'; 'en-GB' = 'UK'; 'en-US' = 'UK'; 'es-ES' = 'UK'; 'ja-JP' = 'UK' }
foreach ($scenario in $startupLanguages.GetEnumerator()) {
    & $ui --startup-language $scenario.Key $scenario.Value
    if ($LASTEXITCODE -ne 0) { throw "Falha no idioma inicial para $($scenario.Key)." }
}
& $ui $fixture
if ($LASTEXITCODE -ne 0) { throw 'Falha no teste de interface.' }
Write-Output "Evidências preservadas em: $fixture"
