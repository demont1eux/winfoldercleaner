param(
  [string]$Tag = "v1.0.1",
  # Apaga o repositório no GitHub e cria de novo: é a forma garantida de zerar a lista de colaboradores.
  [switch]$Recreate
)

# Publica o WinFolderCleaner em demont1eux/winfoldercleaner e cria a RELEASE com o .exe anexado.
# Requer: git e GitHub CLI (gh) logado (gh auth login). Com -Recreate: gh auth refresh -h github.com -s delete_repo

$ErrorActionPreference = 'Continue'   # erros dos programas são checados pelo código de saída
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)

$owner = "demont1eux"; $name = "winfoldercleaner"; $repo = "$owner/$name"
$email = "demont1eux@users.noreply.github.com"
$desc  = "WinFolderCleaner: ferramenta Windows portátil para analisar e limpar pastas (inclui AppData) com segurança."
$exe   = "bin\WinFolderCleaner.exe"
$gh = "C:\Program Files\GitHub CLI\gh.exe"
if (-not (Test-Path $gh)) { $gh = "gh" }

function Fail($m) { Write-Host $m -ForegroundColor Red; exit 1 }
function Run  { param([string]$p) $a = $args; & $p @a; if ($LASTEXITCODE -ne 0) { Fail "Falhou: $p $($a -join ' ')" } }
function Quiet { param([string]$p) $a = $args; & $p @a 2>&1 | Out-Null; $global:LASTEXITCODE = 0 }

Run $gh auth status
if (-not (Test-Path $exe)) { Fail "$exe não encontrado. Rode scripts\build.ps1 primeiro." }

Run git config user.name "Demont1eux"
Run git config user.email $email
Run git branch -M main

git add -A
if (git status --porcelain) { Run git commit -m "chore: update WinFolderCleaner ($Tag)" }

# Trava de segurança: nenhum commit pode ter outro autor além de você
$others = git log --all --format='%ae' | Where-Object { $_ -ne $email } | Sort-Object -Unique
if ($others) { Fail "Há commits com outro e-mail ($($others -join ', ')). Não publique assim." }

if ($Recreate) {
  $ok = Read-Host "Isso APAGA $repo no GitHub e cria de novo (perde stars/issues). Digite o nome do repositório para confirmar"
  if ($ok -ne $name) { Fail "Cancelado." }
  Run $gh repo delete $repo --yes
  Start-Sleep -Seconds 3
  Run $gh repo create $repo --public --description $desc
  Quiet git remote remove origin
  Run git remote add origin "https://github.com/$repo.git"
  Run git push -u origin main
} else {
  Quiet git remote add origin "https://github.com/$repo.git"
  Run git push -u origin main --force
}

# Remove tags/releases antigas (a v1.0.0 tinha o exe com o nome antigo)
foreach ($t in @("v1.0.0", $Tag)) {
  Quiet $gh release delete $t --repo $repo --yes --cleanup-tag
  Quiet git push origin ":refs/tags/$t"
  Quiet git tag -d $t
}

Quiet $gh repo edit $repo --description $desc --add-topic windows,cleanup,winforms,dotnet,appdata,disk-space,portable,privacy,folder-cleaner

# A release cria a tag sozinha e já anexa o executável
Run $gh release create $Tag $exe --repo $repo --target main --title "WinFolderCleaner $($Tag.TrimStart('v'))" --notes-file CHANGELOG.md --latest

# Confere se o .exe realmente foi anexado; se não, envia de novo
$assets = & $gh release view $Tag --repo $repo --json assets --jq '.assets[].name'
if ($assets -notcontains "WinFolderCleaner.exe") {
  Write-Host "Exe não apareceu na release, enviando de novo..." -ForegroundColor Yellow
  Run $gh release upload $Tag $exe --repo $repo --clobber
}
Write-Host "Arquivos na release: $(& $gh release view $Tag --repo $repo --json assets --jq '[.assets[].name] | join(", ")')"
Write-Host "`nPublicado: https://github.com/$repo/releases/tag/$Tag" -ForegroundColor Green
