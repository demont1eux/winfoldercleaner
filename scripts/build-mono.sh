#!/usr/bin/env bash
# Compila com Mono (mcs) para verificação em Linux/CI. O binário oficial continua sendo gerado por scripts/build.ps1 no Windows.
set -euo pipefail
cd "$(dirname "$0")/.."
OUT="${1:-out/WinFolderCleaner.mono.exe}"
mkdir -p "$(dirname "$OUT")"
mcs -nowarn:0414,0169 -target:winexe -platform:x64 -out:"$OUT" -win32icon:assets/icon.ico \
  -r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll -r:System.Management.dll -r:System.Web.Extensions.dll \
  -recurse:'src/*.cs'
echo "OK: $OUT"
