// 由 verify_install.py 拷进临时工程的 Assets/Editor。做 README「安装」里要在编辑器里点的那几步，然后出包。
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class VerifySetup
{
    private const string Out = "VerifyOut";

    // 第一步：URP 资产、TMP Essentials。导入素材包会触发重编译，所以与出包分成两次启动。
    // 导入是异步的，不能带 -quit：导完再由这里退出
    public static void Prepare()
    {
        Directory.CreateDirectory("Assets/Settings");
        var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
        AssetDatabase.CreateAsset(renderer, "Assets/Settings/Renderer.asset");
        ResourceReloader.ReloadAllNullIn(renderer, "Packages/com.unity.render-pipelines.universal");
        var pipeline = UniversalRenderPipelineAsset.Create(renderer);
        AssetDatabase.CreateAsset(pipeline, "Assets/Settings/URP.asset");
        GraphicsSettings.defaultRenderPipeline = pipeline;

        var essentials = new[] { "com.unity.ugui", "com.unity.textmeshpro" }
            .Select(p => Path.GetFullPath($"Packages/{p}/Package Resources/TMP Essential Resources.unitypackage")).First(File.Exists);
        AssetDatabase.importPackageCompleted += _ => EditorApplication.delayCall += () =>
        {
            AssetDatabase.SaveAssets();
            EditorApplication.Exit(0);
        };
        AssetDatabase.importPackageFailed += (_, error) => { Debug.LogError(error); EditorApplication.Exit(1); };
        AssetDatabase.ImportPackage(essentials, false);
    }

    // 第二步：登记样例（欢迎窗口的那个按钮）、查样例里丢失的引用、出包
    public static void Build()
    {
        Directory.CreateDirectory(Out);
        var report = new StringWriter();
        try
        {
            string scene = AssetDatabase.FindAssets("VnStorySamples t:Scene").Select(AssetDatabase.GUIDToAssetPath).First();
            report.WriteLine("示例场景：" + scene);

            // 欢迎窗口那个按钮征得同意之后走的就是这个方法；按钮本身会弹确认框，批处理里等于取消
            var register = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Ale.VnFramework.Addressables.Editor")
                .GetTypes().First(t => t.Name == "VnFrameworkDemoAddressables")
                .GetMethod("ApplyRegistration", BindingFlags.NonPublic | BindingFlags.Static);
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            string sample = AssetDatabase.AssetPathToGUID(Path.GetDirectoryName(scene).Replace('\\', '/'));
            report.WriteLine("登记样例：" + register.Invoke(null, new object[] { settings, sample, settings.DefaultGroup, null, 0 }));
            CheckMissing(scene, report);

            AddressableAssetSettings.BuildPlayerContent(out var content);
            report.WriteLine("Addressables：" + (string.IsNullOrEmpty(content.Error) ? "成功" : content.Error));
            var player = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = Path.GetFullPath(Out + "/Demo/Demo.exe"),
                target = BuildTarget.StandaloneWindows64,
            });
            report.WriteLine($"出包：{player.summary.result}，{player.summary.totalErrors} 个错误");
        }
        catch (Exception e) { report.WriteLine("异常：" + e); }
        File.WriteAllText(Out + "/build.txt", report.ToString());
    }

    private static void CheckMissing(string scene, TextWriter report)
    {
        int count = 0;
        void Check(GameObject root, string where)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            foreach (var c in t.GetComponents<Component>())
            {
                if (!c) { report.WriteLine($"  丢失脚本：{where} / {t.name}"); count++; continue; }
                var property = new SerializedObject(c).GetIterator();
                while (property.NextVisible(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                    if (property.objectReferenceValue != null || property.objectReferenceInstanceIDValue == 0) continue;
                    report.WriteLine($"  丢失引用：{where} / {t.name} / {c.GetType().Name}.{property.propertyPath}");
                    count++;
                }
            }
        }

        foreach (var root in EditorSceneManager.OpenScene(scene).GetRootGameObjects()) Check(root, "场景");
        string folder = Path.GetDirectoryName(scene).Replace('\\', '/');
        foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath))
            Check(AssetDatabase.LoadAssetAtPath<GameObject>(path), Path.GetFileName(path));
        report.WriteLine($"样例里丢失的脚本与引用：{count} 处");
    }
}
