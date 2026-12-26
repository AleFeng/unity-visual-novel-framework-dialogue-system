using System;
using System.Collections;
using PixelCrushers.DialogueSystem;
using UnityEngine;

namespace Ale.VnFramework
{
    /// <summary>台词播放速度档位。枚举值即倍率，别改数值——存档里存的就是它。</summary>
    public enum EVnPlaybackSpeedTier
    {
        /// <summary>1 倍速（默认）。</summary>
        X1 = 1,
        /// <summary>2 倍速。</summary>
        X2 = 2,
        /// <summary>3 倍速。</summary>
        X3 = 3,
    }

    /// <summary>快进状态。</summary>
    public enum EVnFastForwardState
    {
        /// <summary>未按住。</summary>
        Off,
        /// <summary>按住且生效。</summary>
        Active,

        /// <summary>
        /// 按住了，但已被「新对话停止」打断——<b>必须松开再按</b>才能重新生效。
        ///
        /// <para>用三态而不是一个 bool，是因为「按着却不生效」这个状态必须能被看见：
        /// 否则玩家一路按住会在每个未读行抖动式地一停一走，而日志里什么都看不出来。</para>
        /// </summary>
        Suppressed,
    }

    /// <summary>
    /// 演出播放控制：自动播放、播放速度档位、快进、新对话停止。
    ///
    /// <para><b>挂在 <see cref="VnStoryManager"/> 所在的那个 GameObject 上</b>（Dialogue Manager 根）。
    /// 选项菜单的通知是 Dialogue System 用 <c>BroadcastMessage</c> 发到该物体的，挂别处收不到；
    /// 其余通知走 <c>DialogueManager.instance</c> 的 C# 事件，与挂在哪无关。
    /// <see cref="Start"/> 里会检查并告警。</para>
    ///
    /// <para><b>本组件不绑任何按键。</b>本包不引用 Input System，而旧版 <c>UnityEngine.Input</c>
    /// 在启用了新输入系统的工程里直接抛异常。UI 按钮走 EventSystem（见 <c>VnPlaybackButton</c>），
    /// 键盘由宿主自行绑到这里的公开方法上。</para>
    /// </summary>
    [DisallowMultipleComponent]
    public class VnPlaybackController : MonoBehaviour
    {
        #region 配置

        [Header("自动播放")]
        [Tooltip("自动播放 默认是否开启。需求要求默认关闭。")]
        [SerializeField] private bool autoPlayDefaultOn;
        [Tooltip("自动播放 停留时长（秒）：本行演完之后再等多久推进下一句。快进时会按倍率压缩。")]
        [SerializeField] private float autoPlayDelay = 1.0f;
        [Tooltip("等待打字机起播的宽限时长（秒）。见 CorAutoAdvance 的说明，一般不用改。")]
        [SerializeField] private float typewriterStartGrace = 0.5f;

        [Header("播放速度")]
        [Tooltip("默认速度档位。只影响台词打字机（字速与标点停顿）。")]
        [SerializeField] private EVnPlaybackSpeedTier defaultSpeedTier = EVnPlaybackSpeedTier.X1;

        [Header("快进")]
        [Tooltip("快进倍率：默认 10 倍。作用于补间、延时、角色动画、粒子与语音。")]
        [SerializeField] private float fastForwardRate = 10.0f;
        [Tooltip("快进倍率 打字机：默认 30 倍。台词的快进速度可能跟 场景快进不匹配，需要独立调整)")]
        [SerializeField] private float fastForwardTypewriterRate = 30.0f;
        [Tooltip("新对话停止 默认是否开启。开启后，快进中遇到从未出现过的对话节点会中止快进。")]
        [SerializeField] private bool stopOnUnreadDefaultOn = true;

        #endregion

        #region 状态

        // 这三项运行时直接改的是上面的配置字段，先记下 Inspector 上的原值，开新游戏时写回
        private float _autoPlayDelayDefault;
        private float _fastForwardRateDefault;
        private float _fastForwardTypewriterRateDefault;

        private bool _autoPlay;
        private EVnPlaybackSpeedTier _speedTier;
        private EVnFastForwardState _fastForwardState;
        // 正在跳到下一个选项。它是快进的一种：状态同样是 Active，只是不用按住、每帧推进一句。快进一停就跟着清掉
        private bool _isSkipping;
        // 正在跳过整段剧情。跳过途中 _isSkipping 也为 true；一段播完、下一段还没开播的空当里只有它为 true
        private bool _isSkippingStory;
        private bool _stopOnUnread;

        private Coroutine _advanceRoutine;
        private bool _isResponseMenuOpen;
        private bool _isUiHidden;
        private bool _isStoryPaused;
        private bool _subscribed;

        /// <summary>自动播放开关。默认关闭。</summary>
        public bool AutoPlay
        {
            get => _autoPlay;
            set
            {
                if (_autoPlay == value) return;
                _autoPlay = value;
                RefreshAdvanceWatcher();
                RaiseStateChanged();
            }
        }

        /// <summary>台词播放速度档位。只影响打字机。</summary>
        public EVnPlaybackSpeedTier SpeedTier
        {
            get => _speedTier;
            set
            {
                if (_speedTier == value) return;
                _speedTier = value;
                ApplyRate();
                RaiseStateChanged();
            }
        }

        /// <summary>快进状态。只读；用 <see cref="BeginFastForward"/> / <see cref="EndFastForward"/> 改。</summary>
        public EVnFastForwardState FastForwardState => _fastForwardState;

        /// <summary>快进是否正在生效（<see cref="EVnFastForwardState.Active"/>）。</summary>
        public bool IsFastForwarding => _fastForwardState == EVnFastForwardState.Active;

        /// <summary>是否正在跳到下一个选项（<see cref="SkipToNextChoice"/>）。期间 <see cref="IsFastForwarding"/> 也为 true。</summary>
        public bool IsSkipping => _isSkipping;

        /// <summary>是否正在跳过整段剧情（<see cref="SkipStory"/>）。连播的段与段之间也为 true。</summary>
        public bool IsSkippingStory => _isSkippingStory;

        /// <summary>选项菜单是否正开着，等玩家选。</summary>
        public bool IsResponseMenuOpen => _isResponseMenuOpen;

        /// <summary>新对话停止开关。默认开启。</summary>
        public bool StopOnUnread
        {
            get => _stopOnUnread;
            set
            {
                if (_stopOnUnread == value) return;
                _stopOnUnread = value;
                RaiseStateChanged();
            }
        }

        /// <summary>快进倍率。作用于补间、延时、角色动画、粒子与语音，<b>不含打字机</b>。</summary>
        public float FastForwardRate
        {
            get => fastForwardRate;
            set { fastForwardRate = Mathf.Max(1f, value); ApplyRate(); }
        }

        /// <summary>快进时的打字机倍率（字速与标点停顿）。与 <see cref="FastForwardRate"/> 各自独立。</summary>
        public float FastForwardTypewriterRate
        {
            get => fastForwardTypewriterRate;
            set { fastForwardTypewriterRate = Mathf.Max(1f, value); ApplyRate(); }
        }

        /// <summary>自动播放的停留时长（秒）。</summary>
        public float AutoPlayDelay
        {
            get => autoPlayDelay;
            set => autoPlayDelay = Mathf.Max(0f, value);
        }

        /// <summary>任意状态变化时触发，供按钮刷新图标。</summary>
        public event Action StateChanged;

        /// <summary>快进被「新对话停止」打断时触发，供 UI 给个提示。</summary>
        public event Action FastForwardBlocked;

        #endregion

        #region 生命周期

        private void Awake()
        {
            _autoPlayDelayDefault = autoPlayDelay;
            _fastForwardRateDefault = fastForwardRate;
            _fastForwardTypewriterRateDefault = fastForwardTypewriterRate;

            _autoPlay = autoPlayDefaultOn;
            _speedTier = defaultSpeedTier;
            _stopOnUnread = stopOnUnreadDefaultOn;
            _fastForwardState = EVnFastForwardState.Off;
        }

        private void Start()
        {
            if (DialogueManager.hasInstance && DialogueManager.instance.gameObject != gameObject)
            {
                Debug.LogWarning("剧情演出 >> VnPlaybackController 没有挂在 Dialogue Manager 所在的物体上。" +
                                 "选项菜单的通知是 BroadcastMessage 发到那个物体的，挂在别处会收不到，" +
                                 "表现为「选项菜单弹出时快进不会自动停」。其余功能不受影响。");
            }

            Subscribe();
            ApplyRate();
        }

        private void OnEnable()
        {
            // Start 之前 DialogueManager 未必就绪，故订阅动作放在 Start；这里只补 OnDisable 之后的重订阅。
            if (_subscribed || !DialogueManager.hasInstance) return;
            Subscribe();
            // 禁用时停掉了自动推进，当前这一行要接着盯
            RefreshAdvanceWatcher();
        }

        private void OnDisable()
        {
            Unsubscribe();
            StopAdvanceRoutine();
            // 组件被禁用时按住的快进必须收回：否则 IPointerUp 永远收不到，倍率会一直卡着。
            ForceStopFastForward();
        }

        private void OnDestroy() => Unsubscribe();

        private void Subscribe()
        {
            if (_subscribed || !DialogueManager.hasInstance) return;
            _subscribed = true;
            // 先减后加：静态单例上的事件，重复订阅会让一次通知触发多遍。
            DialogueManager.instance.preparingConversationLine -= OnPreparingConversationLine;
            DialogueManager.instance.preparingConversationLine += OnPreparingConversationLine;
            DialogueManager.instance.conversationLinePrepared -= OnConversationLinePrepared;
            DialogueManager.instance.conversationLinePrepared += OnConversationLinePrepared;
            DialogueManager.instance.conversationEnded -= OnConversationEndedEvent;
            DialogueManager.instance.conversationEnded += OnConversationEndedEvent;
        }

        private void Unsubscribe()
        {
            if (!_subscribed || !DialogueManager.hasInstance) return;
            _subscribed = false;
            DialogueManager.instance.preparingConversationLine -= OnPreparingConversationLine;
            DialogueManager.instance.conversationLinePrepared -= OnConversationLinePrepared;
            DialogueManager.instance.conversationEnded -= OnConversationEndedEvent;
        }

        #endregion

        #region 公开操作
        // 剧情演出暂停中（VnStoryManager.Pause）这几个按钮操作都不响应；ApplySettings 等读档 / 设置界面的写入不受影响。

        /// <summary>切换自动播放。可直接接到 Button.OnClick。</summary>
        public void ToggleAutoPlay()
        {
            if (_isStoryPaused) return;
            AutoPlay = !_autoPlay;
        }

        /// <summary>在 1x → 2x → 3x → 1x 之间循环。可直接接到 Button.OnClick。</summary>
        public void CycleSpeedTier()
        {
            if (_isStoryPaused) return;
            switch (_speedTier)
            {
                case EVnPlaybackSpeedTier.X1: SpeedTier = EVnPlaybackSpeedTier.X2; break;
                case EVnPlaybackSpeedTier.X2: SpeedTier = EVnPlaybackSpeedTier.X3; break;
                default: SpeedTier = EVnPlaybackSpeedTier.X1; break;
            }
        }

        /// <summary>切换新对话停止。可直接接到 Button.OnClick。</summary>
        public void ToggleStopOnUnread()
        {
            if (_isStoryPaused) return;
            StopOnUnread = !_stopOnUnread;
        }

        /// <summary>
        /// 进入快进（按下时调用）。从 <see cref="EVnFastForwardState.Suppressed"/> 进入是允许的——
        /// 那正是「松开后重新按」的语义。
        /// </summary>
        public void BeginFastForward()
        {
            if (_isStoryPaused) return;
            if (_isSkipping || _isSkippingStory)
            {
                // 跳过途中按住快进：改由手控制，松开即停
                _isSkipping = false;
                _isSkippingStory = false;
                RefreshAdvanceWatcher();
                RaiseStateChanged();
            }
            if (_fastForwardState == EVnFastForwardState.Active) return;
            SetFastForwardState(EVnFastForwardState.Active);
        }

        /// <summary>退出快进（松开时调用）。</summary>
        public void EndFastForward()
        {
            bool wasSkippingStory = _isSkippingStory;
            _isSkippingStory = false;
            if (_fastForwardState == EVnFastForwardState.Off)
            {
                if (wasSkippingStory) RaiseStateChanged();   // 停在段与段之间的空当里
                return;
            }
            SetFastForwardState(EVnFastForwardState.Off);
        }

        /// <summary>强制收回快进（对话结束、弹出菜单、组件禁用等）。</summary>
        public void ForceStopFastForward() => EndFastForward();

        /// <summary>
        /// 跳到下一个选项：不用按住，每帧推进一句，直到弹出选项、本段对话结束，
        /// 或（<see cref="StopOnUnread"/> 开着时）遇到没读过的台词。
        ///
        /// <para>途中每一句照常走完：脚本、变量、玩法回调都会执行，舞台、背景音乐与环境音逐句更新，
        /// 停下时就是那一句该有的样子；只有音效与语音不放，每帧一句会叠成噪音。</para>
        /// <para>没有对话在进行、选项已经弹出、界面隐藏或剧情暂停中时不响应。</para>
        /// </summary>
        public void SkipToNextChoice()
        {
            if (_isSkipping || _isStoryPaused || _isUiHidden || _isResponseMenuOpen) return;
            if (!isActiveAndEnabled || !DialogueManager.isConversationActive) return;

            _isSkipping = true;
            if (_fastForwardState != EVnFastForwardState.Active)
            {
                SetFastForwardState(EVnFastForwardState.Active);
                return;
            }
            RefreshAdvanceWatcher();
            RaiseStateChanged();
        }

        /// <summary>
        /// 跳过整段剧情：与 <see cref="SkipToNextChoice"/> 一样每帧推进一句，但不停在没读过的台词（不改动 <see cref="StopOnUnread"/> 设置），
        /// 连播时一段播完接着跳下一段，直到弹出选项或整场结束。
        ///
        /// <para>与直接 <see cref="VnStoryManager.StopVnStory"/> 的区别：每一句的脚本、变量与玩法回调都会执行，
        /// 每一段都算读完，已读与 <see cref="VnStoryManager.ConversationCompleted"/> 照常。</para>
        /// <para>停下的时机与不响应的场合同 <see cref="SkipToNextChoice"/>。</para>
        /// </summary>
        public void SkipStory()
        {
            if (_isSkippingStory) return;
            SkipToNextChoice();
            if (!_isSkipping) return;
            _isSkippingStory = true;
            RaiseStateChanged();
        }

        /// <summary>取消跳过，停在当前这一句。没在跳过时什么都不做。</summary>
        public void CancelSkip()
        {
            if (_isSkipping || _isSkippingStory) EndFastForward();
        }

        #endregion

        #region 存档

        /// <summary>取当前配置的**深拷贝**。调用方持有并序列化它的期间，玩家继续改设置不会影响这份快照。</summary>
        public VnPlaybackSettingsData GetSettings() => new VnPlaybackSettingsData
        {
            autoPlay = _autoPlay,
            autoPlayDelay = autoPlayDelay,
            speedTier = (int)_speedTier,
            fastForwardRate = fastForwardRate,
            fastForwardTypewriterRate = fastForwardTypewriterRate,
            stopOnUnread = _stopOnUnread,
        };

        /// <summary>
        /// 按存档覆盖配置。<b>不触发 <see cref="StateChanged"/></b>——这是
        /// <c>ISaveableRuntime</c> 的契约：批量替换状态后由调用方自行刷新界面。
        /// 刷新用 <see cref="NotifyStateChanged"/>。
        ///
        /// <para>接受 <c>null</c> 与脏数据：档位越界会被夹回 1~3，时长与倍率会被夹到合法范围，
        /// 而不是抛异常——一份坏存档不该让整个演出系统起不来。</para>
        /// </summary>
        public void ApplySettings(VnPlaybackSettingsData data)
        {
            if (data == null) return;

            _autoPlay = data.autoPlay;
            autoPlayDelay = Mathf.Max(0f, data.autoPlayDelay);
            fastForwardRate = Mathf.Max(1f, data.fastForwardRate);
            // 非正数视为「这份存档里没有这个字段」，保留 Inspector 上配好的值。
            // 本字段是 1.6.1 才加的，1.6.0 及更早存下来的档、以及零初始化的自定义二进制格式
            // 都会给到 0；若照搬 Max(1f, 0) 夹成 1，快进时打字机就完全不提速了，
            // 表现为「按住快进，演出快了、字还是一个个蹦」——静默降级比报错更难查。
            if (data.fastForwardTypewriterRate > 0f)
                fastForwardTypewriterRate = Mathf.Max(1f, data.fastForwardTypewriterRate);
            _stopOnUnread = data.stopOnUnread;

            var tier = Mathf.Clamp(data.speedTier, 1, 3);
            _speedTier = (EVnPlaybackSpeedTier)tier;

            // 快进态不进存档：它是「按住」这个瞬时动作的产物，读档时必须回到未按住。
            _fastForwardState = EVnFastForwardState.Off;
            _isSkipping = false;
            _isSkippingStory = false;

            ApplyRate();
            RefreshAdvanceWatcher();
        }

        /// <summary>恢复到 Inspector 上配置的默认值（开新游戏）。同样不触发变更事件。</summary>
        public void ResetToDefaults()
        {
            autoPlayDelay = _autoPlayDelayDefault;
            fastForwardRate = _fastForwardRateDefault;
            fastForwardTypewriterRate = _fastForwardTypewriterRateDefault;
            _autoPlay = autoPlayDefaultOn;
            _speedTier = defaultSpeedTier;
            _stopOnUnread = stopOnUnreadDefaultOn;
            _fastForwardState = EVnFastForwardState.Off;
            _isSkipping = false;
            _isSkippingStory = false;

            ApplyRate();
            RefreshAdvanceWatcher();
        }

        /// <summary>主动广播一次状态变更，让按钮刷新图标。读档 / 重置之后由调用方调用。</summary>
        public void NotifyStateChanged() => RaiseStateChanged();

        /// <summary>
        /// 由 <see cref="VnUiHider"/> 告知界面已隐藏 / 已恢复。
        /// 隐藏期间暂停自动推进——玩家藏起 UI 是为了看画面，这时候把台词翻过去就白藏了。
        /// </summary>
        public void SetUiHidden(bool hidden)
        {
            if (_isUiHidden == hidden) return;
            _isUiHidden = hidden;
            if (hidden) ForceStopFastForward();
            RefreshAdvanceWatcher();
        }

        /// <summary>
        /// 由 <see cref="VnStoryManager.Pause"/> / <see cref="VnStoryManager.Resume"/> 告知剧情演出已暂停 / 继续。
        /// 暂停时收回快进、停掉自动推进，暂停期间按钮操作（自动、倍速、新对话停止、快进）不响应；继续时按原状态恢复自动推进。
        /// </summary>
        public void SetStoryPaused(bool paused)
        {
            if (_isStoryPaused == paused) return;
            if (paused) ForceStopFastForward();   // 先收回倍率再置标记
            _isStoryPaused = paused;
            RefreshAdvanceWatcher();
        }

        #endregion

        #region 倍率合成

        private void SetFastForwardState(EVnFastForwardState state)
        {
            if (_fastForwardState == state) return;
            _fastForwardState = state;
            if (state != EVnFastForwardState.Active) _isSkipping = false;

            ApplyRate();

            if (state == EVnFastForwardState.Active)
            {
                // 进入快进的第一件事是把当前行的打字机收掉。
                // 一是因为「快进」本就该立刻看到整行；二是 Dialogue System 的打字循环里
                // delay = 1 / charactersPerSecond **只在起播时算一次**，中途提速不会平滑加速，
                // 而是变成「每 delay 秒吐一大把字」的顿挫。收掉再推进，字速就永远只在
                // 「没有行正在打字」时被改写，跳字与顿挫都不会发生。
                StopTypewritersNow();
            }

            RefreshAdvanceWatcher();
            RaiseStateChanged();

            if (state == EVnFastForwardState.Suppressed) FastForwardBlocked?.Invoke();
        }

        /// <summary>
        /// 把当前状态合成为两条倍率推给 <see cref="VnStoryManager"/>。
        ///
        /// <para><b>快进与档位取 Max，不是相乘。</b>相乘会让 3 档速的玩家按下快进拿到 90 倍；
        /// 而纯覆盖又会在「快进打字机倍率 2、档位 3」时反而变慢——按下快进结果更慢是明显的 bug。
        /// Max 保证单调不减，且默认值（30 > 3）下等价于覆盖。</para>
        ///
        /// <para>演出倍率<b>不含</b>档位：档位按需求只管台词打字机。
        /// 快进时两条倍率各取各的——打字机用 <see cref="fastForwardTypewriterRate"/>，
        /// 其余演出用 <see cref="fastForwardRate"/>。</para>
        /// </summary>
        private void ApplyRate()
        {
            var manager = VnStoryManager.Instance;
            if (!manager) return;

            float tier = (int)_speedTier;
            bool ff = _fastForwardState == EVnFastForwardState.Active;

            float typewriter = ff ? Mathf.Max(tier, fastForwardTypewriterRate) : tier;
            float playback = ff ? fastForwardRate : 1f;

            manager.SetPlaybackRate(playback, typewriter);
        }

        private void StopTypewritersNow()
        {
            var manager = VnStoryManager.Instance;
            if (manager) manager.StopAllTypewriters();
        }

        private void RaiseStateChanged()
        {
            try
            {
                StateChanged?.Invoke();
            }
            catch (Exception e)
            {
                // 一个按钮的刷新回调抛异常，不该让后面的按钮全部停在旧图标上。
                Debug.LogError("[VnPlayback] 状态变更回调抛出异常：" + e);
            }
        }

        #endregion

        #region Dialogue System 回调

        // 行准备阶段，**早于** SimStatus 被打标——这是全流程里唯一能读到「更新前已读状态」的时刻。
        private void OnPreparingConversationLine(DialogueEntry entry)
        {
            if (!_stopOnUnread || _isSkippingStory) return;
            if (_fastForwardState != EVnFastForwardState.Active) return;

            var manager = VnStoryManager.Instance;
            if (!manager || !manager.ReadHistory.IsUnread(entry)) return;

            // 中止快进。注意是 Suppressed 而不是 Off：按钮多半还按着，
            // 置 Off 的话下一帧的按住状态会让它立刻恢复，表现为在每个未读行抖动式地一停一走。
            bool wasSkipping = _isSkipping;
            SetFastForwardState(EVnFastForwardState.Suppressed);
            // 跳过是点一下触发的，没有人按着，不必等松手
            if (wasSkipping) SetFastForwardState(EVnFastForwardState.Off);
        }

        // 一行准备就绪、即将显示。注意此刻打字机**还没起播**，见 CorAutoAdvance 的宽限窗说明。
        private void OnConversationLinePrepared(Subtitle subtitle)
        {
            _isResponseMenuOpen = false;
            // 跳过整段剧情时，上一段播完、这一段开播：接着跳。收场淡出途中的行不算
            if (_isSkippingStory && !IsStoryClosing)
            {
                StopEndStorySkip();
                if (!_isSkipping) SkipToNextChoice();
            }
            RefreshAdvanceWatcher();
        }

        private void OnConversationEndedEvent(Transform actor)
        {
            _isResponseMenuOpen = false;
            if (!_isSkippingStory)
            {
                StopAdvanceRoutine();
                ForceStopFastForward();
                return;
            }

            // 播完回调里直接开了下一段的，新的一段此刻已经在播，接着跳；否则收回倍率，等下一段开播
            if (DialogueManager.isConversationActive)
            {
                RefreshAdvanceWatcher();
                return;
            }
            SuspendStorySkip();
            // 不一定有收场：宿主直接用 Dialogue System 开的、登记了不自动收场的都没有。等不到下一段就算结束，
            // 否则之后不相干的剧情会自己开始跳
            HandleStoryEnded();
        }

        private static bool IsStoryClosing => VnStoryManager.Instance && VnStoryManager.Instance.IsClosing;

        // 收回快进，但记着还在跳过整段剧情
        private void SuspendStorySkip()
        {
            StopAdvanceRoutine();
            SetFastForwardState(EVnFastForwardState.Off);
        }

        /// <summary>
        /// 开始收场。撞上会话围栏的那种后面可能还有连播的下一段，跳过整段剧情时先记着；其余的一律停下。
        /// </summary>
        internal void HandleStoryClosing(bool isByFence)
        {
            if (isByFence && _isSkippingStory) SuspendStorySkip();
            else ForceStopFastForward();
        }

        // 正在等连播的下一段
        private Coroutine _endStorySkipRoutine;

        /// <summary>一段播完或收场走完。连播的下一段会在一帧后开播，等不到就是真的结束了。</summary>
        internal void HandleStoryEnded()
        {
            if (!_isSkippingStory) return;
            StopEndStorySkip();
            if (isActiveAndEnabled) _endStorySkipRoutine = StartCoroutine(CorEndStorySkip());
            else EndFastForward();
        }

        private void StopEndStorySkip()
        {
            if (_endStorySkipRoutine != null) StopCoroutine(_endStorySkipRoutine);
            _endStorySkipRoutine = null;
        }

        private IEnumerator CorEndStorySkip()
        {
            yield return null;
            yield return null;
            _endStorySkipRoutine = null;
            if (!_isSkipping) EndFastForward();
        }

        /// <summary>
        /// 选项菜单弹出。由 Dialogue System 经 <c>BroadcastMessage</c> 调用，
        /// 故本组件必须与 Dialogue Manager 同物体（<see cref="Start"/> 里有检查）。
        /// </summary>
        [UnityEngine.Scripting.Preserve]
        public virtual void OnConversationResponseMenu(Response[] responses)
        {
            _isResponseMenuOpen = true;
            StopAdvanceRoutine();
            // 与 DS 自己的 stopSkipAllOnResponseMenu 默认行为对齐：选项要玩家自己选，不能快进过去。
            ForceStopFastForward();
        }

        #endregion

        #region 自动推进

        // 需要盯着本行、到点替玩家点继续吗？
        // 自动播放开着，或正在快进——快进必须隐含自动推进，否则一个还要逐句点击的「快进」不成立。
        private bool ShouldWatch => _autoPlay || _fastForwardState == EVnFastForwardState.Active;

        private void RefreshAdvanceWatcher()
        {
            StopAdvanceRoutine();
            if (!isActiveAndEnabled) return;
            if (!ShouldWatch) return;
            if (_isResponseMenuOpen) return;
            if (_isUiHidden) return;
            if (_isStoryPaused) return;
            if (!DialogueManager.isConversationActive) return;

            _advanceRoutine = StartCoroutine(CorAutoAdvance());
        }

        private void StopAdvanceRoutine()
        {
            if (_advanceRoutine == null) return;
            StopCoroutine(_advanceRoutine);
            _advanceRoutine = null;
        }

        /// <summary>
        /// 盯着当前这一行，满足条件后替玩家点一次继续。
        ///
        /// <para><b>为什么不用 <c>OnConversationLineEnd</c> 当「本行播完」的信号。</b>
        /// DS 的 <c>FinishSubtitle()</c> 开头就是 <c>if (!waitForContinue)</c>，
        /// 而本工程 <c>continueButton = Always</c> 意味着每行 <c>waitForContinue</c> 恒为 true，
        /// 于是那个消息要等玩家点了继续才发——正好是我们要产生的动作，用它会成环。</para>
        ///
        /// <para><b>为什么不能直接 <c>while (isPlaying)</c>。</b>调用顺序是
        /// <c>NotifyParticipantsOnConversationLine</c>（本协程在此被拉起）→ <c>ShowSubtitle</c>
        /// → <c>SetContent</c> → <c>StartTyping</c>，<b>我们跑在打字机起播之前</b>，
        /// 此刻 <c>isPlaying</c> 还是 false，直接轮询会当场判定「已播完」而整行跳过。
        /// 故用「观察到在播」作闩，配合宽限窗兜底——没有打字机组件、本行文本为空、
        /// 或面板配了 <c>delayTypewriterUntilOpen</c> 都靠宽限窗退出。</para>
        /// </summary>
        private IEnumerator CorAutoAdvance()
        {
            var manager = VnStoryManager.Instance;
            if (!manager) yield break;

            // 跳过：不等打字机、语音与停留时长，下一帧就推进。先让出一帧——本协程是在 DS 准备这一行的途中拉起的
            if (_isSkipping)
            {
                do yield return null;
                while (!CanAdvanceNow(manager));
                Advance();
                yield break;
            }

            // ① 等打字机起播并结束
            float graceEnd = Time.time + Mathf.Max(0f, typewriterStartGrace);
            bool seenPlaying = false;
            while (true)
            {
                bool playing = manager.IsAnyTypewriterPlaying();
                if (playing) seenPlaying = true;
                else if (seenPlaying || Time.time >= graceEnd) break;
                yield return null;
            }

            // ② 等语音播完。快进时不等：语音本就被压成一闪而过，等它反而把快进拖慢；
            //    后端没实现 IVnAudioPlaybackInfo 时 IsLineVoicePlaying 只剩「延迟未到期」一路判断，
            //    自动播放自然退化为「打字机结束 + 停留时长」。
            if (_fastForwardState != EVnFastForwardState.Active)
            {
                while (manager.IsLineVoicePlaying()) yield return null;
            }

            // ③ 停留计时。快进时按倍率压缩。
            //    用 Time.deltaTime（受 timeScale 影响）而不是 unscaled：与包内 19 处补间的
            //    unscaled:false 保持一致，宿主 timeScale = 0 开菜单时自动播放应当停住。
            float remain = _fastForwardState == EVnFastForwardState.Active
                ? autoPlayDelay / Mathf.Max(0.01f, VnPlaybackRate.Playback)
                : autoPlayDelay;
            while (true)
            {
                // 门关着（多半是资源还在加载）时冻结计时而不是清零：开门之后接着走完剩下的停留时长即可。
                // 停留时长为 0 时同样要等门开，直接放弃的话这一行再也没人推进
                if (CanAdvanceNow(manager))
                {
                    if (remain <= 0f) break;
                    remain -= Time.deltaTime;
                }
                yield return null;
            }

            // ④ 推进
            Advance();
        }

        // 替玩家点一次继续
        private void Advance()
        {
            _advanceRoutine = null;
            var ui = DialogueManager.standardDialogueUI as AbstractDialogueUI;
            if (ui != null) ui.OnContinueConversation();
            // 宿主自己实现的对话 UI 没有这个方法，直接通知 Dialogue System
            else DialogueManager.instance.BroadcastMessage(DialogueSystemMessages.OnConversationContinueAll, SendMessageOptions.DontRequireReceiver);
        }

        // 现在可以推进吗。任何一条不满足都只是「再等等」，不是错误。
        private bool CanAdvanceNow(VnStoryManager manager)
        {
            if (!ShouldWatch) return false;
            if (_isResponseMenuOpen) return false;
            if (_isUiHidden) return false;
            if (!DialogueManager.isConversationActive) return false;

            // DS 认定「本行已展示、正在等继续」的唯一权威信号。它同时也天然防重入：
            // OnContinueConversation 之后它立刻变 false。
            var view = DialogueManager.conversationView;
            if (view == null || !view.isWaitingForContinue) return false;

            // 演出资源还在加载时不能推进，否则会跳过尚未加载完的演出。
            if (manager.IsLoadingAssets) return false;

            return true;
        }

        #endregion
    }
}
