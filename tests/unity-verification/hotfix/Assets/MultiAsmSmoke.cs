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
            // each assembly with xLua configuration carries the code generated for it
            log.Check("units.HfAsm registered", names.Contains("HfAsm"), true);
            log.Check("units." + typeof(MultiAsmSmoke).Assembly.GetName().Name + " registered", names.Contains(typeof(MultiAsmSmoke).Assembly.GetName().Name), true);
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
        // a patch of a method in one assembly leaves the method of the same name in another alone
        log.Step("isolation", () =>
        {
            var a = new HfAsm.HfAsmTwice();
            var b = new HfTwice();
            env.DoString(@"
                xlua.hotfix(CS.HfAsm.HfAsmTwice, 'Twice', function(self, a) return a * 2 + self.k end)
            ");
            log.Check("isolation.other assembly", a.Twice(5), 14);
            log.Check("isolation.Assembly-CSharp not patched yet", b.Twice(5), 10);
            env.DoString("xlua.hotfix(CS.HfTwice, 'Twice', function(self, a) return a * 2 + 100 end)");
            log.Check("isolation.Assembly-CSharp after other assembly", b.Twice(5), 110);
            log.Check("isolation.other assembly unaffected", a.Twice(5), 14);
        });
        log.Finish();
        return log;
    }
}
