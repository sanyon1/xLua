#!/bin/bash
# Builds the XLua.Core variants and the code generator the Unity package ships and copies them
# into it.
#
#   Managed/XLua.Core.dll                  native library loaded by name: desktop, Android, UWP, the editor
#   Managed/Static/XLua.Core.dll           native library linked into the executable: iOS, tvOS
#   Managed/StaticNoSocket/XLua.Core.dll   the same without luasocket: WebGL
#   Analyzers/XLua.SourceGenerator.dll    the code generator, a RoslynAnalyzer Unity runs while compiling
#
# Run it after changing anything under src/xLua.Core and commit the DLLs with the change;
# a package installed from a git URL cannot build them.

set -eu
HERE="$(cd "$(dirname "$0")" && pwd)"
PLUGINS="$HERE/../xLua.Unity/Assets/xLua/Plugins/Managed"
OUT="$HERE/obj/unity-plugins"
# the DLLs record the path of their PDB: map the checkout to /_/, so it does not say where they were built
export ContinuousIntegrationBuild=true

build() { # <output subfolder> <extra msbuild properties...>
    local name="$1"; shift
    dotnet build "$HERE/XLua.Core.csproj" -c Release -nologo -v q -o "$OUT/$name" "$@"
}

build default
build static -p:XLuaStaticLink=true
build static-no-socket -p:XLuaStaticLink=true -p:XLuaNoSocket=true

mkdir -p "$PLUGINS/Static" "$PLUGINS/StaticNoSocket"
cp "$OUT/default/XLua.Core.dll" "$PLUGINS/XLua.Core.dll"
cp "$OUT/static/XLua.Core.dll" "$PLUGINS/Static/XLua.Core.dll"
cp "$OUT/static-no-socket/XLua.Core.dll" "$PLUGINS/StaticNoSocket/XLua.Core.dll"
dotnet build "$HERE/../xLua.SourceGenerator/xLua.SourceGenerator.csproj" -c Release -nologo -v q -o "$OUT/generator"
mkdir -p "$PLUGINS/../Analyzers"
cp "$OUT/generator/XLua.SourceGenerator.dll" "$PLUGINS/../Analyzers/XLua.SourceGenerator.dll"
echo "copied three XLua.Core variants and the generator into $(dirname "$PLUGINS")"
