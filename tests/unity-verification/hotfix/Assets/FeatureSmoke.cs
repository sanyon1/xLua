using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using XLua;

[CSharpCallLua]
public delegate HfVec HfVecOp(HfVec v);

[CSharpCallLua]
public delegate HfAsm.Pt HfPtLoop(int n, HfAsm.Box box, HfAsm.Pt p);

// Lua code kept in memory, for the loader checks.
public class MemoryLuaLoader : ILuaLoader
{
    readonly Dictionary<string, byte[]> chunks = new Dictionary<string, byte[]>();

    public void Add(string moduleName, byte[] chunk)
    {
        chunks[moduleName] = chunk;
    }

    public bool TryLoad(string moduleName, out byte[] chunk, out string chunkName)
    {
        chunkName = "memory/" + moduleName;
        return chunks.TryGetValue(moduleName, out chunk);
    }
}

// Features besides hotfix: the modules xLua ships, SignatureLoader, passing structs without
// allocating, luasocket; in Unity also coroutines (FeatureCoroutineRunner).
public static class FeatureSmoke
{
#if UNITY_5_3_OR_NEWER
    [LuaCallCSharp]
    public static List<Type> lua_call_cs = new List<Type>()
    {
        typeof(UnityEngine.MonoBehaviour),
        typeof(UnityEngine.WaitForSeconds),
    };

    // The coroutine check needs frames, so a component runs the checks and finishes the log.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterSceneLoad)]
    static void StartInUnity()
    {
        new UnityEngine.GameObject("FeatureSmoke").AddComponent<FeatureCoroutineRunner>();
    }
#endif

    public static SmokeLog Run()
    {
        var log = new SmokeLog("FEATURETEST");
        RunChecks(log, new LuaEnv());
        log.Finish();
        return log;
    }

    public static void RunChecks(SmokeLog log, LuaEnv env)
    {
        // asked before any loader is added: these come from XLua.Core itself
        log.Step("modules", () =>
        {
            var r = env.DoString(@"
                local util = require 'xlua.util'
                local memory = require 'xlua.perf.memory'
                local profiler = require 'xlua.perf.profiler'
                local function f() end
                profiler.start()
                for i = 1, 10 do f() end
                local report = profiler.report()
                profiler.stop()
                return util.bind(function(o, a) return o.v + a end, { v = 1 })(2), type(memory.total), report:find('CALLED', 1, true) ~= nil
            ");
            log.Check("modules.xlua.util", Convert.ToInt32(r[0]), 3);
            log.Check("modules.xlua.perf.memory", r[1], "function");
            log.Check("modules.xlua.perf.profiler report", r[2], true);
        });
        log.Step("signature", () =>
        {
            // the format SignatureLoader reads: a 128 byte RSA signature of the SHA1 of the code, then the code
            var rsa = new RSACryptoServiceProvider(1024);
            string publicKey = Convert.ToBase64String(rsa.ExportCspBlob(false));
            byte[] code = Encoding.UTF8.GetBytes("return 'signed'");
            byte[] sig = rsa.SignData(code, new SHA1CryptoServiceProvider());
            var memory = new MemoryLuaLoader();
            memory.Add("signed.ok", Concat(sig, code));
            memory.Add("signed.changed", Concat(sig, Encoding.UTF8.GetBytes("return 'changed'")));
            env.AddLoader(new SignatureLoader(publicKey, memory));
            log.Check("signature.signed code runs", env.DoString("return require 'signed.ok'")[0], "signed");
            string error = "none";
            try { env.DoString("require 'signed.changed'"); }
            catch (LuaException e) { error = e.Message.Contains("invalid signature") ? "invalid signature" : e.Message; }
            log.Check("signature.changed code is refused", error, "invalid signature");
        });
        log.Step("gc", () => CheckNoAllocation(log, env));
#if UNITY_WEBGL && !UNITY_EDITOR
        log.Skipped("socket", "luasocket is not in the WebGL library");
#else
        log.Step("socket", () =>
        {
            var r = env.DoString(@"
                local socket = require 'socket'
                local server = assert(socket.tcp())
                assert(server:bind('127.0.0.1', 0))
                assert(server:listen(1))
                server:settimeout(5)
                local _, port = server:getsockname()
                local client = assert(socket.tcp())
                client:settimeout(5)
                assert(client:connect('127.0.0.1', port))
                local conn = assert(server:accept())
                conn:settimeout(5)
                assert(client:send('ping\n'))
                local line, err = conn:receive('*l')
                client:close(); conn:close(); server:close()
                return line or err
            ");
            log.Check("socket.tcp loopback", r[0], "ping");
        });
#endif
    }

    static byte[] Concat(byte[] a, byte[] b)
    {
        var r = new byte[a.Length + b.Length];
        Array.Copy(a, r, a.Length);
        Array.Copy(b, 0, r, a.Length, b.Length);
        return r;
    }

    // [GCOptimize] structs cross between C# and Lua without managed allocations: C# calls Lua with
    // one, and Lua calls C# (generated code of another assembly) with one, many times over.
    static void CheckNoAllocation(SmokeLog log, LuaEnv env)
    {
        string counterName;
        var counter = AllocationCounter.Find(out counterName);
        if (counter == null)
        {
            log.Skipped("gc", "no way to count managed allocations here: " + counterName);
            return;
        }
        log.Line("gc counter: " + counterName);
        env.DoString(@"
            function gc_vec(v) return v end
            function gc_loop(n, box, p) for i = 1, n do p = box:Move(p) end return p end
        ");
        var vecOp = env.Global.Get<HfVecOp>("gc_vec");
        var loop = env.Global.Get<HfPtLoop>("gc_loop");
        var box = new HfAsm.Box();
        var v = new HfVec(1, 2, 3);
        var p = new HfAsm.Pt(0, 0);
        for (int i = 0; i < 100; i++) v = vecOp(v);
        p = loop(100, box, p);

        const int n = 100000;
        long bytes = AllocationCounter.Measure(counter, () => { for (int i = 0; i < n; i++) v = vecOp(v); });
        if (bytes < 0) log.Skipped("gc.C# calls Lua", "a collection ran during every try");
        else log.Check("gc.C# calls Lua with a struct, bytes per call", bytes / n, 0L);
        bytes = AllocationCounter.Measure(counter, () => { p = loop(n, box, p); });
        if (bytes < 0) log.Skipped("gc.Lua calls C#", "a collection ran during every try");
        else log.Check("gc.Lua calls C# with a struct, bytes per call", bytes / n, 0L);
        // a try that a collection spoiled runs the loop again, moving p by n each time
        log.Check("gc.values came through", v.X == 1 && p.X > 100 && (p.X - 100) % n == 0, true);
    }
}

// Counts the managed memory allocated, with what the runtime offers: the bytes the thread allocated
// (.NET Core), the bytes the app domain allocated (.NET Framework), or the used size of the heap
// (Unity, whose GC does not count allocations; it only grows while no collection runs).
public static class AllocationCounter
{
    static object[] sink = new object[1000];
    const int Attempts = 5;

    public static Func<long> Find(out string name)
    {
        var tried = new List<string>();
        var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
        if (method != null && Works((Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method)))
        {
            name = "GC.GetAllocatedBytesForCurrentThread";
            return (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
        }
        tried.Add("GC.GetAllocatedBytesForCurrentThread");
        try
        {
            var enabled = typeof(AppDomain).GetProperty("MonitoringIsEnabled", BindingFlags.Public | BindingFlags.Static);
            var total = typeof(AppDomain).GetProperty("MonitoringTotalAllocatedMemorySize", BindingFlags.Public | BindingFlags.Instance);
            if (enabled != null && total != null)
            {
                enabled.SetValue(null, true, null);
                Func<long> f = () => (long)total.GetValue(AppDomain.CurrentDomain, null);
                if (Works(f))
                {
                    name = "AppDomain.MonitoringTotalAllocatedMemorySize";
                    return f;
                }
            }
        }
        catch (Exception) { }
        tried.Add("AppDomain.MonitoringTotalAllocatedMemorySize");
#if UNITY_5_3_OR_NEWER
        Func<long> used = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong;
        if (Works(used))
        {
            name = "Profiler.GetMonoUsedSizeLong";
            return used;
        }
        tried.Add("Profiler.GetMonoUsedSizeLong");
#endif
        name = "tried " + string.Join(", ", tried.ToArray());
        return null;
    }

    // Whether the counter sees 50000 small arrays being allocated. Seeing them is enough, even when
    // a collection ran meanwhile (a small heap collects often): a collection only takes away.
    static bool Works(Func<long> counter)
    {
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            GC.Collect();
            long before = counter();
            for (int i = 0; i < 50000; i++) sink[i % sink.Length] = new object[4];
            if (counter() - before >= 50000 * 16) return true;
        }
        return false;
    }

    // the bytes allocated while the action ran, or -1 when a collection ran during every try
    public static long Measure(Func<long> counter, Action action)
    {
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            // collected first, so that no collection is due while counting
            GC.Collect();
            int collections = GC.CollectionCount(0);
            long before = counter();
            action();
            long after = counter();
            if (GC.CollectionCount(0) == collections) return after - before;
        }
        return -1;
    }
}

#if UNITY_5_3_OR_NEWER
// Runs the checks of FeatureSmoke, then a coroutine written in Lua (util.cs_generator) on this
// component, which takes frames.
[LuaCallCSharp]
public class FeatureCoroutineRunner : UnityEngine.MonoBehaviour
{
    IEnumerator Start()
    {
        var log = new SmokeLog("FEATURETEST");
        var env = new LuaEnv();
        FeatureSmoke.RunChecks(log, env);

        string first = null;
        log.Step("coroutine.start", () =>
        {
            env.Global.Set("runner", this);
            env.DoString(@"
                local util = require 'xlua.util'
                co_steps = ''
                runner:StartCoroutine(util.cs_generator(function()
                    co_steps = co_steps .. 'a'
                    coroutine.yield(nil)
                    co_steps = co_steps .. 'b'
                    coroutine.yield(CS.UnityEngine.WaitForSeconds(0.1))
                    co_steps = co_steps .. 'c'
                end))
            ");
            first = env.Global.Get<string>("co_steps");
        });
        float until = UnityEngine.Time.realtimeSinceStartup + 5;
        while (first != null && env.Global.Get<string>("co_steps") != "abc" && UnityEngine.Time.realtimeSinceStartup < until)
        {
            yield return null;
        }
        if (first != null)
        {
            log.Check("coroutine.first step runs at once", first, "a");
            log.Check("coroutine.steps over frames", env.Global.Get<string>("co_steps"), "abc");
        }
        log.Finish();
    }
}
#endif
