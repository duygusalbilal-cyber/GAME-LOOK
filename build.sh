#!/bin/sh
# Mono ile derleme (Linux/macOS). Windows'ta build.ps1 / GitHub Actions kullanılır.
set -e
cd "$(dirname "$0")"
mkdir -p build
mcs -nologo -target:winexe -sdk:4.5 -langversion:6 -codepage:utf8 -optimize+ -nowarn:414,169,649,219 \
  -out:build/KeyLoopStudio.exe -r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll \
  src/Program.cs src/Core/*.cs src/UI/*.cs
mcs -nologo -sdk:4.5 -codepage:utf8 -nowarn:414,169,649,219 -out:build/CoreTests.exe -r:System.Windows.Forms.dll src/Core/*.cs tests/CoreTests.cs
echo "Derlendi: build/KeyLoopStudio.exe"
