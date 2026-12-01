# Features and their test status per platform

Every feature of the package has to work on every platform with xLua installed as a package.
This file lists the features and tracks which of them are tested where. A platform is done when
its column has no ⏳ or ❌ left.

- ✅ tested and passing (the suite that tests it is named in the feature list)
- 🟡 tested only in part (what is missing is in the notes)
- ⏳ the test exists but has not run on this platform yet
- ❌ no test yet
- — does not apply

Platforms: Unity editor play mode, Windows players (Mono, IL2CPP), Android (IL2CPP, on a device),
WebGL, and .NET outside Unity. The Unity columns are checked by `tests/unity-verification/run.sh`
with the verified editors (2022.3.0f1, 6000.0.23f1); .NET by `tests/run-dotnet.sh`.

## Features

| ID | Feature | Tested by |
|---|---|---|
| F01 | Run Lua: `LuaEnv`, `DoString`, globals | unit tests |
| F02 | `require` through loaders the program adds (`LuaEnv.AddLoader(ILuaLoader)`), asked in the order they were added; `SignatureLoader` | unit tests (the test loader, loader order); `SignatureLoader`: hotfix suite (`FeatureSmoke`) |
| F03 | `.lua` files imported as text assets in Unity (`LuaImporter`); binary content refused | unit tests load their `.lua` files from Resources; importing and refusing: hotfix suite (`ImportCheck`, editor only) |
| F04 | Modules xLua ships (`xlua.util`, `xlua.perf.memory`, `xlua.perf.profiler`), found without a loader (embedded in XLua.Core) | hotfix suite (`FeatureSmoke`) |
| F05 | Lua calls C# by reflection | unit tests (`luaCallCsReflect`) |
| F06 | Lua calls C# through generated code | unit tests (`luaCallCs`), consumer |
| F07 | C# calls Lua through delegates (`[CSharpCallLua]`) | unit tests, consumer |
| F08 | C# calls Lua through interfaces | unit tests, consumer |
| F09 | C# uses `LuaTable` and `LuaFunction` | unit tests |
| F10 | Lua uses extension methods, generic methods, events and operators of C# | unit tests |
| F11 | Structs and enums passed without GC allocation (`[GCOptimize]`) | unit tests pass them; no allocation: hotfix suite (`FeatureSmoke`) |
| F12 | Generated code in each assembly, registered before the first `LuaEnv` (`GenRegistry`) | hotfix (2 assemblies), consumer (3 assemblies) |
| F13 | Hotfix of methods: instance and static, properties, `out`/`ref`, struct arguments, generic classes, removing a patch | hotfix |
| F14 | Hotfix of constructors | hotfix |
| F15 | Hotfix of operators | hotfix |
| F16 | Hotfix of events | hotfix |
| F17 | Hotfix of methods returning `IEnumerator` (`util.cs_generator`) | hotfix |
| F18 | Hotfix of `async` methods | hotfix |
| F19 | Hotfix configuration warnings at build time (`HotfixFlag.IntKey`, a `[Hotfix]` list naming a type of another assembly) | hotfix, `tests/run-dotnet.sh` |
| F20 | Coroutines written in Lua (`util.cs_generator` run by `MonoBehaviour.StartCoroutine`) | hotfix suite (`FeatureCoroutineRunner`) |
| F21 | luasocket (`socket`, not in the WebGL library) | hotfix suite (`FeatureSmoke`) |
| F22 | Managed code stripping at the highest level | every player (hotfix, unit, consumer) |
| F23 | Code generation: Generate Code, the `link.xml` it writes, `XLuaGenerate` outside Unity | every suite generates before it runs |

"hotfix suite" is `tests/unity-verification/hotfix/Assets`. Its sources (but `Editor`) also build
for .NET (`tests/xLua.Tests.Features`), so `tests/run-dotnet.sh` runs the same checks outside Unity.

## Status

| ID | Editor | Win Mono | Win IL2CPP | Android | WebGL | .NET |
|---|---|---|---|---|---|---|
| F01 | ✅ | ✅ | ✅ | ⏳ | ⏳ | ✅ |
| F02 | ✅ | ⏳ | ⏳ | ⏳ | ⏳ | ✅ |
| F03 | ✅ | ⏳ | ⏳ | ⏳ | ⏳ | — |
| F04 | ✅ | ⏳ | ⏳ | ⏳ | ⏳ | ✅ |
| F05 | ✅ | ✅ | ✅ | ⏳ | ⏳ | ✅ |
| F06 | ✅ | ✅ | ✅ | ⏳ | ⏳ | ✅ |
| F07 | ✅ | ✅ | ✅ | ⏳ | ⏳ | ✅ |
| F08 | ✅ | ✅ | ✅ | ⏳ | ⏳ | ✅ |
| F09 | ✅ | ✅ | ✅ | ⏳ | ⏳ | ✅ |
| F10 | ✅ | ✅ | ✅ | ⏳ | ⏳ | ✅ |
| F11 | ✅ | ⏳ | ⏳ | ⏳ | ⏳ | ✅ |
| F12 | ✅ | ✅ | ✅ | ⏳ | ⏳ | 🟡 |
| F13 | ✅ | ✅ | ✅ | ⏳ | ⏳ | ✅ |
| F14 | ✅ | ⏳ | ⏳ | ⏳ | ⏳ | ✅ |
| F15 | ✅ | ⏳ | ⏳ | ⏳ | ⏳ | ✅ |
| F16 | ✅ | ⏳ | ⏳ | ⏳ | ⏳ | ✅ |
| F17 | ✅ | ⏳ | ⏳ | ⏳ | ⏳ | ✅ |
| F18 | ✅ | ⏳ | ⏳ | ⏳ | ⏳ | ✅ |
| F19 | ✅ | — | — | — | — | ✅ |
| F20 | ✅ | ⏳ | ⏳ | ⏳ | ⏳ | — |
| F21 | ✅ | ⏳ | ⏳ | ⏳ | — | ✅ |
| F22 | — | ⏳ | ⏳ | ⏳ | ⏳ | — |
| F23 | ✅ | — | — | — | — | ✅ |

Notes:

- Win Mono, Win IL2CPP: the checks added to the hotfix suite (F02 `SignatureLoader`, F03, F04,
  F11, F14–F18, F20, F21) and the highest stripping level for the hotfix and unit players (F22)
  have not run on players yet. The ✅ there are from the last player run, before loading changed
  (`ILuaLoader`, `.lua` files).
- WebGL: `run.sh` has no WebGL runner yet; the checks exist.
- F11: the hotfix suite counts the managed bytes allocated while a `[GCOptimize]` struct crosses
  100000 times each way (C# calls Lua, Lua calls generated C# of another assembly). It uses the
  first counter that sees allocations: `GC.GetAllocatedBytesForCurrentThread` (.NET),
  `AppDomain.MonitoringTotalAllocatedMemorySize`, or the used size of the heap (Unity, whose GC
  counts nothing per thread); without one it reports `skip`.
- F12 on .NET: wraps across two assemblies work (one set of generated code in the program), but
  the `[Hotfix]` types of a library are not injected: the generated code is in the program, which
  the library cannot reference. The hotfix suite reports those two checks as `skip` outside Unity.
- F19 and F23 happen at build time in the editor, the same for every player.
- F22: the players of every suite build with the highest stripping level; the hotfix and unit
  suites keep their own test code with a `link.xml`, since Lua reaches it by reflection.
- The unit tests leave out their GenCode and tdr suites (commented out in `main.lua`).
- The package ships one Lua build (the native library in `Plugins`); other Lua versions are not
  covered.

Last runs: 2026-12-01. Editor (all suites, 2022.3.0f1 and 6000.0.23f1) and .NET after the checks
were added. Players (Win Mono, Win IL2CPP) before the checks were added and before loading
changed, with 2022.3.0f1 and 6000.0.23f1.
