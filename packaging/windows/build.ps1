<#
.SYNOPSIS
Makes the Windows packages: an installer and a .zip. Needs the .NET SDK and Inno Setup 6.3 or later.
.EXAMPLE
packaging/windows/build.ps1 -Version 1.0.0
#>
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $Output = 'artifacts'
)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../..')

$name = "OpenSSC-$Version-windows-x64"
$appDir = [IO.Path]::GetFullPath((Join-Path (Get-Location) "artifacts/stage/$name"))
if (Test-Path $appDir) { Remove-Item $appDir -Recurse -Force }
$outDir = (New-Item $Output -ItemType Directory -Force).FullName

dotnet publish src/OpenSSC -c Release -r win-x64 --self-contained -warnaserror "-p:Version=$Version" -p:DebugType=embedded -o $appDir
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
Copy-Item LICENSE (Join-Path $appDir 'LICENSE.txt')

$zip = Join-Path $outDir "$name.zip"
Compress-Archive $appDir $zip -Force

$iscc = (Get-Command iscc -ErrorAction SilentlyContinue).Source
if (-not $iscc) { $iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe' }
if (-not (Test-Path $iscc)) { throw 'Inno Setup is not installed: https://jrsoftware.org/isinfo.php' }
& $iscc /Qp "/DVersion=$Version" "/DNumericVersion=$($Version.Split('-')[0])" "/DAppDir=$appDir" "/DOutDir=$outDir" packaging/windows/openssc.iss
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed' }
