$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$ExePath = Join-Path $Root "dist\RadialConvert.exe"
[System.Reflection.Assembly]::LoadFrom($ExePath) | Out-Null
Add-Type -AssemblyName System.Drawing

$TestDir = Join-Path $Root "scratch_test_run"
if (Test-Path $TestDir) { Remove-Item -Recurse -Force $TestDir }
New-Item -ItemType Directory -Force -Path $TestDir | Out-Null

function Assert-True($cond, $msg) {
    if (-not $cond) { throw "ASSERTION FAILED: $msg" }
}

# 1. Test Markdown -> HTML, TXT, PDF, ZIP, TAR.ZST (matching screenshot!)
$mdPath = Join-Path $TestDir "ML to Agents Layer-by-Layer.md"
@"
# ML to Agents Layer-by-Layer

A concise **learning** guide with `code` and tables.

| Layer | Purpose |
| --- | --- |
| Tokenization | Split text |
| Attention | Mix context |

- Fast preset
- Bal preset
- HQ preset
"@ | Set-Content -Path $mdPath -Encoding UTF8

$mdInfo = [RadialConvert.ConversionEngine]::InspectSelection([string[]]@($mdPath))
Assert-True ($mdInfo.TypeAndCategory -eq "MD · Document") "Expected 'MD · Document', got '$($mdInfo.TypeAndCategory)'"
$mdTargets = [RadialConvert.ConversionEngine]::GetTargetFormats($mdInfo)
$labels = @($mdTargets | ForEach-Object { $_.Label }) -join ","
Assert-True ($labels -eq "HTML,TXT,PDF,ZIP,TAR.ZST") "Expected 'HTML,TXT,PDF,ZIP,TAR.ZST', got '$labels'"

foreach ($fmt in $mdTargets) {
    $res = [RadialConvert.ConversionEngine]::ConvertAsync($mdInfo, $fmt, [RadialConvert.QualityPreset]::HQ).GetAwaiter().GetResult()
    Assert-True $res.Success "MD -> $($fmt.Label) failed: $($res.Message)"
    Assert-True (Test-Path $res.OutputPath) "Missing output: $($res.OutputPath)"
    Assert-True ((Get-Item $res.OutputPath).Length -gt 0) "Empty output: $($res.OutputPath)"
    if ($fmt.Id -eq "pdf") {
        $bytes = [System.IO.File]::ReadAllBytes($res.OutputPath)
        $sig = [System.Text.Encoding]::ASCII.GetString($bytes, 0, 5)
        Assert-True ($sig -eq "%PDF-") "Invalid PDF header: $sig"
    }
    Write-Host "PASS: MD -> $($fmt.Label) ($((Get-Item $res.OutputPath).Length) bytes)"
}

# Verify collision-safe naming on second HTML conversion
$htmlFmt = $mdTargets | Where-Object { $_.Id -eq "html" } | Select-Object -First 1
$res2 = [RadialConvert.ConversionEngine]::ConvertAsync($mdInfo, $htmlFmt, [RadialConvert.QualityPreset]::Fast).GetAwaiter().GetResult()
Assert-True ($res2.OutputPath -like "* (1).html") "Expected collision-safe ' (1).html', got $($res2.OutputPath)"
Write-Host "PASS: Collision-safe naming ($($res2.OutputPath | Split-Path -Leaf))"

# 2. Test JSON -> YAML, CSV, XML, HTML
$jsonPath = Join-Path $TestDir "users.json"
'[{"name":"Alice","role":"Admin","score":98},{"name":"Bob","role":"User","score":85}]' | Set-Content -Path $jsonPath -Encoding UTF8
$jsonInfo = [RadialConvert.ConversionEngine]::InspectSelection([string[]]@($jsonPath))
$jsonTargets = [RadialConvert.ConversionEngine]::GetTargetFormats($jsonInfo)
foreach ($fmt in $jsonTargets) {
    $res = [RadialConvert.ConversionEngine]::ConvertAsync($jsonInfo, $fmt, [RadialConvert.QualityPreset]::Bal).GetAwaiter().GetResult()
    Assert-True $res.Success "JSON -> $($fmt.Label) failed: $($res.Message)"
    Assert-True ((Get-Item $res.OutputPath).Length -gt 0) "Empty output: $($res.OutputPath)"
    Write-Host "PASS: JSON -> $($fmt.Label)"
}

# 3. Test PNG -> JPG, BMP, ICO, PDF
$pngPath = Join-Path $TestDir "sample.png"
$bmp = New-Object System.Drawing.Bitmap 128, 128
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.Clear([System.Drawing.Color]::CornflowerBlue)
$g.FillEllipse([System.Drawing.Brushes]::White, 20, 20, 88, 88)
$g.Dispose()
$bmp.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()

$pngInfo = [RadialConvert.ConversionEngine]::InspectSelection([string[]]@($pngPath))
$pngTargets = [RadialConvert.ConversionEngine]::GetTargetFormats($pngInfo)
foreach ($fmt in $pngTargets) {
    $res = [RadialConvert.ConversionEngine]::ConvertAsync($pngInfo, $fmt, [RadialConvert.QualityPreset]::HQ).GetAwaiter().GetResult()
    Assert-True $res.Success "PNG -> $($fmt.Label) failed: $($res.Message)"
    Assert-True ((Get-Item $res.OutputPath).Length -gt 0) "Empty output: $($res.OutputPath)"
    Write-Host "PASS: PNG -> $($fmt.Label) ($((Get-Item $res.OutputPath).Length) bytes)"
}

# 4. Test ZIP -> EXTRACT
$zipFile = Join-Path $TestDir "ML to Agents Layer-by-Layer.zip"
$zipInfo = [RadialConvert.ConversionEngine]::InspectSelection([string[]]@($zipFile))
$zipTargets = [RadialConvert.ConversionEngine]::GetTargetFormats($zipInfo)
$extractFmt = $zipTargets | Where-Object { $_.Id -eq "extract" } | Select-Object -First 1
$extRes = [RadialConvert.ConversionEngine]::ConvertAsync($zipInfo, $extractFmt, [RadialConvert.QualityPreset]::HQ).GetAwaiter().GetResult()
Assert-True $extRes.Success "ZIP -> EXTRACT failed: $($extRes.Message)"
Assert-True (Test-Path (Join-Path $extRes.OutputPath "ML to Agents Layer-by-Layer.md")) "Extracted file missing!"
Write-Host "PASS: ZIP -> EXTRACT"

# 4b. Test PDF -> PNG & TXT
$pdfFile = Join-Path $TestDir "ML to Agents Layer-by-Layer.pdf"
$pdfInfo = [RadialConvert.ConversionEngine]::InspectSelection([string[]]@($pdfFile))
$pdfTargets = [RadialConvert.ConversionEngine]::GetTargetFormats($pdfInfo)
foreach ($fmt in @($pdfTargets | Where-Object { $_.Id -in @("png", "txt") })) {
    $res = [RadialConvert.ConversionEngine]::ConvertAsync($pdfInfo, $fmt, [RadialConvert.QualityPreset]::Bal).GetAwaiter().GetResult()
    Assert-True $res.Success "PDF -> $($fmt.Label) failed: $($res.Message)"
    Assert-True ((Get-Item $res.OutputPath).Length -gt 0) "Empty output: $($res.OutputPath)"
    Write-Host "PASS: PDF -> $($fmt.Label) ($((Get-Item $res.OutputPath).Length) bytes)"
}

# 5. UI Smoke Test: instantiate RadialOverlayWindow in STA PowerShell
if ([System.Threading.Thread]::CurrentThread.GetApartmentState() -eq [System.Threading.ApartmentState]::STA) {
    $settings = New-Object RadialConvert.AppSettings
    $win = New-Object RadialConvert.RadialOverlayWindow($mdInfo, $settings, $null)
    Assert-True ($win.Width -eq 460 -and $win.Height -eq 460) "Unexpected radial window size"
    $win.Close()
    Write-Host "PASS: RadialOverlayWindow UI instantiation"
} else {
    Write-Host "SKIP: STA UI smoke test (run powershell -STA to enable)"
}

Remove-Item -Recurse -Force $TestDir
Write-Host "`nALL CONVERSION TESTS PASSED!"
