#!/bin/bash
# Builds the .NET side (XLua.Core and the tools), generates code for the test programs, builds
# them with it and runs them. The hotfix weaver runs inside that build (XLua.Hotfix.MSBuild), so
# nothing is injected afterwards. Windows x64 only: the tests load the x86_64 native library of the
# Unity package. Needs the .NET SDK.
#
#   tests/run-dotnet.sh            # Release
#   CONFIG=Debug tests/run-dotnet.sh
#
# XLua.Core leaves out run-time code emission, so without generated code CSharpCallLua
# delegates and interfaces do not work. That is why only the GenCode programs are checked.

set -eu
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$HERE/.."
CONFIG="${CONFIG:-Release}"
BIN="bin/$CONFIG/net472"
FAILED=0

# no node reuse: a build node that keeps running would keep the weaver task's file loaded
build() { local project="$1"; shift; dotnet build "$project" -c "$CONFIG" -nologo -v q -clp:NoSummary -nodeReuse:false "$@"; }
fail() { echo "FAILED: $*"; FAILED=1; }

echo "=== build: XLua.Core, tools, test programs without generated code"
build "$ROOT/xLua.sln"

GENERATE="$ROOT/src/xLua.Tools.Generate/$BIN/XLuaGenerate.exe"

echo "=== generate"
for t in Tests UnitTests; do
    src="$HERE/xLua.$t/$BIN"
    gen="$HERE/xLua.$t.GenCode/Gen"
    rm -rf "$gen"
    exe=$(ls "$src"/XLua*.exe)
    (cd "$src" && "$GENERATE" "$(basename "$exe")" "$gen/" "$src") | tail -1
done

echo "=== pack: XLua.Core and XLua.Hotfix into artifacts/nuget"
rm -rf "$ROOT/artifacts/nuget" "$HERE/xLua.Tests.GenCode/obj/packages" "$HERE/xLua.Tests.HotfixList/obj/packages"
for p in "$ROOT/src/xLua.Core/XLua.Core.csproj" "$ROOT/src/xLua.Hotfix.MSBuild/XLua.Hotfix.MSBuild.csproj"; do
    dotnet pack "$p" -c "$CONFIG" -nologo -v q -nodeReuse:false -o "$ROOT/artifacts/nuget"
done
ls "$ROOT/artifacts/nuget"

echo "=== build: test programs with generated code, hotfix woven by the XLua.Hotfix package"
build "$HERE/xLua.Gen.Tests/xLua.Gen.Tests.sln"
out="$HERE/xLua.Tests.GenCode/$BIN"

echo "=== build: a [Hotfix] list naming a type of another assembly must warn"
# no incremental build: the warning comes from weaving, which runs after an actual compile
log=$(build "$HERE/xLua.Tests.HotfixList/xLua.Tests.HotfixList.csproj" --no-incremental 2>&1) || fail "xLua.Tests.HotfixList did not build"
echo "$log" | grep "lists HotfixListTest.OtherTarget" | sort -u
echo "$log" | grep -q "HotfixListConfig.hotfix lists HotfixListTest.OtherTarget of assembly HotfixListLib, which is not injected" \
    || { echo "$log"; fail "no warning about the [Hotfix] list naming a type of another assembly"; }

echo "=== build: the checks of the Unity hotfix suite (and its other assembly), then their generated code"
rm -rf "$HERE"/xLua.Tests.Features*/obj/packages "$HERE/xLua.Tests.Features/Lib/obj/packages"
build "$HERE/xLua.Tests.Features/xLua.Tests.Features.csproj"
src="$HERE/xLua.Tests.Features/$BIN"
gen="$HERE/xLua.Tests.Features.GenCode/Gen"
rm -rf "$gen"
(cd "$src" && "$GENERATE" XLuaFeatures.exe HfAsm.dll "$gen/" "$src") | tail -1
build "$HERE/xLua.Tests.Features.GenCode/xLua.Tests.Features.GenCode.csproj"

echo "=== run: XLuaFeaturesGenCode"
log=$(cd "$HERE/xLua.Tests.Features.GenCode/$BIN" && ./XLuaFeaturesGenCode.exe 2>&1) || fail "XLuaFeaturesGenCode exited with $?"
echo "$log" | grep "FAIL\|skip\|SUMMARY\|gen assemblies\|gc counter"
for t in HOTFIXTEST MULTITEST FEATURETEST; do
    echo "$log" | grep -q "^$t SUMMARY .* fail=0" || fail "$t"
done

echo "=== run: XLuaTestGenCode"
log=$(cd "$out" && ./XLuaTestGenCode.exe 2>&1) || fail "XLuaTestGenCode exited with $?"
echo "$log"
echo "$log" | grep -q "by gen code: x=3,y=4" || fail "AccessByGenGode did not go through generated code"
[ "$(echo "$log" | grep -c "2 + 4 =6")" = 2 ] || fail "hotfix of Calc.Add and CalcByConfig.Add"
echo "$log" | grep -qi "exception" && fail "XLuaTestGenCode threw"

echo "=== run: XLuaUnitTestGenCode"
out="$HERE/xLua.UnitTests.GenCode/$BIN"
rm -f "$out/ltest_case_failed.txt"
log=$(cd "$out" && ./XLuaUnitTestGenCode.exe 2>&1) || fail "XLuaUnitTestGenCode exited with $?"
echo "$log" | grep -E "PASSED|FAILED|TESTS" | sort | uniq -c
echo "$log" | grep -q "\[  PASSED  \] 273 tests\." || fail "unit tests"

if [ "$FAILED" = 0 ]; then echo "=== all passed"; else echo "=== some checks failed"; exit 1; fi
