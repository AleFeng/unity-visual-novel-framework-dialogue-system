using System;
using System.Collections.Generic;
using System.Reflection;
using Ale.AnimSimulatorSystem;
using Ale.Toolkit.Runtime;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Ale.VnFramework.Tests
{
    /// <summary>
    /// 播放模式用例的最小演出环境：Dialogue System、<see cref="VnStoryManager"/> 与 <see cref="VnStoryPlayer"/>，
    /// 对话 UI、资源加载器与音频后端都是假的，不依赖任何场景、预制体或样例。
    /// </summary>
    internal sealed class VnTestRig : IDisposable
    {
        private static int s_nextDatabaseId;

        private readonly GameObject _root;
        private readonly GameObject _playerObject;
        private readonly IAssetLoader _originalLoader;
        private readonly IVnAudioBackend _originalAudio;
        private readonly DialogueDatabase _database;

        public readonly VnStoryManager Manager;
        public readonly VnStoryPlayer Player;
        public readonly CanvasGroup UiGroup;
        public readonly CanvasGroup MaskGroup;
        public readonly SpriteRenderer Background;
        public readonly FakeDialogueUi Ui;
        public readonly FakeAssets Assets = new FakeAssets();
        public readonly FakeAudio Audio = new FakeAudio();

        /// <param name="conversations">剧情库。用 <see cref="Conversation"/> 造。</param>
        public VnTestRig(params Conversation[] conversations)
        {
            _originalLoader = ToolkitAssets.Loader;
            _originalAudio = VnStoryAudio.IsAvailable ? VnStoryAudio.Backend : null;
            ToolkitAssets.Loader = Assets;
            VnStoryAudio.Backend = Audio;

            _database = ScriptableObject.CreateInstance<DialogueDatabase>();
            _database.name = "VnTest" + s_nextDatabaseId++;
            var template = Template.FromDefault();
            _database.actors.Add(template.CreateActor(1, "Player", true));
            _database.actors.Add(template.CreateActor(2, "Npc", false));
            _database.actors.Add(template.CreateActor(3, "Npc2", false));
            _database.conversations.AddRange(conversations);

            // 先不激活：所有配置写好之后 Awake 才跑
            _root = new GameObject("VnTestRig");
            _root.SetActive(false);
            UiGroup = Child<CanvasGroup>("Ui");
            MaskGroup = Child<CanvasGroup>("Mask");
            Background = Child<SpriteRenderer>("BackgroundCurrent");

            var controller = _root.AddComponent<DialogueSystemController>();
            controller.initialDatabase = _database;
            controller.dontDestroyOnLoad = false;
            controller.preloadResources = false;
            controller.warmUpConversationController = DialogueSystemController.WarmUpMode.Off;
            controller.includeSimStatus = true;
            controller.displaySettings.subtitleSettings.continueButton = DisplaySettings.SubtitleSettings.ContinueButtonMode.Always;

            Manager = _root.AddComponent<VnStoryManager>();
            Set("uiCanvasGroup", UiGroup);
            Set("srBackgroundCurrent", Background);
            Set("srBackgroundLast", Child<SpriteRenderer>("BackgroundLast"));

            Ui = Child<FakeDialogueUi>("DialogueUi");
            _root.SetActive(true);
            controller.dialogueUI = Ui;

            _playerObject = new GameObject("VnTestPlayer");
            Player = _playerObject.AddComponent<VnStoryPlayer>();
        }

        public static bool IsActive => DialogueManager.isConversationActive;

        /// <summary>正在播的会话名；没有对话在进行时为 null。</summary>
        public static string Playing => IsActive ? DialogueManager.lastConversationStarted : null;

        /// <summary>黑幕默认不配，要测的用例自己打开。</summary>
        public void UseScreenMask(float timeout)
        {
            Set("screenMaskCanvasGroup", MaskGroup);
            Set("screenMaskTimeout", timeout);
        }

        /// <summary>等价于玩家点一次「继续」。</summary>
        public void Continue() => _root.BroadcastMessage("OnConversationContinueAll", SendMessageOptions.DontRequireReceiver);

        public void Set(string field, object value) => FieldOf(field).SetValue(Manager, value);

        public T Get<T>(string field) => (T)FieldOf(field).GetValue(Manager);

        private static FieldInfo FieldOf(string name)
            => typeof(VnStoryManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
               ?? throw new MissingFieldException(nameof(VnStoryManager), name);

        private T Child<T>(string name) where T : Component
        {
            var child = new GameObject(name);
            child.transform.SetParent(_root.transform, false);
            return child.AddComponent<T>();
        }

        public void Dispose()
        {
            Object.DestroyImmediate(_playerObject);
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_database);
            ToolkitAssets.Loader = _originalLoader;
            VnStoryAudio.Backend = _originalAudio;
        }

        /// <summary>造一段直线会话，节点编号从 1 起。</summary>
        /// <param name="lines">每行的演出字段，按「字段名, 值」成对给；没有字段的行给空数组。</param>
        public static Conversation Conversation(int id, string title, params string[][] lines)
        {
            var template = Template.FromDefault();
            var conversation = template.CreateConversation(id, title);
            conversation.ActorID = 1;
            conversation.ConversantID = 2;
            for (int i = 0; i <= lines.Length; i++)
            {
                var entry = template.CreateDialogueEntry(i, id, i == 0 ? "START" : "Line" + i);
                entry.ActorID = 2;
                entry.ConversantID = 1;
                if (i > 0)
                {
                    entry.DialogueText = title + i;
                    for (int f = 0; f < lines[i - 1].Length; f += 2)
                        Field.SetValue(entry.fields, lines[i - 1][f], lines[i - 1][f + 1]);
                }
                if (i < lines.Length) entry.outgoingLinks.Add(new Link(id, i, id, i + 1));
                conversation.dialogueEntries.Add(entry);
            }
            return conversation;
        }

        public static string[] Line(params string[] fields) => fields;

        /// <summary>一句台词 → 两个选项 → 汇合到最后一句。节点编号：1 = 开头，2 / 3 = 选项，4 = 结尾。</summary>
        public static Conversation Choice(int id, string title)
        {
            var conversation = Conversation(id, title, Line(), Line(), Line(), Line());
            var entries = conversation.dialogueEntries;
            for (int i = 1; i <= 3; i++) entries[i].outgoingLinks.Clear();
            for (int i = 2; i <= 3; i++)
            {
                entries[i].ActorID = 1;
                entries[i].ConversantID = 2;
                entries[i].DialogueText = title + "-Option" + (i - 1);
                entries[1].outgoingLinks.Add(new Link(id, 1, id, i));
                entries[i].outgoingLinks.Add(new Link(id, i, id, 4));
            }
            entries[4].DialogueText = title + "-End";
            return conversation;
        }

        /// <summary>等价于玩家点选项菜单里的第几项（从 0 起）。</summary>
        public void Choose(int index) => DialogueManager.conversationView.SelectResponse(
            new SelectedResponseEventArgs(DialogueManager.currentConversationState.pcResponses[index]));
    }

    /// <summary>只有时长、没有画面的动画后端：任何状态名都认，每条动画都是 2 秒。</summary>
    internal sealed class FakeAnimator : AnimatorBase
    {
        public float Alpha = 1f;
        public float FadeDuration { set => animFadeDuration = value; }
        public bool IsDisplayOnInit { set => isDisplayOnInit = value; }
        /// <summary>照 Unity 动画后端的做法：透明度另外写到自己或最近的父级的 CanvasGroup 上，第一次写时认定。</summary>
        public bool WritesCanvasGroup;
        private CanvasGroup _canvasGroup;
        /// <summary>起播过的动画名，按时间顺序。</summary>
        public readonly List<string> Played = new List<string>();

        /// <summary>渲染器在子物体上：淡出后会被停用。不设就在自己身上。</summary>
        public Transform SubRenderer;
        /// <summary>动画被停掉时当场触发，好比动画后端自己的事件。</summary>
        public Action OnStopped;

        protected override Component ResolveDefaultRenderer() => SubRenderer ? SubRenderer : transform;
        protected override void StopAnimOnRenderer(Component rendererParam, int trackIndex, AnimData resumeAnimData) => OnStopped?.Invoke();
        protected override IEnumerable<FAnimStateData> EnumerateStateDatas()
        {
            foreach (var state in new[] { "idle", "smile" })
                yield return new FAnimStateData { stateName = state, animDatas = new[] { new AnimData(state, 10, true, false, 1f, 0f) } };
        }
        protected override bool PlayAnimOnRenderer(Component rendererParam, AnimData animData, int trackIndex)
        {
            Played.Add(animData.ResolveAnimName());
            return true;
        }
        protected override float GetAnimDuration(Component rendererParam, string animName) => 2f;
        protected override float GetRendererAlpha(Component rendererParam) => Alpha;
        protected override void SetRendererAlpha(Component rendererParam, float alpha)
        {
            Alpha = alpha;
            if (!WritesCanvasGroup) return;
            if (!_canvasGroup) _canvasGroup = GetComponentInParent<CanvasGroup>(true);
            if (_canvasGroup) _canvasGroup.alpha = alpha;
        }

        /// <summary>给物体挂上角色组件并接好本后端。物体应处于未激活状态。</summary>
        public static VnActorAnimator AddActor(GameObject go, out FakeAnimator animator)
        {
            animator = go.AddComponent<FakeAnimator>();
            var actor = go.AddComponent<VnActorAnimator>();
            typeof(VnActorAnimator).GetField("actorAnimator", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(actor, animator);
            return actor;
        }
    }

    /// <summary>只记下显示过哪些台词的对话 UI。</summary>
    internal sealed class FakeDialogueUi : MonoBehaviour, IDialogueUI
    {
        public readonly List<string> Shown = new List<string>();
#pragma warning disable 67
        public event EventHandler<SelectedResponseEventArgs> SelectedResponseHandler;
#pragma warning restore 67
        public void Open() { }
        public void Close() { }
        public void ShowSubtitle(Subtitle subtitle) => Shown.Add(subtitle.formattedText.text);
        public void HideSubtitle(Subtitle subtitle) { }
        public void ShowResponses(Subtitle subtitle, Response[] responses, float timeout) { }
        public void HideResponses() { }
        public void ShowQTEIndicator(int index) { }
        public void HideQTEIndicator(int index) { }
        public void ShowAlert(string message, float duration) { }
        public void HideAlert() { }
    }

    /// <summary>记录调用的音频后端。</summary>
    internal sealed class FakeAudio : IVnAudioBackend, IVnAudioPlaybackInfo, IVnAudioHostMusic
    {
        /// <summary>按时间顺序的「动作 Key」，如 <c>play voice1</c>、<c>channel bgm1</c>、<c>stop voice1</c>。</summary>
        public readonly List<string> Calls = new List<string>();
        public readonly Dictionary<string, float> Pitch = new Dictionary<string, float>();

        /// <summary>对场景音乐的调用，按时间顺序：<c>pause</c> / <c>resume</c>。</summary>
        public readonly List<string> HostMusic = new List<string>();
        public void PauseHostMusic() => HostMusic.Add("pause");
        public void ResumeHostMusic() => HostMusic.Add("resume");

        /// <summary>各通道正在放的 Key。用例可以自己移除一条，表示它响完了。</summary>
        public readonly Dictionary<string, string> Channels = new Dictionary<string, string>();

        public void PlayWithChannel(EVnAudioCategory category, string channelName, string audioKey, float volume, float pitch)
        {
            Calls.Add("channel " + audioKey);
            Channels[channelName] = audioKey;
        }
        public void StopWithChannel(EVnAudioCategory category, string channelName)
        {
            Calls.Add("stopchannel " + channelName);
            Channels.Remove(channelName);
        }
        public void Play(EVnAudioCategory category, string audioKey, float volume, float pitch)
        {
            Calls.Add("play " + audioKey);
            Pitch[audioKey] = pitch;
        }
        public void Stop(EVnAudioCategory category, string audioKey) => Calls.Add("stop " + audioKey);
        public bool IsPlaying(EVnAudioCategory category, string audioKey) => Channels.ContainsValue(audioKey);
        public void SetPlaybackRate(EVnAudioCategory category, string audioKey, float rate) => Pitch[audioKey] = rate;
    }

    /// <summary>可控的资源加载器：记引用计数；<see cref="IsManual"/> 时由用例决定何时加载完。</summary>
    internal sealed class FakeAssets : IAssetLoader
    {
        /// <summary>地址里含有这个键就返回对应资源（地址带文件夹与扩展名，用例只关心名字）。</summary>
        public readonly Dictionary<string, Object> Available = new Dictionary<string, Object>();
        public readonly Dictionary<string, int> RefCounts = new Dictionary<string, int>();
        public bool IsManual;

        private readonly List<KeyValuePair<string, Action>> _pending = new List<KeyValuePair<string, Action>>();

        public int RefCount(string name)
        {
            int total = 0;
            foreach (var kv in RefCounts) if (kv.Key.Contains(name)) total += kv.Value;
            return total;
        }

        /// <summary>让所有（或名字匹配的）在途加载完成。</summary>
        public void CompletePending(string name = "")
        {
            foreach (var kv in _pending.FindAll(p => p.Key.Contains(name)))
            {
                _pending.Remove(kv);
                kv.Value();
            }
        }

        public void LoadByAddress<T>(string address, GameObject owner, Action<T> onLoaded) where T : Object
        {
            Action finish = () =>
            {
                T asset = null;
                foreach (var kv in Available) if (address.Contains(kv.Key)) asset = kv.Value as T;
                if (asset) RefCounts[address] = (RefCounts.TryGetValue(address, out var count) ? count : 0) + 1;
                onLoaded(asset);
            };
            if (IsManual) _pending.Add(new KeyValuePair<string, Action>(address, finish));
            else finish();
        }

        public void ReleaseAddress(string address) => RefCounts[address]--;

        public void Load<T>(AttributeValue value, int index, GameObject owner, Action<T> onLoaded) where T : Object => throw new NotSupportedException();
        public void Load<T>(Object liveRef, string address, GameObject owner, Action<T> onLoaded) where T : Object => throw new NotSupportedException();
        public void Release(GameObject owner) { }
    }
}
