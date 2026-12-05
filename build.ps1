$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$testExecutable = Join-Path $env:TEMP ('QingJieTest_' + [Guid]::NewGuid().ToString('N') + '.exe')
$finalExecutable = Join-Path $projectRoot '轻截.exe'
$manifest = Join-Path $projectRoot 'app.manifest'
$iconSource = Join-Path $projectRoot 'icon.png'
$iconFile = Join-Path $projectRoot 'app.ico'
$iconBuilder = Join-Path $projectRoot 'tools\make-icon.ps1'

if (-not (Test-Path -LiteralPath $compiler)) {
    throw '找不到 Windows 自带的 C# 编译器。'
}

$sources = Get-ChildItem -LiteralPath $projectRoot -Filter '*.cs' | Select-Object -ExpandProperty FullName
$references = @(
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll'
)

& $iconBuilder -Source $iconSource -Output $iconFile
if (-not (Test-Path -LiteralPath $iconFile)) { throw '图标生成失败。' }

try {
    & $compiler /nologo /target:exe /platform:anycpu /win32manifest:$manifest /win32icon:$iconFile /out:$testExecutable $references $sources
    if ($LASTEXITCODE -ne 0) { throw '测试版编译失败。' }

    & $testExecutable --self-test
    if ($LASTEXITCODE -ne 0) { throw '自动检查未通过。' }

    & $compiler /nologo /target:winexe /optimize+ /platform:anycpu /win32manifest:$manifest /win32icon:$iconFile /out:$finalExecutable $references $sources
    if ($LASTEXITCODE -ne 0) { throw '正式版编译失败。' }

    $result = Get-Item -LiteralPath $finalExecutable
    Write-Host ('BUILD OK: ' + $result.FullName + ' (' + $result.Length + ' bytes)')
}
finally {
    if (Test-Path -LiteralPath $testExecutable) {
        Remove-Item -LiteralPath $testExecutable -Force
    }
}
