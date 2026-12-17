# Compila src\** + tests\** com o csc do .NET Framework e roda os testes automatizados (Windows).
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$out = Join-Path $env:TEMP 'wfc-tests.exe'
& $csc /nologo /target:exe /platform:x64 /utf8output /main:WinFolderCleanerApp.Tests.Runner /out:$out `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Web.Extensions.dll `
  /recurse:"$raiz\src\*.cs" "$raiz\tests\Tests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar os testes.' }
& $out $raiz
exit $LASTEXITCODE
