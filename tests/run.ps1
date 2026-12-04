$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$output = Join-Path ([IO.Path]::GetTempPath()) ("TinctureTests-{0}.exe" -f [guid]::NewGuid())

Push-Location -LiteralPath $root
try {
    & $compiler /nologo /main:ProjectTests "/out:$output" /reference:Microsoft.VisualBasic.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /resource:tests\fixtures\belt-test.png,belt.png /resource:tests\fixtures\items-test.png,items.png Tincture.cs DetectorHud.cs BeltLog.cs tests\ProjectTests.cs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $output
    exit $LASTEXITCODE
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
