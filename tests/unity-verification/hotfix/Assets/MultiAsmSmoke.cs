using System;
using XLua;

// Lives in Assembly-CSharp and uses a value type of another generated assembly.
[LuaCallCSharp]
public class HfUser
{
    public HfAsm.Pt Echo(HfAsm.Pt p) { return new HfAsm.Pt(p.Y, p.X); }
    public HfAsm.Mode Flip(HfAsm.Mode m) { return m == HfAsm.Mode.On ? HfAsm.Mode.Off : HfAsm.Mode.On; }
}

public static class MultiAsmSmoke
{
#if UNITY_5_3_OR_NEWER
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterSceneLoad)]
#endif
    public static SmokeLog Run()
    {
        var log = new SmokeLog("MULTITEST");
        var env = new LuaEnv();
        log.Step("units", () =>
        {
            var names = string.Join(",", Array.ConvertAll(GenRegistry.GenAssemblies, a => a.GetName().Name));
            log.Line("gen assemblies: " + names);
#if UNITY_5_3_OR_NEWER
            // Unity generates the code for the types of an assembly definition into that assembly
            log.Check("units.HfAsm registered", names.Contains("HfAsm"), true);
            log.Check("units.Assembly-CSharp registered", names.Contains("Assembly-CSharp"), true);
#else
            // XLuaGenerate makes one set of code for all the assemblies it is given, built into the program
            log.Check("units.program registered", names.Contains(typeof(MultiAsmSmoke).Assembly.GetName().Name), true);
#endif
        });
        log.Step("wraps", () =>
        {
            env.DoString(@"
                local b = CS.HfAsm.Box()
                local p = b:Move(CS.HfAsm.Pt(10, 20))
                m_x, m_y = p.X, p.Y
                m_mode = b.Mode == CS.HfAsm.Mode.On
                local e = CS.HfUser():Echo(CS.HfAsm.Pt(3, 4))
                m_ex, m_ey = e.X, e.Y
                m_flip = CS.HfUser():Flip(CS.HfAsm.Mode.On) == CS.HfAsm.Mode.Off
                function m_op(p) return CS.HfAsm.Pt(p.X * 2, p.Y * 2) end
                m_named = { Name = function(self) return 'named' end }
            ");
            log.Check("wraps.struct in own assembly", env.Global.Get<int>("m_x") + "," + env.Global.Get<int>("m_y"), "11,22");
            log.Check("wraps.enum in own assembly", env.Global.Get<bool>("m_mode"), true);
            log.Check("wraps.struct used from Assembly-CSharp", env.Global.Get<int>("m_ex") + "," + env.Global.Get<int>("m_ey"), "4,3");
            log.Check("wraps.enum used from Assembly-CSharp", env.Global.Get<bool>("m_flip"), true);
            var r = env.Global.Get<HfAsm.PtOp>("m_op")(new HfAsm.Pt(2, 3));
            log.Check("wraps.delegate of other assembly", r.X + "," + r.Y, "4,6");
            log.Check("wraps.interface of other assembly", env.Global.Get<HfAsm.INamed>("m_named").Name(), "named");
        });
#if UNITY_5_3_OR_NEWER
        log.Step("hotfix", () =>
        {
            var t = new HfAsm.HfAsmTarget();
            env.DoString(@"
                xlua.hotfix(CS.HfAsm.HfAsmTarget, 'Add', function(self, a, b) return a + b + self.bias end)
                xlua.hotfix(CS.HfAsm.HfAsmTarget, 'Shift', function(self, p) return CS.HfAsm.Pt(p.X + 1, p.Y + 1) end)
            ");
            log.Check("hotfix.other assembly instance", t.Add(1, 2), 8);
            log.Check("hotfix.other assembly struct", t.Shift(new HfAsm.Pt(1, 1)).X, 2);
        });
        // IntKey types, which are injected in the default mode now
        log.Step("intkey", () =>
        {
            var a = new HfAsm.HfAsmIntKey();
            var b = new HfIntKey();
            env.DoString(@"
                xlua.hotfix(CS.HfAsm.HfAsmIntKey, 'Twice', function(self, a) return a * 2 + self.k end)
            ");
            log.Check("intkey.other assembly", a.Twice(5), 14);
            env.DoString("xlua.hotfix(CS.HfIntKey, 'Twice', function(self, a) return a * 2 + 100 end)");
            log.Check("intkey.Assembly-CSharp after other assembly", b.Twice(5), 110);
            log.Check("intkey.other assembly unaffected", a.Twice(5), 14);
        });
#else
        // Outside Unity the generated code is in the program, which HfAsm cannot reference, so the
        // weaver has none to inject HfAsm with: the [Hotfix] types of a library are not injected yet.
        log.Skipped("hotfix", "the [Hotfix] types of a library are not injected outside Unity yet");
        log.Skipped("intkey", "the [Hotfix] types of a library are not injected outside Unity yet");
#endif
        log.Finish();
        return log;
    }
}
