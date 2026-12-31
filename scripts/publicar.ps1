# Compila no seu PC e publica em demont1eux/winfoldercleaner (sem --force: o histórico é mantido).
# Requer git e GitHub CLI logado (gh auth login). A versão vem de src\App\AssemblyInfo.cs.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $raiz
$repo = 'demont1eux/winfoldercleaner'
$exe = Join-Path $raiz 'bin\WinFolderCleaner.exe'

# versão e tag saem do próprio código, para não esquecer de atualizar aqui
$m = Select-String -Path (Join-Path $raiz 'src\App\AssemblyInfo.cs') -Pattern 'AssemblyVersion\("(\d+\.\d+\.\d+)'
if (-not $m) { throw 'Não achei a versão em src\App\AssemblyInfo.cs' }
$ver = $m.Matches[0].Groups[1].Value; $tag = "v$ver"

function Checar($o) { if ($LASTEXITCODE -ne 0) { throw "Falhou: $o" } }

foreach ($c in 'git', 'gh') { if (-not (Get-Command $c -ErrorAction SilentlyContinue)) { throw "$c não encontrado. Instale e tente de novo." } }
# os programas de linha de comando escrevem avisos no canal de erro; isso não pode abortar o script
$ErrorActionPreference = 'Continue'
gh auth status 2>&1 | Out-Host; Checar 'gh auth status (rode: gh auth login)'
$ErrorActionPreference = 'Stop'

# o build fecha o WinFolderCleaner se estiver aberto (era isso que travava o .exe)
& (Join-Path $PSScriptRoot 'build.ps1')
Set-Location -LiteralPath $raiz
if (-not (Test-Path -LiteralPath $exe)) { throw 'O build não gerou bin\WinFolderCleaner.exe' }

Write-Host "`nO programa vai abrir. Teste as abas (Limpeza, Otimização, Meu PC) e depois feche a janela." -ForegroundColor Cyan
Start-Process $exe -Wait
if ((Read-Host "Abriu sem erro? Publicar a versão $tag agora? (s/n)") -ne 's') { Write-Host 'Cancelado. Nada foi publicado.'; return }

# notas da versão = a seção desta versão no CHANGELOG.md
$notas = Join-Path $env:TEMP ("wfc-notas-" + [guid]::NewGuid().ToString('N') + '.md')
$txt = Get-Content -LiteralPath (Join-Path $raiz 'CHANGELOG.md') -Raw -Encoding UTF8
$mm = [regex]::Match($txt, "(?ms)^##\s+v?$([regex]::Escape($ver))\b.*?\r?\n(.*?)(?=^##\s|\z)")
$corpo = if ($mm.Success -and $mm.Groups[1].Value.Trim() -ne '') { $mm.Groups[1].Value.Trim() } else { "WinFolderCleaner $ver" }
[IO.File]::WriteAllText($notas, $corpo, (New-Object Text.UTF8Encoding($false)))

$tmp = Join-Path $env:TEMP ("wfc-publicar-" + [guid]::NewGuid().ToString('N'))
$ErrorActionPreference = 'Continue'
gh repo clone $repo $tmp 2>&1 | Out-Host; Checar 'clonar o repositório'
$ErrorActionPreference = 'Stop'
foreach ($d in 'src', 'scripts') { $p = Join-Path $tmp $d; if (Test-Path $p) { Remove-Item -Recurse -Force $p } }
foreach ($i in 'src', 'scripts', 'assets', 'bin', 'docs', 'tests', 'README.md', 'CHANGELOG.md', 'NOTICE.md', 'LICENSE', '.gitignore', '.gitattributes', '.editorconfig', 'Compilar.bat', 'Publicar.bat') {
    if (Test-Path $i) { Copy-Item -Path $i -Destination $tmp -Recurse -Force }
}

Set-Location -LiteralPath $tmp
$ErrorActionPreference = 'Continue'
git config user.name 'Demont1eux'
git config user.email 'demont1eux@users.noreply.github.com'
git add -A 2>&1 | Out-Null; Checar 'git add'
if (git status --porcelain) { git commit -q -m "WinFolderCleaner $tag"; Checar 'git commit' }
git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push origin HEAD 2>&1 | Out-Host; Checar 'git push'
# a tag precisa apontar para este commit; sem isso, republicar a mesma versão deixava o "Source code" da release no código antigo
git tag -f $tag 2>&1 | Out-Null
git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push -f origin $tag 2>&1 | Out-Host; Checar 'mover a tag da versão'

gh release view $tag --repo $repo 2>&1 | Out-Null
if ($LASTEXITCODE -eq 0) {
    gh release upload $tag $exe --repo $repo --clobber 2>&1 | Out-Host; Checar 'enviar o exe'
    gh release edit $tag --repo $repo --title "WinFolderCleaner $ver" --notes-file $notas 2>&1 | Out-Host; Checar 'atualizar as notas'
}
else { gh release create $tag $exe --repo $repo --title "WinFolderCleaner $ver" --notes-file $notas --latest 2>&1 | Out-Host; Checar 'criar a release' }
$ErrorActionPreference = 'Stop'

Set-Location -LiteralPath $raiz
Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
Remove-Item -Force $notas -ErrorAction SilentlyContinue
Write-Host "`nPublicado: https://github.com/$repo/releases/tag/$tag" -ForegroundColor Green
