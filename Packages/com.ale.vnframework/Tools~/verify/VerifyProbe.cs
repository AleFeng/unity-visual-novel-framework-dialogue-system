// 由 verify_install.py 拷进临时工程的 Assets。跟着包一起出，启动时带 -probe <目录> 才工作：把示例剧情从头播到尾，写日志、截图、退出。
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ale.VnFramework;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.EventSystems;

public class VerifyProbe : MonoBehaviour
{
    private static string s_dir;
    private readonly Dictionary<string, int> _problems = new Dictionary<string, int>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        var args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, "-probe");
        if (i < 0) return;
        s_dir = args[i + 1];
        Application.runInBackground = true;
        DontDestroyOnLoad(new GameObject("VerifyProbe", typeof(VerifyProbe)));
    }

    private static void Log(string s) => File.AppendAllText(Path.Combine(s_dir, "probe.txt"), s + "\n");

    private void OnEnable() => Application.logMessageReceived += OnLog;

    private void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Log) return;
        string line = $"[{type}] {message.Split('\n')[0]}";
        _problems[line] = (_problems.TryGetValue(line, out int n) ? n : 0) + 1;
    }

    private static IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(s_dir, name + ".png"));
        yield return new WaitForSeconds(0.3f);
    }

    // 按屏幕位置点，等价于玩家点一下：被挡住、没有 EventSystem 都会点不到
    private static string Click(string name)
    {
        var target = FindObjectsOfType<RectTransform>().FirstOrDefault(t => t.name == name);
        if (!target) return name + " 没找到";
        if (!EventSystem.current) return "场景里没有 EventSystem";
        var data = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center)) };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(data, hits);
        if (hits.Count == 0) return name + " 点不到";
        var handled = ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.pointerClickHandler);
        return name + " → " + (handled ? handled.name : "无响应");
    }

    private static StandardUIResponseButton[] Menu()
        => FindObjectsOfType<StandardUIResponseButton>().OrderByDescending(b => b.transform.position.y).ToArray();

    private IEnumerator Start()
    {
        yield return new WaitForSeconds(4f);
        var manager = VnStoryManager.Instance;
        Log($"Unity {Application.unityVersion}，管理器{(manager ? "已就位" : "缺失")}，对话{(DialogueManager.isConversationActive ? "已开播" : "没有开播")}");
        yield return Shot("1_开场");

        float deadline = Time.realtimeSinceStartup + 80f;
        int menus = 0;
        while (DialogueManager.isConversationActive && Time.realtimeSinceStartup < deadline)
        {
            yield return new WaitForSeconds(0.12f);
            var view = DialogueManager.conversationView;
            if (view == null) break;
            if (view.isWaitingForContinue)
            {
                if (!manager.IsLoadingAssets) ((AbstractDialogueUI)DialogueManager.standardDialogueUI).OnContinueConversation();
                continue;
            }
            if (Menu().Length == 0) continue;
            yield return new WaitForSeconds(0.4f);
            if (menus == 0) yield return Shot("2_选项");
            if (menus == 1)
            {
                Log(Click("BtnBacklog") + "，剧情暂停 " + manager.IsPaused);
                yield return new WaitForSeconds(0.3f);
                yield return Shot("3_对话历史");
                Log(Click("Button Close") + "，剧情暂停 " + manager.IsPaused);
            }
            var menu = Menu();
            if (menu.Length > 0) menu[menus++ % menu.Length].OnClick();
        }

        int lines = manager ? manager.Backlog.Entries.Count : 0;
        Log($"结果：{(manager && lines > 0 && !DialogueManager.isConversationActive ? "播到结尾" : "没有播完")}，{lines} 句，选了 {menus} 次");
        foreach (var kv in _problems.OrderByDescending(p => p.Value)) Log($"{kv.Value} 次 {kv.Key}");
        Application.Quit();
    }
}
