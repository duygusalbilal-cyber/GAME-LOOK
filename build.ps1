# KeyLoop Stüdyo — Windows'ta derleme (Visual Studio 2019/2022 veya Build Tools gerekir)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = $null
if (Test-Path $vswhere) {
  $vs = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -property installationPath
  if ($vs) { $csc = Join-Path $vs "MSBuild\Current\Bin\Roslyn\csc.exe" }
}
if (-not $csc -or -not (Test-Path $csc)) { throw "Roslyn csc.exe bulunamadı. Visual Studio Build Tools kurun." }
New-Item -ItemType Directory -Force build | Out-Null
$src = @("src\Program.cs") + (Get-ChildItem src\Core\*.cs).FullName + (Get-ChildItem src\UI\*.cs).FullName
& $csc /nologo /target:winexe /optimize+ /langversion:6 /codepage:65001 /nowarn:414,169,649,219 /out:build\KeyLoopStudio.exe `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $src
if ($LASTEXITCODE -ne 0) { throw "Derleme başarısız" }
& $csc /nologo /optimize+ /codepage:65001 /nowarn:414,169,649,219 /out:build\CoreTests.exe /r:System.Windows.Forms.dll (Get-ChildItem src\Core\*.cs).FullName tests\CoreTests.cs
Write-Host "Derlendi: build\KeyLoopStudio.exe"
