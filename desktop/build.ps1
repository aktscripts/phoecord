$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Path bin -Force | Out-Null
Add-Type -AssemblyName System.Drawing
$bitmap=[Drawing.Bitmap]::new(64,64)
$canvas=[Drawing.Graphics]::FromImage($bitmap)
$canvas.SmoothingMode='AntiAlias'
function Paint-Wing($color,$vertices) {
    $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($color))
    $points=for($i=0;$i -lt $vertices.Count;$i+=2) { [Drawing.Point]::new($vertices[$i],$vertices[$i+1]) }
    $canvas.FillPolygon($brush,[Drawing.Point[]]$points)
    $brush.Dispose()
}
Paint-Wing '#28214F' @(12,1,52,1,63,12,63,52,52,63,12,63,1,52,1,12)
Paint-Wing '#AFA4FF' @(8,11,34,24,39,34,27,32,17,26)
Paint-Wing '#AFA4FF' @(13,29,33,38,27,46)
Paint-Wing '#71F5C3' @(20,55,40,19,48,15,58,22,48,23,39,42)
$png=[IO.MemoryStream]::new()
$bitmap.Save($png,[Drawing.Imaging.ImageFormat]::Png)
$writer=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\bin\bird.ico"))
$writer.Write([byte[]]@(0,0,1,0,1,0,64,64,0,0,1,0,32,0))
$writer.Write([int]$png.Length)
$writer.Write([int]22)
$writer.Write($png.ToArray())
$writer.Dispose()
$png.Dispose()
$canvas.Dispose()
$bitmap.Dispose()
$options=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/win32icon:bin\bird.ico','/resource:plugins.tsv,plugins.tsv','/reference:System.Web.Extensions.dll','/reference:Microsoft.CSharp.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','Model.cs','App.cs','Tests.cs')
& $compiler /target:exe /out:bin\Check.exe @options
if ($LASTEXITCODE) { throw 'Test build failed' }
& .\bin\Check.exe --test
if ($LASTEXITCODE) { throw 'Desktop tests failed' }
& $compiler /target:winexe /out:bin\PhoeCordLocal.exe @options
if ($LASTEXITCODE) { throw 'Build failed' }
Get-FileHash -LiteralPath .\bin\PhoeCordLocal.exe | Format-List
} finally { Pop-Location }
