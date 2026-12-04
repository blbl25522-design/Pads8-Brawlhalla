# Builds Pads8.exe with the C# compiler included in Windows, then runs the mapping tests.
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location -LiteralPath $PSScriptRoot
try {
    $refs = '/r:System.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll'
    & $csc /nologo /utf8output /codepage:65001 /platform:x64 /optimize+ /warn:4 /target:winexe /win32icon:Pads8.ico /main:Pads8.Program /out:Pads8.exe $refs Pads8.cs
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    $testExe = Join-Path ([IO.Path]::GetTempPath()) 'Pads8.Tests.exe'
    & $csc /nologo /utf8output /codepage:65001 /platform:x64 /target:exe /main:Pads8.Tests "/out:$testExe" $refs Pads8.cs Pads8.Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
    & $testExe
    $code = $LASTEXITCODE
    Remove-Item -LiteralPath $testExe
    if ($code -ne 0) { throw 'Tests failed' }
} finally { Pop-Location }
