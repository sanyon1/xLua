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
| F02 | `require` through loaders the program adds (`LuaEnv.AddLoader(ILuaLoader)`), asked in the order they were added; `SignatureLoader` | unit tests (the test loader, loader order); `SignatureLoader`: - |
| F03 | `.lua` files imported as text assets in Unity (`LuaImporter`); binary content refused | unit tests load their `.lua` files from Resources; refusing binary: - |
| F04 | Modules xLua ships (`xlua.util`, `xlua.perf.memory`, `xlua.perf.profiler`), found without a loader (embedded in XLua.Core) | - |
| F05 | Lua calls C# by reflection | unit tests (`luaCallCsReflect`) |
| F06 | Lua calls C# through generated code | unit tests (`luaCallCs`), consumer |
| F07 | C# calls Lua through delegates (`[CSharpCallLua]`) | unit tests, consumer |
| F08 | C# calls Lua through interfaces | unit tests, consumer |
| F09 | C# uses `LuaTable` and `LuaFunction` | unit tests |
| F10 | Lua uses extension methods, generic methods, events and operators of C# | unit tests |
| F11 | Structs and enums passed without GC allocation (`[GCOptimize]`) | unit tests, in part |
| F12 | Generated code in each assembly, registered before the first `LuaEnv` (`GenRegistry`) | hotfix (2 assemblies), consumer (3 assemblies) |
| F13 | Hotfix of methods: instance and static, properties, `out`/`ref`, struct arguments, generic classes, removing a patch | hotfix |
| F14 | Hotfix of constructors | - |
| F15 | Hotfix of operators | - |
| F16 | Hotfix of events | - |
| F17 | Hotfix of methods returning `IEnumerator` (`util.cs_generator`) | - |
| F18 | Hotfix of `async` methods | - |
| F19 | Hotfix configuration warnings at build time (`HotfixFlag.IntKey`, a `[Hotfix]` list naming a type of another assembly) | hotfix, `tests/run-dotnet.sh` |
| F20 | Coroutine helpers (`util.cs_coroutine`) | - |
| F21 | luasocket (`socket`, not in the WebGL library) | - |
| F22 | Managed code stripping at the highest level | consumer only |
| F23 | Code generation: Generate Code, the `link.xml` it writes, `XLuaGenerate` outside Unity | every suite generates before it runs |

## Status

| ID | Editor | Win Mono | Win IL2CPP | Android | WebGL | .NET |
|---|---|---|---|---|---|---|
| F01 | ✅ | ✅ | ✅ | ⏳ | ❌ | ✅ |
| F02 | ⏳ | ⏳ | ⏳ | ⏳ | ❌ | ⏳ |
| F03 | ⏳ | ⏳ | ⏳ | ⏳ | ❌ | — |
| F04 | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| F05 | ✅ | ✅ | ✅ | ⏳ | ❌ | ✅ |
| F06 | ✅ | ✅ | ✅ | ⏳ | ❌ | ✅ |
| F07 | ✅ | ✅ | ✅ | ⏳ | ❌ | ✅ |
| F08 | ✅ | ✅ | ✅ | ⏳ | ❌ | ✅ |
| F09 | ✅ | ✅ | ✅ | ⏳ | ❌ | ✅ |
| F10 | ✅ | ✅ | ✅ | ⏳ | ❌ | ✅ |
| F11 | 🟡 | 🟡 | 🟡 | ⏳ | ❌ | 🟡 |
| F12 | ✅ | ✅ | ✅ | ⏳ | ❌ | 🟡 |
| F13 | ✅ | ✅ | ✅ | ⏳ | ❌ | 🟡 |
| F14 | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| F15 | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| F16 | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| F17 | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| F18 | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| F19 | ✅ | — | — | — | — | ✅ |
| F20 | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| F21 | ❌ | ❌ | ❌ | ❌ | — | ❌ |
| F22 | — | 🟡 | 🟡 | ⏳ | ❌ | — |
| F23 | ✅ | — | — | — | — | ✅ |

Notes:

- F02, F03: loading changed (xLua has no loaders of its own; `.lua` files, `ILuaLoader`) after the last full run; they are ⏳ until the suites run again. The other ✅ also rely on the new test loader.
- F11: the unit tests pass some `[GCOptimize]` structs; nothing checks that no GC allocation happens.
- F12 on .NET: the test programs are a single assembly.
- F13 on .NET: only `Calc.Add` is patched.
- F19 and F23 happen at build time in the editor, the same for every player.
- F22: only the consumer suite builds with the highest stripping level; hotfix and unit build with
  the lowest.
- The unit tests leave out their GenCode and tdr suites (commented out in `main.lua`).
- The package ships one Lua build (the native library in `Plugins`); other Lua versions are not
  covered.

Last full run: 2026-12-01, 2022.3.0f1 and 6000.0.23f1, editor, Win Mono and Win IL2CPP.
