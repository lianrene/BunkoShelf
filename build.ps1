$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root 'src'
$distDir = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'
$wm = 'C:\Windows\System32\WinMetadata'

$outExe = Join-Path $distDir 'BunkoShelf.exe'
$manifest = Join-Path $srcDir 'app.manifest'

$sources = Get-ChildItem -Path $srcDir -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName }

$argsList = @(
    '/nologo',
    '/utf8output',
    '/codepage:65001',
    '/target:winexe',
    '/optimize+',
    '/platform:anycpu',
    "/out:$outExe",
    "/win32manifest:$manifest",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\PresentationFramework.dll",
    "/r:$wpf\WindowsBase.dll",
    "/r:$fw\System.Xaml.dll",
    "/r:$fw\System.Drawing.dll",
    "/r:$fw\System.Xml.dll",
    "/r:$fw\System.Xml.Linq.dll",
    "/r:$fw\System.IO.Compression.dll",
    "/r:$fw\System.IO.Compression.FileSystem.dll",
    "/r:$fw\System.Web.Extensions.dll",
    "/r:$fw\System.Runtime.dll",
    "/r:$wm\Windows.Foundation.winmd",
    "/r:$wm\Windows.Storage.winmd",
    "/r:$wm\Windows.Data.winmd"
) + $sources

Write-Host "Compiling BunkoShelf native Windows WPF executable..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$fi = Get-Item $outExe
Write-Host ("Built successfully: {0} ({1:N0} bytes)" -f $fi.FullName, $fi.Length)
