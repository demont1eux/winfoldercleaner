#!/usr/bin/env bash
# Compila e roda a ferramenta de capturas/benchmark sob Xvfb (só desenvolvimento, Linux).
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p out
mcs -langversion:5 -nowarn:0414,0169,0649 -target:exe -platform:x64 -main:ShotsTool.Shots -out:out/shots.exe \
  -r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll -r:System.Management.dll -r:System.Web.Extensions.dll \
  -recurse:'src/*.cs' tools/Shots.cs
export HOME=${SHOTS_HOME:-${HOME:-/tmp/h}}; mkdir -p "$HOME" 2>/dev/null || true
xvfb-run -a -s "-screen 0 1280x800x24" mono out/shots.exe "${1:-out/shots}" "${2:-}" 2>&1 | grep -v "^Gtk not found"
