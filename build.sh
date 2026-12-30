#!/bin/bash
# Build Banshkhali Jamaat Media Studio (C# WinForms, .NET Framework 4.8, x86).
# Reuses the Prime Tribune Studio .NET SDK if present.
set -e
cd "$(dirname "$0")"
DOTNET="${DOTNET:-$HOME/workspace/prime-tribune-studio/phase4/.dotnet/dotnet}"
if [ ! -x "$DOTNET" ]; then DOTNET="$PWD/.dotnet/dotnet"; fi
if [ ! -x "$DOTNET" ]; then
  curl -sSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
  TMPDIR="$PWD/.tmp" bash /tmp/dotnet-install.sh --channel 8.0 --install-dir "$PWD/.dotnet"
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export TMPDIR="$PWD/.tmp"; mkdir -p "$TMPDIR" pkg
"$DOTNET" build src/BanshkhaliJamaatStudio.csproj -c Release -o pkg/build
file "pkg/build/Banshkhali Jamaat Media Studio.exe"
