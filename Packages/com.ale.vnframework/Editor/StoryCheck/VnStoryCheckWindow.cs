using System;
using System.Collections.Generic;
using System.Linq;
using PixelCrushers.DialogueSystem;
using PixelCrushers.DialogueSystem.DialogueEditor;
using UnityEditor;
using UnityEngine;
using static Ale.Toolkit.Editor.ToolkitEditorL10n;

namespace Ale.VnFramework.Editor.StoryCheck
{
    /// <summary>剧本检查窗口：选剧情库与管理器，列出 <see cref="VnStoryChecker"/> 查到的问题，点一条跳到对应节点。</summary>
    public class VnStoryCheckWindow : EditorWindow
    {
        private const int MaxShown = 500;

        [SerializeField] private VnStoryManager manager;
        [SerializeField] private DialogueDatabase database;
        [SerializeField] private string ignoredFields = string.Empty;

        private List<VnStoryIssue> _issues;
        private DialogueDatabase _checkedDatabase;
        private Vector2 _scroll;

        [MenuItem("Tools/Ale Toolkit/VN Framework/Check Story", priority = 1022)]
        public static void Open() => GetWindow<VnStoryCheckWindow>(Tr("剧本检查")).Show();

        private void OnEnable()
        {
            minSize = new Vector2(480f, 260f);
            ignoredFields = EditorPrefs.GetString(VnFrameworkEditorPrefs.StoryCheckIgnoredFields, string.Empty);
            FillMissing();
        }

        // 选的是场景里的管理器时，换场景后就空了
        private void OnFocus() => FillMissing();

        private void FillMissing()
        {
            if (!manager) manager = FindManager();
            if (!database) database = DatabaseOf(manager);
        }

        private static VnStoryManager FindManager()
        {
            var inScene = FindFirstObjectByType<VnStoryManager>(FindObjectsInactive.Include);
            if (inScene) return inScene;
            return AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) && path.IndexOf("Story", StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(AssetDatabase.LoadAssetAtPath<VnStoryManager>).FirstOrDefault(m => m);
        }

        private static DialogueDatabase DatabaseOf(VnStoryManager storyManager)
        {
            var controller = storyManager ? storyManager.GetComponent<DialogueSystemController>() : null;
            return controller ? controller.initialDatabase : null;
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField(Tr("不用播放，就能查出写错的字段名、找不到的资源、认不出的参数、不存在的动画状态与音频 Key，以及断开的链接。只读，不改剧本。"),
                EditorStyles.wordWrappedMiniLabel);
            EditorGUI.BeginChangeCheck();
            manager = (VnStoryManager)EditorGUILayout.ObjectField(Tr("管理器"), manager, typeof(VnStoryManager), true);
            if (EditorGUI.EndChangeCheck() && DatabaseOf(manager)) database = DatabaseOf(manager);
            database = (DialogueDatabase)EditorGUILayout.ObjectField(Tr("剧情库"), database, typeof(DialogueDatabase), false);
            EditorGUI.BeginChangeCheck();
            ignoredFields = EditorGUILayout.TextField(new GUIContent(Tr("忽略的字段"), Tr("自己加的字段名恰好与框架的很像时，写在这里就不再报。多个用逗号分开。")), ignoredFields);
            if (EditorGUI.EndChangeCheck()) EditorPrefs.SetString(VnFrameworkEditorPrefs.StoryCheckIgnoredFields, ignoredFields);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!manager || !database))
                    if (GUILayout.Button(Tr("检查"))) RunCheck();
                using (new EditorGUI.DisabledScope(_issues == null || _issues.Count == 0))
                    if (GUILayout.Button(Tr("复制全部"), GUILayout.Width(100f)))
                        GUIUtility.systemCopyBuffer = string.Join("\n", _issues);
            }
            if (_issues == null) return;

            EditorGUILayout.LabelField(_issues.Count == 0 ? Tr("✓ 没有发现问题") : Fmt("{0} 个问题，点一条跳到对应节点", _issues.Count), EditorStyles.boldLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var issue in _issues.Take(MaxShown))
                if (GUILayout.Button(issue.ToString(), RowStyle))
                    DialogueEditorWindow.OpenDialogueEntry(_checkedDatabase, issue.Conversation.id, issue.Entry.id);
            if (_issues.Count > MaxShown) EditorGUILayout.LabelField(Fmt("只列出前 {0} 个，其余用「复制全部」查看", MaxShown));
            EditorGUILayout.EndScrollView();
        }

        private static GUIStyle s_rowStyle;
        private static GUIStyle RowStyle => s_rowStyle ?? (s_rowStyle = new GUIStyle(EditorStyles.helpBox) { fontSize = 12, wordWrap = true });

        private void RunCheck()
        {
            try
            {
                EditorUtility.DisplayProgressBar(Tr("剧本检查"), database.name, 0.5f);
                _issues = VnStoryChecker.Check(database, manager, ignoredFields.Split(',', '，').Select(f => f.Trim()).Where(f => f.Length > 0).ToArray());
                _checkedDatabase = database;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }
}
