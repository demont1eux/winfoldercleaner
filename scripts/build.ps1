# Compila o WinFolderCleaner (Windows, usa o csc.exe do .NET Framework que já vem no sistema).
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe não encontrado em $csc" }

New-Item -ItemType Directory -Force -Path bin | Out-Null
$raiz = (Get-Location).Path
$exe = Join-Path $raiz 'bin\WinFolderCleaner.exe'
$novo = Join-Path $raiz 'bin\WinFolderCleaner.novo.exe'

# 1) Programa aberto = .exe travado = erro CS0016 "O arquivo já está sendo usado por outro processo".
#    Por isso ele é fechado antes de compilar.
$abertos = @(Get-Process -Name 'WinFolderCleaner' -ErrorAction SilentlyContinue)
if ($abertos.Count -gt 0) {
    Write-Host "O WinFolderCleaner está aberto e trava o arquivo. Fechando..." -ForegroundColor Yellow
    foreach ($p in $abertos) { try { $p.Kill(); [void]$p.WaitForExit(8000) } catch { } }
    Start-Sleep -Milliseconds 500
}

# 2) Compila para um arquivo temporário: se algo falhar, o .exe antigo continua intacto.
if (Test-Path -LiteralPath $novo) { Remove-Item -LiteralPath $novo -Force }
& $csc /nologo /target:winexe /optimize+ /platform:x64 /utf8output `
  /win32icon:assets\icon.ico `
  /out:$novo `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Web.Extensions.dll `
  /recurse:src\*.cs

if ($LASTEXITCODE -ne 0) {
    if (Test-Path -LiteralPath $novo) { Remove-Item -LiteralPath $novo -Force -ErrorAction SilentlyContinue }
    throw "Falha na compilação. Leia os erros (error CS...) acima."
}

# 3) Troca o .exe. O antivírus às vezes segura o arquivo por 1 ou 2 segundos, então tenta algumas vezes.
$trocou = $false
for ($i = 1; $i -le 12 -and -not $trocou; $i++) {
    try { Move-Item -LiteralPath $novo -Destination $exe -Force -ErrorAction Stop; $trocou = $true }
    catch { Start-Sleep -Milliseconds 700 }
}
if (-not $trocou) {
    throw "Compilou, mas não consegui gravar $exe. Feche o que estiver usando esse arquivo (Explorer com a pasta aberta no painel de visualização, antivírus) e rode de novo. O novo programa ficou em: $novo"
}
Write-Host "OK: bin\WinFolderCleaner.exe" -ForegroundColor Green
