using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Ale.AnimSimulatorSystem;
using PixelCrushers.DialogueSystem;
using UnityEditor;
using UnityEngine;
using static Ale.Toolkit.Editor.ToolkitEditorL10n;

namespace Ale.VnFramework.Editor.StoryCheck
{
    /// <summary>检查出来的一个问题。</summary>
    public sealed class VnStoryIssue
    {
        public readonly Conversation Conversation;
        public readonly DialogueEntry Entry;
        /// <summary>出问题的字段标题。与字段无关的问题（链接等）为空字符串。</summary>
        public readonly string FieldTitle;
        public readonly string Message;

        public VnStoryIssue(Conversation conversation, DialogueEntry entry, string fieldTitle, string message)
        {
            Conversation = conversation;
            Entry = entry;
            FieldTitle = fieldTitle ?? string.Empty;
            Message = message;
        }

        public override string ToString()
            => $"{Conversation.Title} [{Entry.id}] {(FieldTitle.Length > 0 ? FieldTitle + "：" : string.Empty)}{Message}";
    }

    /// <summary>
    /// 剧本检查：不用播放，就能查出写错的字段名、找不到的资源、认不出的参数、不存在的动画状态与音频 Key，以及断开的链接。
    /// 只读，不改任何东西。菜单见 <see cref="VnStoryCheckWindow"/>；也可以在自己的自检或出包流程里调用 <see cref="Check"/>。
    /// </summary>
    public static class VnStoryChecker
    {
        /// <summary>
        /// 列出全部可寻址资源：地址 → 资产路径。由 Addressables 那个程序集登记；没启用 ATK_ADDRESSABLE 时为 null，改查 Resources。
        /// </summary>
        public static Func<Dictionary<string, string>> CollectAddresses;

        // Dialogue System 自己的节点字段。多语言版本按字段类型识别，不在这里列
        private static readonly HashSet<string> BuiltInTitles = new HashSet<string>
        {
            "Title", "Pictures", "Description", "Actor", "Conversant", "Menu Text", "Dialogue Text", "Parenthetical", "Audio Files",
            "Video File", "Sequence", "Response Menu Sequence", "Animation", "Articy Id", "Voice Over File", "Entrytag",
        };

        // Dialogue System 运行时自己写进 Lua 的变量，剧情库里不会有
        private static readonly HashSet<string> BuiltInVariables = new HashSet<string>
        {
            "Actor", "ActorIndex", "Conversant", "ConversantIndex", "Speaker", "Alert",
        };

        private static readonly Regex VariablePattern = new Regex("Variable\\[\\s*[\"']([^\"']+)[\"']\\s*\\]", RegexOptions.Compiled);

        /// <summary>检查整个剧情库。</summary>
        /// <param name="database">剧情库。</param>
        /// <param name="manager">管理器（预制体或场景里的都行），字段标题、资源路径以它的配置为准。</param>
        /// <param name="ignoredFields">自定义字段名恰好与已知标题很像时，放进这里就不再报。可空。</param>
        public static List<VnStoryIssue> Check(DialogueDatabase database, VnStoryManager manager, ICollection<string> ignoredFields = null)
        {
            if (!database) throw new ArgumentNullException(nameof(database));
            if (!manager) throw new ArgumentNullException(nameof(manager));
            return new Run(database, manager, ignoredFields).Execute();
        }

        private enum EFieldFormat { Asset, Numbers, States, Audio, Number, Other }

        private sealed class FFieldRule
        {
            public EFieldFormat Format;
            public string Folder = string.Empty;     // Asset：地址前缀。只在用 Addressables 时有意义
            public string Extension = string.Empty;  // Asset：地址后缀。同上
            public bool IsPrefab;                    // Asset：预制体，否则是图片
            public bool HasDelay;                    // Asset：允许「名称|延迟」
            public string PrefabTitle;               // States：配套的预制体字段
        }

        private sealed class Run
        {
            private readonly DialogueDatabase _database;
            private readonly SerializedObject _manager;
            private readonly ICollection<string> _ignored;
            private readonly Dictionary<string, FFieldRule> _rules = new Dictionary<string, FFieldRule>();
            private readonly Dictionary<string, string> _addresses;
            private readonly HashSet<string> _audioKeys = CollectAudioKeys();
            private readonly Dictionary<string, HashSet<string>> _statesByAddress = new Dictionary<string, HashSet<string>>();
            private readonly Dictionary<string, string> _suggestions = new Dictionary<string, string>();
            private readonly List<VnStoryIssue> _issues = new List<VnStoryIssue>();

            private Conversation _conversation;
            private DialogueEntry _entry;
            private bool _isLinkedFromOutside;   // 有别的会话的链接流进当前会话

            public Run(DialogueDatabase database, VnStoryManager manager, ICollection<string> ignored)
            {
                _database = database;
                _manager = new SerializedObject(manager);
                _ignored = ignored ?? Array.Empty<string>();
                _addresses = CollectAddresses?.Invoke();

                Add("backgroundFieldTitle", new FFieldRule { Format = EFieldFormat.Asset, Folder = Text("backgroundAddressableFolder"), Extension = Text("backgroundAddressableExtension") });
                Add("backgroundFadeDurationFieldTitle", new FFieldRule { Format = EFieldFormat.Number });
                Add("dialogueTypewriterSpeedFieldTitle", new FFieldRule { Format = EFieldFormat.Number });
                Add("conversationResponseButtonVariableIsReadFieldTitle", new FFieldRule { Format = EFieldFormat.Other });
                Add("dialogueHeadFieldTitle", new FFieldRule { Format = EFieldFormat.Asset, Folder = Text("dialogueHeadAddressableFolder"), Extension = Text("dialogueHeadExtension") });
                Add("dialogueHeadPrefabFieldTitle", new FFieldRule { Format = EFieldFormat.Asset, IsPrefab = true, HasDelay = true, Folder = Text("dialogueHeadPrefabAddressableFolder"), Extension = Text("dialogueHeadPrefabExtension") });
                Add("dialogueHeadAnimFieldTitle", new FFieldRule { Format = EFieldFormat.States, PrefabTitle = Text("dialogueHeadPrefabFieldTitle") });
                foreach (var kind in new[] { "actor", "effect" })
                {
                    foreach (var title in Texts(kind + "FieldTitle"))
                        Add(title, EFieldFormat.Asset, r => { r.IsPrefab = r.HasDelay = true; r.Folder = Text(kind + "AddressableFolder"); r.Extension = Text(kind + "AddressableExtension"); });
                    foreach (var part in new[] { "Pos", "Rotate", "Scale" })
                        foreach (var title in Texts(kind + part + "FieldTitle")) Add(title, EFieldFormat.Numbers);
                    var prefabs = Texts(kind + "FieldTitle");
                    var anims = Texts(kind + "AnimFieldTitle");
                    for (int i = 0; i < anims.Count; i++)
                    {
                        string prefab = i < prefabs.Count ? prefabs[i] : null;
                        Add(anims[i], EFieldFormat.States, r => r.PrefabTitle = prefab);
                    }
                }
                foreach (var name in new[] { "audioBGMFieldTitle", "audioAmbientFieldTitle", "audioSfxFieldTitle", "audioVoiceFieldTitle" })
                    foreach (var title in Texts(name)) Add(title, EFieldFormat.Audio);
            }

            public List<VnStoryIssue> Execute()
            {
                var variables = new HashSet<string>(_database.variables.Select(v => DialogueLua.StringToTableIndex(v.Name)));
                var linked = new HashSet<(int, int)>();
                var linkedFromOutside = new HashSet<int>();
                foreach (var conversation in _database.conversations)
                    foreach (var entry in conversation.dialogueEntries)
                        foreach (var link in entry.outgoingLinks)
                        {
                            linked.Add((link.destinationConversationID, link.destinationDialogueID));
                            if (link.destinationConversationID != conversation.id) linkedFromOutside.Add(link.destinationConversationID);
                        }

                foreach (var conversation in _database.conversations)
                {
                    _conversation = conversation;
                    _isLinkedFromOutside = linkedFromOutside.Contains(conversation.id);
                    foreach (var entry in conversation.dialogueEntries)
                    {
                        _entry = entry;
                        foreach (var field in entry.fields) CheckField(field);
                        foreach (var link in entry.outgoingLinks)
                        {
                            var target = _database.GetConversation(link.destinationConversationID);
                            if (target == null || target.GetDialogueEntry(link.destinationDialogueID) == null)
                                Report(null, Fmt("链接指向不存在的节点（会话 {0}，节点 {1}）", link.destinationConversationID, link.destinationDialogueID));
                        }
                        if (entry.id != 0 && !linked.Contains((conversation.id, entry.id)))
                            Report(null, Tr("没有任何链接指向这个节点，永远播不到"));
                        CheckVariables(entry.conditionsString, "Conditions", variables);
                        CheckVariables(entry.userScript, "Script", variables);
                    }
                }
                return _issues;
            }

            #region 规则
            private void CheckField(Field field)
            {
                if (field == null || string.IsNullOrEmpty(field.title)) return;
                if (!_rules.TryGetValue(field.title, out var rule))
                {
                    if (field.type != FieldType.Localization && !BuiltInTitles.Contains(field.title) && !_ignored.Contains(field.title)) CheckUnknownTitle(field.title);
                    return;
                }
                if (string.IsNullOrEmpty(field.value)) return;   // 写空值是“清掉 / 停下”的正常用法

                var parts = field.value.Split('|');
                switch (rule.Format)
                {
                    case EFieldFormat.Asset:
                        CheckAsset(field.title, rule, parts[0]);
                        CheckNumbers(field.title, parts, 1, rule.HasDelay ? 2 : 1);
                        break;
                    case EFieldFormat.Numbers: CheckNumbers(field.title, parts, 0, 4); break;
                    case EFieldFormat.Number: CheckNumbers(field.title, parts, 0, 1); break;
                    case EFieldFormat.States: CheckStates(field.title, rule, parts); break;
                    case EFieldFormat.Audio:
                        if (parts[0].Length == 0) Report(field.title, Tr("缺少音频 Key，这一条不会播放"));
                        else if (_audioKeys != null && !_audioKeys.Contains(parts[0])) Report(field.title, Fmt("音频库里没有「{0}」", parts[0]));
                        CheckNumbers(field.title, parts, 1, 4);
                        break;
                }
            }

            // 名字写错的字段运行时完全没有提示，只是不生效。只报与已知标题很像的，免得把项目自定义的字段都报一遍
            private void CheckUnknownTitle(string title)
            {
                if (!_suggestions.TryGetValue(title, out var suggestion))
                {
                    // 允许差几个字随标题长短定，免得 BG 这类短标题把别的字段都当成写错
                    suggestion = _rules.Keys
                        .Select(known => (known, max: Mathf.Min(3, known.Length / 4), distance: IsSameWordLonger(title, known) ? 1 : Distance(title, known, 3)))
                        .Where(c => c.distance <= c.max).OrderBy(c => c.distance).ThenByDescending(c => c.known.Length).Select(c => c.known).FirstOrDefault();
                    _suggestions[title] = suggestion;
                }
                if (suggestion != null) Report(title, Fmt("管理器上没有这个字段标题，不会生效。是不是要写「{0}」？", suggestion));
            }

            // 已知标题后面接着写下去的同一个词：Actor1Pos → Actor1Position。大写开头的是新词（BackgroundMusic），不算
            private static bool IsSameWordLonger(string title, string known)
                => title.Length > known.Length && title.StartsWith(known, StringComparison.OrdinalIgnoreCase) && char.IsLower(title[known.Length]);

            private void CheckAsset(string title, FFieldRule rule, string assetName)
            {
                if (assetName.Length == 0) Report(title, Tr("没有写资源名称"));
                else if (!rule.IsPrefab && assetName == "nil") return;   // 图片写 nil 是“不换”
                else if (AssetPathOf(rule, assetName) == null) Report(title, Fmt("找不到资源「{0}」", AddressOf(rule, assetName)));
            }

            private void CheckNumbers(string title, string[] parts, int first, int max)
            {
                if (parts.Length > max) Report(title, Fmt("最多写 {0} 段，写了 {1} 段，多出来的不生效", max, parts.Length));
                for (int i = first; i < Mathf.Min(parts.Length, max); i++)
                {
                    if (string.IsNullOrWhiteSpace(parts[i])) continue;   // 留空 = 用默认值
                    if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                        Report(title, Fmt("第 {0} 段「{1}」不是数字", i + 1, parts[i]));
                }
            }

            private void CheckStates(string title, FFieldRule rule, string[] states)
            {
                if (string.IsNullOrEmpty(rule.PrefabTitle) || !_rules.TryGetValue(rule.PrefabTitle, out var prefabRule)) return;

                // 这句写了预制体就查它；只写动画的，换的是场上那个，按本会话在这个槽位用过的都算。
                // 能从别的会话流进来的，场上可能是上一段留下的，不下结论
                var own = Field.LookupValue(_entry.fields, rule.PrefabTitle);
                if (string.IsNullOrEmpty(own) && _isLinkedFromOutside) return;
                var candidates = !string.IsNullOrEmpty(own)
                    ? new[] { own }
                    : _conversation.dialogueEntries.Select(e => Field.LookupValue(e.fields, rule.PrefabTitle)).Where(v => !string.IsNullOrEmpty(v));
                HashSet<string> available = null;
                foreach (var value in candidates)
                {
                    var known = StatesOf(prefabRule, value.Split('|')[0]);
                    if (known == null) return;   // 有查不了的（资源缺失、没挂动画组件），不下结论
                    (available = available ?? new HashSet<string>()).UnionWith(known);
                }
                if (available == null) return;   // 本会话没写过预制体，场上的是上一段留下来的
                foreach (var state in states)
                    if (state.Length > 0 && !available.Contains(state))
                        Report(title, Fmt("预制体上没有动画状态「{0}」，有的是：{1}", state, available.Count > 0 ? string.Join("、", available) : "—"));
            }

            private void CheckVariables(string lua, string source, HashSet<string> variables)
            {
                if (string.IsNullOrEmpty(lua)) return;
                foreach (Match match in VariablePattern.Matches(lua))
                {
                    // Lua 里的变量名是转换过的（空格与符号变成下划线），脚本里要照转换后的写
                    var written = match.Groups[1].Value;
                    if (variables.Contains(written) || BuiltInVariables.Contains(written)) continue;
                    var index = DialogueLua.StringToTableIndex(written);
                    Report(source, variables.Contains(index)
                        ? Fmt("变量「{0}」在脚本里要写成「{1}」，否则取不到", written, index)
                        : Fmt("用了剧情库里没有声明的变量「{0}」", written));
                }
            }
            #endregion

            #region 取数
            private void Report(string fieldTitle, string message) => _issues.Add(new VnStoryIssue(_conversation, _entry, fieldTitle, message));

            private string Text(string property) => _manager.FindProperty(property)?.stringValue ?? string.Empty;

            private List<string> Texts(string property)
            {
                var result = new List<string>();
                var array = _manager.FindProperty(property);
                if (array != null) for (int i = 0; i < array.arraySize; i++) result.Add(array.GetArrayElementAtIndex(i).stringValue);
                return result;
            }

            private void Add(string titleProperty, FFieldRule rule)
            {
                var title = Text(titleProperty);
                if (title.Length > 0) _rules[title] = rule;
            }

            private void Add(string title, EFieldFormat format, Action<FFieldRule> setup = null)
            {
                if (string.IsNullOrEmpty(title)) return;
                var rule = new FFieldRule { Format = format };
                setup?.Invoke(rule);
                _rules[title] = rule;
            }

            // 没用 Addressables 时，剧本里写的就是 Resources 路径，不加前后缀
            private string AddressOf(FFieldRule rule, string assetName) => _addresses != null ? rule.Folder + assetName + rule.Extension : assetName;

            // 找不到时返回 null
            private string AssetPathOf(FFieldRule rule, string assetName)
            {
                string address = AddressOf(rule, assetName);
                if (_addresses != null) return _addresses.TryGetValue(address, out var path) ? path : null;

                // 与运行时的 DirectAssetLoader 一致：去掉最后一段的扩展名，按类型取
                int dot = address.LastIndexOf('.');
                if (dot > address.LastIndexOf('/')) address = address.Substring(0, dot);
                var asset = rule.IsPrefab ? (UnityEngine.Object)Resources.Load<GameObject>(address) : Resources.Load<Sprite>(address);
                return asset ? AssetDatabase.GetAssetPath(asset) : null;
            }

            // 预制体上动画播放器配的状态名。读不到时返回 null；根物体没挂 VnActorAnimator 的，动画字段本来就不生效，返回空表
            private HashSet<string> StatesOf(FFieldRule rule, string assetName)
            {
                var path = AssetPathOf(rule, assetName);
                if (path == null) return null;
                if (_statesByAddress.TryGetValue(path, out var states)) return states;

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var actor = prefab ? prefab.GetComponent<VnActorAnimator>() : null;
                if (prefab && !actor) return _statesByAddress[path] = new HashSet<string>();
                var animator = actor ? new SerializedObject(actor).FindProperty("actorAnimator").objectReferenceValue as AnimatorBase : null;
                if (!animator && prefab) animator = prefab.GetComponentInChildren<AnimatorBase>(true);
                if (animator)
                {
                    // 三个后端的状态表类型不同，但类型名都以 StateData 结尾、状态名都叫 stateName。后端没启用时没有这张表，保持 null
                    var property = new SerializedObject(animator).GetIterator();
                    while (property.Next(true))
                    {
                        if (property.isArray && property.arrayElementType.EndsWith("StateData", StringComparison.Ordinal)) states = states ?? new HashSet<string>();
                        else if (property.name == "stateName" && property.propertyType == SerializedPropertyType.String) states?.Add(property.stringValue);
                    }
                }
                return _statesByAddress[path] = states;
            }

            // 项目里全部 Fs 音频库的 Key。没接 Fs、或一个音频库都没有时返回 null，不查
            private static HashSet<string> CollectAudioKeys()
            {
#if VNS_FS_GAMEFRAMEWORK
                HashSet<string> keys = null;
                foreach (var guid in AssetDatabase.FindAssets("t:ScriptableObject"))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                    if (type == null || !typeof(Fs.GameFramework.Common.AudioSystem.AudioLibraryBase).IsAssignableFrom(type)) continue;
                    var library = AssetDatabase.LoadAssetAtPath<Fs.GameFramework.Common.AudioSystem.AudioLibraryBase>(path);
                    if (!library) continue;
                    keys = keys ?? new HashSet<string>();
                    foreach (var group in library.GetAudioGroups())
                        foreach (var entry in group.GetEntries()) keys.Add(entry.Key);
                }
                return keys;
#else
                return null;
#endif
            }

            // 编辑距离，不分大小写；超过 max 时返回 max + 1
            private static int Distance(string a, string b, int max)
            {
                if (Mathf.Abs(a.Length - b.Length) > max) return max + 1;
                a = a.ToLowerInvariant();
                b = b.ToLowerInvariant();
                var previous = new int[b.Length + 1];
                var current = new int[b.Length + 1];
                for (int j = 0; j <= b.Length; j++) previous[j] = j;
                for (int i = 1; i <= a.Length; i++)
                {
                    current[0] = i;
                    for (int j = 1; j <= b.Length; j++)
                        current[j] = Mathf.Min(Mathf.Min(current[j - 1], previous[j]) + 1, previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                    (previous, current) = (current, previous);
                }
                return Mathf.Min(previous[b.Length], max + 1);
            }
            #endregion
        }
    }
}
