using System.Collections;
using UnityEngine;

// The unit tests run in Main.Start of xLuaTest/main.unity and print their results. A player then
// quits by itself, so run.sh does not have to kill it.
public static class PlayerQuit
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        if (Application.isEditor) return;
        new GameObject("PlayerQuit").AddComponent<PlayerQuitAfterTests>();
    }
}

public class PlayerQuitAfterTests : MonoBehaviour
{
    IEnumerator Start()
    {
        yield return new WaitForSeconds(5);
        Debug.Log("XLUATEST player done");
        Application.Quit();
    }
}
