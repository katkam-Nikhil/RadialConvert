$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$SrcDir = Join-Path $Root "src"
$DistDir = Join-Path $Root "dist"
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

$FxDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$Csc = Join-Path $FxDir "csc.exe"
$WpfDir = Join-Path $FxDir "WPF"

# Generate crisp multi-size app icon for the executable
$IcoPath = Join-Path $DistDir "RadialConvert.ico"
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 64, 64
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)
$bgBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(15, 23, 42))
$ringPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(56, 189, 248)), 4.0
$dotBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(14, 165, 233))
$g.FillEllipse($bgBrush, 4, 4, 56, 56)
$g.DrawEllipse($ringPen, 10, 10, 44, 44)
$g.FillEllipse($dotBrush, 24, 24, 16, 16)
$g.Dispose()
$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBytes = $ms.ToArray()
$ms.Dispose()
$bmp.Dispose()
$fs = [System.IO.File]::Create($IcoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]1)
$bw.Write([byte]64); $bw.Write([byte]64); $bw.Write([byte]0); $bw.Write([byte]0)
$bw.Write([uint16]1); $bw.Write([uint16]32)
$bw.Write([uint32]$pngBytes.Length); $bw.Write([uint32]22)
$bw.Write($pngBytes)
$bw.Close()
$fs.Close()

$OutExe = Join-Path $DistDir "RadialConvert.exe"

$SourceFiles = @(
    (Join-Path $SrcDir "Models.cs"),
    (Join-Path $SrcDir "PdfWriter.cs"),
    (Join-Path $SrcDir "PdfInputConverter.cs"),
    (Join-Path $SrcDir "MarkdownAndDataConverters.cs"),
    (Join-Path $SrcDir "ConversionEngine.cs"),
    (Join-Path $SrcDir "ExplorerHelper.cs"),
    (Join-Path $SrcDir "RadialOverlayWindow.cs"),
    (Join-Path $SrcDir "DropZoneWindow.cs"),
    (Join-Path $SrcDir "Program.cs")
)

$References = @(
    "System.dll",
    "System.Core.dll",
    "System.Drawing.dll",
    "System.Windows.Forms.dll",
    "System.Xaml.dll",
    "System.Xml.dll",
    "System.Xml.Linq.dll",
    "System.Web.Extensions.dll",
    "Microsoft.CSharp.dll",
    (Join-Path $FxDir "System.IO.Compression.dll"),
    (Join-Path $FxDir "System.IO.Compression.FileSystem.dll"),
    (Join-Path $FxDir "System.Runtime.dll"),
    (Join-Path $FxDir "System.Threading.Tasks.dll"),
    "C:\Windows\System32\WinMetadata\Windows.Data.winmd",
    "C:\Windows\System32\WinMetadata\Windows.Storage.winmd",
    "C:\Windows\System32\WinMetadata\Windows.Foundation.winmd",
    (Join-Path $WpfDir "WindowsBase.dll"),
    (Join-Path $WpfDir "PresentationCore.dll"),
    (Join-Path $WpfDir "PresentationFramework.dll"),
    (Join-Path $WpfDir "UIAutomationClient.dll"),
    (Join-Path $WpfDir "UIAutomationTypes.dll")
)

$ArgsList = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:x64",
    "/win32icon:$IcoPath",
    "/out:$OutExe"
)
foreach ($r in $References) { $ArgsList += "/r:$r" }
foreach ($s in $SourceFiles) { $ArgsList += $s }

& $Csc @ArgsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Built successfully: $OutExe"
