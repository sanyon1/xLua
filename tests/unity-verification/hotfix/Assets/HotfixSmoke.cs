using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using XLua;

[LuaCallCSharp]
[GCOptimize]
public struct HfVec
{
    public float X, Y, Z;
    public HfVec(float x, float y, float z) { X = x; Y = y; Z = z; }
}

[Hotfix]
public class HfTarget
{
    private int bias = 10;
    public int Add(int a, int b) { return a + b; }
    public static string Name() { return "cs"; }
    public HfVec Scale(HfVec v, float f) { return new HfVec(v.X * f, v.Y * f, v.Z * f); }
    public int Bias { get { return bias; } }
    public void Out(int a, out int tripled, ref int acc) { tripled = a * 2; acc += a; }
}

[Hotfix]
public class HfGeneric<T>
{
    public T Echo(T v) { return v; }
}

[Hotfix(HotfixFlag.IntKey)]
public class HfIntKey
{
    private int k = 3;
    public int Twice(int a) { return a * 2; }
    public static int Zero() { return 0; }
}

[Hotfix]
public class HfCtor
{
    private int v;
    public HfCtor(int a) { v = a; }
    public int V { get { return v; } }
}

[Hotfix]
[LuaCallCSharp]
public class HfMoney
{
    public int Cents;
    public HfMoney(int cents) { Cents = cents; }
    public static HfMoney operator +(HfMoney a, HfMoney b) { return new HfMoney(a.Cents + b.Cents); }
}

[Hotfix]
public class HfEvents
{
    public HfEvents() { }
    public event Action<int> Changed;
    public void Fire(int v) { if (Changed != null) Changed(v); }
}

[Hotfix]
public class HfSteps
{
    public IEnumerator Steps() { yield return 1; }
}

[Hotfix]
[LuaCallCSharp]
public class HfAsync
{
    public static int Last;
#pragma warning disable 1998 // async without await: the C# versions finish at once, so no test waits
    public async Task<int> Compute(int a) { return a; }
    public async void Notify(int v) { Last = v; }
#pragma warning restore 1998
    public static Task<int> FromResult(int v) { return Task.FromResult(v); }
}

[CSharpCallLua]
public delegate int HfListed(int a, int b);

// Same signature as HfListed but not generated: the runtime has to find a bridge function by signature.
public delegate int HfUnlisted(int a, int b);

public static class HfConfig
{
    // A Lua table returned for an IEnumerator (util.cs_generator) needs the interface's bridge.
    [CSharpCallLua]
    public static List<Type> csharp_call_lua = new List<Type>() { typeof(IEnumerator) };
}

public static class HotfixSmoke
{
#if UNITY_5_3_OR_NEWER
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterSceneLoad)]
#endif
    public static SmokeLog Run()
    {
        var log = new SmokeLog("HOTFIXTEST");
        var env = new LuaEnv();
        var t = new HfTarget();
        log.Step("before", () =>
        {
            log.Check("before.Add", t.Add(1, 2), 3);
            log.Check("before.Name", HfTarget.Name(), "cs");
        });
        log.Step("instance", () =>
        {
            env.DoString("xlua.hotfix(CS.HfTarget, 'Add', function(self, a, b) return a + b + self.bias end)");
            log.Check("instance.Add (reads private field)", t.Add(1, 2), 13);
        });
        log.Step("static", () =>
        {
            env.DoString("xlua.hotfix(CS.HfTarget, 'Name', function() return 'lua' end)");
            log.Check("static.Name", HfTarget.Name(), "lua");
        });
        log.Step("struct", () =>
        {
            env.DoString("xlua.hotfix(CS.HfTarget, 'Scale', function(self, v, f) return CS.HfVec(v.X * f + 1, v.Y, v.Z) end)");
            log.Check("struct.Scale.X", t.Scale(new HfVec(1, 1, 1), 2).X, 3f);
        });
        log.Step("property", () =>
        {
            env.DoString("xlua.hotfix(CS.HfTarget, 'get_Bias', function(self) return 99 end)");
            log.Check("property.Bias", t.Bias, 99);
        });
        log.Step("outref", () =>
        {
            env.DoString("xlua.hotfix(CS.HfTarget, 'Out', function(self, a, acc) return a * 3, acc + 100 end)");
            int tripled; int acc = 1;
            t.Out(5, out tripled, ref acc);
            log.Check("outref.out", tripled, 15);
            log.Check("outref.ref", acc, 101);
        });
        log.Step("generic", () =>
        {
            env.DoString("xlua.hotfix(CS.HfGeneric(CS.System.Int32), 'Echo', function(self, v) return v + 1 end)");
            log.Check("generic.Echo", new HfGeneric<int>().Echo(1), 2);
        });
        log.Step("unpatch", () =>
        {
            env.DoString("xlua.hotfix(CS.HfTarget, 'Add', nil)");
            log.Check("unpatch.Add", t.Add(1, 2), 3);
        });
        log.Step("delegates", () =>
        {
            env.DoString("function hf_mul(a, b) return a * b end");
            log.Check("delegates.listed", env.Global.Get<HfListed>("hf_mul")(6, 7), 42);
            log.Check("delegates.unlisted (matched by signature)", env.Global.Get<HfUnlisted>("hf_mul")(6, 7), 42);
        });
        // IntKey types, which are injected in the default mode now
        log.Step("intkey", () =>
        {
            var k = new HfIntKey();
            log.Check("intkey.before.Twice", k.Twice(5), 10);
            env.DoString(@"
                xlua.hotfix(CS.HfIntKey, 'Twice', function(self, a) return a * 2 + self.k end)
                xlua.hotfix(CS.HfIntKey, 'Zero', function() return 7 end)
            ");
            log.Check("intkey.Twice (reads private field)", k.Twice(5), 13);
            log.Check("intkey.Zero", HfIntKey.Zero(), 7);
        });
        // the patch of a constructor runs after the C# body
        log.Step("ctor", () =>
        {
            log.Check("ctor.before", new HfCtor(2).V, 2);
            env.DoString("xlua.hotfix(CS.HfCtor, '.ctor', function(self, a) self.v = self.v + a * 10 end)");
            log.Check("ctor.V", new HfCtor(2).V, 22);
        });
        log.Step("operator", () =>
        {
            log.Check("operator.before", (new HfMoney(1) + new HfMoney(2)).Cents, 3);
            env.DoString("xlua.hotfix(CS.HfMoney, 'op_Addition', function(a, b) return CS.HfMoney(a.Cents + b.Cents + 100) end)");
            log.Check("operator.+", (new HfMoney(1) + new HfMoney(2)).Cents, 103);
        });
        log.Step("event", () =>
        {
            env.DoString(@"
                local util = require 'xlua.util'
                xlua.hotfix(CS.HfEvents, {
                    ['.ctor'] = function(self) util.state(self, { handlers = {} }) end;
                    add_Changed = function(self, cb) table.insert(self.handlers, cb) end;
                    remove_Changed = function(self, cb)
                        for i, h in ipairs(self.handlers) do
                            if h == cb then table.remove(self.handlers, i) break end
                        end
                    end;
                    Fire = function(self, v)
                        for _, h in ipairs(self.handlers) do h(v * 2) end
                    end;
                })
            ");
            var e = new HfEvents();
            int got = 0;
            Action<int> handler = v => got = v;
            e.Changed += handler;
            e.Fire(3);
            log.Check("event.add and raise", got, 6);
            e.Changed -= handler;
            got = 0;
            e.Fire(3);
            log.Check("event.remove", got, 0);
        });
        log.Step("ienumerator", () =>
        {
            env.DoString(@"
                local util = require 'xlua.util'
                xlua.hotfix(CS.HfSteps, 'Steps', function(self)
                    return util.cs_generator(function()
                        coroutine.yield(10)
                        coroutine.yield(20)
                    end)
                end)
            ");
            var steps = new List<string>();
            var it = new HfSteps().Steps();
            while (it.MoveNext()) steps.Add(Convert.ToInt32(it.Current).ToString());
            log.Check("ienumerator.Steps", string.Join(",", steps.ToArray()), "10,20");
        });
        log.Step("async", () =>
        {
            var a = new HfAsync();
            log.Check("async.before", a.Compute(2).Result, 2);
            env.DoString(@"
                xlua.hotfix(CS.HfAsync, {
                    Compute = function(self, a) return CS.HfAsync.FromResult(a * 10) end;
                    Notify = function(self, v) CS.HfAsync.Last = v * 3 end;
                })
            ");
            log.Check("async.Task<int>", a.Compute(2).Result, 20);
            a.Notify(5);
            log.Check("async.void", HfAsync.Last, 15);
        });
        log.Finish();
        return log;
    }
}
