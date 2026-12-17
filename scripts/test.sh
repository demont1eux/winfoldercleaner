#!/usr/bin/env bash
# Compila src/** + tests/** com Mono (mcs) e executa os testes automatizados.
set -euo pipefail
cd "$(dirname "$0")/.."
OUT="${TMPDIR:-/tmp}/wfc-tests.exe"
mcs -nowarn:0414,0169 -target:exe -platform:x64 -main:WinFolderCleanerApp.Tests.Runner -out:"$OUT" \
  -r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll -r:System.Management.dll -r:System.Web.Extensions.dll \
  -recurse:'src/*.cs' tests/Tests.cs
mono "$OUT" "$PWD"
