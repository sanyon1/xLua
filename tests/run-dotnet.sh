#!/bin/bash
# Builds the .NET side (XLua.Core, XLua.SourceGenerator, the XLua.Hotfix weaver and the tools),
# packs XLua.Core and XLua.Hotfix, builds the test programs and runs them. Code is generated while
# each test assembly compiles (XLua.SourceGenerator) and the hotfix weaver runs inside that build
# (XLua.Hotfix), so nothing is generated or injected afterwards. Windows x64 only: the tests load
# the x86_64 native library of the Unity package. Needs the .NET SDK.
#
#   tests/run-dotnet.sh            # Release
#   CONFIG=Debug tests/run-dotnet.sh

set -eu
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$HERE/.."
CONFIG="${CONFIG:-Release}"
BIN="bin/$CONFIG/net472"
FAILED=0

# no node reuse: a build node that keeps running would keep the weaver task's and the generator's files loaded
build() { local project="$1"; shift; dotnet build "$project" -c "$CONFIG" -nologo -v q -clp:NoSummary -nodeReuse:false "$@"; }
fail() { echo "FAILED: $*"; FAILED=1; }

echo "=== build: XLua.Core, XLua.SourceGenerator, XLua.Hotfix weaver, tools"
build "$ROOT/xLua.sln"

echo "=== pack: XLua.Core (with the generator) and XLua.Hotfix into artifacts/nuget"
rm -rf "$ROOT/artifacts/nuget"
find "$HERE" -path "*/obj/packages" -type d -prune -exec rm -rf {} +
for p in "$ROOT/src/xLua.Core/XLua.Core.csproj" "$ROOT/src/xLua.Hotfix.MSBuild/XLua.Hotfix.MSBuild.csproj"; do
    dotnet pack "$p" -c "$CONFIG" -nologo -v q -nodeReuse:false --no-build -o "$ROOT/artifacts/nuget"
done
ls "$ROOT/artifacts/nuget"
unzip -l "$ROOT"/artifacts/nuget/XLua.Core.*.nupkg | grep -q "analyzers/dotnet/cs/XLua.SourceGenerator.dll" \
    || fail "the XLua.Core package does not carry the generator"

echo "=== build: test programs, code generated and hotfix woven while they compile"
for p in xLua.Tests/xLua.Tests.csproj xLua.UnitTests/xLua.UnitTests.csproj xLua.Tests.Features/xLua.Tests.Features.csproj; do
    build "$HERE/$p" || fail "$p did not build"
done

echo "=== build: [assembly: Hotfix] naming a type of another assembly must warn"
# no incremental build: the warning comes from weaving, which runs after an actual compile
log=$(build "$HERE/xLua.Tests.HotfixList/xLua.Tests.HotfixList.csproj" --no-incremental 2>&1) || fail "xLua.Tests.HotfixList did not build"
echo "$log" | grep "names HotfixListTest.OtherTarget" | sort -u
echo "$log" | grep -q "\[assembly: Hotfix\] of XLuaHotfixListTest names HotfixListTest.OtherTarget of assembly HotfixListLib, which is not injected" \
    || { echo "$log"; fail "no warning about [assembly: Hotfix] naming a type of another assembly"; }

echo "=== run: XLuaFeatures (the checks of the Unity hotfix suite)"
log=$(cd "$HERE/xLua.Tests.Features/$BIN" && ./XLuaFeatures.exe 2>&1) || fail "XLuaFeatures exited with $?"
echo "$log" | grep "FAIL\|skip\|SUMMARY\|gen assemblies\|gc counter"
for t in HOTFIXTEST MULTITEST FEATURETEST; do
    echo "$log" | grep -q "^$t SUMMARY .* fail=0 skip=0" || fail "$t"
done

echo "=== run: XLuaTest"
log=$(cd "$HERE/xLua.Tests/$BIN" && ./XLuaTest.exe 2>&1) || fail "XLuaTest exited with $?"
echo "$log"
echo "$log" | grep -q "by gen code: x=3,y=4" || fail "AccessByGenGode did not go through generated code"
[ "$(echo "$log" | grep -c "2 + 4 =6")" = 2 ] || fail "hotfix of Calc.Add and CalcByConfig.Add"
echo "$log" | grep -qi "exception" && fail "XLuaTest threw"

echo "=== run: XLuaUnitTest"
out="$HERE/xLua.UnitTests/$BIN"
rm -f "$out/ltest_case_failed.txt"
log=$(cd "$out" && ./XLuaUnitTest.exe 2>&1) || fail "XLuaUnitTest exited with $?"
echo "$log" | grep -E "PASSED|FAILED|TESTS" | sort | uniq -c
echo "$log" | grep -q "\[  PASSED  \] 273 tests\." || fail "unit tests"

if [ "$FAILED" = 0 ]; then echo "=== all passed"; else echo "=== some checks failed"; exit 1; fi
