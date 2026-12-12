# Compila o WinFolderCleaner (Windows, usa o csc.exe do .NET Framework que já vem no sistema).
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe não encontrado em $csc" }

New-Item -ItemType Directory -Force -Path bin | Out-Null

& $csc /nologo /target:winexe /optimize+ /platform:x64 /utf8output `
  /win32icon:assets\icon.ico `
  /out:bin\WinFolderCleaner.exe `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll `
  /recurse:src\*.cs

if ($LASTEXITCODE -ne 0) { throw "Falha na compilação." }
Write-Host "OK: bin\WinFolderCleaner.exe" -ForegroundColor Green
