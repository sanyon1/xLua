using System;
using System.Text;

// The results of one group of checks, printed at once when the group finishes:
//
//     <PREFIX> ok   <check> = <value>
//     <PREFIX> FAIL <check> = <value> (expected <value>)
//     <PREFIX> skip <check>: <why>
//     <PREFIX> SUMMARY pass=<n> fail=<n> skip=<n>
//
// The sources of this folder (but Editor) build in Unity and, unchanged, in the .NET test program
// tests/xLua.Tests.Features, so both check the same things.
public class SmokeLog
{
    readonly string prefix;
    readonly StringBuilder sb = new StringBuilder();
    public int Pass, Fail, Skip;

    public SmokeLog(string prefix)
    {
        this.prefix = prefix;
    }

    public void Line(string text)
    {
        sb.AppendLine(prefix + " " + text);
    }

    public void Check(string name, object actual, object expected)
    {
        bool ok = Equals(actual, expected);
        if (ok) Pass++; else Fail++;
        Line((ok ? "ok  " : "FAIL") + " " + name + " = " + actual + (ok ? "" : " (expected " + expected + ")"));
    }

    public void Step(string name, Action action)
    {
        try { action(); }
        catch (Exception e) { Fail++; Line("FAIL " + name + " threw " + e.GetType().Name + ": " + e.Message.Split('\n')[0]); }
    }

    public void Skipped(string name, string why)
    {
        Skip++;
        Line("skip " + name + ": " + why);
    }

    public void Finish()
    {
        Line("SUMMARY pass=" + Pass + " fail=" + Fail + " skip=" + Skip);
        Write(sb.ToString());
    }

    public static void Write(string text)
    {
#if UNITY_5_3_OR_NEWER
        UnityEngine.Debug.Log(text);
#else
        Console.WriteLine(text);
#endif
    }
}
