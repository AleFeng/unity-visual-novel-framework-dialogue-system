using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Ale.VnFramework
{
    /// <summary>
    /// 对话历史面板：列出 <see cref="VnStoryManager.Backlog"/>，可滚动回看、重听语音。
    /// 挂在面板的根物体上，默认不激活；打开与关闭就是激活与停用这个物体。
    ///
    /// <para><b>打开期间暂停剧情</b>（<see cref="VnStoryManager.Pause"/>），关闭时继续。
    /// 暂停会关掉对话画布的射线投射器，所以面板要有自己的 Canvas 与 GraphicRaycaster 才点得到。</para>
    ///
    /// <para>打开期间占着焦点：键盘、手柄按上下逐句移动，“确认”重听那一句，“取消”关闭，关闭后焦点还给原来的物体。</para>
    ///
    /// <para>不绑任何按键：样例用 <c>VnPlaybackButton</c> 打开，滚轮或键盘由宿主接到
    /// <see cref="Open"/> / <see cref="Close"/>。</para>
    /// </summary>
    // 早于 EventSystem（-1000），理由同 VnPlaybackSelectable
    [DefaultExecutionOrder(-1100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas), typeof(GraphicRaycaster))]
    public class VnBacklogPanel : MonoBehaviour, IMoveHandler, ISubmitHandler, ICancelHandler
    {
        [Tooltip("滚动列表。内容物体上要有纵向布局与自适应高度（VerticalLayoutGroup + ContentSizeFitter）。")]
        [SerializeField] private ScrollRect scrollRect;
        [Tooltip("条目模板。放在滚动内容下面，运行时会被藏起来，按它复制。")]
        [SerializeField] private VnBacklogItem itemTemplate;

        // shortcut: 每句一个物体，不做虚拟滚动（台词有长有短，定高列表用不上）；历史上限调到上千条、打开明显卡顿时再换
        private readonly List<VnBacklogItem> _items = new List<VnBacklogItem>();
        // 正在重听的语音 Key
        private readonly List<string> _replayingKeys = new List<string>();
        private Coroutine _replayRoutine;
        // 剧情是不是由本面板暂停的。宿主自己先暂停了的话，关闭时不替它继续
        private bool _hasPausedStory;
        // 打开时订阅的那个管理器，关闭时向它退订
        private VnStoryManager _manager;
        // 键盘、手柄移到了第几条。-1 = 还没动过，不显示
        private int _cursor = -1;
        private int _count;
        // 打开前占着焦点的物体
        private GameObject _selectedBefore;

        /// <summary>面板是否开着。</summary>
        public bool IsOpen => gameObject.activeSelf;

        /// <summary>
        /// 打开并滚到最新一句，剧情暂停。已经开着时只刷新内容。
        /// <para>没有演出、对话界面还在淡入、正在收场或有黑幕转场时不响应：那时面板要么看不见、要么点不到，
        /// 却会把剧情停在半路。</para>
        /// </summary>
        public void Open()
        {
            var manager = VnStoryManager.Instance;
            if (!manager || !manager.IsStoryUiReady) return;

            if (!IsOpen)
            {
                _manager = manager;
                manager.StoryClosing += Close;
                _hasPausedStory = !manager.IsPaused;
                if (_hasPausedStory) manager.Pause();
                gameObject.SetActive(true);
                _selectedBefore = VnUiFocus.Take(gameObject);
            }
            Rebuild(manager.Backlog.Entries);
        }

        /// <summary>关闭，剧情从原处继续。</summary>
        public void Close() => gameObject.SetActive(false);

        /// <summary>切换开关。</summary>
        public void Toggle()
        {
            if (IsOpen) Close(); else Open();
        }

        /// <summary>重听一句的语音。先停掉正在重听的那句。</summary>
        public void PlayVoices(VnBacklogEntry entry)
        {
            StopReplay();
            if (entry != null && entry.Voices.Count > 0) _replayRoutine = StartCoroutine(ReplayRoutine(entry.Voices));
        }

        private void Rebuild(IReadOnlyList<VnBacklogEntry> entries)
        {
            itemTemplate.gameObject.SetActive(false);
            for (int i = 0; i < entries.Count; i++)
            {
                if (i == _items.Count) _items.Add(Instantiate(itemTemplate, itemTemplate.transform.parent));
                _items[i].gameObject.SetActive(true);
                _items[i].Bind(this, entries[i]);
            }
            for (int i = entries.Count; i < _items.Count; i++) _items[i].gameObject.SetActive(false);
            _count = entries.Count;
            _cursor = -1;

            // 高度要等布局算完才有，不先算的话会停在中间
            LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.content);
            scrollRect.verticalNormalizedPosition = 0f;
            scrollRect.velocity = Vector2.zero;
        }

        // 剧本给几条语音配了先后的延迟，重听时照样错开；最早那条不必再等。用真实时间：剧情暂停中也要能听
        private IEnumerator ReplayRoutine(IReadOnlyList<FVnBacklogVoice> voices)
        {
            var remaining = new List<FVnBacklogVoice>(voices);
            remaining.Sort((a, b) => a.Delay.CompareTo(b.Delay));
            float played = remaining[0].Delay;
            foreach (var voice in remaining)
            {
                if (voice.Delay > played) yield return new WaitForSecondsRealtime(voice.Delay - played);
                played = voice.Delay;
                VnStoryAudio.Play(EVnAudioCategory.Voice, voice.Key, voice.Volume, voice.Pitch);
                _replayingKeys.Add(voice.Key);
            }
        }

        private void StopReplay()
        {
            if (_replayRoutine != null) StopCoroutine(_replayRoutine);
            _replayRoutine = null;
            // 按 Key 停：重听的恰好是当前这一行时，它被暂停的那条也会一起停掉，继续后这一行不再有语音
            foreach (var key in _replayingKeys) VnStoryAudio.Stop(EVnAudioCategory.Voice, key);
            _replayingKeys.Clear();
        }

        /// <summary>上下移到相邻的一句，并滚到看得见的地方。第一次按时落在最新一句上。</summary>
        public void OnMove(AxisEventData eventData)
        {
            int step = eventData.moveDir == MoveDirection.Up ? -1 : eventData.moveDir == MoveDirection.Down ? 1 : 0;
            if (step == 0 || _count == 0) return;

            int next = _cursor < 0 ? _count - 1 : Mathf.Clamp(_cursor + step, 0, _count - 1);
            if (_cursor >= 0) _items[_cursor].SetCursor(false);
            _cursor = next;
            _items[_cursor].SetCursor(true);
            ScrollTo((RectTransform)_items[_cursor].transform);
        }

        /// <summary>重听移到的那一句。</summary>
        public void OnSubmit(BaseEventData eventData)
        {
            if (_cursor >= 0) PlayVoices(_items[_cursor].Entry);
        }

        /// <inheritdoc/>
        public void OnCancel(BaseEventData eventData) => Close();

        private void ScrollTo(RectTransform item)
        {
            var viewport = scrollRect.viewport ? scrollRect.viewport : (RectTransform)scrollRect.transform;
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, item);
            var rect = viewport.rect;
            // 比可视区还高的一条以顶端为准
            float offset = bounds.max.y > rect.yMax || bounds.size.y > rect.height ? rect.yMax - bounds.max.y
                : bounds.min.y < rect.yMin ? rect.yMin - bounds.min.y : 0f;
            if (Mathf.Approximately(offset, 0f)) return;
            scrollRect.velocity = Vector2.zero;
            scrollRect.content.localPosition += new Vector3(0f, offset, 0f);
        }

        private void LateUpdate() => VnUiFocus.TryKeep(gameObject);

        private void Update()
        {
            VnUiFocus.TryKeep(gameObject);

            // 宿主在面板开着时关掉自己的暂停菜单，会把剧情一起放开。面板还盖着，接着停住
            if (!_manager || _manager.IsPaused) return;
            _manager.Pause();
            _hasPausedStory = true;
        }

        private void OnDisable()
        {
            if (_manager) _manager.StoryClosing -= Close;
            _manager = null;
            VnUiFocus.GiveBack(gameObject, _selectedBefore);
            _selectedBefore = null;
            StopReplay();
            if (!_hasPausedStory) return;
            _hasPausedStory = false;
            if (!VnStoryManager.IsQuitting && VnStoryManager.Instance) VnStoryManager.Instance.Resume();
        }
    }
}
