using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;
using Ale.Toolkit.Runtime;
using PixelCrushers;
using PixelCrushers.DialogueSystem;

#if ATK_LOCALIZATION
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
#endif

namespace Ale.VnFramework
{
    /// <summary>
    /// 角色预制体加载数据。
    /// </summary>
    struct FActorPrefabLoadData
    {
        /// <summary>
        /// 角色预制体地址。
        /// </summary>
        public string AssetAddress;
        /// <summary>
        /// 角色预制体 资产。
        /// </summary>
        public GameObject PrefabAsset;
        /// <summary>
        /// 角色预制体 实例。
        /// </summary>
        public GameObject PrefabInstance;
        /// <summary>
        /// 角色动画组件。
        /// </summary>
        public VnActorAnimator ActorAnimator;
    }

    /// <summary>一次在途的预制体加载。加载途中翻到的句子依次记在里面，加载完一起写上。</summary>
    sealed class FActorLoadRequest
    {
        public string AssetAddress;
        /// <summary>出场延时。加载途中又记上一句就归零：与加载完再翻一样，立刻出场。</summary>
        public float Delay;
        /// <summary>挂载锚点，只有头像用。</summary>
        public Transform Anchor;
        public readonly List<FActorLineParam> Lines = new List<FActorLineParam>();
    }

    /// <summary>一句里对角色写的参数，没写的字段为 null。</summary>
    struct FActorLineParam
    {
        /// <summary>这一句写了预制体名。</summary>
        public bool IsInit;
        public string Pos, Rotate, Scale, Anim;
    }
    
    /// <summary>
    /// Vn故事系统 管理器组件。
    /// </summary>
    public class VnStoryManager : ToolkitMonoSingleton<VnStoryManager>, ISaveableRuntime
    {
        protected override void Awake()
        {
            base.Awake();
            // 基类判定为重复实例时会销毁本对象并 return，但派生类的 override 仍会继续执行。
            // 若不在此处拦下，下面的 Lua 函数注册会把绑定改到一个即将被销毁的对象上。
            if (Instance != this) return;

            // 注册Lua函数-背景淡入淡出时间
            Lua.RegisterFunction("BackgroundFadeDuration", this, SymbolExtensions.GetMethodInfo(() => BackgroundFadeDuration(0)));
            // 注册持久化数据
            PersistentDataManager.RegisterPersistentData(gameObject);
            
            // 初始化 UI设置
            InitUI();
            // 初始化 演出黑幕
            InitScreenMask();
            // 初始化 背景
            InitBackground();
            
#if ATK_LOCALIZATION
            // 初始化 多语言
            AwakeLocalization();
#endif
            // 初始化 对话
            AwakeDialogue();

            // 订阅演出倍率变更，把倍率推给场上的角色与特效。
            // 静态事件在关闭 Reload Domain 的工程里会留住上一次运行的订阅者，故必须与 OnDestroy 配对。
            VnPlaybackRate.PlaybackChanged -= OnPlaybackRateChanged;
            VnPlaybackRate.PlaybackChanged += OnPlaybackRateChanged;
        }

        protected override void OnDestroy()
        {
            // 与 Awake 对称：重复实例从未做过下面这些注册，也就不该反注册。
            // 注意要在 base.OnDestroy() 之前判断——基类会把 Instance 置空。
            bool isSingletonInstance = Instance == this;
            base.OnDestroy();
            if (!isSingletonInstance) return;

            // Lua 环境是静态的，回放改过的变量要在这里写回去
            if (!IsQuitting && DialogueManager.hasInstance) EndReplay();

            // 暂停中被销毁：放开暂停。VnTween 的暂停是静态的，不放开的话之后所有演出补间都停着。
            if (_isPaused) Resume();

            // 剧情还没停就被销毁（切场景）：排着的延迟播放会在本对象没了之后照样响起来，已在放的背景音乐与环境音也再没人停。
            // 退出时音频系统可能已经先拆掉，不去碰它
            if (!IsQuitting)
            {
                ClearAllChannels();
                ClearAllSfx();
                ResumeHostMusic();
            }

            // 注销Lua函数。必须与 Awake 的注册配对：Lua 环境是静态的，注册项会强引用 this，
            // 而 Dialogue System 的 RegisterFunction 不是覆盖语义——同名函数再次注册时它只打一条
            // 「已注册」日志并**保留旧绑定**。不注销的话，下一个 VnStoryManager 注册会被忽略，
            // 剧本里的 BackgroundFadeDuration() 从此驱动的是已销毁的那个实例。
            Lua.UnregisterFunction("BackgroundFadeDuration");
            // 注销持久化数据
            PersistentDataManager.UnregisterPersistentData(gameObject);

            // 与 Awake 的订阅配对。不退订的话，事件会一直强引用已销毁的本实例，
            // 下一个实例上场后两个都会收到通知、其中一个在改一堆已经不存在的对象。
            VnPlaybackRate.PlaybackChanged -= OnPlaybackRateChanged;
            // 倍率归位：静态值会跨播放会话存活，退出时若正处于快进，下次进播放所有补间都会是 5 倍速。
            VnPlaybackRate.Set(1f, 1f);

#if ATK_LOCALIZATION
            // 销毁 多语言
            OnDestroyLocalization();
#endif
        }

        // protected virtual 而非 private：Unity 的魔法方法只认最派生的那份声明，
        // 子类若各自声明一个 private Start，本方法会被**静默跳过**，SimStatus 的开关随之失效
        // ——那是最难查的一类坏法。开放覆写并要求调用 base，与 Awake / OnDestroy 同一约定。
        protected virtual void Start()
        {
            if (Instance != this) return;

            // SimStatus 的开关必须在 Start 而不是 Awake 里压——
            // DialogueSystemController 与本类在同一个 GameObject 上，两者 Awake 的先后未定义，
            // 而它的 Awake 里有一句会把 DialogueLua.includeSimStatus 覆写回 Inspector 上的值。
            // 详见 VnReadHistory.EnsureSimStatusEnabled 的说明。
            VnReadHistory.EnsureSimStatusEnabled();

            // 勾了「跟随系统语言」而系统是简体 / 繁体中文时，Dialogue System 认不出来、把语言设成 null，
            // 之后第一次弹消息提示就抛空引用。空字符串才是它说的「默认语言」。
            if (Localization.language == null) Localization.language = string.Empty;

            if (DialogueManager.hasInstance && DialogueManager.instance.gameObject != gameObject)
                Debug.LogWarning("剧情演出 >> VnStoryManager 没有挂在 Dialogue Manager 所在的物体上，已读记录不会生效：" +
                                 "Dialogue System 的行准备消息只发给那个物体。请把它们放在同一个物体上。", this);
        }

        #region 已读记录
        private VnReadHistory _readHistory;

        /// <summary>
        /// 已读记录。运行时判定走 Dialogue System 的 SimStatus，本对象负责紧凑持久化与读档回填。
        /// </summary>
        public VnReadHistory ReadHistory => _readHistory ?? (_readHistory = new VnReadHistory());
        #endregion

        #region 对话历史
        [Header("对话历史")]
        [Tooltip("对话历史最多保留多少句，满了丢最旧的。")]
        [SerializeField] private int backlogCapacity = 200;

        private VnBacklog _backlog;

        /// <summary>对话历史：玩家看过的台词，从旧到新。</summary>
        public VnBacklog Backlog => _backlog ?? (_backlog = new VnBacklog(backlogCapacity));

        /// <summary>
        /// 把这一行记进对话历史。没有台词的行（只换背景之类）不记。
        /// </summary>
        private void RecordBacklog(Subtitle subtitle)
        {
            // 停顿符号只对打字机有意义，历史里会原样显示出来
            var text = UITools.StripRPGMakerCodes(subtitle.formattedText?.text);
            if (string.IsNullOrWhiteSpace(text)) return;

            // 上一步是选项菜单、这一行又由玩家说出，就是玩家选中的那一项。
            // 只看前者不够：选项本身没有文本时 Dialogue System 不清这个标记，会顺延到后面的台词
            var view = DialogueManager.conversationView;
            bool isChoice = view != null && view.LastModeWasResponseMenu && subtitle.speakerInfo.isPlayer;

            List<FVnBacklogVoice> voices = null;
            foreach (var fieldTitle in audioVoiceFieldTitle)
            {
                if (!TryParseAudioParam(Field.LookupValue(subtitle.dialogueEntry.fields, fieldTitle),
                        out var key, out var volume, out var pitch, out var delay)) continue;
                (voices ?? (voices = new List<FVnBacklogVoice>())).Add(new FVnBacklogVoice(key, volume, pitch, delay));
            }

            Backlog.Add(new VnBacklogEntry(subtitle.dialogueEntry.conversationID, subtitle.dialogueEntry.id,
                subtitle.speakerInfo.Name, text, isChoice, voices));
        }
        #endregion

        #region 存档接口
        [Header("存档")]
        [Tooltip("要随剧情存档的变量：剧情库里的变量名，或以 * 结尾的前缀（如 选项_*）。支持整数与是 / 否两种变量。\n" +
                 "读档时写回，存档里没有的与开新游戏时还原成剧情库里的初始值。留空则不管变量，由宿主自己存。")]
        [SerializeField] private string[] savedVariables = Array.Empty<string>();
        [Tooltip("自动播放、倍速等播放设置是否随剧情存档走。\n" +
                 "关掉后存档、读档、开新游戏都不碰播放设置，由宿主用 Playback.GetSettings / ApplySettings 另存（如放进全局设置）。")]
        [SerializeField] private bool savePlaybackSettings = true;

        /// <summary>
        /// 对话 UI 所在的画布。<see cref="VnUiHider"/> 靠它实现「隐藏所有 UI」。
        /// <para>⚠️ 只读暴露：Dialogue System 要求这块画布的 GameObject 保持激活，不要去 <c>SetActive(false)</c>。</para>
        /// </summary>
        public Canvas UiCanvas => uiCanvas;

        /// <summary>播放控制组件。挂在本物体上，没挂时为 null（配置部分的存档会被跳过）。</summary>
        public VnPlaybackController Playback => _playback ? _playback : (_playback = GetComponent<VnPlaybackController>());
        private VnPlaybackController _playback;

        /// <summary>
        /// 取全部需要持久化的状态，返回**深拷贝**。宿主持有并序列化它的期间，
        /// 继续玩不会改变已取出的这份快照。
        ///
        /// <para><b>本包只提供 Get / Set，不实现 Load / Save</b>——落盘归宿主的存档系统。</para>
        /// <para>覆写点：宿主子类在 base 的结果上补充自己的数据。剧情选择变量不必自己采集，
        /// 在 Inspector 的「存档」里填上变量名或前缀即可，见 <see cref="VnStorySaveData.choices"/>。</para>
        /// </summary>
        public virtual VnStorySaveData GetSaveData() => new VnStorySaveData
        {
            version = 1,
            settings = savePlaybackSettings && Playback ? Playback.GetSettings() : null,
            // 回放途中取的存档不能带上回放留下的内容
            readHistory = _replay != null ? _replay.ReadHistory : ReadHistory.Encode(),
            choices = _replay != null
                ? _replay.SavedVariables?.ConvertAll(d => new VnStoryChoiceData { variableName = d.variableName, value = d.value })
                : CollectSavedVariables(),
        };

        /// <summary>
        /// 从存档恢复。**覆盖**语义而非合并：先丢弃当前内存状态，再按存档重建；
        /// 存档里没有、内存里有的条目不会残留。
        ///
        /// <para>接受 <c>null</c> 与字段缺失的脏数据（跳过而非抛异常），且<b>不触发任何变更事件</b>——
        /// 这是 <see cref="ISaveableRuntime"/> 一族的契约——指的是**玩法**事件，避免读档时层层级联。
        /// <b>1.6.1 起，纯视图刷新是个例外</b>：本方法会在写入设置后自动调一次
        /// <c>Playback.NotifyStateChanged()</c>，按钮图标不必再由调用方手动刷新。
        /// 该事件只被按钮用来换图，不会回流进任何玩法逻辑。</para>
        /// <para>覆写点：宿主子类在 base 之后回填自己的数据。</para>
        /// </summary>
        public virtual void LoadSaveData(VnStorySaveData data)
        {
            if (data == null)
            {
                ResetAll();
                return;
            }

            EndReplay();   // 先还原再覆盖：晚了的话，回放收尾会把刚读进来的盖掉
            Backlog.Clear();
            RestoreSavedVariables(data.choices);
            if (Playback)
            {
                if (savePlaybackSettings) Playback.ApplySettings(data.settings);
                Playback.ForceStopFastForward();
                // 按钮只读设置项（自动播放 / 档位 / 快进 / 新对话停止），与后面的已读记录无关，
                // 所以此刻通知取到的状态已经是完整的。
                Playback.NotifyStateChanged();
            }

            string error;
            if (!ReadHistory.Load(data.readHistory, out error))
            {
                Debug.LogWarning($"剧情演出 >> 已读记录解析失败（{error}），已按「什么都没读过」处理。");
            }
        }

        /// <summary>
        /// 清空本系统的全部运行时状态，回到初始态（开新游戏 / 读档前清场）。
        /// 同样<b>不触发玩法变更事件</b>；与 <see cref="LoadSaveData"/> 一致，
        /// 1.6.1 起会自动刷新一次按钮图标。
        /// <para>覆写点：宿主子类在 base 之后清掉自己的数据。⚠️ <see cref="LoadSaveData"/>
        /// 收到 null 时会调本方法，覆写里不要再反过来调 LoadSaveData，会成环。</para>
        /// </summary>
        public virtual void ResetAll()
        {
            EndReplay();   // 理由同 LoadSaveData
            ReadHistory.ClearAll();
            Backlog.Clear();
            RestoreSavedVariables(null);
            if (Playback)
            {
                if (savePlaybackSettings) Playback.ResetToDefaults();
                Playback.ForceStopFastForward();
                // 与 LoadSaveData 同理：ResetToDefaults 自己按契约不发事件，由这里补一次视图刷新。
                Playback.NotifyStateChanged();
            }
            // 有播放控制组件时倍率归它管：不随存档走的倍速档位要留着
            else SetPlaybackRate(1f, 1f);
        }

        // 存档里有、但所在的剧情库还没加载进来的变量（按章节加载剧情库时）。库加载之后补写，在那之前存档照样带着
        private readonly List<VnStoryChoiceData> _unloadedVariables = new List<VnStoryChoiceData>();

        // 取要存的变量。没有配置时返回 null，存档里不写这一项
        private List<VnStoryChoiceData> CollectSavedVariables()
        {
            List<VnStoryChoiceData> result = null;
            RestoreUnloadedVariables();
            foreach (var data in _unloadedVariables)
                (result ?? (result = new List<VnStoryChoiceData>())).Add(
                    new VnStoryChoiceData { variableName = data.variableName, value = data.value });
            foreach (var variable in EnumerateSavedVariables())
            {
                var current = DialogueLua.GetVariable(variable.Name);
                double value = variable.Type == FieldType.Boolean ? (current.asBool ? 1 : 0) : ReadNumber(current);
                int rounded = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, Math.Round(value)));
                if (Math.Abs(value - rounded) > 1e-6)
                    Debug.LogWarning($"剧情演出 >> 变量 '{variable.Name}' 的值 {value} 不是整数，存档里只能记 {rounded}。", this);
                (result ?? (result = new List<VnStoryChoiceData>())).Add(
                    new VnStoryChoiceData { variableName = variable.Name, value = rounded });
            }
            return result;
        }

        // 把要存的变量写回去；存档里没有的还原成剧情库里的初始值，不能留着上一局的
        private void RestoreSavedVariables(List<VnStoryChoiceData> saved)
        {
            _unloadedVariables.Clear();
            if (saved != null) _unloadedVariables.AddRange(saved.FindAll(d => d != null && IsSavedVariable(d.variableName)));
            foreach (var variable in EnumerateSavedVariables())
            {
                if (RestoreVariable(variable)) continue;
                if (variable.Type == FieldType.Boolean) DialogueLua.SetVariable(variable.Name, variable.InitialBoolValue);
                else DialogueLua.SetVariable(variable.Name, variable.InitialFloatValue);
            }
        }

        // 剧情库后来才加载进来的，补写它的变量
        private void RestoreUnloadedVariables()
        {
            if (_unloadedVariables.Count == 0) return;
            foreach (var variable in EnumerateSavedVariables()) RestoreVariable(variable);
        }

        private bool RestoreVariable(Variable variable)
        {
            int index = _unloadedVariables.FindIndex(d => d.variableName == variable.Name);
            if (index < 0) return false;
            int value = _unloadedVariables[index].value;
            _unloadedVariables.RemoveAt(index);
            if (variable.Type == FieldType.Boolean) DialogueLua.SetVariable(variable.Name, value != 0);
            else DialogueLua.SetVariable(variable.Name, value);
            return true;
        }

        // Lua 的数字是双精度，用 asFloat 取会把大整数改掉
        internal static double ReadNumber(Lua.Result result)
            => double.TryParse(result.asString, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0;

        // 剧情库里在名单上、类型也支持的变量
        private IEnumerable<Variable> EnumerateSavedVariables()
        {
            if (savedVariables == null || savedVariables.Length == 0 || !DialogueManager.hasInstance) yield break;
            // 取剧情库会顺带把它载入：载入时要把全部变量写成初始值，得赶在写回存档之前
            var database = DialogueManager.masterDatabase;
            if (database == null) yield break;

            foreach (var variable in database.variables)
            {
                if (variable == null || !IsSavedVariable(variable.Name)) continue;
                if (variable.Type == FieldType.Number || variable.Type == FieldType.Boolean) yield return variable;
                else Debug.LogWarning($"剧情演出 >> 变量 '{variable.Name}' 是 {variable.Type} 类型，不能随剧情存档，只支持数字与是 / 否。", this);
            }
        }

        private bool IsSavedVariable(string variableName)
        {
            if (string.IsNullOrEmpty(variableName) || savedVariables == null) return false;
            foreach (var rule in savedVariables)
            {
                if (string.IsNullOrEmpty(rule)) continue;
                bool isMatch = rule[rule.Length - 1] == '*'
                    ? variableName.StartsWith(rule.Substring(0, rule.Length - 1), StringComparison.Ordinal)
                    : variableName == rule;
                if (isMatch) return true;
            }
            return false;
        }
        #endregion

        #region 播放倍率
        /// <summary>
        /// 设置演出倍率。本管理器是 <see cref="VnPlaybackRate"/> 的唯一写入者。
        /// </summary>
        /// <param name="playbackRate">演出倍率：补间、延时、角色动画、粒子、语音。</param>
        /// <param name="typewriterRate">打字机倍率：字速与标点停顿。</param>
        public void SetPlaybackRate(float playbackRate, float typewriterRate)
        {
            // Set 内部会调整在途补间的速度，并在演出倍率真的变了时触发 PlaybackChanged（→ 角色 / 特效跟随）。
            VnPlaybackRate.Set(playbackRate, typewriterRate);
            // 打字机倍率不走事件——只改档位、不进快进时 PlaybackChanged 并不触发，这里显式重刷。
            RefreshTypewriterSpeed();
        }

        private void OnPlaybackRateChanged(float rate)
        {
            ApplyPlaybackRateToActors(rate);
            ApplyPlaybackRateToVoice();
        }

        /// <summary>
        /// 把演出倍率推给场上所有角色、特效与头像预制体。快进途中加载出来的新实例由加载处单独应用。
        /// </summary>
        public void ApplyPlaybackRateToActors(float rate)
        {
            foreach (var kvp in _mapActorAnimator) ApplyPlaybackRateToInstance(kvp.Value.PrefabInstance, rate);
            ApplyPlaybackRateToInstance(_dialogueHeadPrefabLoadData.PrefabInstance, rate);
        }

        // 常速时不必动它：没挂接收组件的预制体是绝对赋值，会冲掉作者配的速度
        private static void ApplyPlaybackRateToNewInstance(GameObject instance)
        {
            if (!Mathf.Approximately(VnPlaybackRate.Playback, 1f)) ApplyPlaybackRateToInstance(instance, VnPlaybackRate.Playback);
        }

        private static void ApplyPlaybackRateToInstance(GameObject instance, float rate)
        {
            if (!instance) return;

            // 先找可选契约的实现者（本包的 VnActorAnimator 实现了它，第三方组件也可以）。
            // 找得到就交给它自己决定怎么缩放后端——它会正确缓存作者基准值。
            var receivers = instance.GetComponentsInChildren<IVnPlaybackRateReceiver>(true);
            if (receivers.Length > 0)
            {
                foreach (var receiver in receivers) receiver.OnVnPlaybackRateChanged(rate);
            }
            else
            {
                ApplyPlaybackRateToPlainInstance(instance, rate);
            }
        }

        /// <summary>
        /// 没有 <see cref="IVnPlaybackRateReceiver"/> 时的降级路径（纯图片 / 纯粒子预制体）。
        /// 判据与 <c>FadeInActorsAndEffects</c> 的降级分支一致。
        ///
        /// <para><b>这里是绝对赋值而不是「作者基准 × 倍率」</b>：本管理器不为这类实例缓存基准值，
        /// 相乘会在连续变速时逐次累乘（1→5→1 之后会停在 5 而不是回到 1）。
        /// 代价是把 <c>simulationSpeed</c> 配成非 1 的预制体会被改写成倍率本身；
        /// 需要保住自定义基准速度的，给预制体挂上 <see cref="VnActorAnimator"/>——它会正确缓存基准。</para>
        /// </summary>
        private static void ApplyPlaybackRateToPlainInstance(GameObject instance, float rate)
        {
            foreach (var anim in instance.GetComponentsInChildren<Animator>(true))
            {
                if (anim) anim.speed = rate;
            }

            foreach (var ps in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!ps) continue;
                // ParticleSystem.main 是结构体，必须取出来改完再写回，不能直接给属性链赋值。
                var main = ps.main;
                main.simulationSpeed = rate;
            }
        }
        #endregion

        #region 流程控制
        private bool _isVnStoryStarted; // Vn故事系统 是否已经开始

        // 正在等待「播放完成」的对话名。为空表示当前没有在等任何对话。
        // 存名字而不是一个布尔标记：OnConversationEnd 对**任何**对话都会触发，
        // 包括剧本里链去的其它对话、以及别处启动的联动对话，必须能认出是不是本次这段。
        private string _pendingFinishConversation;
        // 上面那段对话播放完成后的回调
        private Action _onStoryFinished;
        // 上面那段对话播放完成后，是否自动 StopVnStory
        private bool _autoStopOnFinished = true;
        // 对话结束后还没清掉的演出资源（头像、背景、角色与特效、音频）。对话一结束就清的话，
        // 最后一句在收场淡出之前就变了样：头像消失、角色与背景先退场、特效撤掉。
        // 所以留在场上，等收场淡出走完（StopVnStory）或下一段开播（OnConversationStart）时再清。
        private bool _isStageClearPending;

        // 收场淡出进行中（StopVnStory 已调用、FinishStop 还没跑）。收尾动作放在字段里而不是只挂在淡出的回调上：
        // 淡出途中又开新剧情时要当场收完，途中再次 StopVnStory 时要能把回调并进来。
        private bool _isStopping;
        // 这次收场是否要停掉 Dialogue System 的对话。
        private bool _stopEndsConversation;
        // 收场真正停妥后的回调。
        private Action _onStopped;
        // AbortVnStory 调过几次。它作废一切登记，还没走完的收尾与播放器的连播队列靠它发现自己已被作废。
        internal int AbortSerial { get; private set; }
        // 正在由本类主动停对话，期间收到的 OnConversationEnd 先不兑现播完回调（见 StopStoryConversation）。
        private bool _isStoppingConversation;
        // 上面那段期间确实有对话结束，停完后要补兑现。
        private bool _isFinishDeferred;
        // 最近一次开播是否真的开始了：由 OnConversationStart 置位。
        private bool _hasConversationStarted;
        // 最近一次开播没播起来。开场黑幕据此揭幕，不去等一个不会出现的对话框。
        private bool _isStartFailed;

        /// <summary>
        /// 开始 Vn故事系统
        /// </summary>
        /// <param name="conversationName">要播放的对话名称。为空则只做淡入、不播对话。</param>
        /// <param name="onFinished">对话<b>播放完成后</b>的回调。
        /// <para>⚠️ 自然播完与中途 <see cref="StopVnStory"/> <b>都会</b>触发——两者都经 Dialogue System
        /// 同一个 <c>OnConversationEnd</c> 收口。需要区分的话，在回调里查 <see cref="LastEndReason"/>。</para>
        /// <para>没播起来（返回 <c>false</c>）时<b>不会</b>触发。</para>
        /// <para>⚠️ 自然播完时，回调运行在 <c>ConversationController.Close()</c> 的广播里，此时 Dialogue System
        /// 尚未走完收尾。在回调里直接开下一段对话是可行的（见 <paramref name="autoStopOnFinished"/>），
        /// 但更重的重入操作建议自行延后一帧。由 StopVnStory 停下的，回调在对话停妥之后才触发。</para></param>
        /// <param name="autoStopOnFinished">对话播放完成后是否自动调用 <see cref="StopVnStory"/>，默认 <c>true</c>。
        /// <para>传 <c>false</c> 用于「一段接一段连播」：UI 与背景留在场上，由调用方自行决定何时收场。</para>
        /// <para>1.8.2 起对话结束时不当场清场：最后一句的头像、角色、背景与音频留在场上，
        /// 这次 StopVnStory 把它们与 UI 一起淡出，淡完再清，并复位 <c>_isVnStoryStarted</c>，
        /// 好让下一次 StartVnStory 能重新走一遍淡入。</para></param>
        /// <param name="skipStartEntryConditions">是否<b>跳过入口节点的条件判定</b>，默认 <c>false</c>。
        /// <para>Dialogue System 的条件挂在<b>节点</b>上、在<b>遍历出边时</b>求值。会话的 START 指向首个真实
        /// 节点，于是那个节点的条件顺带充当了「本会话的准入门」：条件不成立时（<c>falseConditionAction</c>
        /// 为 Block）START 就没有任何有效出边，<c>StartConversation</c> 原地返回——
        /// <b>一行都不播，也不发 OnConversationEnd</b>，调用方只看到「点了没反应」。</para>
        /// <para>传 <c>true</c> 改为直接以首个真实节点作为入口开播，那道门便不再被求值。用于
        /// 「剧情回顾」这类<b>准入已由外部判定</b>的场景——能不能看由存档/节点树说了算，
        /// 不该再受当前存档槽的选择变量影响。</para>
        /// <para>只影响入口这一步：开播之后各节点出边上的条件（含跨会话链接的分支选择）<b>照常求值</b>。</para></param>
        /// <returns>指定的对话是否真的开始了。<c>false</c> = 没播起来（名字不存在、入口条件不成立、
        /// 或已有别的对话在进行），原因已打警告，为它淡入的对话框会收回。未指定对话名称时恒为 <c>true</c>。</returns>
        public bool StartVnStory(string conversationName = null, Action onFinished = null,
            bool autoStopOnFinished = true, bool skipStartEntryConditions = false)
        {
            // 上一次收场还在淡出：当场收完再开。否则旧对话还占着，Dialogue System 默认不打断它，新剧情会被拒播。
            FinishStop();

            bool isFadedInHere = !_isVnStoryStarted;
            bool wasStageHidden = _isStageHidden;
            // 会话级的淡入只做一次；重复调用时跳过，但不能连带把下面的「开始对话」也吞掉。
            // 一度是整个方法早退，于是：剧情自然播完后 _isVnStoryStarted 无人清除
            // （自然结束不经过 StopVnStory，VnStoryPlayer 也只翻自己的 IsPlaying），
            // 此后再播任何一段剧情都是静默空操作。
            if (!_isVnStoryStarted)
            {
                _isVnStoryStarted = true;

                // 淡入 UI
                FadeInUI();
                // 淡入 背景;
                FadeInBackground();
                // 淡入 角色、特效
                FadeInActorsAndEffects();
            }

            if (string.IsNullOrEmpty(conversationName))
            {
                // 没有对话可等，onFinished 永远不会被触发。静默丢弃极难排查，故明确告警。
                if (onFinished != null)
                    Debug.LogWarning("剧情演出 >> StartVnStory 未传入对话名称，onFinished 不会被触发。", this);
                return true;
            }

            // 没播起来时要还原成原来的登记：正在进行的那段对话还等着它的回调
            var previousConversation = _pendingFinishConversation;
            var previousOnFinished = _onStoryFinished;
            var previousAutoStop = _autoStopOnFinished;

            // 上一次登记的回调还没兑现就被顶掉：多半是漏了停止、或重复调用。告警但不阻断。
            if (_onStoryFinished != null)
                Debug.LogWarning($"剧情演出 >> '{_pendingFinishConversation}' 的 onFinished 尚未触发，" +
                                 $"已被 '{conversationName}' 覆盖。", this);

            _pendingFinishConversation = conversationName;
            _onStoryFinished = onFinished;
            _autoStopOnFinished = autoStopOnFinished;

            // 开始 指定的对话演出
            _hasConversationStarted = false;
            StartStoryConversation(conversationName, skipStartEntryConditions);
            _isStartFailed = !_hasConversationStarted;
            if (!_isStartFailed) return true;

            // Dialogue System 播不起来时直接返回、不发任何消息。不在这里收拾的话，
            // 空对话框会一直挡在屏幕上，登记的回调也永远等不到。
            _pendingFinishConversation = previousConversation;
            _onStoryFinished = previousOnFinished;
            _autoStopOnFinished = previousAutoStop;
            Debug.LogWarning($"剧情演出 >> '{conversationName}' 没有播起来：{DescribeStartFailure(conversationName)}", this);

            // 只收演出，不停对话：此刻若有对话在进行，那是别处启动的
            if (isFadedInHere || autoStopOnFinished && !DialogueManager.IsConversationActive) StopVnStory(false);
            // 那段对话的角色原本显示着的，不跟着藏起来
            if (_isStageHidden && !wasStageHidden && DialogueManager.IsConversationActive) FadeInActorsAndEffects();
            return false;
        }

        private static string DescribeStartFailure(string conversationName)
        {
            if (DialogueManager.IsConversationActive)
                return $"'{DialogueManager.lastConversationStarted}' 还在进行，Dialogue System 没有开启打断。";

            var database = DialogueManager.hasInstance ? DialogueManager.masterDatabase : null;
            return database == null || database.GetConversation(conversationName) == null
                ? "剧情库里没有这个会话，请检查名称。"
                : "没有可播的首句，多半是首句的条件不成立。准入已由外部判定时可传 skipStartEntryConditions。";
        }
        
        /// <summary>
        /// 停止 Vn故事系统。
        /// <para>⚠️ 本方法只是<b>开始</b>收场：UI 要淡出约半秒，对话要等淡出走完才真正停。
        /// 需要「等它彻底停妥」的调用方（如演出黑幕的收场转场）请用 <paramref name="onComplete"/>，
        /// 别在本方法返回后就当作已经停了。</para>
        /// </summary>
        /// <param name="clearAllData">清除 所有数据</param>
        /// <param name="onComplete">收场<b>真正完成</b>后的回调：对话已停、UI 已淡到全透明。
        /// <para>本来就没在演出时立刻兑现——「已经是收场状态」也是一种完成，
        /// 否则等它的调用方会挂在那儿等一个永远不来的信号。上一次收场还在淡出时并进那一次，等它停妥。</para></param>
        public void StopVnStory(bool clearAllData = true, Action onComplete = null)
        {
            if (_isStopping)
            {
                // 停不停对话以开始收场的那次为准：先「暂时离开」、宿主物体随后停用又触发一次普通停止是常见顺序，
                // 对话要留着。这时要彻底停掉请用 AbortVnStory
                _onStopped += onComplete;
                return;
            }
            if (!_isVnStoryStarted)
            {
                ClearStageIfPending();
                if (!DialogueManager.IsConversationActive)
                {
                    ResumeHostMusic();
                    // 暂时离开之后，对话在后台自己播完了：没有淡出可走，这里就是停妥
                    if (_isStoryRunning)
                    {
                        ClearConversationFence();
                        RaiseStoryEnded();
                    }
                }
                onComplete?.Invoke();
                return;
            }
            _isVnStoryStarted = false;
            CloseInteractions();
            _isStopping = true;
            _stopEndsConversation = clearAllData;
            _onStopped = onComplete;
            if (clearAllData && DialogueManager.IsConversationActive && !_isStoppedByFence) LastEndReason = EVnStoryEndReason.Stopped;

            // 淡出 背景
            FadeOutBackground();
            // 淡出 角色、特效
            FadeOutActorsAndEffects();
            // 淡出 UI。放在最后：没有可淡的东西时它会当场回调
            FadeOutUI(FinishStop);
        }

        // 开始收场时触发。历史面板靠它关掉自己：它让剧情暂停着，不关的话淡出走不动，关闭按钮又随对话界面一起失效
        internal event Action StoryClosing;

        /// <summary>收场已经开始、淡出还没走完。</summary>
        internal bool IsClosing => _isStopping;

        /// <summary>
        /// 演出界面是否已经完整地摆在玩家面前：淡入走完、没在收场、没有黑幕转场。
        /// </summary>
        internal bool IsStoryUiReady => _isVnStoryStarted && _isUiFadeInCompleted && _screenMaskRoutine == null;

        /// <summary>
        /// 收场的第一步：收回快进与跳过（否则淡出的这段时间里还在一句句往下推），关掉开着的历史面板。
        /// </summary>
        private void CloseInteractions()
        {
            if (Playback) Playback.HandleStoryClosing(_isStoppedByFence);
            StoryClosing?.Invoke();
        }

        /// <summary>
        /// 收场的收尾：淡出走完时执行；淡出途中又开新剧情时由 <see cref="StartVnStory"/> 与
        /// <see cref="VnStoryPlayer"/> 提前执行。只会执行一次，不在收场时是空操作。
        /// </summary>
        internal void FinishStop()
        {
            if (!_isStopping) return;
            _isStopping = false;
            var onStopped = _onStopped;
            _onStopped = null;
            int abortSerial = AbortSerial;

            // 停止 当前的对话演出。
            bool isConversationEnded = _stopEndsConversation && StopStoryConversation();

            // UI 已经淡完，对话结束时留在场上的演出资源到此才清（上一行停对话发出的 OnConversationEnd 也只是登记清场）
            ClearStageIfPending();

            // 围栏撑到这里才撤：StopVnStory 只是**开始**收场，对话要等淡出结束才真正停。
            // 若在一开始就撤，这半秒里玩家再点几下，后续那些行就成了「没围栏」的
            // 普通行——会被播出来、也会被宿主记进已读与解锁。围栏留到最后一刻，
            // 这段窗口里的行才会继续被 OnConversationLine 挡在门外。
            // 只是暂时离开（没停对话）时留着，回来续播仍不能流出边界。场景音乐同理：剧情的音乐还在放。
            if (!DialogueManager.IsConversationActive)
            {
                ClearConversationFence();
                ResumeHostMusic();
            }
            ShowHiddenUi();

            // 登记的播完回调先取出来：宿主可能在 StoryEnded 里直接开下一段，会把它顶掉，重播同一段时还会被当场兑现
            var finish = isConversationEnded ? TakePendingFinish() : null;

            // 赶在回调之前：宿主可能在回调里直接开下一段，那时再报就分不清报的是哪一场了
            if (!DialogueManager.IsConversationActive) RaiseStoryEnded();

            // 播完回调放在清场与撤围栏之后：宿主可能在里面直接开下一段，不能再被上面几步误伤
            if (AbortSerial == abortSerial) finish?.Invoke();

            // 收场到此为止才算走完。演出黑幕等的就是这一刻——早一步揭幕，
            // 玩家会看见对话框还剩半截透明度浮在下一层界面上。
            if (AbortSerial != abortSerial) return;   // 播完回调里调了 AbortVnStory，一并作废
            // 宿主回调抛异常不能穿出去：本方法可能正跑在 StartVnStory 里，新剧情会因此开不了
            try { onStopped?.Invoke(); }
            catch (Exception e) { Debug.LogException(e, this); }
        }

        /// <summary>
        /// 立即终止剧情演出：宿主回标题、读档这类「整局作废」的时刻用，当帧收拾干净。
        /// <list type="bullet">
        ///   <item>作废 <see cref="StartVnStory"/> 登记的播完回调（<c>onFinished</c> 与自动收场），
        ///         以及还没兑现的 <see cref="StopVnStory"/> 回调——都不会被触发。</item>
        ///   <item>停掉黑幕转场（转场回调不再兑现），揭掉黑幕。</item>
        ///   <item>停掉 Dialogue System 正在进行的对话（照常派发 <c>OnConversationEnd</c>），撤会话围栏。</item>
        ///   <item>对话框立刻透明、不挡点击（不淡出），清舞台（头像、背景、角色与特效、音频），隐藏 UI 的恢复显示。</item>
        ///   <item>清空对话历史。</item>
        /// </list>
        /// <para>与 <see cref="StopVnStory"/> 的分工：剧情途中暂时离开、之后还要接着播时用 <c>StopVnStory(false)</c>（淡出、保留对话）；
        /// 正常收场用 <c>StopVnStory()</c>（淡出完再停对话、触发播完回调）。<c>StopVnStory(false)</c> 之后对话仍在进行，
        /// 再调 <c>StopVnStory(true)</c> 会因为已不在演出中而直接返回，那时要彻底收拾就用本方法。</para>
        /// <para>没在演出、也没有残留对话时调用无副作用。演出暂停（<see cref="Pause"/>）中也可以调，暂停状态不变。</para>
        /// </summary>
        public void AbortVnStory()
        {
            // 先作废播完回调：下面停对话会派发 OnConversationEnd，不能再兑现它
            _pendingFinishConversation = null;
            _onStoryFinished = null;
            _autoStopOnFinished = true;
            _isStopping = false;
            _onStopped = null;
            AbortSerial++;
            _isStoppedByFence = false;   // 撞围栏的淡出途中作废：下面收场时不能再当作“后面还有下一段”

            // 黑幕转场：停协程（开播 / 收场的回调都不再兑现），揭掉黑幕
            StopScreenMaskRoutine();
            if (screenMaskCanvasGroup)
            {
                ToolkitTween.Kill(screenMaskCanvasGroup);
                _screenMaskTween = default;
                screenMaskCanvasGroup.alpha = 0f;
                screenMaskCanvasGroup.blocksRaycasts = false;
            }

            CloseInteractions();

            // 停对话、撤围栏
            if (DialogueManager.hasInstance && DialogueManager.isConversationActive) StopStoryConversation();
            ClearConversationFence();

            // 对话框：停掉在途的淡入 / 淡出（不让它们的完成回调再跑），直接置为透明、不挡点击
            _isVnStoryStarted = false;
            if (uiCanvasGroup) VnTween.Kill(uiCanvasGroup);
            InitUI();
            if (!uiCanvasGroup) SetUiRaycasterEnabled(false);

            // 清舞台：对话结束时留在场上的、还没结束的，一并清掉
            _isStageClearPending = true;
            ClearStageIfPending();
            ResumeHostMusic();
            Backlog.Clear();

            ShowHiddenUi();

            _currentConversationTitle = null;
            if (_isStoryRunning) LastEndReason = EVnStoryEndReason.Aborted;
            RaiseStoryEnded();
        }

        // 隐藏 UI 期间收场：宿主的画布与全屏点击捕获器都要还原，否则下一层界面看不见、第一下点击被吃掉
        private void ShowHiddenUi()
        {
            var hider = GetComponent<VnUiHider>();
            if (hider && hider.IsHidden) hider.Show();
        }

        /// <summary>
        /// 开始 对话。
        /// </summary>
        /// <param name="conversationName">要播放的 对话名称。</param>
        /// <param name="skipStartEntryConditions">跳过入口节点的条件判定，见
        /// <see cref="StartVnStory"/> 的同名参数。</param>
        private void StartStoryConversation(string conversationName, bool skipStartEntryConditions = false)
        {
            if (string.IsNullOrEmpty(conversationName)) return;

            // 停止 正在进行的对话
            // StopStoryConversation();
            RestoreUnloadedVariables();
            // 同步 所有外部变量值到Dialogue System。
            SetAllVariablesToDialogueSystem();

            // 指定入口节点开播，Dialogue System 便不会去求值 START 那条出边上的条件。
            // 解析不出首节点时回落到常规开播：宁可让那道门继续拦着，也不要静默播错位置。
            var initialEntryId = skipStartEntryConditions ? ResolveFirstEntryId(conversationName) : -1;
            if (initialEntryId >= 0)
            {
                DialogueManager.StartConversation(conversationName, null, null, initialEntryId);
                return;
            }

            // 开始新的对话
            DialogueManager.StartConversation(conversationName);
        }

        /// <summary>
        /// 解析某个会话的<b>首个真实节点</b> id —— 即 START 那条出边所指向的节点。
        /// </summary>
        /// <param name="conversationName">对话名称（Conversation Title）。</param>
        /// <returns>首个真实节点的 id；会话不存在、没有 START、或 START 没有指向本会话内节点的
        /// 出边时返回 <c>-1</c>（调用方据此回落到常规开播）。</returns>
        /// <remarks>只认落在<b>本会话内</b>的出边：START 也可以直接链去别的会话，
        /// 那种情形没有「本会话的首节点」可言，交给 Dialogue System 自己按常规流程处理。</remarks>
        public static int ResolveFirstEntryId(string conversationName)
        {
            if (string.IsNullOrEmpty(conversationName)) return -1;

            var database = DialogueManager.hasInstance ? DialogueManager.masterDatabase : null;
            var conversation = database != null ? database.GetConversation(conversationName) : null;
            if (conversation == null) return -1;

            var startEntry = conversation.GetFirstDialogueEntry();
            if (startEntry == null || startEntry.outgoingLinks == null) return -1;

            foreach (var link in startEntry.outgoingLinks)
            {
                if (link != null && link.destinationConversationID == conversation.id)
                    return link.destinationDialogueID;
            }
            return -1;
        }
        
        /// <summary>
        /// 停止 当前对话。期间收到的「对话结束」不当场兑现播完回调：<c>DialogueManager.StopConversation</c>
        /// 在广播结束消息之后还会把当前会话控制器置空，宿主若在回调里开了下一段，那段会当场变成没人管的孤儿。
        /// </summary>
        /// <returns>是否有对话因此结束。为 <c>true</c> 时由调用方兑现 <see cref="TakePendingFinish"/>。</returns>
        private bool StopStoryConversation()
        {
            _isStoppingConversation = true;
            _isFinishDeferred = false;
            try { DialogueManager.StopConversation(); }
            finally { _isStoppingConversation = false; }
            return _isFinishDeferred;
        }
        
        /// <summary>
        /// 获取所有 对话名称 列表。
        /// </summary>
        /// <returns></returns>
        public string[] GetAllConversationName()
        {
            // 获取所有对话名称列表
            var conversationNames = DialogueManager.MasterDatabase.conversations.ConvertAll(c => c.Title).ToArray();
            
            return conversationNames;
        }

        // ── Dialogue System 的消息处理器（以下五个） ─────────────────────────────
        //
        // 它们由 DialogueManager 经 BroadcastMessage **按方法名字符串**调用，代码里没有任何
        // 直接引用。两个后果，两条应对：
        //
        // ① **托管裁剪**：对 IL2CPP 的静态分析器而言，这是「没有任何调用方的方法」——
        //    教科书级的裁剪目标。目前 ProjectSettings 的 managedStrippingLevel 未设、走默认 Low，
        //    不裁用户程序集，所以尚未发作；一旦为移动端调到 Medium / High 就会变成真 bug
        //    （本工程 Android 已是 IL2CPP）。故一律加 [Preserve]。
        // ② **可覆写**：Pixel Crushers 自己的组件把这些声明为 public virtual（其插件内有 32 处），
        //    子类得以拦截或扩展演出流程。本类此前是 private，比任何一个 PC 组件都严。
        //    它们所在的类都不是 sealed、当前也没有任何子类，故提升为 public virtual 纯属加法。
        //
        // ⚠️ 覆写时务必调用 base，否则整条演出链路会断掉。

        /// <summary>
        /// 当 对话 开始。由 Dialogue System 经 <c>BroadcastMessage</c> 调用。
        /// <para>覆写点：可在此切换输入模式等。<b>请调用 base。</b>
        /// 连播的每一段都会触发；场景音乐的暂停与恢复不必在这里做，见 <see cref="IVnAudioHostMusic"/>。</para>
        /// </summary>
        /// <param name="actor"></param>
        [Preserve]
        public virtual void OnConversationStart(Transform actor)
        {
            _hasConversationStarted = true;
            _isStoryRunning = true;
            if (_replay == null) IsReplaying = false;   // 回放结束后接着开的普通剧情
            _isStoppedByFence = false;

            // 上一段结束时留在场上的演出资源，赶在新一段的首行之前清掉：首行在本消息之后才处理，
            // 新一段的角色 / 背景不会被误清。
            ClearStageIfPending();
            // 离开期间宿主自己开了新对话：它的角色照常出场
            _isStageHidden = false;
        }

        /// <summary>
        /// 当 Dialogue System 准备某一行。由它经 <c>SendMessage</c> 调用，早于给该行打「已显示」标记。
        ///
        /// <para>在这里把该行所属会话的已读状态推进 Lua。<b>不能挪到 <see cref="OnConversationStart"/></b>：
        /// 跨会话链接进入的会话不发那条消息，它的已读会既不从存档恢复、也不写进存档；
        /// 而指定入口节点开播时，首行的标记早在那条消息之前就打好了，再水合会把它覆盖回未读。</para>
        /// <para>覆写点：<b>请调用 base</b>，否则已读记录不生效。</para>
        /// </summary>
        [Preserve]
        public virtual void OnPrepareConversationLine(DialogueEntry entry)
        {
            if (entry == null) return;
            VnReadHistory.EnsureSimStatusEnabled();
            ReadHistory.HydrateConversation(entry.conversationID);
        }

        /// <summary>
        /// 当 对话 结束。由 Dialogue System 经 <c>BroadcastMessage</c> 调用。
        /// <para>覆写点：可在此恢复输入模式等。<b>请调用 base</b>——
        /// base 登记清场，全部演出资源靠它在收场淡出走完或下一段开播时回收，跳过会造成句柄泄漏。</para>
        /// <para>1.8.2 起不当场清场：最后一句的头像、角色、背景、特效与音频留到收场淡出走完
        /// （<see cref="StopVnStory"/>）或下一段开播（<see cref="OnConversationStart"/>）时再清。</para>
        /// </summary>
        /// <param name="actor"></param>
        [Preserve]
        public virtual void OnConversationEnd(Transform actor)
        {
            _isStageClearPending = true;

            // 赶在播完回调之前还原：宿主多半在回调里存档、刷新界面
            EndReplay();

            // 播放完成收尾：触发 StartVnStory 登记的回调，并按需自动收场。
            // 回调里若接着播下一段，清场在新一段的 OnConversationStart 里先做完，新一段的角色 / 背景不受影响。
            if (_isStoppingConversation)
            {
                _isFinishDeferred = true;
                _currentConversationTitle = null;
                return;
            }

            // 回放是给这一段设的围栏。自然播完就撤，回调里接着开的下一段不能被它拦下
            if (IsReplaying) ClearConversationFence();

            // 与 Dialogue System 判断“播完了”同一个条件。后面还有台词或选项就结束的，是被别处直接停掉的（没有经过本类）；
            // 状态为空是在选项上按了取消
            var state = DialogueManager.instance.conversationController?.currentState;
            bool isFinished = state != null && !state.HasValidNPCResponse() && !state.HasValidPCResponses();
            LastEndReason = isFinished ? EVnStoryEndReason.Finished : EVnStoryEndReason.Stopped;
            string finishedTitle = isFinished ? _currentConversationTitle : null;
            _currentConversationTitle = null;
            bool isReplay = IsReplaying;
            TakePendingFinish()?.Invoke();
            // 放在播完回调之后：在这两个地方接着开下一段都可以，回调先登记的不会被事件里开的顶掉
            if (finishedTitle != null && !isReplay) RaiseConversationEvent(ConversationCompleted, finishedTitle);
        }

        /// <summary>
        /// 清掉对话结束时留在场上的演出资源（见 <see cref="_isStageClearPending"/>）。没有待清的就什么都不做。
        /// </summary>
        private void ClearStageIfPending()
        {
            if (!_isStageClearPending) return;
            _isStageClearPending = false;

            // 清除所有 对话 头像图像
            ClearAllDialogueHeadImage();
            // 清除 对话 头像预制体
            ClearAllDialogueHeadPrefab();
            // 清空并隐藏 背景图像组件
            ClearAllBackground();
            // 清除所有 角色 预制体。场景特效 也会全部清除。
            ClearAllActors();
            // 清除所有 背景音乐与环境音
            ClearAllChannels();
            // 清除所有 音效与语音
            ClearAllSfx();
        }

        /// <summary>
        /// 取出对话播放完成后的收尾，由调用方兑现：触发 <see cref="StartVnStory"/> 登记的 onFinished，
        /// 并按登记时的选择决定是否自动 <see cref="StopVnStory"/>。没有登记、或结束的不是登记的那段时返回 <c>null</c>。
        ///
        /// <para>只认「结束的这段正是本次等待的那段」：<c>OnConversationEnd</c> 对**任何**对话都会触发，
        /// 包括剧本链去的其它对话与别处启动的联动对话。判据取
        /// <c>DialogueManager.lastConversationEnded</c>——它由 <c>ConversationController.Close()</c>
        /// 在广播 <c>OnConversationEnd</c> 的<b>前一行</b>写入，此刻取到的必然是刚结束的那段。</para>
        /// </summary>
        private Action TakePendingFinish()
        {
            if (string.IsNullOrEmpty(_pendingFinishConversation)) return null;
            if (DialogueManager.lastConversationEnded != _pendingFinishConversation) return null;

            // ⚠️ 先取出、再清空、最后才调用，两个理由：
            // ① 回调里若再次 StartVnStory，新登记的那份不会被本次的清空抹掉；
            // ② 当「角色是对话管理器的父物体」时，DS 的 InformParticipants 会把 OnConversationEnd
            //    广播两遍（它只挡住了 actor / conversant 恰好**就是**管理器的情形）。
            //    清空在前，回调便只会执行一次。
            var onFinished = _onStoryFinished;
            var autoStop = _autoStopOnFinished;
            _pendingFinishConversation = null;
            _onStoryFinished = null;
            _autoStopOnFinished = true;
            return () => FinishStoryConversation(onFinished, autoStop);
        }

        private void FinishStoryConversation(Action onFinished, bool autoStop)
        {
            try
            {
                onFinished?.Invoke();
            }
            catch (Exception e)
            {
                // 宿主回调抛异常不能把 DS 的收尾带崩：本方法运行在 ConversationController.Close()
                // 的 BroadcastMessage 里，异常穿出去会让 Close() 后半段
                //（把本次会话从活动列表移除、清空 currentConversationState）不再执行。
                Debug.LogException(e, this);
            }

            // 回调里已经接着开了下一段时不收场，否则刚起头的新剧情会被立刻淡出。
            // 此刻本段的 isActive 已在 Close() 里置 false，所以这里为 true 只可能是新开的那段。
            if (autoStop && !DialogueManager.IsConversationActive) StopVnStory();
        }
        
        /// <summary>
        /// 当 对话行 开始。由 Dialogue System 经 <c>BroadcastMessage</c> 调用，是整条演出的分发中枢。
        /// <para>覆写点：可在 base 之前做前置处理、之后做收尾，或整段替换以自定义分发顺序。
        /// <b>不调 base 就等于关掉全部演出</b>（背景 / 角色 / 特效 / 音频 / 玩法系统都在里面）。</para>
        /// </summary>
        /// <param name="subtitle"></param>
        [Preserve]
        public virtual void OnConversationLine(Subtitle subtitle)
        {
            if (subtitle == null) return;

            // 越出会话围栏：拦停，不播这一行（详见 SetConversationFence）
            if (IsOutsideConversationFence(subtitle))
            {
                string completedTitle = _currentConversationTitle;
                _currentConversationTitle = null;
                if (!_isStopping)   // 收场淡出途中流到这里的，原因仍是被停掉
                {
                    _isStoppedByFence = true;
                    LastEndReason = EVnStoryEndReason.Fenced;
                }
                StopVnStory();
                // 收场会停掉对话的，这一句的文字不该在淡出途中露出来：不显示它，也不让它自己往下走，上一句留在原处陪着淡完
                if (_isStopping && _stopEndsConversation)
                {
                    subtitle.formattedText.noSubtitle = true;
                    subtitle.sequence = "Delay(99999)";
                }
                if (completedTitle != null && !IsReplaying) RaiseConversationEvent(ConversationCompleted, completedTitle);
                HideIfConversationClosed(subtitle);
                return;
            }

            // 记进对话历史
            RecordBacklog(subtitle);

            // 处理 对话变化
            OnConversationLineDialogueChange(subtitle);
            // 处理 头像预制体变化。必须排在 OnConversationLineDialogueChange 之后：
            // 它要先让图片头像那一路把本行的 DialogueHead 处理完，才好判断该不该把图片头像清掉。
            OnConversationLineDialogueHeadPrefabChange(subtitle);
            // 处理 背景变化
            OnOnConversationLineBackgroundChange(subtitle);
            // 处理 角色变化
            OnConversationLineActorChange(subtitle);
            // 处理 特效变化
            OnConversationLineEffectChange(subtitle);
            // 处理 音频变化
            OnConversationLineAudioChange(subtitle);
            // 处理 玩法系统
            OnConversationLineGamePlaySystem(subtitle);

            // 分支选项落地通知。带「选项按钮已读变量」字段的节点即分支选项节点——
            // 这是本包与剧本的既有约定（该字段同时驱动选项按钮的已读 UI）。
            // 此刻节点的 Script（写入已读标记与选择变量）已由 Dialogue System 执行完毕：
            // ConversationModel.GetState 先 ExecuteEntry（Lua.Run userScript）后才轮到本广播，
            // 子类在这里读取选择变量拿到的必然是新值。
            var isReadVariable = Field.LookupValue(subtitle.dialogueEntry.fields,
                conversationResponseButtonVariableIsReadFieldTitle);
            if (isReadVariable != null) OnConversationChoiceSelected(subtitle);

            TrackConversation(subtitle);
            HideIfConversationClosed(subtitle);
        }

        // 会话事件是在 Dialogue System 显示这一句的途中发出的。宿主在里面换播了别的，这一句就不能再显示，否则会盖掉新剧情的第一句
        private static void HideIfConversationClosed(Subtitle subtitle)
        {
            var record = subtitle.activeConversationRecord;
            if (record != null && !record.isConversationActive) subtitle.sequence = "None()";
        }

        /// <summary>
        /// 当 玩家选中了一个分支选项（该选项的对话行开始播放、其 Script 已执行完毕）。
        /// <para>覆写点：宿主子类在此记录剧情选择（读取刚被 Script 写入的选择变量）、
        /// 触发选择时自动存档等。基类空实现，覆写无须调用 base。</para>
        /// <para>判定依据是节点上的「选项按钮已读变量」字段
        /// （<see cref="ConversationResponseButtonVariableIsReadFieldTitle"/>）——
        /// 没配该字段的响应节点（如「全部阅读后继续」的汇合选项）不会触发本通知。</para>
        /// </summary>
        /// <param name="subtitle">选项节点的字幕。conversationID / dialogueEntry 可定位到具体选项。</param>
        protected virtual void OnConversationChoiceSelected(Subtitle subtitle)
        {
        }
        
        /// <summary>
        /// 当 对话行 结束。由 Dialogue System 经 <c>BroadcastMessage</c> 调用。
        /// <para>本类不需要在这里做任何事，方法体刻意留空——它存在的意义是作为覆写点：
        /// 子类可在每行对话演完之后插入自己的逻辑（结算、埋点、条件判定等）。</para>
        /// </summary>
        /// <param name="subtitle"></param>
        [Preserve]
        public virtual void OnConversationLineEnd(Subtitle subtitle)
        {
        }
        #endregion
        
        #region UI设置
        [Header("UI设置")]
        [Tooltip("UI Canvas 组件")]
        [SerializeField] private Canvas uiCanvas;
        [Tooltip("UI CanvasGroup 组件（用于控制 UI淡入淡出）")]
        [SerializeField] private CanvasGroup uiCanvasGroup;

        // 当前是否正在淡入UI。用于控制在拖拽过程中 不切换动画动作播放器时，保持UI状态不变。
        private bool _isUiFadeIn;

        // UI 淡入是否已经**走完**。_isUiFadeIn 在淡入刚开始时就为 true，那半秒里对话框还只有
        // 一点点不透明度；演出黑幕要判断「对话框真的显示出来了没有」，看的是本旗子。
        private bool _isUiFadeInCompleted;
        
        /// <summary>
        /// 初始化 UI设置
        /// </summary>
        private void InitUI()
        {
            // 初始化 UI设置
            // UI画布组 初始化非激活。等待其他系统 调用打开。
            if (uiCanvasGroup)
            {
                uiCanvasGroup.alpha = 0f;
                uiCanvasGroup.interactable = false; // 不可交互
                uiCanvasGroup.blocksRaycasts = false; // 不接收射线
            }
            _isUiFadeIn = false;
            _isUiFadeInCompleted = false;
        }
        
        /// <summary>
        /// 淡入 UI
        /// </summary>
        private void FadeInUI()
        {
            if (_isUiFadeIn) return; // 已经是淡入状态则不重复执行
            _isUiFadeIn = true;
            // 新一轮淡入开始，先把「已淡完」复位。
            _isUiFadeInCompleted = false;
            
            // 淡入 UI
            if (uiCanvasGroup)
            {
                // 打断在途的淡出：同一目标上先起的补间照样会走完并触发回调
                VnTween.Kill(uiCanvasGroup);
                // 淡入动画
                VnTween.FadeCanvasGroup(uiCanvasGroup, 1f, 0.5f, unscaled: false, onComplete: () =>
                {
                    // uiCanvasGroup可用
                    uiCanvasGroup.interactable = true; // 可交互
                    uiCanvasGroup.blocksRaycasts = true; // 接收射线
                    _isUiFadeInCompleted = true;
                });
            }
            else if (uiCanvas)
            {
                uiCanvas.gameObject.SetActive(true);
                // 与 FadeOutUI 的兜底路径成对：那里断掉了射线，这里必须收回来，否则淡出过一次 UI 就永久失灵。
                SetUiRaycasterEnabled(true);
                _isUiFadeInCompleted = true;
            }
            else
            {
                // 两者都没配：没有可淡入的东西，那就当它「已经淡完了」。
                // 否则等这面旗子的演出黑幕会一路等到超时，白白黑屏几秒。
                _isUiFadeInCompleted = true;
            }
        }
        
        /// <summary>
        /// 淡出 UI
        /// </summary>
        /// <param name="onComplete"></param>
        private void FadeOutUI(Action onComplete)
        {
            if (_isUiFadeIn == false) // 已经是淡出状态则不重复执行
            {
                onComplete?.Invoke();
                return;
            }
            _isUiFadeIn = false;
            _isUiFadeInCompleted = false;
            
            // 淡出 UI
            if (uiCanvasGroup)
            {
                // DialogueSystem需要uiCanvas保持激活状态，因此 不进行非激活设置。
                // uiCanvasGroup不可用
                uiCanvasGroup.interactable = false; // 不可交互
                uiCanvasGroup.blocksRaycasts = false; // 不接收射线
                // 打断在途的淡入，否则它走完时会把上面两项改回去，留下一张看不见却拦着点击的对话框
                VnTween.Kill(uiCanvasGroup);
                // 淡出动画
                VnTween.FadeCanvasGroup(uiCanvasGroup, 0f, 0.5f, unscaled: false, onComplete: () =>
                {
                    // 完成回调
                    onComplete?.Invoke();
                });
            }
            else if (uiCanvas)
            {
                // 走到这里的前提就是 uiCanvasGroup 为空——此处一度仍在给 uiCanvasGroup 赋值，
                // 必然 NRE，且异常发生在 onComplete 之前，对话因此永远停不下来。
                //
                // 没有 CanvasGroup 就没有 alpha 可淡、也没有 interactable 可关，能做的只有断掉射线。
                // 不用 SetActive(false)：上面那条注释说得很清楚，DialogueSystem 需要 uiCanvas 保持激活。
                // GraphicRaycaster.enabled 正是 blocksRaycasts 的对应物，且不动激活状态。
                SetUiRaycasterEnabled(false);
                // 完成回调
                onComplete?.Invoke();
            }
            else
            {
                // 两者都没配：没有可淡出的东西，但回调仍必须触发，
                // 否则 StopVnStory 里的 StopStoryConversation 永远不会执行。
                onComplete?.Invoke();
            }
        }

        /// <summary>
        /// 开关 <see cref="uiCanvas"/> 上的射线投射器。仅用于没有 <see cref="uiCanvasGroup"/> 的兜底路径，
        /// 承担 <c>CanvasGroup.blocksRaycasts</c> 的角色。组件缺席时静默跳过。
        /// </summary>
        private void SetUiRaycasterEnabled(bool enable)
        {
            // 暂停中射线投射器由 Pause 关着：只记下想要的状态，Resume 时再生效
            if (_isPaused)
            {
                _uiRaycasterEnabledBeforePause = enable;
                return;
            }

            if (!uiCanvas) return;
            var raycaster = uiCanvas.GetComponent<GraphicRaycaster>();
            if (raycaster) raycaster.enabled = enable;
        }
        #endregion

        #region 全局暂停
        // 剧情演出的全局暂停。宿主在游戏暂停时调用，也可以按需单独用；与 Time.timeScale 无关。
        private bool _isPaused;
        // 暂停时由本类停下的 Dialogue System。它早已被别处暂停的话本类不碰，继续时也不放开。
        private bool _pausedDialogueSystem;
        // 暂停时停下的语音 Key，继续时逐个接着放。
        private readonly List<string> _pausedVoiceKeys = new List<string>();
        // 暂停前对话画布射线投射器的开关。
        private bool _uiRaycasterEnabledBeforePause;

        /// <summary>剧情演出是否在暂停中（<see cref="Pause"/>）。</summary>
        public bool IsPaused => _isPaused;

        /// <summary>
        /// 暂停剧情演出（全局）。重复调用无副作用，与 <c>Time.timeScale</c> 无关。停住的是：
        /// <list type="bullet">
        ///   <item>Dialogue System（<c>DialogueManager.Pause</c>）：打字机、字幕计时、序列器延时与语音等待。</item>
        ///   <item>自动播放与快进（<see cref="VnPlaybackController.SetStoryPaused"/>）：先收回快进，再停自动推进。</item>
        ///   <item>演出补间（<see cref="VnTween"/>：角色移动、淡入淡出、延时出场等）、背景交叉淡，以及不随时间缩放的黑幕转场；
        ///         暂停中新起的也先停着。黑幕转场等待资源的超时不计暂停的时长。</item>
        ///   <item>本行正在播的语音（音频后端实现了 <see cref="IVnAudioPauseControl"/> 时）。背景音乐、环境音与音效照放。</item>
        ///   <item>对话画布的点击（关掉它的射线投射器）：继续、选项、播放按钮都点不到；
        ///         自动、倍速、新对话停止、快进与隐藏 UI 的按钮操作也不响应。</item>
        /// </list>
        /// <para>不停的：角色动画（由动画后端驱动，游戏暂停时随时间缩放停住）、Dialogue System 场景切换管理器的动画。
        /// 暂停中照样可以 <see cref="StopVnStory"/>，收场的补间会停着，等 <see cref="Resume"/> 后走完。</para>
        /// </summary>
        public void Pause()
        {
            if (_isPaused) return;

            // 先收回快进：倍率与在途补间的速度回到常速，再整体停住
            var playback = Playback;
            if (playback) playback.SetStoryPaused(true);

            var raycaster = uiCanvas ? uiCanvas.GetComponent<GraphicRaycaster>() : null;
            _uiRaycasterEnabledBeforePause = raycaster && raycaster.enabled;
            if (raycaster) raycaster.enabled = false;

            _isPaused = true;
            VnTween.SetPaused(true);
            if (_screenMaskTween.IsActive) _screenMaskTween.Pause();

            if (DialogueManager.hasInstance && !DialogueTime.isPaused)
            {
                DialogueManager.Pause();
                _pausedDialogueSystem = true;
            }

            _pausedVoiceKeys.Clear();
            foreach (var kvp in _dicSfxFieldTitleToAudioKey)
            {
                if (kvp.Value.Category != EVnAudioCategory.Voice) continue;
                VnStoryAudio.Pause(EVnAudioCategory.Voice, kvp.Value.Key);
                _pausedVoiceKeys.Add(kvp.Value.Key);
            }
        }

        /// <summary>从 <see cref="Pause"/> 停住的地方继续。重复调用无副作用。</summary>
        public void Resume()
        {
            if (!_isPaused) return;
            _isPaused = false;

            foreach (var key in _pausedVoiceKeys)
                VnStoryAudio.Resume(EVnAudioCategory.Voice, key);
            _pausedVoiceKeys.Clear();

            if (_pausedDialogueSystem)
            {
                _pausedDialogueSystem = false;
                DialogueManager.Unpause();
            }

            if (_screenMaskTween.IsActive) _screenMaskTween.Resume();
            VnTween.SetPaused(false);

            SetUiRaycasterEnabled(_uiRaycasterEnabledBeforePause);

            // 最后恢复自动推进：语音先接着放，自动播放才不会以为本行语音已经播完
            var playback = Playback;
            if (playback) playback.SetStoryPaused(false);
        }
        #endregion

        #region 演出黑幕
        // Des：
        // 一场演出的**开场与收场**各遮一次黑幕。要遮的是这两段本来就不该被看见的过程：
        //   开场——Dialogue System 的对话画布是 ScreenSpaceOverlay，永远盖在所有相机输出之上，
        //         于是对话框会先于背景与角色亮相，还要等演出资源陆续加载回来才铺齐；
        //   收场——对话画布同理会比宿主界面晚一步淡完，玩家会看见半透明的对话框浮在下一层界面上。
        //
        // ⚠️ 黑幕自己也必须挂在一张 **ScreenSpaceOverlay、且 sortingOrder 高于对话画布** 的画布上，
        //    否则盖不住对话框——宿主工程的 UI 分层若是 ScreenSpaceCamera / WorldSpace，
        //    无论排多前都会被 Overlay 画布压在下面。
        //
        // ⚠️ 黑幕挂在本管理器（常驻）身上，不能挂在宿主界面上：收场时界面会先关掉，
        //    而黑幕要比它活得久——不然幕布跟着界面一起消失，遮了等于没遮。
        //
        // 连播不经过这里：本 region 的两个转场由**宿主界面的开与关**驱动，而连播全程界面既不开也不关，
        // 段与段之间自然没有黑幕。

        [Header("演出黑幕")]
        [Tooltip("演出黑幕的 CanvasGroup。开场与收场用它遮住 Dialogue System 的加载与收尾过程。\n" +
                 "留空则黑幕整体关闭：下面两个转场方法退化成直通，其余流程不受影响。\n" +
                 "⚠️ 它所在的画布必须是 ScreenSpaceOverlay 且 sortingOrder 高于对话画布，否则盖不住对话框。")]
        [SerializeField] private CanvasGroup screenMaskCanvasGroup;

        [Tooltip("黑幕淡入 / 淡出的时长（秒）。")]
        [SerializeField] private float screenMaskFadeDuration = 0.3f;

        [Tooltip("转场里等待「演出就绪」「收场停妥」的最长时间（秒）。超时即强行揭幕并告警——\n" +
                 "宁可让玩家看到一个还没铺好的画面，也绝不把他永久留在全黑里。")]
        [SerializeField] private float screenMaskTimeout = 8f;

        // 正在跑的转场协程。同一时刻只允许一个。
        private Coroutine _screenMaskRoutine;

        /// <summary>是否配了演出黑幕。没配时两个转场方法退化成直通。</summary>
        public bool HasScreenMask => screenMaskCanvasGroup;

        /// <summary>黑幕当前是否全黑。</summary>
        public bool IsScreenMaskOpaque => screenMaskCanvasGroup && screenMaskCanvasGroup.alpha >= 1f;

        /// <summary>当前是否正在跑一次转场。</summary>
        public bool IsPlayingScreenMaskTransition => _screenMaskRoutine != null;

        /// <summary>
        /// 演出是否已经「铺好」，可以揭幕了。
        ///
        /// <para>两个条件：UI 淡入已经<b>走完</b>（对话框真的显示出来了，而不是还停在 alpha 0.2 上），
        /// 且没有演出资源在加载中（背景 / 角色 / 头像都已就位）。</para>
        ///
        /// <para>刻意<b>不</b>要求「对话处于激活状态」：会话被入口条件拦下时它永远为 false，
        /// 那样只会让玩家干瞪着黑幕直到超时。该不该开播是调用方的事，黑幕只管别挡着。</para>
        /// </summary>
        public bool IsStoryPresentationReady => _isUiFadeInCompleted && !IsLoadingAssets;

        /// <summary>
        /// 初始化 演出黑幕。黑幕初始全透明、不拦射线。
        /// </summary>
        private void InitScreenMask()
        {
            if (!screenMaskCanvasGroup) return;
            screenMaskCanvasGroup.alpha = 0f;
            screenMaskCanvasGroup.interactable = false;
            screenMaskCanvasGroup.blocksRaycasts = false;
        }

        /// <summary>
        /// <b>开场转场</b>：黑幕淡入到全黑 → 全黑时执行 <paramref name="onBlackout"/>（调用方在此开播剧情）
        /// → 等演出就绪（<see cref="IsStoryPresentationReady"/>）→ 黑幕淡出。
        /// </summary>
        /// <param name="onBlackout">屏幕全黑的那一刻要做的事，通常是「开始播这段剧情」。
        /// <para>它抛出的异常会被就地吞掉并记录：让异常穿出去会打断转场协程，黑幕就永远停在全黑上。</para></param>
        /// <param name="onComplete">整个转场走完（黑幕已经淡回全透明）后的回调。</param>
        public void PlayStoryIntroTransition(Action onBlackout, Action onComplete = null)
        {
            if (!HasScreenMask)
            {
                // 没配黑幕：退化成直通，表现与没有本功能时完全一致。
                InvokeScreenMaskCallback(onBlackout, "开场");
                InvokeScreenMaskCallback(onComplete, "开场");
                return;
            }

            StopScreenMaskRoutine();
            _screenMaskRoutine = StartCoroutine(StoryIntroTransitionRoutine(onBlackout, onComplete));
        }

        /// <summary>
        /// <b>收场转场</b>：黑幕淡入到全黑 → 全黑时停止演出（<see cref="StopVnStory"/>）→ 演出<b>真正停妥后</b>
        /// 执行 <paramref name="onStopped"/>（调用方在此关闭宿主界面）→ 黑幕淡出。
        ///
        /// <para>停止演出这一步由本方法自己做，而不是交给调用方：它是异步的（UI 要淡出约半秒，
        /// 对话要等淡出走完才真正停），得等它停妥才能揭幕，这个等待没有理由让每个调用方各写一遍。</para>
        /// </summary>
        /// <param name="onStopped">演出已停妥、屏幕仍全黑的那一刻要做的事，通常是「关闭宿主界面」。
        /// <para>同样会吞掉异常，理由见 <see cref="PlayStoryIntroTransition"/>。</para></param>
        /// <param name="onComplete">整个转场走完（黑幕已经淡回全透明）后的回调。</param>
        public void PlayStoryOutroTransition(Action onStopped, Action onComplete = null)
        {
            if (!HasScreenMask)
            {
                // 没配黑幕：停演出、关界面，一步不等——与没有本功能时的收场表现一致。
                StopVnStory();
                InvokeScreenMaskCallback(onStopped, "收场");
                InvokeScreenMaskCallback(onComplete, "收场");
                return;
            }

            // 不等到全黑才收：黑幕合上之前还有几十帧
            CloseInteractions();
            StopScreenMaskRoutine();
            _screenMaskRoutine = StartCoroutine(StoryOutroTransitionRoutine(onStopped, onComplete));
        }

        /// <summary>
        /// 黑幕淡入（淡到全黑）。低层原语，正常的开场 / 收场请直接用上面那两个转场。
        /// </summary>
        public void FadeInScreenMask(Action onComplete = null)
        {
            FadeScreenMask(1f, onComplete);
        }

        /// <summary>
        /// 黑幕淡出（淡回全透明）。低层原语，正常的开场 / 收场请直接用上面那两个转场。
        /// </summary>
        public void FadeOutScreenMask(Action onComplete = null)
        {
            FadeScreenMask(0f, onComplete);
        }

        private void FadeScreenMask(float targetAlpha, Action onComplete)
        {
            if (!HasScreenMask)
            {
                InvokeScreenMaskCallback(onComplete, "黑幕");
                return;
            }

            StopScreenMaskRoutine();
            _screenMaskRoutine = StartCoroutine(FadeScreenMaskThenRoutine(targetAlpha, onComplete));
        }

        private IEnumerator StoryIntroTransitionRoutine(Action onBlackout, Action onComplete)
        {
            yield return FadeScreenMaskRoutine(1f);

            _isStartFailed = false;

            // 全黑了才开播：Dialogue System 的加载与亮相全程被遮住。
            InvokeScreenMaskCallback(onBlackout, "开场");

            yield return WaitScreenMaskConditionRoutine(IsStoryPresentationReadyCheck,
                "开场转场 >> 等演出就绪超时，强行揭幕。检查是不是有演出资源一直没加载回来。");

            yield return FadeScreenMaskRoutine(0f);

            _screenMaskRoutine = null;
            InvokeScreenMaskCallback(onComplete, "开场");
        }

        private IEnumerator StoryOutroTransitionRoutine(Action onStopped, Action onComplete)
        {
            yield return FadeScreenMaskRoutine(1f);

            // 全黑了才收场。StopVnStory 只是**开始**收场，故必须等它的完成回调。
            bool stopped = false;
            StopVnStory(true, () => stopped = true);

            yield return WaitScreenMaskConditionRoutine(() => stopped,
                "收场转场 >> 等演出停妥超时，强行揭幕。检查 UI 淡出的完成回调是不是没回来。");

            // 演出已停妥，此刻才关界面：整个切换都发生在全黑之下。
            InvokeScreenMaskCallback(onStopped, "收场");

            // 等一帧再揭幕。关界面是同步生效的，但下一层界面的布局与渲染要到下一帧才落地，
            // 早一帧揭幕会闪一下它的旧状态。
            yield return null;

            yield return FadeScreenMaskRoutine(0f);

            _screenMaskRoutine = null;
            InvokeScreenMaskCallback(onComplete, "收场");
        }

        private IEnumerator FadeScreenMaskThenRoutine(float targetAlpha, Action onComplete)
        {
            yield return FadeScreenMaskRoutine(targetAlpha);

            _screenMaskRoutine = null;
            InvokeScreenMaskCallback(onComplete, "黑幕");
        }

        // 黑幕当前这一段补间。留着句柄是为了剧情演出暂停时停住它（Pause / Resume）。
        private ToolkitTweenHandle _screenMaskTween;

        /// <summary>
        /// 把黑幕补间到目标不透明度，等它走完。
        /// </summary>
        private IEnumerator FadeScreenMaskRoutine(float targetAlpha)
        {
            if (!screenMaskCanvasGroup) yield break;

            // 幕布一动就吃掉所有点击：这段时间里正在开播 / 收场，输入没有任何合理去处，
            // 漏下去只会点在对话框的继续按钮上，白白跳掉一行。
            screenMaskCanvasGroup.blocksRaycasts = true;

            bool done = false;
            // 直接用 ToolkitTween 而不是 VnTween：黑幕是转场 chrome，不该跟着演出倍速走
            //（快进时把转场也压成 1/5 秒，画面只会在两次闪烁之间来回跳）。
            // unscaled：暂停菜单把 timeScale 压到 0 时，转场仍然要走得完。
            // 剧情演出暂停（Pause）时黑幕也停住：留着句柄，暂停中起的这一段先停着。
            ToolkitTween.Kill(screenMaskCanvasGroup);
            _screenMaskTween = ToolkitTween.FadeCanvasGroup(screenMaskCanvasGroup, targetAlpha,
                Mathf.Max(0f, screenMaskFadeDuration), EToolkitEase.OutQuad, true, () => done = true);
            if (_isPaused) _screenMaskTween.Pause();

            while (!done) yield return null;

            // 透明了就把射线还回去，否则黑幕会变成一张永远拦着所有点击的隐形板子。
            if (targetAlpha <= 0f) screenMaskCanvasGroup.blocksRaycasts = false;
        }

        // 供 WaitScreenMaskConditionRoutine 用的谓词。写成方法而不是 lambda，
        // 是为了让 CodeDom 之类的老编译器也能吃下这段（工程里的 execute_code 走的就是 C# 6）。
        private bool IsStoryPresentationReadyCheck()
        {
            // 没播起来就没有可等的，立刻揭幕
            return IsStoryPresentationReady || _isStartFailed;
        }

        /// <summary>
        /// 等某个条件成立，最多等 <see cref="screenMaskTimeout"/> 秒。超时只告警不抛错——
        /// 转场的任何一环出问题，代价都不该是把玩家永久留在全黑里。
        /// </summary>
        private IEnumerator WaitScreenMaskConditionRoutine(Func<bool> condition, string timeoutMessage)
        {
            float deadline = Time.unscaledTime + Mathf.Max(0f, screenMaskTimeout);
            while (!condition())
            {
                // 剧情演出暂停（Pause）的这段不算进等待时间
                if (_isPaused) deadline += Time.unscaledDeltaTime;
                else if (Time.unscaledTime >= deadline)
                {
                    Debug.LogWarning($"[VnStoryManager] {timeoutMessage}（已等 {screenMaskTimeout} 秒）", this);
                    yield break;
                }
                yield return null;
            }
        }

        /// <summary>
        /// 兑现转场回调。异常必须就地吞掉：回调是宿主代码（开播、关界面），
        /// 让异常穿出去会打断转场协程，黑幕便永远停在全黑上——那是最糟的失败方式。
        /// </summary>
        private void InvokeScreenMaskCallback(Action callback, string phase)
        {
            if (callback == null) return;
            try
            {
                callback.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogError($"[VnStoryManager] {phase}转场 >> 回调抛出异常，已就地吞掉以保证黑幕能揭开。", this);
                Debug.LogException(e, this);
            }
        }

        private void StopScreenMaskRoutine()
        {
            if (_screenMaskRoutine == null) return;
            StopCoroutine(_screenMaskRoutine);
            _screenMaskRoutine = null;
        }
        #endregion
        
        #region 演出日志

        /// <summary>
        /// 演出流水日志。<b>只用于「发生了什么」的流水记录，不要拿它报错</b>——
        /// 真正的告警仍应直接用 <c>Debug.LogWarning</c>，那些在发行版里必须保留。
        ///
        /// <para><b>为什么用 <c>[Conditional]</c> 而不是运行时开关</b>：
        /// <c>Debug.Log($"…")</c> 的插值串在**调用之前**就构造好了，
        /// <c>Debug.unityLogger</c> 的过滤、乃至 <c>if (flag)</c> 守卫都救不了实参求值。
        /// <c>[Conditional]</c> 是**调用点**消除——符号没定义时，连同实参一起从 IL 里消失。</para>
        ///
        /// <para>多个 <c>[Conditional]</c> 之间是「或」：编辑器内照常输出；
        /// 发行版默认静默，想要日志就自行定义 <c>VNS_VERBOSE_LOG</c>。
        /// 这一路演出日志逐条对话都会刷，不门控的话会淹掉玩家的 log 文件——
        /// 顺带一提，Dialogue System 自己的 info 级日志默认就是关的（<c>DialogueDebug.level</c>
        /// 默认为 <c>Warning</c>，且叠了 <c>Debug.isDebugBuild</c>）。</para>
        ///
        /// <para>包内 <c>NullVnAudioBackend.WarnOnce</c> 是同款写法。</para>
        /// </summary>
        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("VNS_VERBOSE_LOG")]
        private static void LogVerbose(string message) => Debug.Log(message);

        #endregion

        #region 资源加载与卸载
        // 已加载的资源 计数器。
        private readonly Dictionary<string, int> _dicLoadedAssetCounter = new Dictionary<string, int>();
        // 已加载的资源表。
        // ⚠️ 只以地址为键、值类型是 UnityEngine.Object，而 LoadAsset 的泛型形参 T 随调用点变化
        // （头像用 Object、背景用 Sprite、角色与特效用 GameObject）。同一个地址若被两种 T 请求，
        // 第二次的 `loadedAsset as T` 会对一个完好的资源静默返回 null。
        // 目前四类资源的地址前缀（ActorsHead/ Backgrounds/ Actors/ Effects/）互不重叠，故不会发生；
        // 若将来出现共用地址的情况，这里要改成以 (地址, 类型) 为键。
        private readonly Dictionary<string, UnityEngine.Object> _dicLoadedAssets = new Dictionary<string, UnityEngine.Object>();
        // 在途加载的全部请求（含发起加载的那一次）。key=地址。
        private readonly Dictionary<string, List<Action<UnityEngine.Object>>> _dicPendingCallbacks =
            new Dictionary<string, List<Action<UnityEngine.Object>>>();
        // 由本类在运行时 Sprite.Create 出来的 Sprite（地址解析到的是 Texture2D 而非 Sprite 时才有）。
        // 这种 Sprite 不属于 Addressables，UnloadAsset 释放的只是它背后的纹理句柄，它自己必须显式 Destroy，
        // 否则每换一次头像 / 背景就漏一个。以地址为键，生命周期便与纹理严格对齐——
        // 尤其是背景交叉淡入淡出期间旧图仍在 srBackgroundLast 上显示，早一步销毁会让淡出的那张凭空消失。
        private readonly Dictionary<string, Sprite> _dicRuntimeCreatedSprites = new Dictionary<string, Sprite>();

        /// <summary>
        /// 把地址解析到的 <see cref="Texture2D"/> 包成 <see cref="Sprite"/> 并登记，供 <see cref="UnloadAsset"/> 回收。
        /// 资源本身就是 Sprite 时直接返回，不登记也无需回收。
        /// </summary>
        private Sprite ResolveSprite(UnityEngine.Object asset, string assetAddress)
        {
            var sprite = asset as Sprite;
            if (sprite) return sprite;

            var texture = asset as Texture2D;
            if (!texture) return null;

            // 同一地址包过就共用那一张：它可能正绑在另一个角色的头像上，不能销毁重建
            if (!string.IsNullOrEmpty(assetAddress) &&
                _dicRuntimeCreatedSprites.TryGetValue(assetAddress, out sprite) && sprite) return sprite;

            // pivot 是「相对 rect 归一化」的，不是像素坐标：中心点恒为 (0.5, 0.5)。
            // 背景那一路曾误传 (width * 0.5f, height * 0.5f)，等于把轴心推到上千个 rect 之外。
            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            sprite.name = texture.name;

            if (!string.IsNullOrEmpty(assetAddress))
            {
                _dicRuntimeCreatedSprites[assetAddress] = sprite;
            }
            return sprite;
        }

        /// <summary>销毁并注销某地址上由本类创建的 Sprite。地址没有登记过时是空操作。</summary>
        private void DestroyRuntimeCreatedSprite(string assetAddress)
        {
            if (string.IsNullOrEmpty(assetAddress)) return;
            if (!_dicRuntimeCreatedSprites.TryGetValue(assetAddress, out var sprite)) return;

            _dicRuntimeCreatedSprites.Remove(assetAddress);
            if (sprite) Destroy(sprite);
        }

        /// <summary>
        /// 加载资源。委派给 <see cref="ToolkitAssets"/>：启用 ATK_ADDRESSABLE 时走 Addressables 异步加载，
        /// 否则回退 Resources（同步）。本方法在其之上做引用计数。
        /// <para><b>每次加载成功，调用方都欠一次 <see cref="UnloadAsset"/>。</b>加载是异步的：回调回来时若已经不需要它了
        /// （换了别的、被清掉、对话结束），由回调自己放掉并返回；<b>不要</b>在加载途中提前卸载。</para>
        /// <para>地址格式同样由 ATK_ADDRESSABLE 决定（启用时带文件夹路径与扩展名，否则是裸名），
        /// 与加载后端共用同一个宏，避免出现「完整路径 + Resources」这种必然取不到的组合。</para>
        /// </summary>
        /// <param name="assetAddress"></param>
        /// <param name="onAssetLoaded"></param>
        /// <typeparam name="T"></typeparam>
        private void LoadAsset<T>(string assetAddress, Action<T> onAssetLoaded) where T : UnityEngine.Object
        {
            // 检查 资源是否已经加载。
            // 注意判活方式：Dictionary 里存着键就会让 TryGetValue 返回 true，哪怕值是 null 或
            // 已被销毁的对象（Unity 的「假 null」——托管引用还在，但重载的 == 判定为 null）。
            // 这两种情况都必须当成未命中重新加载，否则该地址会被永久毒化、再也不会真正加载一次。
            if (_dicLoadedAssets.TryGetValue(assetAddress, out var loadedAsset))
            {
                if (loadedAsset)
                {
                    // 增加 已加载资源计数器
                    _dicLoadedAssetCounter[assetAddress] = _dicLoadedAssetCounter.GetValueOrDefault(assetAddress, 0) + 1;
                    // 资源已经加载，直接调用回调
                    onAssetLoaded?.Invoke(loadedAsset as T);
                    return;
                }

                // 死条目：清掉它与配套计数，落到下面走一次真正的加载。
                _dicLoadedAssets.Remove(assetAddress);
                _dicLoadedAssetCounter.Remove(assetAddress);
            }

            Action<UnityEngine.Object> request = asset => onAssetLoaded?.Invoke(asset as T);

            // ── 同址并发：只排队，不再向后端要第二次 ──────────────────────────────
            // 同一行里两个槽位配了同一个预制体时（3 个角色槽 + 3 个特效槽，很现实），
            // 两次请求都会在回调之前发生、都 miss _dicLoadedAssets。
            //
            // 后端（AddressableManager）自己也按地址去重，**不会**重复取 Addressable 句柄——
            // 但它的 RefCount 会被加两次，而本类的 UnloadAsset 只在自己的计数归零时释放**一次**，
            // 于是 RefCount 2 → 1，永远到不了 0：句柄与资源永久滞留。
            //
            // 故在这里确立不变式：**同一地址同时只有一次在途加载**，后端那边的引用计数也只有 1。
            if (_dicPendingCallbacks.TryGetValue(assetAddress, out var requests))
            {
                requests.Add(request);
                return;
            }
            requests = new List<Action<UnityEngine.Object>> { request };
            _dicPendingCallbacks[assetAddress] = requests;

            ToolkitAssets.LoadByAddress<T>(assetAddress, asset =>
            {
                _dicPendingCallbacks.Remove(assetAddress);

                // 加载失败时回调传入 null：不入缓存、不加计数、也不释放（后端没持有过句柄），但仍然回调，
                // 让调用方走自己的失败分支。若把 null 写进 _dicLoadedAssets，该地址就再也不会重试加载。
                if (asset)
                {
                    _dicLoadedAssets[assetAddress] = asset;
                    // 每个请求各自都会调一次 UnloadAsset，计数必须与请求数一致才配得平
                    _dicLoadedAssetCounter[assetAddress] =
                        _dicLoadedAssetCounter.GetValueOrDefault(assetAddress, 0) + requests.Count;
                }

                InvokeRequests(requests, asset);
            });
        }

        /// <summary>
        /// 逐个回调本次加载的全部请求。逐个 try/catch：一个回调抛异常不应让后面的请求收不到结果，
        /// 更不应让上面刚记好的计数与实际回调数对不上。
        /// </summary>
        private static void InvokeRequests(List<Action<UnityEngine.Object>> requests, UnityEngine.Object asset)
        {
            for (int i = 0; i < requests.Count; i++)
            {
                try { requests[i](asset); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
        
        /// <summary>
        /// 卸载资源：放掉一次引用，归零时才真正释放。只对加载成功过的地址有效，见 <see cref="LoadAsset{T}"/>。
        /// </summary>
        /// <param name="assetAddress"></param>
        private void UnloadAsset(string assetAddress)
        {
            if (string.IsNullOrEmpty(assetAddress)) return;
            
            // 检查 是否 已加载资源。这里只关心「该地址是否登记过」，取不到值也无所谓，故用 ContainsKey。
            if (_dicLoadedAssets.ContainsKey(assetAddress))
            {
                // 减少 已加载资源计数器
                _dicLoadedAssetCounter[assetAddress] = _dicLoadedAssetCounter.GetValueOrDefault(assetAddress, 1) - 1;
                if (_dicLoadedAssetCounter[assetAddress] <= 0)
                {
                    _dicLoadedAssetCounter.Remove(assetAddress);
                    // 先销毁本类为该地址创建的 Sprite，再放纹理句柄——顺序反了会留下一个指向已释放纹理的 Sprite
                    DestroyRuntimeCreatedSprite(assetAddress);
                    // 卸载资源
                    ToolkitAssets.ReleaseAddress(assetAddress);
                    // 从已加载资源表中移除
                    _dicLoadedAssets.Remove(assetAddress);
                }
            }
        }
        #endregion
        
        #region 对话
        [Header("对话")]
        [Tooltip("对话-选项按钮。全局变量-是否已读-变量名称。会从 这个全局变量，获取 是否已读的状态，来设置 选项按钮的 UI显示状态。")]
        [SerializeField] private string conversationResponseButtonVariableIsReadFieldTitle = "ConversationResponseButtonVariableIsRead";
        
        /// <summary>
        /// 对话-选项按钮。全局变量-是否已读-变量名称。会从 这个全局变量，获取 是否已读的状态，来设置 选项按钮的 UI显示状态。
        /// </summary>
        public string ConversationResponseButtonVariableIsReadFieldTitle
        {
            get => conversationResponseButtonVariableIsReadFieldTitle;
        }
        
        /// <summary>
        /// 初始化 对话
        /// </summary>
        private void AwakeDialogue()
        {
            // 获取 StandardDialogueUI
            var dialogueUI = DialogueManager.dialogueUI as StandardDialogueUI;
            if (dialogueUI && dialogueUI.conversationUIElements != null)
            {
                var panels = dialogueUI.conversationUIElements.subtitlePanels;
                if (panels != null)
                {
                    foreach (var panel in panels)
                    {
                        if (!panel) continue;
                        // 获取 打字机组件
                        if (panel.subtitleText != null && panel.subtitleText.gameObject)
                        {
                            // 取基类而非 TextMeshProTypewriterEffect：面板挂的可能是
                            // UnityUITypewriterEffect（未装 TextMeshPro 时），取具体子类会漏掉它、调速静默失效。
                            var typewriter = panel.subtitleText.gameObject.GetComponent<AbstractTypewriterEffect>();
                            if (typewriter)
                                // 连同作者配置的标点停顿一起记下来当基准，原因见 FTypewriterEntry 的说明。
                                // 这里是全流程中唯一读这两个值的地方，且早于任何倍率写入。
                                _dialogueTypewriters.Add(new FTypewriterEntry
                                {
                                    Typewriter = typewriter,
                                    FullPauseBase = typewriter.fullPauseDuration,
                                    QuarterPauseBase = typewriter.quarterPauseDuration,
                                });
                            else
                                Debug.LogWarning($"剧情演出 >> 字幕面板 '{panel.name}' 的字幕文本组件上没有打字机组件，无法设置打字机速度。" +
                                                 $"请在该文本组件上添加 TextMeshPro Typewriter Effect（或 Unity UI Typewriter Effect）。");
                        }
                        else
                        {
                            Debug.LogWarning($"剧情演出 >> 字幕面板 '{panel.name}' 未配置字幕文本组件（subtitleText 为空），无法设置打字机速度。");
                        }
                        // 获取 继续按钮
                        if (panel.continueButton)
                        {
                            _dialogueContinueButtons.Add(panel.continueButton);
                        }
                    }
                }
            }
        }
        
        /// <summary>
        /// 对话行 对话变化
        /// </summary>
        /// <param name="subtitle"></param>
        private void OnConversationLineDialogueChange(Subtitle subtitle)
        {
            // 打字机 速度倍率
            var dialogueTypewriterSpeed = Field.LookupValue(subtitle.dialogueEntry.fields, dialogueTypewriterSpeedFieldTitle);
            if (!string.IsNullOrEmpty(dialogueTypewriterSpeed))
            {
                var speed = -1f;
                ParseFloat(dialogueTypewriterSpeed, ref speed);
                if (speed > 0f)
                {
                    // 设置 打字机速度
                    SetAllTypewritersSpeed(speed);
                }
            }
            else
            {
                // 恢复默认 打字机速度
                SetAllTypewritersSpeed();
            }
            
            // 对话框 头像
            var dialogueHead = Field.LookupValue(subtitle.dialogueEntry.fields, dialogueHeadFieldTitle);
            if (dialogueHead == "")
            {
                // 设置 为空头像
                SetDialogueHeadImage(null, subtitle.speakerInfo.nameInDatabase);
            }
            else if (!string.IsNullOrEmpty(dialogueHead))
            {
                // 设置 头像图像，传入当前说话者的数据库名称
                SetDialogueHeadImage(dialogueHead, subtitle.speakerInfo.nameInDatabase);
            }
        }

        #region 继续按钮
        // 继续按钮组件列表。只用来认焦点，显隐由 Dialogue System 自己管
        private readonly List<Button> _dialogueContinueButtons = new List<Button>();
        internal bool IsContinueButton(GameObject target) => _dialogueContinueButtons.Exists(b => b && b.gameObject == target);
        
        /// <summary>
        /// 是否正在加载演出资源。
        ///
        /// <para>自动播放、快进与跳到选项必须看这个门：它为 true 时演出还没到位，别往下翻。
        /// 玩家自己点继续不拦，加载途中翻过去的句子会在加载完时补上。</para>
        ///
        /// <para>⚠️ 未开启 <c>ATK_ADDRESSABLE</c> 的直接模式下 <c>ToolkitAssets</c> 是同步回调，
        /// <c>LoadAsset</c> 返回前就已加载完，本属性实际恒为 false。</para>
        /// </summary>
        public bool IsLoadingAssets => _dicPendingCallbacks.Count > 0;
        #endregion
        
        #region 打字机
        [Header("对话-打字机")]
        [Tooltip("对话-打字机 速度 字段标题。默认为1.0倍速")]
        [SerializeField] private string dialogueTypewriterSpeedFieldTitle = "DialogueTypewriterSpeed";
        [Tooltip("对话-打字机 字符数/秒（默认10）")]
        [SerializeField] private float dialogueTypewriterPerSecond = 10f;
        
        /// <summary>
        /// 一个打字机组件，连同它在预制体上**作者配置的**标点停顿基准值。
        ///
        /// <para>停顿基准必须在收集时缓存一次：之后本管理器会独占写入
        /// <c>fullPauseDuration</c> / <c>quarterPauseDuration</c>（按倍率缩放），
        /// 若等到倍率已经不是 1 时才第一次去读，读到的就是被缩放过的值——
        /// 基准一旦污染，此后每次变速都在错误的基数上再除一次，越调越离谱。</para>
        /// </summary>
        private struct FTypewriterEntry
        {
            public AbstractTypewriterEffect Typewriter;
            public float FullPauseBase;
            public float QuarterPauseBase;
        }

        // 如果你只需要快速访问所有的打字机组件。
        // 用基类装：TextMeshProTypewriterEffect 与 UnityUITypewriterEffect 都派生自它，
        // charactersPerSecond 与两个停顿时长也都声明在基类上，故两种实现都能被收集与调速。
        private readonly List<FTypewriterEntry> _dialogueTypewriters = new List<FTypewriterEntry>();

        // 当前这一行由剧本节点指定的速度倍率（字段标题 DialogueTypewriterSpeed）。
        // 与玩家侧的倍率相乘才是最终字速，故要留着——倍率中途变化时需要用它重算。
        private float _lineTypewriterSpeed = 1.0f;

        /// <summary>
        /// 设置 打字机的速度。<paramref name="speed"/> 是**剧本节点**给的倍率，
        /// 与玩家侧的 <see cref="VnPlaybackRate.Typewriter"/> 相乘。
        /// </summary>
        /// <param name="speed">速度倍率。默认为 1.0</param>
        private void SetAllTypewritersSpeed(float speed = 1.0f)
        {
            _lineTypewriterSpeed = speed;
            RefreshTypewriterSpeed();
        }

        /// <summary>
        /// 按当前倍率重刷全部打字机的字速与标点停顿。
        /// 切换播放速度档位、进出快进之后调用。
        ///
        /// <para><b>字速的写入时机很讲究。</b>Dialogue System 的打字循环里
        /// <c>goal = elapsed * charactersPerSecond</c>，<c>elapsed</c> 从行首累计，
        /// 而 <c>delay = 1 / charactersPerSecond</c> **只在起播时算一次**。所以在一行打到一半时
        /// 提高字速，既会因为 <c>goal</c> 突变而一次性蹦出一大段字，又会因为外层循环仍按老节奏轮转
        /// 而变成「每 0.1 秒吐 5 个字」的顿挫——后者比跳字更难看。
        /// 因此调用方应当只在**行边界**改字速；进入快进时先把当前行的打字机 <c>Stop()</c> 掉再推进，
        /// 于是字速永远只在「没有行正在打字」时被写。</para>
        ///
        /// <para><b>标点停顿则可以随时改。</b>它们是每次逐字循环重新读的，不会跳变。
        /// 而且不缩放的话速度档基本是假的：样例配的是句号停 1 秒、逗号停 0.3 秒的**绝对秒数**，
        /// 一句 30 字的中文台词打字 1.5 秒、标点却要停 1.6 秒——只调字速的话 3 档速实际只有 1.48 倍。</para>
        /// </summary>
        public void RefreshTypewriterSpeed()
        {
            var rate = VnPlaybackRate.Typewriter;
            var cps = _lineTypewriterSpeed * dialogueTypewriterPerSecond * rate;

            foreach (var entry in _dialogueTypewriters)
            {
                var tw = entry.Typewriter;
                if (!tw) continue;
                tw.charactersPerSecond = cps;
                tw.fullPauseDuration = entry.FullPauseBase / rate;
                tw.quarterPauseDuration = entry.QuarterPauseBase / rate;
            }
        }

        /// <summary>
        /// 立刻停掉所有字幕打字机，把本行文本一次显示完（等价于玩家点了一下「跳到全显」）。
        ///
        /// <para>进入快进时调用：这样字速就永远只在「没有行正在打字」时被改写，
        /// 避开 DS 打字循环中途变速的跳字与顿挫。详见 <see cref="RefreshTypewriterSpeed"/>。</para>
        /// </summary>
        public void StopAllTypewriters()
        {
            foreach (var entry in _dialogueTypewriters)
            {
                if (entry.Typewriter && entry.Typewriter.isPlaying) entry.Typewriter.Stop();
            }
        }

        /// <summary>当前是否还有字幕打字机在逐字显示。自动播放据此判断「本行文本是否已显示完」。</summary>
        public bool IsAnyTypewriterPlaying()
        {
            foreach (var entry in _dialogueTypewriters)
            {
                if (entry.Typewriter && entry.Typewriter.isPlaying) return true;
            }
            return false;
        }
        #endregion

        #region 头像切换
        [Header("对话-头像切换")]
#if ATK_ADDRESSABLE
        [Tooltip("对话-头像切换 文件夹路径")]
        [SerializeField] private string dialogueHeadAddressableFolder = "VNFrameworkDemo/Assets/ActorsHead/";
        [Tooltip("对话-头像切换 扩展名。通常为PNG格式")]
        [SerializeField] private string dialogueHeadExtension = ".png";
#endif
        [Tooltip("对话-头像切换 字段标题")]
        [SerializeField] private string dialogueHeadFieldTitle = "DialogueHead";

        // 一个角色当前的图片头像。
        private sealed class FDialogueHeadImage
        {
            // 最近一次请求的资源地址（可能包含路径/扩展名）。
            public string RequestedAddress;
            // 正绑在该角色头像上的资源地址，持有它的一次引用。加载途中仍是上一张。
            public string BoundAddress;
        }

        // 各角色的图片头像。key=角色的数据库名称。
        // 引用按角色持有：SetActorPortraitSprite 是按角色绑定、持续生效的，别的角色换头像时不能把它放掉，
        // 否则它下次开口而那一行没写头像字段时，绑着的就是一张已经释放的图。
        private readonly Dictionary<string, FDialogueHeadImage> _dialogueHeadImages = new Dictionary<string, FDialogueHeadImage>();
        
        /// <summary>
        /// 设置 对话 头像图像
        /// </summary>
        /// <param name="headImageName"></param>
        /// <param name="actorName">Actor database name (used for SetActorPortraitSprite)</param>
        private void SetDialogueHeadImage(string headImageName, string actorName)
        {
            if (string.IsNullOrEmpty(actorName))
            {
                Debug.LogWarning("剧情演出 >> 设置对话头像时，actorName 为空，无法通过 DialogueManager 绑定头像。");
                return;
            }
            
            // 头像名称 为空时，表示清除头像
            if (string.IsNullOrEmpty(headImageName))
            {
                // 在途的加载回来时发现记录已换，会自己放掉
                if (_dialogueHeadImages.TryGetValue(actorName, out var cleared))
                {
                    _dialogueHeadImages.Remove(actorName);
                    UnloadAsset(cleared.BoundAddress);
                }
                // 通过 DialogueManager 将 头像图片 绑定到 actor 的 portrait（持久生效）
                DialogueManager.instance.SetActorPortraitSprite(actorName, null);
                return;
            }

#if ATK_ADDRESSABLE
            var newAddress = $"{dialogueHeadAddressableFolder}{headImageName}{dialogueHeadExtension}";
#else
            var newAddress = headImageName;
#endif

            if (!_dialogueHeadImages.TryGetValue(actorName, out var head))
                _dialogueHeadImages[actorName] = head = new FDialogueHeadImage();

            // 这个角色已经是这张头像：无事可做。连续几行同一个人说话是最常见的写法。
            if (string.Equals(newAddress, head.RequestedAddress)) return;
            head.RequestedAddress = newAddress;
            LogVerbose($"剧情演出 >> 设置对话头像为 '{newAddress}'。");

            // 加载 头像图片
            LoadAsset<UnityEngine.Object>(newAddress, (asset) =>
            {
                // 处理Sprite或Texture2D两种情况
                var sprite = ResolveSprite(asset, newAddress);
                bool isCurrent = _dialogueHeadImages.TryGetValue(actorName, out var current) && current == head &&
                                 head.RequestedAddress == newAddress;

                if (!sprite)
                {
                    Debug.LogWarning($"剧情演出 >> 无法加载对话头像 '{newAddress}'。请检查名称是否正确。");
                    if (asset) UnloadAsset(newAddress);   // 加载到了，但不是图片
                    // 继续显示原来那张；清掉请求记录，下次再配同一张时会重试
                    if (isCurrent) head.RequestedAddress = head.BoundAddress;
                    return;
                }

                // 过期的请求：加载期间这个角色换了别的头像、被清空，或对话已结束
                if (!isCurrent)
                {
                    UnloadAsset(newAddress);
                    return;
                }

                // 通过 DialogueManager 将 头像图片 绑定到 actor 的 portrait（持久生效）
                DialogueManager.instance.SetActorPortraitSprite(actorName, sprite);

                // 换绑之后再卸载 上一个头像图片
                var previousAddress = head.BoundAddress;
                head.BoundAddress = newAddress;
                UnloadAsset(previousAddress);
            });
        }

        /// <summary>
        /// 清除所有 对话 头像图像
        /// </summary>
        private void ClearAllDialogueHeadImage()
        {
            foreach (var kvp in _dialogueHeadImages) UnloadAsset(kvp.Value.BoundAddress);
            _dialogueHeadImages.Clear();
        }
        #endregion

        #region 头像预制体
        [Header("对话-头像预制体")]
#if ATK_ADDRESSABLE
        [Tooltip("对话-头像预制体 文件夹路径")]
        [SerializeField] private string dialogueHeadPrefabAddressableFolder = "VNFrameworkDemo/Assets/ActorsHead/";
        [Tooltip("对话-头像预制体 扩展名。一般使用Prefab")]
        [SerializeField] private string dialogueHeadPrefabExtension = ".prefab";
#endif
        [Tooltip("Conversation中，节点上配置的 字段标题 头像预制体。[预制体名称|延迟显示]")]
        [SerializeField] private string dialogueHeadPrefabFieldTitle = "DialogueHeadPrefab";
        [Tooltip("Conversation中，节点上配置的 字段标题 头像动画。[动画Key1|动画Key2|动画Key3|...]")]
        [SerializeField] private string dialogueHeadAnimFieldTitle = "DialogueHeadAnim";

        // 当前头像预制体的加载数据。assetAddress 为空表示当前没有加载任何头像预制体。
        private FActorPrefabLoadData _dialogueHeadPrefabLoadData;
        // 当前（或正在加载的）头像预制体的名称，剧本里只写了动画的句子靠它认出要改的是谁。没有头像时为 null。
        private string _dialogueHeadPrefabName;
        // 延迟显示的补间句柄。卸载时必须 Kill——否则实例已经销毁，回调还会去初始化一个空引用。
        private ToolkitTweenHandle _dialogueHeadPrefabDelayTween;
        // 头像在途的加载请求。加载回来时已经不是它的即视为过期，丢弃结果（原因同 _actorLoadRequests）。
        private FActorLoadRequest _dialogueHeadLoadRequest;

        /// <summary>
        /// 对话行 头像预制体变化。
        ///
        /// <para>与 <c>DialogueHead</c>（Sprite → <c>SetActorPortraitSprite</c> → 对话框 Image）是<b>两套并存</b>的
        /// 头像方案，按节点上配了哪个字段选用。预制体这套把一个在 Canvas 下做好的 UI 预制体实例化到字幕面板的
        /// 头像父节点下；预制体上挂了 <see cref="VnActorAnimator"/> 的话，还能用 <c>DialogueHeadAnim</c>
        /// 切换状态，做成会动的表情头像。</para>
        ///
        /// <para>本类<b>不负责渲染</b>——RectTransform 布局、遮罩、层级都是做预制体时自行解决的问题。
        /// 这里只做四件事：实例化、挂到正确的锚点下、把动画状态喂给 VnActorAnimator、换人时回收。</para>
        /// </summary>
        /// <param name="subtitle"></param>
        private void OnConversationLineDialogueHeadPrefabChange(Subtitle subtitle)
        {
            var headPrefabParam = Field.LookupValue(subtitle.dialogueEntry.fields, dialogueHeadPrefabFieldTitle);
            var headAnimParam = Field.LookupValue(subtitle.dialogueEntry.fields, dialogueHeadAnimFieldTitle);
            var dialogueHead = Field.LookupValue(subtitle.dialogueEntry.fields, dialogueHeadFieldTitle);

            // 只写了动画：等于把场上那个头像预制体再写一遍，换表情不必逐句重写预制体。
            // 本行改用图片头像时不算；场上没有头像时名称为 null，照常跳过。
            // 动画是空值的也不算：剧本模板里常年留着这个空字段，不能因此把头像的表情清掉
            if (headPrefabParam == null && !string.IsNullOrEmpty(headAnimParam) && string.IsNullOrEmpty(dialogueHead))
                headPrefabParam = _dialogueHeadPrefabName;

            // 节点上没有这个字段：本行不由预制体头像接管，整段跳过，头像交给 DialogueHead 那一路。
            // 判据与其它演出字段一致——Field.LookupValue 对**缺失**字段返回 null，对**空值**字段返回 ""。
            // 正是靠这个区分，两套头像方案才能在同一个剧情库里按节点混用。
            if (headPrefabParam == null) return;

            // 配了字段但值为空：卸载当前头像预制体
            if (headPrefabParam == "")
            {
                UnloadDialogueHeadPrefab();
                return;
            }

            // 预制体头像接管本行。本行若没配图片头像，就把 actor 上绑着的 portrait 清掉，
            // 否则上一行 DialogueHead 留下的那张图会与预制体头像一起出现在对话框里。
            //
            // ⚠️ 清的是**绑定**，而不是直接 SetGameObjectActive(portraitImage, false)：
            // 面板自己在 StandardUISubtitlePanel.SetPortraitImage 里按 `sprite != null` 管 Image 的显隐，
            // 直接改激活状态会在下一次 SetContent 时被它覆盖回来。
            var speakerName = subtitle.speakerInfo != null ? subtitle.speakerInfo.nameInDatabase : null;
            if (string.IsNullOrEmpty(dialogueHead) && !string.IsNullOrEmpty(speakerName))
                SetDialogueHeadImage(null, speakerName);

            // 取锚点。取不到就整行放弃——实例化到错误的父节点下，比压根不显示更难查。
            var anchor = GetDialogueHeadPrefabAnchor(subtitle);
            if (!anchor) return;

            // 头像预制体名称 与 延迟显示
            ParseStringAndFloat(headPrefabParam, out var headAssetPrefab, out var delay);
            if (string.IsNullOrEmpty(headAssetPrefab))
            {
                UnloadDialogueHeadPrefab();
                return;
            }

#if ATK_ADDRESSABLE
            // 使用Addressables时，添加文件夹路径与扩展名
            var headAssetPrefabAddress = $"{dialogueHeadPrefabAddressableFolder}{headAssetPrefab}{dialogueHeadPrefabExtension}";
#else
            var headAssetPrefabAddress = headAssetPrefab;
#endif
            LoadDialogueHeadPrefab(headAssetPrefab, headAssetPrefabAddress, anchor, headAnimParam, delay);
        }

        /// <summary>
        /// 取头像预制体的挂载锚点：当前这行字幕会显示在哪块面板上，头像就挂到那块面板的头像父节点下。
        ///
        /// <para>字幕面板会随说话人在 NPC / PC 两块之间切换，所以锚点必须<b>逐行</b>取，不能缓存。</para>
        ///
        /// <para>⚠️ 取的是 <c>portraitImage</c> 的<b>父节点</b>而不是 Image 本身：Image 会被面板按
        /// <c>sprite != null</c> 反复 SetActive，挂在它下面的话，一旦本行没有图片头像就会跟着一起消失。
        /// 做兄弟节点则不受影响。</para>
        /// </summary>
        /// <param name="subtitle"></param>
        /// <returns>锚点 Transform；取不到时返回 null。</returns>
        private Transform GetDialogueHeadPrefabAnchor(Subtitle subtitle)
        {
            var standardUI = DialogueManager.dialogueUI as StandardDialogueUI;
            var subtitleControls = standardUI != null && standardUI.conversationUIElements != null
                ? standardUI.conversationUIElements.standardSubtitleControls
                : null;
            if (subtitleControls == null)
            {
                Debug.LogWarning("剧情演出 >> 取不到 StandardDialogueUI 的字幕控制器，头像预制体无处安放。" +
                                 "请确认对话 UI 使用的是 Standard Dialogue UI。");
                return null;
            }

            var panel = subtitleControls.GetPanel(subtitle, out _);
            if (!panel || !panel.portraitImage)
            {
                Debug.LogWarning("剧情演出 >> 当前字幕面板未配置 Portrait Image，头像预制体无处安放。" +
                                 "请在该字幕面板的 Portrait Image 字段上指定头像图片组件。");
                return null;
            }

            return panel.portraitImage.transform.parent;
        }

        /// <summary>
        /// 加载头像预制体。
        /// </summary>
        /// <param name="headAssetPrefab">头像预制体名称</param>
        /// <param name="headAssetPrefabAddress">头像预制体资源地址</param>
        /// <param name="anchor">挂载锚点</param>
        /// <param name="headAnimParam">头像动画组</param>
        /// <param name="delay">延迟显示</param>
        private void LoadDialogueHeadPrefab(string headAssetPrefab, string headAssetPrefabAddress,
            Transform anchor, string headAnimParam, float delay)
        {
            // 已经加载着同一个预制体：不重新实例化，只更新锚点与动画状态。
            // 连续几行同一个人说话是最常见的写法，每行都重新实例化会让头像逐行闪一下，
            // 也会让 Spine / Live2D 的循环动画不断从头拉起。
            if (_dialogueHeadPrefabLoadData.PrefabInstance &&
                _dialogueHeadPrefabLoadData.AssetAddress == headAssetPrefabAddress)
            {
                // 上一行配的延迟显示还没到点：现在就显示。留着它的话，到点时会把头像改回上一行的表情
                _dialogueHeadPrefabDelayTween.Complete();
                ReparentDialogueHeadPrefab(anchor);
                SetDialogueHeadPrefabAnim(_dialogueHeadPrefabLoadData, headAnimParam);
                return;
            }

            // 同一个头像还在加载：把这一句记上，加载完一起写
            var request = _dialogueHeadLoadRequest;
            if (request != null && request.AssetAddress == headAssetPrefabAddress)
            {
                request.Delay = 0f;
                request.Anchor = anchor;
                request.Lines.Add(new FActorLineParam { Anim = headAnimParam });
                return;
            }

            // 换人了：先卸载旧的，再加载新的
            UnloadDialogueHeadPrefab();
            _dialogueHeadPrefabName = headAssetPrefab;

            LogVerbose($"剧情演出 >> 加载头像预制体 '{headAssetPrefab}'。");

            request = new FActorLoadRequest { AssetAddress = headAssetPrefabAddress, Delay = delay, Anchor = anchor };
            request.Lines.Add(new FActorLineParam { Anim = headAnimParam });
            _dialogueHeadLoadRequest = request;

            LoadAsset<GameObject>(headAssetPrefabAddress, (headPrefab) =>
            {
                bool isCurrent = _dialogueHeadLoadRequest == request;
                if (isCurrent) _dialogueHeadLoadRequest = null;

                if (!headPrefab)
                {
                    // 加载失败这里**不能**调 UnloadAsset：LoadAsset 在失败路径上既没入缓存也没加计数
                    // （见 LoadAsset 的回调），补一次卸载会把别人的计数扣掉。
                    Debug.LogWarning($"剧情演出 >> 头像预制体 '{headAssetPrefab}' 加载失败。请检查名称是否正确。");
                    if (isCurrent) _dialogueHeadPrefabName = null;
                    return;
                }

                // 过期的请求：加载期间头像已被卸载、换了人，或对话已结束
                if (!isCurrent)
                {
                    LogVerbose($"剧情演出 >> 头像预制体 '{headAssetPrefab}' 加载完成时头像已变更，放弃本次显示。");
                    UnloadAsset(headAssetPrefabAddress);
                    return;
                }

                // 锚点可能在异步加载期间失效（对话已结束、面板被销毁）。此时实例化出来的头像
                // 会挂到场景根上，再也不会被面板的显隐带走，也没人负责销毁它。
                if (!request.Anchor)
                {
                    LogVerbose($"剧情演出 >> 头像预制体 '{headAssetPrefab}' 加载完成时锚点已失效，放弃本次显示。");
                    UnloadAsset(headAssetPrefabAddress);
                    return;
                }

                // 实例化到锚点下。第三个参数 false = 保留预制体的**局部**变换：
                // 这是 UI 预制体，位置尺寸由它自己的 RectTransform 决定，不能按世界坐标摆。
                var headPrefabInstance = Instantiate(headPrefab, request.Anchor, false);
                headPrefabInstance.SetActive(false); // 等 InitDialogueHeadPrefab 激活（延时期间也靠它藏住）

                // 头像动画组件。缺失是受支持的降级形态——静态图头像本就不需要它，
                // 只是没有淡入淡出与状态切换，故用 LogVerbose 而非 Warning。
                var headAnimator = headPrefabInstance.GetComponent<VnActorAnimator>();
                if (!headAnimator)
                    LogVerbose($"剧情演出 >> 头像预制体 '{headAssetPrefab}' 未挂载 VnActorAnimator，" +
                               $"按静态头像处理（无淡入淡出与动画状态，{dialogueHeadAnimFieldTitle} 字段不生效）。");

                var loadData = new FActorPrefabLoadData
                {
                    AssetAddress = headAssetPrefabAddress,
                    PrefabAsset = headPrefab,
                    PrefabInstance = headPrefabInstance,
                    ActorAnimator = headAnimator
                };
                _dialogueHeadPrefabLoadData = loadData;
                ApplyPlaybackRateToNewInstance(headPrefabInstance);

                if (request.Delay > 0f)
                {
                    _dialogueHeadPrefabDelayTween = VnTween.DelayedCall(request.Delay,
                        () => InitDialogueHeadPrefab(loadData, headAnimParam), unscaled: false);
                }
                else
                {
                    InitDialogueHeadPrefab(loadData, headAnimParam);
                    // 加载途中翻过去的几句，依次写上
                    for (int i = 1; i < request.Lines.Count; i++)
                        SetDialogueHeadPrefabAnim(loadData, request.Lines[i].Anim);
                }
            });
        }

        /// <summary>
        /// 初始化头像预制体：激活、淡入、切到目标动画状态。
        /// </summary>
        /// <param name="loadData"></param>
        /// <param name="headAnimParam">头像动画组</param>
        private void InitDialogueHeadPrefab(FActorPrefabLoadData loadData, string headAnimParam)
        {
            if (!loadData.PrefabInstance) return;

            if (!loadData.ActorAnimator)
            {
                // 静态头像：激活即完成
                loadData.PrefabInstance.SetActive(true);
                return;
            }

            // ⚠️ 位置/旋转/缩放一律回传**实例当前值**，等于让 ExecuteInit 在这三项上空转。
            // ExecuteInit 写的是世界变换（transform.position / eulerAngles / localScale），
            // 对 UI 预制体来说那会把它从 Canvas 的布局里拽出去。头像的位置尺寸应当由预制体
            // 自己的 RectTransform 决定，剧本不该、也没有字段去干预它。
            var headTrans = loadData.PrefabInstance.transform;

            // 动画组：字段缺失（null）时传 null，表示沿用预制体自身配置的初始状态；
            // 字段存在但为空时传空数组，表示明确不进入任何状态。判据与 InitActorPrefab 一致
            // ——ParseStringArray 对两者都返回空数组，不看原串就区分不出来。
            ParseStringArray(headAnimParam, out var toStateArray);
            loadData.ActorAnimator.ExecuteInit(headTrans.position, headTrans.eulerAngles, headTrans.localScale,
                headAnimParam == null ? null : toStateArray);
        }

        /// <summary>
        /// 切换头像预制体的动画状态。用于「同一个头像连续说话、只换表情」这条最常见的路径。
        /// </summary>
        /// <param name="loadData"></param>
        /// <param name="headAnimParam">头像动画组</param>
        private void SetDialogueHeadPrefabAnim(FActorPrefabLoadData loadData, string headAnimParam)
        {
            if (!loadData.ActorAnimator) return;

            // 字段缺失时什么都不做——沿用当前状态。
            // ⚠️ 不能在这里对 null 传空数组：SwitchStateArray 传空数组会把渲染器引用计数减到 0，
            // 从而**淡出隐藏头像**（AnimatorBase 把可见性绑在状态使用计数上的既有语义）。
            // 那会让「本行没写 DialogueHeadAnim」表现为头像凭空消失。
            if (headAnimParam == null) return;

            ParseStringArray(headAnimParam, out var toStateArray);
            loadData.ActorAnimator.SwitchStateArray(toStateArray);
        }

        /// <summary>
        /// 把头像预制体移到新的锚点下。字幕在 NPC / PC 两块面板之间切换时需要。
        /// </summary>
        /// <param name="anchor"></param>
        private void ReparentDialogueHeadPrefab(Transform anchor)
        {
            var instance = _dialogueHeadPrefabLoadData.PrefabInstance;
            if (!instance || !anchor) return;
            if (instance.transform.parent == anchor) return;

            // worldPositionStays: false —— 保留局部变换，让头像在新面板里落到同样的布局位置。
            // 传 true 会按世界坐标换算，两块面板的 RectTransform 一旦尺寸不同，头像就会错位。
            instance.transform.SetParent(anchor, false);
        }

        /// <summary>
        /// 卸载当前头像预制体。
        /// </summary>
        private void UnloadDialogueHeadPrefab()
        {
            // 先掐掉在途的延迟显示：实例马上要销毁了，回调再去 Init 就是操作空引用。
            _dialogueHeadPrefabDelayTween.Kill();
            // 作废在途的加载：还没加载回来时下面的记录是空的，会直接返回
            _dialogueHeadLoadRequest = null;
            _dialogueHeadPrefabName = null;

            var loadData = _dialogueHeadPrefabLoadData;
            if (string.IsNullOrEmpty(loadData.AssetAddress)) return;

            // 先清空记录：下面的销毁可能带延时，期间不应再被任何路径当作「当前头像」使用
            _dialogueHeadPrefabLoadData = default;

            var assetAddress = loadData.AssetAddress;
            var instance = loadData.PrefabInstance;

            if (loadData.ActorAnimator)
            {
                // 交给动画组件收尾（淡出、粒子播完再回收），完成后卸载资源
                loadData.ActorAnimator.ExecuteDestroy(() => UnloadAsset(assetAddress));
                return;
            }

            // 静态头像：直接销毁并卸载。
            // 与 UnloadActorPrefab 同一取舍——没挂组件也必须把 UnloadAsset 执行掉，
            // 否则 Addressable 句柄会随每次换头像泄漏一个。
            if (instance) Destroy(instance);
            UnloadAsset(assetAddress);
        }

        /// <summary>
        /// 清除 头像预制体。对话结束时调用。
        /// </summary>
        private void ClearAllDialogueHeadPrefab()
        {
            UnloadDialogueHeadPrefab();
        }
        #endregion
        #endregion

        #region 背景
        [Header("背景")]
        [Tooltip("背景图像组件 当前")]
        [SerializeField] private SpriteRenderer srBackgroundCurrent;
        [Tooltip("背景图像组件 上次（用于淡入淡出效果）")]
        [SerializeField] private SpriteRenderer srBackgroundLast;
        
#if ATK_ADDRESSABLE
        [Tooltip("背景资产的文件夹路径")]
        [SerializeField] private string backgroundAddressableFolder = "VNFrameworkDemo/Assets/Backgrounds/";
        [Tooltip("背景资产的扩展名。建议使用jpg以节省空间")]
        [SerializeField] private string backgroundAddressableExtension = ".jpg";
#endif
        [Tooltip("Conversation中，节点上配置的 字段标题 背景")]
        [SerializeField] private string backgroundFieldTitle = "Background";
        [Tooltip("Conversation中，节点上配置的 字段标题 背景淡入淡出时间")]
        [SerializeField] private string backgroundFadeDurationFieldTitle = "BackgroundFadeDuration";
        
        [Tooltip("背景淡入淡出时间（秒）")]
        [SerializeField] public float backgroundFadeDuration = 0.3f;
        
        private bool _isBackgroundFadeIn; // 当前背景是否是淡入状态
        // 清除所有背景图像的 延时句柄。值类型，无效句柄为 default。
        private ToolkitTweenHandle _tweenClearAllBackground;
        // 最近一次启动的背景切换协程。用于「启动新的之前先停掉上一条」——同一时刻多条协程
        // 会争写同一组渲染器。可能指向一条已结束的协程，对其 StopCoroutine 是空操作，无妨。
        private Coroutine _backgroundCoroutine;

        /// <summary>停掉在途的背景切换协程，并卸载正在淡出的上一张背景。</summary>
        private void StopBackgroundCoroutine()
        {
            if (_backgroundCoroutine == null) return;

            StopCoroutine(_backgroundCoroutine);
            _backgroundCoroutine = null;
            UnloadLastBackground();
        }

        /// <summary>卸载 上一张背景图像。正常结束与提前退出两类路径都必须走到。</summary>
        private void UnloadLastBackground()
        {
            if (string.IsNullOrEmpty(_backgroundAssetNameLast)) return;

            UnloadAsset(_backgroundAssetNameLast);
            _backgroundAssetNameLast = null;
        }
        
        /// <summary>
        /// 初始化 背景
        /// </summary>
        private void InitBackground()
        {
            // 初始化背景图像组件
            if (srBackgroundCurrent)
            {
                srBackgroundCurrent.sprite = null;
                srBackgroundCurrent.color = new Color(1f, 1f, 1f, 0f);
                srBackgroundCurrent.gameObject.SetActive(false);
            }
            if (srBackgroundLast)
            {
                srBackgroundLast.sprite = null;
                srBackgroundLast.color = new Color(1f, 1f, 1f, 0f);
                srBackgroundLast.gameObject.SetActive(false);
            }
            // 初始化背景状态
            _isBackgroundFadeIn = false;
        }
        
        /// <summary>
        /// 淡入 背景。
        /// </summary>
        private void FadeInBackground()
        {
            if (_isBackgroundFadeIn) return; // 已经是淡入状态则不重复执行
            _isBackgroundFadeIn = true;
            
            if (srBackgroundCurrent)
            {
                srBackgroundCurrent.gameObject.SetActive(true);
                // 本门面不做覆盖管理，先打断该目标上的在途补间再起新的
                VnTween.Kill(srBackgroundCurrent);
                VnTween.FadeSpriteRenderer(srBackgroundCurrent, 1f, backgroundFadeDuration, unscaled: false);
            }
            if (srBackgroundLast)
            {
                srBackgroundLast.gameObject.SetActive(true);
                VnTween.Kill(srBackgroundLast);
                VnTween.FadeSpriteRenderer(srBackgroundLast, 0f, backgroundFadeDuration, unscaled: false);
            }
        }
        
        /// <summary>
        /// 淡出 背景。
        /// </summary>
        private void FadeOutBackground()
        {
            if (!_isBackgroundFadeIn) return; // 已经是淡出状态则不重复执行
            _isBackgroundFadeIn = false;
            
            if (srBackgroundCurrent)
            {
                VnTween.Kill(srBackgroundCurrent);
                VnTween.FadeSpriteRenderer(srBackgroundCurrent, 0f, backgroundFadeDuration, unscaled: false,
                    onComplete: () =>
                    {
                        srBackgroundCurrent.gameObject.SetActive(false);
                    });
            }
            if (srBackgroundLast)
            {
                VnTween.Kill(srBackgroundLast);
                VnTween.FadeSpriteRenderer(srBackgroundLast, 0f, backgroundFadeDuration, unscaled: false,
                    onComplete: () =>
                    {
                        srBackgroundLast.gameObject.SetActive(false);
                    });
            }
        }
        
        /// <summary>
        /// 清除所有 背景图像
        /// </summary>
        /// <returns></returns>
        private void ClearAllBackground()
        {
            float delay = backgroundFadeDuration;

            // 上一次清理的延时还没到点：由这一次接手。留着它的话，到点时会把之后新换上的背景一起清掉
            _tweenClearAllBackground.Kill();

            // 先停掉在途的切换协程：否则它会在这里清完之后继续跑，
            // 把刚隐藏的渲染器重新激活、重新贴图，背景「自己又亮回来」。
            StopBackgroundCoroutine();
            // 请求记录当场清掉：在途的加载回来时会发现自己已经过期，不会把背景又显示出来
            _backgroundAssetName = null;

            // 淡出背景图像
            if (srBackgroundCurrent)
            {
                VnTween.Kill(srBackgroundCurrent);
                VnTween.FadeSpriteRenderer(srBackgroundCurrent, 0f, delay, unscaled: false);
            }
            if (srBackgroundLast)
            {
                VnTween.Kill(srBackgroundLast);
                VnTween.FadeSpriteRenderer(srBackgroundLast, 0f, delay, unscaled: false);
            }
            _tweenClearAllBackground = VnTween.DelayedCall(delay, () =>
            {
                // 卸载背景图像资源
                UnloadAsset(_backgroundShownAddress);
                _backgroundShownAddress = null;
                // 清空并隐藏背景图像组件
                if (srBackgroundCurrent)
                {
                    srBackgroundCurrent.sprite = null;
                    srBackgroundCurrent.gameObject.SetActive(false);
                }
                if (srBackgroundLast)
                {
                    srBackgroundLast.sprite = null;
                    srBackgroundLast.gameObject.SetActive(false);
                }

                _tweenClearAllBackground = default;
            }, unscaled: false);

            // 背景已经淡到 alpha 0 并隐藏，状态上等同于「已淡出」，标记必须一并清掉。
            // 否则下次 FadeInBackground 会在开头早退：backgroundFadeDuration 为 0 时
            // 背景被赋值却停在 alpha 0，画面上什么都看不见。
            _isBackgroundFadeIn = false;
        }
        
        #region 设置背景
        // 最近一次请求的背景地址。
        private string _backgroundAssetName;
        // 正在显示的背景地址，持有它的一次引用。加载途中仍是上一张。
        private string _backgroundShownAddress;
        // 正在淡出的上一张背景地址，持有它的一次引用，切换结束时放掉。
        private string _backgroundAssetNameLast;
        
        /// <summary>
        /// 对话行 背景变化
        /// </summary>
        /// <param name="subtitle"></param>
        private void OnOnConversationLineBackgroundChange(Subtitle subtitle)
        {
            // 上次清除背景图像的延时未结束，强制完成（同步触发其回调）
            if (_tweenClearAllBackground.IsActive)
            {
                _tweenClearAllBackground.Complete();
                _tweenClearAllBackground = default;
            }
            
            // 淡入淡出时长：与 Lua 函数 BackgroundFadeDuration() 一样，写了之后一直生效
            var fadeDuration = Field.LookupValue(subtitle.dialogueEntry.fields, backgroundFadeDurationFieldTitle);
            if (!string.IsNullOrEmpty(fadeDuration))
            {
                var seconds = backgroundFadeDuration;
                ParseFloat(fadeDuration, ref seconds);
                BackgroundFadeDuration(Mathf.Max(0f, seconds));
            }

            // 尝试从 对话行字段 获取 背景图像名称
            var background = Field.LookupValue(subtitle.dialogueEntry.fields, backgroundFieldTitle);
            if (string.IsNullOrEmpty(background) == false)
            {
                // 设置背景图像
                SetBackgroundImage(background);
            }
        }
        
        /// <summary>
        /// 设置背景图像。
        /// </summary>
        /// <param name="backgroundName"></param>
        private void SetBackgroundImage(string backgroundName)
        {
            if (string.IsNullOrEmpty(backgroundName) || string.Equals(backgroundName, "nil")) return;

#if ATK_ADDRESSABLE
            // 使用Addressables时，添加文件夹路径
            var newAddress = $"{backgroundAddressableFolder}{backgroundName}{backgroundAddressableExtension}";
#else
            var newAddress = backgroundName;
#endif

            // 已经是这张背景：直接返回。连续几行配同一张背景是很常见的写法，
            // 不拦的话每行都会重走一遍「加载 → 计数增减 → 重启协程 → 对自己做一次交叉淡入」。
            if (string.Equals(newAddress, _backgroundAssetName)) return;

            // 记录背景图像名称
            _backgroundAssetName = newAddress;
            // 日志输出
            LogVerbose($"剧情演出 >> 设置背景图像为 '{_backgroundAssetName}'。");

            // 加载图像资源。把本次请求的地址一并带进回调：加载是异步的，回来时可能已经不是当前背景了。
            var requestedAddress = _backgroundAssetName;
            LoadAsset<Sprite>(requestedAddress, asset => OnBackgroundAssetLoaded(asset, requestedAddress));
        }

        /// <summary>
        /// 资源加载完成 背景图像
        /// </summary>
        /// <param name="asset">加载回来的资源。</param>
        /// <param name="requestedAddress">发起本次加载时的背景地址，用于判断回调是否已经过期。</param>
        private void OnBackgroundAssetLoaded(UnityEngine.Object asset, string requestedAddress)
        {
            // 迟到的回调：等待期间又切了别的背景，这一张已经不是当前要显示的了。
            // 若不拦，赢的会是「最后完成的」而不是「最后请求的」——快进时画面会停在中间某一张。
            // 第二个条件：加载途中 A → B → A 切回来，A 会有两次回调，第二次来时已经显示着了。
            // 引用计数在 LoadAsset 里已经加过，这里必须放掉，否则该地址永远留在表里。
            if (requestedAddress != _backgroundAssetName || requestedAddress == _backgroundShownAddress)
            {
                if (asset) UnloadAsset(requestedAddress);
                return;
            }

            // Sprite 直接用；是 Texture2D 时包一层。
            // ⚠️ 后一路目前不可达：加载走的是 LoadAsset<Sprite>，泛型一直传到 Addressables.LoadAssetAsync<Sprite>，
            // 拿回来的只可能是 Sprite 或 null。这里保留只是防御——但**别为了「激活」它而把加载放宽成 <Object>**：
            // 那样取到的是纹理主资源，运行时包出的 Sprite 会丢掉导入器的 pixels-per-unit，背景尺寸会跟着变。
            // （此处一度自行 Sprite.Create 且把 pivot 传成了像素中心，pivot 其实是相对 rect 归一化的，见 ResolveSprite。）
            var image = ResolveSprite(asset, _backgroundAssetName);
            if (!image)
            {
                Debug.LogWarning($"剧情演出 >> 无法加载背景图像 '{_backgroundAssetName}'。请检查名称是否正确。");
                // 继续显示原来那张；请求记录退回去，下次再配同一张时会重试
                _backgroundAssetName = _backgroundShownAddress;
                return;
            }

            // 背景要显示出来了：连播换段时 ClearAllBackground 把它记成了「已淡出」，
            // 不改回来的话收场的 FadeOutBackground 会早退，背景要等对话框淡完才退场。
            if (_isVnStoryStarted) _isBackgroundFadeIn = true;

            // 启动协程，设置背景图像。
            // 存句柄并先停掉在途的那条：跳过 / 快进时（VN 的常态）行推进得比 backgroundFadeDuration 快，
            // 会叠开多个协程同时写 srBackgroundCurrent.color 与 srBackgroundLast.sprite，最后谁写谁赢。
            StopBackgroundCoroutine();
            _backgroundAssetNameLast = _backgroundShownAddress;
            _backgroundShownAddress = requestedAddress;
            _backgroundCoroutine = StartCoroutine(SetBackgroundImageCoroutine(image));
        }
        
        /// <summary>
        /// 设置背景淡入淡出时间。
        /// </summary>
        /// <param name="duration"></param>
        private void BackgroundFadeDuration(double duration)
        {
            backgroundFadeDuration = (float)duration;
            // 设置Lua变量，保持同步
            DialogueLua.SetVariable(backgroundFadeDurationFieldTitle, duration);
        }
        #endregion

        #region 背景切换特效
        /// <summary>
        /// 设置背景图像的协程。
        /// </summary>
        /// <param name="image"></param>
        /// <returns></returns>
        private IEnumerator SetBackgroundImageCoroutine(Sprite image)
        {
            // 整个方法体包在 try/finally 里，只为一件事：无论从哪条路径退出，都必须卸载上一张背景。
            // 此前卸载写在方法末尾，而下面有两条 yield break 会绕过它（fadeDuration 为 0 的快路径、
            // 以及「单渲染器 + 无场景切换管理器」的路径）；一旦绕过，下次换背景就会覆写
            // _backgroundAssetNameLast，那个地址的句柄再也放不掉——fadeDuration 设 0 时每换一次漏一个。
            // 被外部停掉的那条由 StopBackgroundCoroutine 自己卸载，不依赖 Unity 停协程时是否执行 finally。
            try
            {
                // 渲染器可能没配（其余四处 InitBackground / FadeIn / FadeOut / ClearAll 都做了守卫，唯独这里没有），
                // 也可能在协程在途时随场景被销毁，而本管理器是 DontDestroyOnLoad 的。
                if (!srBackgroundCurrent) yield break;

                // 激活 当前背景图像组件
                if (srBackgroundCurrent.gameObject.activeSelf == false)
                    srBackgroundCurrent.gameObject.SetActive(true);

                // 淡入淡出时间为0时，直接切换图像
                if (Mathf.Approximately(0, backgroundFadeDuration))
                {
                    // 直接设置 当前背景图像
                    srBackgroundCurrent.sprite = image;
                    // 清空并隐藏 上个背景图像
                    if (srBackgroundLast && srBackgroundLast.gameObject.activeSelf)
                    {
                        srBackgroundLast.sprite = null;
                        srBackgroundLast.gameObject.SetActive(false);
                    }
                    yield break;
                }

                // 如果只有background Image，使用DialogueManager的场景切换管理器进行切换
                if (srBackgroundCurrent && !srBackgroundLast)
                {
                    var sceneTransitionManager = DialogueManager.instance.GetComponentInChildren<StandardSceneTransitionManager>();
                    if (sceneTransitionManager)
                    {
                        // 使用场景切换管理器进行切换
                        // 离开场景，淡出
                        sceneTransitionManager.leaveSceneTransition.TriggerAnimation();
                        // 等待淡出动画完成和额外的淡入淡出时间
                        yield return new WaitForSeconds(sceneTransitionManager.leaveSceneTransition.animationDuration + backgroundFadeDuration);
                        // 跨过 yield 之后渲染器可能已经没了
                        if (!srBackgroundCurrent) yield break;
                        // 切换图像
                        srBackgroundCurrent.sprite = image;
                        // 进入场景，淡入
                        sceneTransitionManager.enterSceneTransition.TriggerAnimation();
                    }
                    else
                    {
                        // 无场景切换管理器，直接切换图像
                        srBackgroundCurrent.sprite = image;
                    }
                }
                // 有两个背景图像时，使用淡入淡出效果切换
                else if (srBackgroundCurrent && srBackgroundLast)
                {
                    // BackgroundLast覆盖在BackgroundCurrent上。先激活 BackgroundLast。
                    if (srBackgroundLast.gameObject.activeSelf == false)
                        srBackgroundLast.gameObject.SetActive(true);
                    // 将旧背景图设置到BackgroundLast。设置为不透明。
                    srBackgroundLast.sprite = srBackgroundCurrent.sprite;
                    srBackgroundLast.color = new Color(1, 1, 1, 1);
                    srBackgroundLast.enabled = true;
                    // 将新背景图设置到BackgroundCurrent。设置为透明。
                    srBackgroundCurrent.sprite = image;
                    srBackgroundCurrent.color = new Color(1, 1, 1, 0);
                    // 淡入淡出效果
                    float elapsed = 0;
                    while (elapsed < backgroundFadeDuration)
                    {
                        // 每帧都要判活：本管理器 DontDestroyOnLoad，渲染器却随场景走
                        if (!srBackgroundCurrent || !srBackgroundLast) yield break;
                        var t = (elapsed / backgroundFadeDuration);
                        srBackgroundLast.color = new Color(1, 1, 1, 1 - t);
                        srBackgroundCurrent.color = new Color(1, 1, 1, t);
                        yield return null;
                        // 乘演出倍率：背景交叉淡是手写插值而不是补间，走不了 VnTween 那条路。
                        // 中途变速当帧生效。
                        // 剧情演出暂停中（Pause）不推进。
                        if (!_isPaused) elapsed += Time.deltaTime * VnPlaybackRate.Playback;
                    }
                    if (!srBackgroundCurrent || !srBackgroundLast) yield break;
                    // 动画结束后，设置新背景为不透明，隐藏旧背景
                    srBackgroundLast.enabled = false;
                    srBackgroundCurrent.color = new Color(1, 1, 1, 1);
                }
            }
            finally
            {
                // 卸载上个背景图像资源。走到这里的路径包括正常结束与上面每一条 yield break。
                //
                // 注意这里不清 _backgroundCoroutine：fadeDuration 为 0 且加载同步返回时，整条协程会在
                // StartCoroutine 内部跑完，finally 先于外层那句赋值执行——在这里置空会立刻被覆盖回去。
                // 字段本就只用于「启动新的之前停掉上一条」，而对已结束的协程调 StopCoroutine 是空操作。
                UnloadLastBackground();
            }
        }
        #endregion
        #endregion

        #region 角色
        [Header("角色")]
#if ATK_ADDRESSABLE
        [Tooltip("角色资产 的文件夹路径")]
        [SerializeField] private string actorAddressableFolder = "VNFrameworkDemo/Assets/Actors/";
        [Tooltip("角色资产 的扩展名。一般使用Prefab")]
        [SerializeField] private string actorAddressableExtension = ".prefab";
#endif
        [Tooltip("Conversation中，节点上配置的 字段标题 角色 ")]
        [SerializeField] private string[] actorFieldTitle = { "Actor1Prefab", "Actor2Prefab", "Actor3Prefab" };
        [Tooltip("Conversation中，节点上配置的 字段标题 角色位置。[世界坐标X|世界坐标Y|世界坐标Z|移动速度倍率]")]
        [SerializeField] private string[] actorPosFieldTitle = { "Actor1Pos", "Actor2Pos", "Actor3Pos" };
        [Tooltip("Conversation中，节点上配置的 字段标题 角色旋转。[旋转角度X|旋转角度Y|旋转角度Z|旋转速度倍率]")]
        [SerializeField] private string[] actorRotateFieldTitle = { "Actor1Rotate", "Actor2Rotate", "Actor3Rotate" };
        [Tooltip("Conversation中，节点上配置的 字段标题 角色缩放。[缩放倍率X|缩放倍率Y|缩放倍率Z|缩放速度倍率]")]
        [SerializeField] private string[] actorScaleFieldTitle = { "Actor1Scale", "Actor2Scale", "Actor3Scale" };
        [Tooltip("Conversation中，节点上配置的 字段标题 角色动画。[动画Key1|动画Key2|动画Key3|...]")]
        [SerializeField] private string[] actorAnimFieldTitle = { "Actor1Anim", "Actor2Anim", "Actor3Anim" };
        
        #region 角色 加载与卸载
        // 已加载的 角色预制体 表。key=字段标题，value=加载数据
        private readonly Dictionary<string, FActorPrefabLoadData> _mapActorAnimator = new Dictionary<string, FActorPrefabLoadData>();
        // 延时出场中的槽位。key=字段标题，value=延时句柄
        private readonly Dictionary<string, ToolkitTweenHandle> _actorInitDelayTweens = new Dictionary<string, ToolkitTweenHandle>();
        // 各槽位在途的加载请求。key=字段标题。
        // 加载是异步的，在途期间映射表里还没有该槽位：此时发出的卸载、换预制体或对话结束都扫不到它，
        // 加载回来后实例照样挂进槽位，成了没人管的孤儿（同一帧连推多句时必现）。
        // 故卸载时从这里拿掉、换预制体时顶掉，加载回来时已经不是它的即视为过期，丢弃结果。
        private readonly Dictionary<string, FActorLoadRequest> _actorLoadRequests = new Dictionary<string, FActorLoadRequest>();

        // 角色与特效正隐藏着：离开、收场时记上，回来、清场或开始新的对话时去掉。
        // 不能直接看 _isVnStoryStarted：宿主绕过 StartVnStory、自己开对话的，角色本来就要显示。
        private bool _isStageHidden;
        // 已经加载好、还没出场的槽位（等延时，或隐藏着、等回来）。key=字段标题。
        // value=动画参数：第一项用来初始化，后面的依次切换；位姿已经直接写在实例上
        private readonly Dictionary<string, List<string>> _waitingActorAnims = new Dictionary<string, List<string>>();

        /// <summary>
        /// 对话行 角色变化
        /// </summary>
        /// <param name="subtitle"></param>
        private void OnConversationLineActorChange(Subtitle subtitle)
        {
            for (int i = 0; i < actorFieldTitle.Length; i++)
            {
                // 获取 角色预制体
                var actorFieldTitleName = this.actorFieldTitle[i];
                var actorPrefabParam = Field.LookupValue(subtitle.dialogueEntry.fields, actorFieldTitleName);
                if (actorPrefabParam == "")
                {
                    // 配置了字段标题，但是值为空，卸载该 角色预制体
                    UnloadActorPrefab(actorFieldTitleName);
                }
                else
                {
                    // 获取 角色预制体名称 和 延迟显示时间
                    ParseStringAndFloat(actorPrefabParam, out var actorAssetPrefab, out var delay);
#if ATK_ADDRESSABLE
                    // 使用Addressables时，添加文件夹路径
                    var actorAssetPrefabAddress = $"{actorAddressableFolder}{actorAssetPrefab}{actorAddressableExtension}";
#else
                    var actorAssetPrefabAddress = actorAssetPrefab;
#endif
                    // 获取 角色位置
                    var actorPosParam = Field.LookupValue(subtitle.dialogueEntry.fields, actorPosFieldTitle[i]);
                    // 获取 角色位置 移动速度
                    var actorRotateParam = Field.LookupValue(subtitle.dialogueEntry.fields, actorRotateFieldTitle[i]);
                    // 获取 角色缩放
                    var actorScaleParam = Field.LookupValue(subtitle.dialogueEntry.fields, actorScaleFieldTitle[i]);
                    // 获取 角色动画
                    var actorAnimParam = Field.LookupValue(subtitle.dialogueEntry.fields, actorAnimFieldTitle[i]);
                    
                    // 加载角色预制体
                    LoadActorPrefab
                    (
                        actorFieldTitleName, actorAssetPrefab, actorAssetPrefabAddress, delay, 
                        actorPosParam, actorRotateParam, actorScaleParam, actorAnimParam
                    );
                }
            }
        }
        
        /// <summary>
        /// 该槽位还在等延时出场的话，立刻出场。Complete 是同步的，返回时角色已落位、激活。
        /// </summary>
        private void CompleteActorInitDelay(string actorFieldTitleName)
        {
            if (!_actorInitDelayTweens.TryGetValue(actorFieldTitleName, out var delayTween)) return;
            _actorInitDelayTweens.Remove(actorFieldTitleName);
            delayTween.Complete();
        }
        
        /// <summary>
        /// 清除所有 角色 预制体。
        /// </summary>
        /// <returns></returns>
        private void ClearAllActors()
        {
            _isStageHidden = false;

            // 作废所有槽位在途的加载：它们还不在映射表里，下面的卸载循环扫不到
            _actorLoadRequests.Clear();

            // 卸载 所有角色预制体。
            // 先快照键：UnloadActorPrefab 会从 _mapActorAnimator 里移除条目，不能直接对字典遍历。
            var actorFieldTitleList = new List<string>(_mapActorAnimator.Keys);
            foreach (var actorFieldTitleName in actorFieldTitleList)
            {
                UnloadActorPrefab(actorFieldTitleName);
            }

            // 这里一度还有第二个循环，把所有实例同帧 Destroy 一遍——
            // 那正好抵消了 UnloadActorPrefab 刻意安排的延迟销毁（Spine 淡出、在途粒子播完再回收），
            // 对话结束这条路径上「不能把在途粒子拦腰截断」的取舍因此完全失效。已删除。
            // 资源计账不受影响：延时回调里的 UnloadAsset 本就带 `if (instance)` 守卫，照常执行。
        }
        
        /// <summary>
        /// 加载角色预制体。
        /// </summary>
        /// <param name="actorFieldTitleName">角色 字段标题。用于确定角色槽位。</param>
        /// <param name="actorAssetPrefab">角色 预制体名称</param>
        /// <param name="actorAssetPrefabAddress">角色 预制体资源地址</param>
        /// <param name="delay">延迟显示</param>
        /// <param name="actorPosParam">角色 位置</param>
        /// <param name="actorRotateParam">角色 旋转</param>
        /// <param name="actorScaleParam">角色 缩放</param>
        /// <param name="actorAnimParam">角色 动画组</param>
        private void LoadActorPrefab
        (
            string actorFieldTitleName, 
            string actorAssetPrefab,
            string actorAssetPrefabAddress,
            float delay,
            string actorPosParam, 
            string actorRotateParam,
            string actorScaleParam, 
            string actorAnimParam
        )
        {
            // 检查 是否已经加载过 该角色预制体
            if (_mapActorAnimator.TryGetValue(actorFieldTitleName, out var actorPrefabLoadData))
            {
                // 上一行配的延时出场还没到点、玩家就翻过来了，而本行仍留着这个角色：立刻让它出场。
                // 不能取消——本行多半没写角色字段，取消的话它从此再也不会出现。要换掉它时由下面的卸载取消。
                if (string.IsNullOrEmpty(actorAssetPrefab) || actorPrefabLoadData.AssetAddress == actorAssetPrefabAddress)
                    CompleteActorInitDelay(actorFieldTitleName);

                // 角色预制体指定为空，或者与已加载的相同，直接进行设置
                if (string.IsNullOrEmpty(actorAssetPrefab))
                {
                    // 已经加载过，进行设置
                    // 有 过渡动画
                    SetActorPrefab(actorFieldTitleName, actorPrefabLoadData, actorPosParam, actorRotateParam, actorScaleParam, actorAnimParam);
                    return;
                }
                else if (actorPrefabLoadData.AssetAddress == actorAssetPrefabAddress)
                {
                    // 已经加载过，立即设置
                    // 无 过渡动画
                    InitActorPrefab(actorFieldTitleName, actorPrefabLoadData, actorPosParam, actorRotateParam, actorScaleParam, actorAnimParam);
                    return;
                }
                else
                {
                    // 该槽位 已经加载了其他角色预制体
                    // 先卸载 旧的角色预制体
                    UnloadActorPrefab(actorFieldTitleName);
                    // 再加载 新的角色预制体
                }
            }
            
            var line = new FActorLineParam
            {
                IsInit = !string.IsNullOrEmpty(actorAssetPrefab),
                Pos = actorPosParam, Rotate = actorRotateParam, Scale = actorScaleParam, Anim = actorAnimParam
            };

            // 该槽位还在加载，本行仍留着这个角色：把这一句记上，加载完一起写
            if (_actorLoadRequests.TryGetValue(actorFieldTitleName, out var request) &&
                (!line.IsInit || request.AssetAddress == actorAssetPrefabAddress))
            {
                request.Delay = 0f;
                request.Lines.Add(line);
                return;
            }

            // 角色预制体名称 为空时，直接返回
            if (!line.IsInit) return;

            // 日志输出
            LogVerbose($"剧情演出 >> 加载Actor预制体 '{actorAssetPrefab}'。");

            // 记下本次请求。顺带作废该槽位之前在途的请求（例如上一行的另一个预制体还没加载回来）
            request = new FActorLoadRequest { AssetAddress = actorAssetPrefabAddress, Delay = delay };
            request.Lines.Add(line);
            _actorLoadRequests[actorFieldTitleName] = request;

            // 加载角色预制体
            Action<GameObject> onAssetLoaded = (asset) =>
            {
                bool isCurrent = _actorLoadRequests.TryGetValue(actorFieldTitleName, out var current) && current == request;
                if (isCurrent) _actorLoadRequests.Remove(actorFieldTitleName);

                // 预制体类型为GameObject时，直接使用
                var actorPrefab = asset;
                if (!actorPrefab)
                {
                    Debug.LogWarning($"剧情演出 >> Actor预制体 '{actorAssetPrefab}' 加载失败。请检查名称是否正确。");
                    return;
                }

                // 过期的请求：加载期间该槽位已被卸载、换了别的预制体，或对话已结束。
                // 不实例化；LoadAsset 已为这次请求加过引用计数，这里放掉
                if (!isCurrent)
                {
                    LogVerbose($"剧情演出 >> Actor预制体 '{actorAssetPrefab}' 加载完成时槽位已变更，放弃本次显示。");
                    UnloadAsset(actorAssetPrefabAddress);
                    return;
                }

                // 实例化角色预制体
                var actorPrefabInstance = Instantiate(actorPrefab, this.transform);
                actorPrefabInstance.SetActive(false); // 设置非激活。等待 InitActorPrefab 激活（延时加载期间也靠它把实例藏住）

                // 获取 角色动画组件。缺失是受支持的降级形态（纯粒子特效即是）——位姿、激活与销毁照常走，
                // 只是没有淡入淡出与动画状态，故用 Log 而非 Warning。
                // 只在实例上取一次：此前预制体资产与实例上各取了一次，前一次的结果只用来判空。
                var actorAnimator = actorPrefabInstance.GetComponent<VnActorAnimator>();
                if (!actorAnimator)
                    LogVerbose($"剧情演出 >> Actor预制体 '{actorAssetPrefab}' 未挂载 VnActorAnimator，按普通预制体处理（无淡入淡出与动画状态）。");

                // 记录 角色预制体
                var actorAnimsLoadData = new FActorPrefabLoadData
                {
                    AssetAddress = actorAssetPrefabAddress,
                    PrefabAsset = actorPrefab,
                    PrefabInstance = actorPrefabInstance,
                    ActorAnimator = actorAnimator
                };
                _mapActorAnimator[actorFieldTitleName] = actorAnimsLoadData;
                ApplyPlaybackRateToNewInstance(actorPrefabInstance);
                
                // 依次写上这一句与加载途中翻过去的几句，再出场
                foreach (var requestLine in request.Lines)
                    WriteWaitingActorLine(actorFieldTitleName, actorPrefabInstance, requestLine);
                if (request.Delay > 0f)
                {
                    _actorInitDelayTweens[actorFieldTitleName] = VnTween.DelayedCall(request.Delay,
                        () => ShowWaitingActor(actorFieldTitleName, actorAnimsLoadData), unscaled: false);
                }
                else
                {
                    ShowWaitingActor(actorFieldTitleName, actorAnimsLoadData);
                }
            };
            
            // 加载 角色预制体资源
            LoadAsset(actorAssetPrefabAddress, onAssetLoaded);
        }
        
        /// <summary>
        /// 卸载角色预制体。
        /// </summary>
        /// <param name="actorFieldTitleName">角色 字段标题</param>
        private void UnloadActorPrefab(string actorFieldTitleName)
        {
            // 先作废该槽位在途的加载：还没加载回来时映射表里没有条目，下面会直接返回
            _actorLoadRequests.Remove(actorFieldTitleName);
            // 取消还没到点的延时出场
            if (_actorInitDelayTweens.TryGetValue(actorFieldTitleName, out var delayTween)) delayTween.Kill();
            _waitingActorAnims.Remove(actorFieldTitleName);

            if (!_mapActorAnimator.TryGetValue(actorFieldTitleName, out var actorPrefabLoadData)) return;

            // 先从映射表移除：下面的销毁可能带延时，期间不应再被淡入淡出等全表遍历扫到
            _mapActorAnimator.Remove(actorFieldTitleName);

            // 提出到局部变量：闭包捕获结构体字段会把整个结构体一起装进闭包类
            var assetAddress = actorPrefabLoadData.AssetAddress;

            if (actorPrefabLoadData.ActorAnimator)
            {
                // 销毁 角色预制体的实例。延迟激活、尚未激活的会直接销毁。
                actorPrefabLoadData.ActorAnimator.ExecuteDestroy(() =>
                {
                    // 卸载 角色预制体资源
                    UnloadAsset(assetAddress);
                });
                return;
            }

            // 无 VnActorAnimator 的普通预制体：自己销毁实例并卸载资源。
            // 此前这里是 ActorAnimator?.ExecuteDestroy(...)，组件缺失时整条链被跳过
            // ——实例永不销毁、UnloadAsset 永不调用（Addressable 句柄泄漏），却已经从映射表里摘掉了。
            var instance = actorPrefabLoadData.PrefabInstance;

            // 实例已不在或未激活：直接销毁，没有在途表现要收尾
            if (!instance || !instance.activeSelf)
            {
                if (instance) Destroy(instance);
                UnloadAsset(assetAddress);
                return;
            }

            // 与 VnActorAnimator.ExecuteDestroy 同一套收尾：先停粒子发射，等在途粒子自然播完再销毁。
            // 「直接做一个自动播放的粒子特效预制体」是受支持的用法，不能因为它没挂组件就被拦腰截断。
            if (!VnActorAnimator.StopParticlesAndGetDelay(instance, out var delayParticle))
            {
                // 没有粒子系统（例如纯图片预制体）：无需等待
                Destroy(instance);
                UnloadAsset(assetAddress);
                return;
            }

            // 刻意不传 owner：要销毁的正是这个实例，绑定生命周期会让回调随对象一起被丢弃，
            // 而 UnloadAsset 靠这个回调执行。与 VnActorAnimator.ExecuteDestroy 的取舍一致。
            VnTween.DelayedCall(delayParticle, () =>
            {
                if (instance) Destroy(instance);
                UnloadAsset(assetAddress);
            }, unscaled: false);
        }
        #endregion
        
        #region 角色 设置参数
        /// <summary>
        /// 给还没出场的实例写上一句：位姿直接写在实例上，动画先记着，由 <see cref="ShowWaitingActor"/> 出场时用。
        /// </summary>
        private void WriteWaitingActorLine(string actorFieldTitleName, GameObject instance, FActorLineParam line)
        {
            var actorTrans = instance.transform;
            VnTween.Kill(actorTrans, complete: true); // 停用前还没走完的位移，不能再盖掉这里写的
            ParseVector3AndFloat(line.Pos, out var toPos, out var _, actorTrans.position);
            ParseVector3AndFloat(line.Rotate, out var toRot, out var _, actorTrans.rotation.eulerAngles);
            ParseVector3AndFloat(line.Scale, out var toScale, out var _, actorTrans.localScale);
            actorTrans.SetPositionAndRotation(toPos, Quaternion.Euler(toRot));
            actorTrans.localScale = toScale;

            if (!_waitingActorAnims.TryGetValue(actorFieldTitleName, out var anims))
                _waitingActorAnims[actorFieldTitleName] = anims = new List<string> { null };
            // 又写了一遍预制体的，等于重新初始化：没写动画就回到最初那一组，与已经出场的一致。
            // 又换了动画的，前面几次切换用不着了；写空的要留着前面的：本来没有状态的，切换到空不会隐藏
            if (line.IsInit || !string.IsNullOrEmpty(line.Anim)) anims.RemoveRange(1, anims.Count - 1);
            if (line.Anim == null) return;
            if (line.IsInit) anims[0] = line.Anim;
            else anims.Add(line.Anim);
        }

        /// <summary>
        /// 让加载好、还没出场的角色出场。正隐藏着的不动，等回来时再出场。
        /// </summary>
        private void ShowWaitingActor(string actorFieldTitleName, FActorPrefabLoadData actorPrefabLoadData)
        {
            if (_isStageHidden || !_waitingActorAnims.TryGetValue(actorFieldTitleName, out var anims)) return;
            _waitingActorAnims.Remove(actorFieldTitleName);

            InitActorPrefab(actorFieldTitleName, actorPrefabLoadData, null, null, null, anims[0]);
            // 不能只用最后一组去初始化：初始化写空是“不进入任何状态、照样显示”，切换到空才是隐藏
            for (int i = 1; i < anims.Count; i++)
                SetActorPrefab(actorFieldTitleName, actorPrefabLoadData, null, null, null, anims[i]);
        }

        /// <summary>
        /// 隐藏期间，还没出场或已停用的实例不能激活：先写上，回来时再出场。
        /// 有动画的角色出过场后一直激活着，不归这里管，由 <see cref="VnActorAnimator"/> 自己保持隐藏。
        /// </summary>
        /// <returns>是否已经这样处理了。</returns>
        private bool TryHoldWhileHidden(string actorFieldTitleName, GameObject instance, bool isInit,
            string actorPosParam, string actorRotateParam, string actorScaleParam, string actorAnimParam)
        {
            if (!_isStageHidden || instance.activeSelf) return false;
            WriteWaitingActorLine(actorFieldTitleName, instance, new FActorLineParam
            {
                IsInit = isInit, Pos = actorPosParam, Rotate = actorRotateParam, Scale = actorScaleParam, Anim = actorAnimParam
            });
            return true;
        }

        /// <summary>
        /// 初始化角色预制体。
        /// </summary>
        /// <param name="actorFieldTitleName">角色 字段标题</param>
        /// <param name="actorPrefabLoadData"></param>
        /// <param name="actorPosParam"></param>
        /// <param name="actorRotateParam"></param>
        /// <param name="actorScaleParam"></param>
        /// <param name="actorAnimParam"></param>
        private void InitActorPrefab
        (
            string actorFieldTitleName,
            FActorPrefabLoadData actorPrefabLoadData,
            string actorPosParam,
            string actorRotateParam,
            string actorScaleParam,
            string actorAnimParam
        )
        {
            if (!actorPrefabLoadData.PrefabInstance) return;
            if (TryHoldWhileHidden(actorFieldTitleName, actorPrefabLoadData.PrefabInstance, true,
                    actorPosParam, actorRotateParam, actorScaleParam, actorAnimParam)) return;
            _waitingActorAnims.Remove(actorFieldTitleName);

            // 获取 角色预制体 实例的 Transform
            var actorTrans = actorPrefabLoadData.PrefabInstance.transform;

            // 角色位置、旋转、缩放。默认 为 预制体 当前值
            ParseVector3AndFloat(actorPosParam, out var toPos, out var _, actorTrans.position);
            ParseVector3AndFloat(actorRotateParam, out var toRot, out var _, actorTrans.rotation.eulerAngles);
            ParseVector3AndFloat(actorScaleParam, out var toScale, out var _, actorTrans.localScale);
            // 角色动画组。字段缺失（null）时传 null，表示沿用预制体自身配置的初始状态；
            // 字段存在但为空时传空数组，表示明确不进入任何状态。判据与 SetActorPrefab 一致
            // ——ParseStringArray 对两者都返回空数组，不看原串就区分不出来。
            ParseStringArray(actorAnimParam, out var toStateArray);

            if (actorPrefabLoadData.ActorAnimator)
            {
                // 交给动画组件：它会落位、激活，并在动画播放器就绪后淡入与切换状态
                actorPrefabLoadData.ActorAnimator.ExecuteInit(
                    toPos, toRot, toScale, actorAnimParam == null ? null : toStateArray);
                if (_isStageHidden) actorPrefabLoadData.ActorAnimator.FadeOut(); // 出过场、正隐藏着的，离开期间又重新初始化
                return;
            }

            // 无 VnActorAnimator 的普通预制体（如纯粒子特效）：自己落位并激活。
            // 与 FadeIn/FadeOutActorsAndEffects 的降级分支同一套判据。
            // 此前这整段都包在组件判空里，而实例在 LoadActorPrefab 中被 SetActive(false)，
            // 于是缺组件的预制体加载后没有任何代码把它激活回来——两个 Demo 特效正是这种。
            // 先禁用再落位再激活：让粒子等由 OnEnable 驱动的组件从头开始，也保证不会在旧位置上被渲染一帧。
            if (actorPrefabLoadData.PrefabInstance.activeSelf)
                actorPrefabLoadData.PrefabInstance.SetActive(false);
            actorTrans.SetPositionAndRotation(toPos, Quaternion.Euler(toRot));
            actorTrans.localScale = toScale;
            actorPrefabLoadData.PrefabInstance.SetActive(true);
        }
        
        /// <summary>
        /// 设置角色预制体。
        /// </summary>
        /// <param name="actorFieldTitleName">角色 字段标题</param>
        /// <param name="actorPrefabLoadData"></param>
        /// <param name="actorPosParam"></param>
        /// <param name="actorRotateParam"></param>
        /// <param name="actorScaleParam"></param>
        /// <param name="actorAnimParam"></param>
        private void SetActorPrefab
        (
            string actorFieldTitleName,
            FActorPrefabLoadData actorPrefabLoadData,  
            string actorPosParam, 
            string actorRotateParam,
            string actorScaleParam, 
            string actorAnimParam
        )
        {
            if (!actorPrefabLoadData.PrefabInstance) return;
            if (TryHoldWhileHidden(actorFieldTitleName, actorPrefabLoadData.PrefabInstance, false,
                    actorPosParam, actorRotateParam, actorScaleParam, actorAnimParam)) return;
            // 离开期间记着没出场、宿主又自己开了新对话的：先出场
            ShowWaitingActor(actorFieldTitleName, actorPrefabLoadData);

            // 获取 角色预制体 实例的 Transform
            var actorTrans = actorPrefabLoadData.PrefabInstance.transform;

            // 设置 角色预制体 实例的位置、缩放、动画
            if (actorPrefabLoadData.ActorAnimator)
            {
                // 完成之前的 位置、缩放 插值动画
                actorPrefabLoadData.ActorAnimator.CompleteTransformTween();

                // 角色位置。默认 为 预制体 当前位置
                if (actorPosParam != null)
                {
                    // 位置变化速度
                    ParseVector3AndFloat(actorPosParam, out var toPos, out var posSpeed, actorTrans.position, 1f);
                    actorPrefabLoadData.ActorAnimator.SetToPosition(toPos, posSpeed);
                }
                // 角色旋转。默认 为 预制体 当前旋转
                if (actorRotateParam != null)
                {
                    // 旋转变化速度
                    ParseVector3AndFloat(actorRotateParam, out var toRot, out var rotSpeed, actorTrans.rotation.eulerAngles, 1f);
                    actorPrefabLoadData.ActorAnimator.SetToRotation(toRot, rotSpeed);
                }
                // 角色缩放。默认 为 预制体 当前缩放
                if (actorScaleParam != null)
                {
                    // 缩放变化速度
                    ParseVector3AndFloat(actorScaleParam, out var toScale, out var scaleSpeed, actorTrans.localScale, 1f);
                    actorPrefabLoadData.ActorAnimator.SetToScale(toScale, scaleSpeed);
                }

                // 角色动画组
                if (actorAnimParam != null)
                {
                    // 切换动画组
                    ParseStringArray(actorAnimParam, out var toStateArray);
                    actorPrefabLoadData.ActorAnimator.SwitchStateArray(toStateArray);
                }
                return;
            }

            // 无 VnActorAnimator 的普通预制体：没有补间能力，直接瞬置（参数里的速度倍率对它无意义）。
            // 这条路不是边角——对话行只要没写 ActorNPrefab 字段，就会走到 SetActorPrefab
            // （Field.LookupValue 对缺失字段返回 null，`== ""` 判定为假），
            // 即「保留该槽位的角色、只改位姿」正是最常见的写法。
            if (!actorPrefabLoadData.PrefabInstance.activeSelf)
                actorPrefabLoadData.PrefabInstance.SetActive(true);
            if (actorPosParam != null)
            {
                ParseVector3AndFloat(actorPosParam, out var toPos, out var _, actorTrans.position, 1f);
                actorTrans.position = toPos;
            }
            if (actorRotateParam != null)
            {
                ParseVector3AndFloat(actorRotateParam, out var toRot, out var _, actorTrans.rotation.eulerAngles, 1f);
                actorTrans.eulerAngles = toRot;
            }
            if (actorScaleParam != null)
            {
                ParseVector3AndFloat(actorScaleParam, out var toScale, out var _, actorTrans.localScale, 1f);
                actorTrans.localScale = toScale;
            }
            // 角色动画组：无动画播放器，忽略
        }
        #endregion
        
        #region 角色、特效 淡入淡出
        /// <summary>
        /// 淡出 所有角色和特效。
        /// 若预制体带有 VnActorAnimator 则执行淡出动画；
        /// 否则为普通预制体，直接设置非激活（可能只是暂时被隐藏，之后还需恢复）。
        /// </summary>
        private void FadeOutActorsAndEffects()
        {
            _isStageHidden = true;
            foreach (var kvp in _mapActorAnimator)
            {
                var data = kvp.Value;
                if (data.ActorAnimator)
                {
                    // 有 VnActorAnimator，尝试淡出
                    bool handled = data.ActorAnimator.FadeOut();
                    if (!handled && data.PrefabInstance)
                    {
                        // VnActorAnimator 无法淡出（无Spine/粒子），降级为设置非激活
                        data.PrefabInstance.SetActive(false);
                    }
                }
                else if (data.PrefabInstance)
                {
                    // 普通预制体，无法淡出，设置非激活
                    data.PrefabInstance.SetActive(false);
                }
            }
        }
        
        /// <summary>
        /// 淡入 所有角色和特效。
        /// 若预制体带有 VnActorAnimator 则执行淡入动画；
        /// 否则为普通预制体，直接设置激活。
        /// 隐藏期间该出场而没出场的，在这里出场；延时还没到点的，继续等。
        /// </summary>
        private void FadeInActorsAndEffects()
        {
            _isStageHidden = false;
            foreach (var kvp in _mapActorAnimator)
            {
                var data = kvp.Value;
                if (_actorInitDelayTweens.TryGetValue(kvp.Key, out var delayTween) && delayTween.IsActive) continue;
                if (_waitingActorAnims.ContainsKey(kvp.Key))
                {
                    ShowWaitingActor(kvp.Key, data);
                    continue;
                }
                if (data.ActorAnimator)
                {
                    // 有 VnActorAnimator，尝试淡入
                    bool handled = data.ActorAnimator.FadeIn();
                    if (!handled && data.PrefabInstance)
                    {
                        // VnActorAnimator 无法淡入（无Spine/粒子），降级为设置激活
                        data.PrefabInstance.SetActive(true);
                    }
                }
                else if (data.PrefabInstance)
                {
                    // 普通预制体，直接激活
                    data.PrefabInstance.SetActive(true);
                }
            }
        }
        #endregion
        #endregion

        #region 场景特效
        [Header("场景特效")]
#if ATK_ADDRESSABLE
        [Tooltip("场景特效的 文件夹路径")]
        [SerializeField] private string effectAddressableFolder = "VNFrameworkDemo/Assets/Effects/";
        [Tooltip("场景特效的 扩展名。一般使用Prefab")]
        [SerializeField] private string effectAddressableExtension = ".prefab";
#endif
        [Tooltip("Conversation中，节点上配置的 字段标题 特效 ")]
        [SerializeField] private string[] effectFieldTitle = { "Effect1Prefab", "Effect2Prefab", "Effect3Prefab" };
        [Tooltip("Conversation中，节点上配置的 字段标题 特效位置。[世界坐标X|世界坐标Y|世界坐标Z|移动速度倍率]")]
        [SerializeField] private string[] effectPosFieldTitle = { "Effect1Pos", "Effect2Pos", "Effect3Pos" };
        [Tooltip("Conversation中，节点上配置的 字段标题 特效旋转。[旋转角度X|旋转角度Y|旋转角度Z|旋转速度倍率]")]
        [SerializeField] private string[] effectRotateFieldTitle = { "Effect1Rotate", "Effect2Rotate", "Effect3Rotate" };
        [Tooltip("Conversation中，节点上配置的 字段标题 特效缩放。[缩放X|缩放Y|缩放Z|缩放速度倍率]")]
        [SerializeField] private string[] effectScaleFieldTitle = { "Effect1Scale", "Effect2Scale", "Effect3Scale" };
        [Tooltip("Conversation中，节点上配置的 字段标题 特效动画。[动画Key1|动画Key2|动画Key3]")]
        [SerializeField] private string[] effectAnimFieldTitle = { "Effect1Anim", "Effect2Anim", "Effect3Anim" };
        
        /// <summary>
        /// 对话行 特效变化
        /// </summary>
        /// <param name="subtitle"></param>
        private void OnConversationLineEffectChange(Subtitle subtitle)
        {
            // 与 角色加载流程、制作流程相同
            for (int i = 0; i < effectFieldTitle.Length; i++)
            {
                // 获取 特效预制体
                var effectFieldTitleName = this.effectFieldTitle[i];
                var effectPrefabParam = Field.LookupValue(subtitle.dialogueEntry.fields, effectFieldTitleName);
                if (effectPrefabParam == "")
                {
                    // 配置了 字段标题，但是值为空，表示卸载该 特效预制体
                    UnloadActorPrefab(effectFieldTitleName);
                }
                else
                {
                    // 获取 特效预制体名称 和 延迟显示时间
                    ParseStringAndFloat(effectPrefabParam, out var effectAssetPrefab, out var delay);
#if ATK_ADDRESSABLE
                    // 使用Addressables时，添加文件夹路径
                    var effectAssetPrefabAddress = $"{effectAddressableFolder}{effectAssetPrefab}{effectAddressableExtension}";
#else
                    var effectAssetPrefabAddress = effectAssetPrefab;
#endif
                    // 获取 特效位置
                    var effectPosParam = Field.LookupValue(subtitle.dialogueEntry.fields, effectPosFieldTitle[i]);
                    // 获取 特效位置 移动速度
                    var effectRotateParam = Field.LookupValue(subtitle.dialogueEntry.fields, effectRotateFieldTitle[i]);
                    // 获取 特效缩放
                    var effectScaleParam = Field.LookupValue(subtitle.dialogueEntry.fields, effectScaleFieldTitle[i]);
                    // 获取 特效动画
                    var effectAnimParam = Field.LookupValue(subtitle.dialogueEntry.fields, effectAnimFieldTitle[i]);

                    // 加载 特效预制体
                    LoadActorPrefab
                    (
                        effectFieldTitleName, effectAssetPrefab, effectAssetPrefabAddress, delay,
                        effectPosParam, effectRotateParam, effectScaleParam, effectAnimParam
                    );
                }
            }
        }
        #endregion
        
        #region 音频
        [Header("音频")]
        [Tooltip("Conversation中，节点上配置的 字段标题 背景音乐 [音频Key|音量|音调|延迟播放时间(秒)]")]
        [SerializeField] private string[] audioBGMFieldTitle = { "AudioBGM1", "AudioBGM2", "AudioBGM3" };
        [Tooltip("Conversation中，节点上配置的 字段标题 环境音 [音频Key|音量|音调|延迟播放时间(秒)]")]
        [SerializeField] private string[] audioAmbientFieldTitle = { "AudioAmbient1", "AudioAmbient2", "AudioAmbient3" };
        [Tooltip("Conversation中，节点上配置的 字段标题 特效音 [音频Key|音量|音调|延迟播放时间(秒)]")]
        [SerializeField] private string[] audioSfxFieldTitle = { "AudioSFX1", "AudioSFX2", "AudioSFX3" };
        [Tooltip("Conversation中，节点上配置的 字段标题 语音 [音频Key|音量|音调|延迟播放时间(秒)]")]
        [SerializeField] private string[] audioVoiceFieldTitle = { "AudioVoice1", "AudioVoice2", "AudioVoice3" };
        
        // 各通道（背景音乐与环境音）正在放什么。key=字段标题（即通道名），用于收场时停止，以及跨行去重。
        private readonly Dictionary<string, (EVnAudioCategory Category, string Key, float Volume, float Pitch)> _dicChannels
            = new Dictionary<string, (EVnAudioCategory, string, float, float)>();
        // 记录 音频-字段标题 到 (音频Key, 音频类别, 剧本配的音调) 的映射表。进入到新的对话行时，停止所有上个对话行播放的音频。
        // 之所以连类别一起记：音效 / 语音共用这张表，而停止时要把正确的类别回传给后端。
        private readonly Dictionary<string, (string Key, EVnAudioCategory Category, float Pitch)> _dicSfxFieldTitleToAudioKey
            = new Dictionary<string, (string, EVnAudioCategory, float)>();
        // 记录 背景音乐与环境音 延迟播放的 延时句柄。
        private readonly List<ToolkitTweenHandle> _channelDelayTweens = new List<ToolkitTweenHandle>();
        // 记录 音效音频 延迟播放的 延时句柄。
        private readonly List<ToolkitTweenHandle> _sfxDelayTweens = new List<ToolkitTweenHandle>();
        
        /// <summary>
        /// 对话行 音频变化
        /// </summary>
        /// <param name="subtitle"></param>
        private void OnConversationLineAudioChange(Subtitle subtitle)
        {
            // 立即完成 背景音乐与环境音 延迟播放的 Tween。
            // 立刻完成切换。避免切换失败。
            CompleteChannelDelayTweens();
            // 背景音乐与环境音：写了字段的才切换（空值即停），没写的一直放着
            ChangeChannels(EVnAudioCategory.Bgm, audioBGMFieldTitle, subtitle);
            ChangeChannels(EVnAudioCategory.Ambient, audioAmbientFieldTitle, subtitle);

            // 停止 上个对话行播放的 音效与语音
            // 不再播放。避免 大量音频叠加播放。影响演出效果。
            ClearAllSfx();
            // 跳到下一个选项的途中每帧一句，音效与语音会叠成噪音，不放
            if (Playback && (Playback.IsSkipping || Playback.IsSkippingStory)) return;
            // 音效
            for (int i = 0; i < audioSfxFieldTitle.Length; i++)
            {
                var audioFieldTitle = audioSfxFieldTitle[i];
                var audioSfxParam = Field.LookupValue(subtitle.dialogueEntry.fields, audioFieldTitle);
                PlaySfxByParam(EVnAudioCategory.Sfx, audioFieldTitle, audioSfxParam);
            }
            // 语音
            for (int i = 0; i < audioVoiceFieldTitle.Length; i++)
            {
                var audioFieldTitle = audioVoiceFieldTitle[i];
                var audioVoiceParam = Field.LookupValue(subtitle.dialogueEntry.fields, audioFieldTitle);
                PlaySfxByParam(EVnAudioCategory.Voice, audioFieldTitle, audioVoiceParam);
            }
        }

        #region 音频 播放与停止
        /// <summary>
        /// 解析音频参数 <c>Key|音量|音调|延迟</c>，没填的音量与音调补成 1。没有配音频时返回 false。
        /// </summary>
        private static bool TryParseAudioParam(string audioParam, out string audioKey, out float volume, out float pitch, out float delay)
        {
            if (!ParseStringAndThreeFloat(audioParam, out audioKey, out volume, out pitch, out delay)) return false;

            // 判据是 < 0 而不是 <= 0：解析器的「没配」哨兵是 -1，0 是一个合法取值。
            // 用 <= 0 的话「音量 0」（本意静音）会被当成没配、反而放成满音量；负音调（倒放）也表达不出来。
            volume = volume < 0f ? 1f : volume; // 音量 默认 1.0f
            pitch = Mathf.Approximately(pitch, -1f) ? 1f : pitch; // 音调 默认 1.0f。影响 播放速度 和 音高。
            return true;
        }

        // 写了参数却没写 Key（如 "|0.5"）：不知道该放什么，跳过并指出是哪个字段
        private void WarnIfAudioKeyMissing(string audioFieldTitle, string audioParam)
        {
            if (string.IsNullOrEmpty(audioParam)) return;
            Debug.LogWarning($"剧情演出 >> 字段 '{audioFieldTitle}' 的值 '{audioParam}' 缺少音频 Key（第一段），本句跳过它。", this);
        }

        /// <summary>
        /// 按本行的字段切换一组通道。没写字段的通道不动，写了空值的停下。
        /// </summary>
        /// <param name="category">背景音乐或环境音。</param>
        /// <param name="fieldTitles">字段标题，一个字段一条通道。</param>
        /// <param name="subtitle"></param>
        private void ChangeChannels(EVnAudioCategory category, string[] fieldTitles, Subtitle subtitle)
        {
            foreach (var fieldTitle in fieldTitles)
            {
                var audioParam = Field.LookupValue(subtitle.dialogueEntry.fields, fieldTitle);
                if (audioParam == null) continue;
                if (audioParam == "")
                {
                    VnStoryAudio.StopWithChannel(category, fieldTitle);
                    _dicChannels.Remove(fieldTitle);
                }
                else PlayChannelByParam(category, fieldTitle, audioParam);
            }
        }

        /// <summary>
        /// 在通道上播放 背景音乐或环境音。
        /// </summary>
        /// <param name="category">背景音乐或环境音。</param>
        /// <param name="audioFieldTitle">音频 字段标题，即通道名。</param>
        /// <param name="audioParam"></param>
        private void PlayChannelByParam(EVnAudioCategory category, string audioFieldTitle, string audioParam)
        {
            if (!TryParseAudioParam(audioParam, out var audioKey, out var volume, out var pitch, out var delay))
            {
                WarnIfAudioKeyMissing(audioFieldTitle, audioParam);
                return;
            }

            // 跨行去重：这个通道已经在放同一首，连续几行配同一首是常见写法。
            // 后端不管这件事（见 IVnAudioBackend），再播一次就会从头放起
            var next = (category, audioKey, volume, pitch);
            if (_dicChannels.TryGetValue(audioFieldTitle, out var playing) && playing.Equals(next) && !HasAmbientEnded(playing)) return;

            void Play()
            {
                if (category == EVnAudioCategory.Bgm) PauseHostMusic();
                VnStoryAudio.PlayWithChannel(category, audioFieldTitle, audioKey, volume, pitch);
                _dicChannels[audioFieldTitle] = next;
            }

            if (delay <= 0f)
            {
                Play();
                return;
            }

            var tweenHolder = new ToolkitTweenHandle[1];
            tweenHolder[0] = VnTween.DelayedCall(delay, () =>
            {
                Play();
                // 从 延迟播放的 句柄列表中 移除
                _channelDelayTweens.Remove(tweenHolder[0]);
            }, unscaled: false);
            // 记录 延迟播放的 句柄。仅登记真正在途的：退出播放时起不了补间，返回的是空句柄
            if (tweenHolder[0].IsActive) _channelDelayTweens.Add(tweenHolder[0]);
        }

        // 场景音乐是不是由本类暂停的。只恢复自己暂停过的。
        private bool _hasPausedHostMusic;

        /// <summary>
        /// 剧情第一次放出背景音乐：让宿主的场景音乐停下，免得两首叠着放。
        /// </summary>
        private void PauseHostMusic()
        {
            if (_hasPausedHostMusic) return;
            _hasPausedHostMusic = true;
            VnStoryAudio.PauseHostMusic();
        }

        /// <summary>
        /// 剧情收场停妥：场景音乐接着放。不放在 <see cref="OnConversationEnd"/> 里——连播的每一段都会走到那里，
        /// 场景音乐会在段与段之间冒出来。
        /// </summary>
        private void ResumeHostMusic()
        {
            if (!_hasPausedHostMusic) return;
            _hasPausedHostMusic = false;
            VnStoryAudio.ResumeHostMusic();
        }

        // 环境音可能不循环（一声鸟叫），响完了再写一次就是要它再响一声。后端查不了播放状态时当作还在放。
        // 背景音乐不查：只为语音实现了查询的后端会一直答「没在放」，那样每行都会从头放起
        private static bool HasAmbientEnded((EVnAudioCategory Category, string Key, float Volume, float Pitch) playing)
            => playing.Category == EVnAudioCategory.Ambient && VnStoryAudio.SupportsPlaybackInfo
               && !VnStoryAudio.IsPlaying(playing.Category, playing.Key);

        /// <summary>
        /// 立即完成 背景音乐与环境音 延迟播放的 延时。
        /// </summary>
        private void CompleteChannelDelayTweens()
        {
            // 必须倒序索引遍历，不能用 foreach：Complete() 是同步的，会就地触发回调，
            // 而回调里有 _channelDelayTweens.Remove(...)，foreach 的枚举器会因版本号失配抛
            // InvalidOperationException（即使只有一个元素也会抛，返回 false 的那次 MoveNext 同样校验版本）。
            for (int i = _channelDelayTweens.Count - 1; i >= 0; i--)
            {
                _channelDelayTweens[i].Complete();
            }
            _channelDelayTweens.Clear();
        }

        /// <summary>
        /// 清除 所有背景音乐与环境音。
        /// </summary>
        private void ClearAllChannels()
        {
            // 立即打断 延迟播放的 延时（不触发回调，故不会再播）
            for (int i = _channelDelayTweens.Count - 1; i >= 0; i--)
            {
                _channelDelayTweens[i].Kill();
            }
            _channelDelayTweens.Clear();
            // 用通道路径停、而不是 Key 路径：它们是经 PlayWithChannel(类别, 字段标题, …) 播出的，
            // 字典的 Key 才是通道名。IVnAudioBackend 明确区分这两条路径，按 Key 停在任何合规后端上都停不掉。
            foreach (var kvp in _dicChannels)
            {
                VnStoryAudio.StopWithChannel(kvp.Value.Category, kvp.Key);
            }
            _dicChannels.Clear();
        }

        /// <summary>
        /// 播放 音频。
        /// </summary>
        /// <param name="category">音频类别。音效 / 语音共用本方法，类别用于回传给音频后端。</param>
        /// <param name="audioFieldTitle">音频 字段标题。用于确定槽位。</param>
        /// <param name="audioParam">音频参数 内容。</param>
        private void PlaySfxByParam(EVnAudioCategory category, string audioFieldTitle, string audioParam)
        {
            // 解析音频参数，获取音频Key和延迟时间
            if (TryParseAudioParam(audioParam, out var audioKey, out var volume, out var pitch, out var delay))
            {
                // 延迟播放
                if (delay > 0f)
                {
                    // 语音的延迟要单独计数：延迟期间它还没进 _dicSfxFieldTitleToAudioKey，
                    // 自动播放若只看那张表会以为「本行没有语音」，在语音响起之前就把台词翻过去。
                    bool isVoice = category == EVnAudioCategory.Voice;
                    if (isVoice) _pendingVoiceDelayCount++;

                    var tweenHolder = new ToolkitTweenHandle[1];
                    tweenHolder[0] = VnTween.DelayedCall(delay, () =>
                    {
                        if (isVoice && _pendingVoiceDelayCount > 0) _pendingVoiceDelayCount--;
                        // 延迟 播放音频。音调在此刻现算，而不是排延时的时候——
                        // 延时本身会被倍率压缩，等它到期时倍率可能已经变了。
                        VnStoryAudio.Play(category, audioKey, volume, EffectiveAudioPitch(category, pitch));
                        // 记录 音频Key 与类别
                        _dicSfxFieldTitleToAudioKey[audioFieldTitle] = (audioKey, category, pitch);
                        // 从 延迟播放的 句柄列表中 移除
                        _sfxDelayTweens.Remove(tweenHolder[0]);
                    }, unscaled: false);
                    // 记录 延迟播放的 句柄。仅登记真正在途的：退出播放时起不了补间，返回的是空句柄
                    if (tweenHolder[0].IsActive) _sfxDelayTweens.Add(tweenHolder[0]);
                }
                else
                {
                    // 立即 播放音频
                    VnStoryAudio.Play(category, audioKey, volume, EffectiveAudioPitch(category, pitch));
                    // 记录 音频Key 与类别
                    _dicSfxFieldTitleToAudioKey[audioFieldTitle] = (audioKey, category, pitch);
                }
            }
            else WarnIfAudioKeyMissing(audioFieldTitle, audioParam);
        }
        
        /// <summary>
        /// 清除 所有音效与语音。
        /// </summary>
        private void ClearAllSfx()
        {
            // 停止所有 延迟播放的 音频
            // 跳过对话后，音频也不再播放。Kill 不触发回调，故延迟的音频不会再播。
            for (int i = _sfxDelayTweens.Count - 1; i >= 0; i--)
            {
                _sfxDelayTweens[i].Kill();
            }
            _sfxDelayTweens.Clear();
            // 停止所有 记录的 音频Key
            foreach (var kvp in _dicSfxFieldTitleToAudioKey)
            {
                VnStoryAudio.Stop(kvp.Value.Category, kvp.Value.Key);
            }
            _dicSfxFieldTitleToAudioKey.Clear();
            // 延时被 Kill 掉了，回调不会执行，计数只能在这里归零
            _pendingVoiceDelayCount = 0;
        }

        #region 语音状态
        // 已排期但尚未响起的语音条数。见 PlaySfxByParam 里的说明。
        private int _pendingVoiceDelayCount;

        /// <summary>
        /// 本行是否还有语音「没播完」——包括**已排期但还没响起**的延迟语音。
        /// 自动播放据此决定要不要继续等。
        ///
        /// <para>后端没有实现 <see cref="IVnAudioPlaybackInfo"/> 时，
        /// <see cref="VnStoryAudio.IsPlaying"/> 恒返回 false（并告警一次），
        /// 于是本方法只剩「延迟尚未到期」这一路判断，自动播放退化为
        /// 「打字机结束 + 停留时长」——这正是想要的降级方向。</para>
        /// </summary>
        public bool IsLineVoicePlaying()
        {
            if (_pendingVoiceDelayCount > 0) return true;

            foreach (var kvp in _dicSfxFieldTitleToAudioKey)
            {
                if (kvp.Value.Category != EVnAudioCategory.Voice) continue;
                if (VnStoryAudio.IsPlaying(EVnAudioCategory.Voice, kvp.Value.Key)) return true;
            }
            return false;
        }

        /// <summary>
        /// 把演出倍率作用到<b>已经在播</b>的语音上。新播的语音由
        /// <see cref="EffectiveAudioPitch"/> 在播放瞬间直接算进 pitch，不走这里。
        /// </summary>
        private void ApplyPlaybackRateToVoice()
        {
            foreach (var kvp in _dicSfxFieldTitleToAudioKey)
            {
                if (kvp.Value.Category != EVnAudioCategory.Voice) continue;
                VnStoryAudio.SetPlaybackRate(EVnAudioCategory.Voice, kvp.Value.Key,
                    EffectiveAudioPitch(EVnAudioCategory.Voice, kvp.Value.Pitch));
            }
        }

        /// <summary>
        /// 播放时的实际音调 = 剧本配的音调 × 演出倍率（**仅语音**）。
        ///
        /// <para>只给语音倍速，是因为 pitch 变速必然变调：BGM 与环境音一旦被拉成 5 倍速就成了噪音，
        /// 主流 VN 的快进也不会去动音乐。需求里点名要倍速的也只有「语音播放速度」。</para>
        /// </summary>
        private static float EffectiveAudioPitch(EVnAudioCategory category, float pitch)
            => category == EVnAudioCategory.Voice ? pitch * VnPlaybackRate.Playback : pitch;
        #endregion
        #endregion
        #endregion

        #region 游戏玩法注册
        // Key=Fields的Title名称, Value=玩法系统的回调方法
        private readonly Dictionary<string, (Action<string> callback, bool isEveryLine)> _gameplaySystemRegistry =
            new Dictionary<string, (Action<string> callback, bool isEveryLine)>();
        // 遍历用的快照缓冲。回调是宿主代码，可能在其中增删注册项，不能直接对字典 foreach。
        private readonly List<KeyValuePair<string, (Action<string> callback, bool isEveryLine)>> _gameplaySystemScratch =
            new List<KeyValuePair<string, (Action<string> callback, bool isEveryLine)>>();

        /// <summary>
        /// 注册 玩法系统。
        /// 其他玩法系统通过此API进行注册，传入Fields的Title名称 和 自定义的回调方法。
        /// 当对话行中存在对应Title且值有效时，会自动调用回调方法并将Value值作为参数传入。
        /// </summary>
        /// <param name="fieldTitle">Fields的Title名称</param>
        /// <param name="callback">玩法系统的回调方法（传参为string，具体参数类型由玩法系统自行解析）</param>
        public void RegisterGameplaySystem(string fieldTitle, Action<string> callback)
            => RegisterGameplaySystem(fieldTitle, callback, false);

        /// <summary>
        /// 注册 玩法系统，可选择每句都回调。适合“写了就做、写空值就停、没写就收起”这类要区分三种情形的玩法。
        /// </summary>
        /// <param name="fieldTitle">Fields的Title名称</param>
        /// <param name="callback">玩法系统的回调方法</param>
        /// <param name="isEveryLine">为 <c>true</c> 时每句对话都回调：这句没写该字段时传 <c>null</c>，写了空值时传空字符串。
        /// 为 <c>false</c> 时只在值非空时回调。</param>
        public void RegisterGameplaySystem(string fieldTitle, Action<string> callback, bool isEveryLine)
        {
            if (string.IsNullOrEmpty(fieldTitle))
            {
                Debug.LogWarning("[VnStoryManager] RegisterGameplaySystem >> fieldTitle 不能为空。");
                return;
            }
            if (callback == null)
            {
                Debug.LogWarning($"[VnStoryManager] RegisterGameplaySystem >> 注册 '{fieldTitle}' 时，callback 不能为 null。");
                return;
            }

            if (_gameplaySystemRegistry.ContainsKey(fieldTitle))
            {
                Debug.LogWarning($"[VnStoryManager] RegisterGameplaySystem >> '{fieldTitle}' 已经注册过了。将覆盖之前的注册。");
                _gameplaySystemRegistry[fieldTitle] = (callback, isEveryLine);
            }
            else
            {
                _gameplaySystemRegistry.Add(fieldTitle, (callback, isEveryLine));
            }
        }

        /// <summary>
        /// 注销 玩法系统。
        /// </summary>
        /// <param name="fieldTitle">Fields的Title名称</param>
        public void UnregisterGameplaySystem(string fieldTitle)
        {
            if (string.IsNullOrEmpty(fieldTitle)) return;
            _gameplaySystemRegistry.Remove(fieldTitle);
        }

        /// <summary>
        /// 对话行 玩法系统。
        /// 遍历所有已注册的玩法系统，尝试从 subtitle 的 Fields 中获取对应 Title 的 Value，
        /// 若值有效则调用对应玩法系统的回调方法，并将 Value 值作为参数传入。
        /// </summary>
        /// <param name="subtitle"></param>
        private void OnConversationLineGamePlaySystem(Subtitle subtitle)
        {
            if (_gameplaySystemRegistry.Count == 0) return;

            // 先快照再遍历：下面调的是宿主工程的回调，它完全可能在里面
            // RegisterGameplaySystem / UnregisterGameplaySystem（比如小游戏结束后登记后续处理器），
            // 直接对字典 foreach 会当场抛 InvalidOperationException。
            _gameplaySystemScratch.Clear();
            foreach (var kvp in _gameplaySystemRegistry) _gameplaySystemScratch.Add(kvp);

            foreach (var kvp in _gameplaySystemScratch)
            {
                var fieldTitle = kvp.Key;
                var (callback, isEveryLine) = kvp.Value;

                // 尝试从 subtitle 的 Fields 中获取对应 Title 的 Value
                var value = Field.LookupValue(subtitle.dialogueEntry.fields, fieldTitle);

                // 值有效时，调用对应玩法系统的回调方法
                if (isEveryLine || !string.IsNullOrEmpty(value))
                {
                    callback?.Invoke(value);
                }
            }
            _gameplaySystemScratch.Clear();
        }
        #endregion
        
        #region 字符串参数解析

        /// <summary>
        /// 解析剧本里的一个数值。所有数值参数都必须经过这里。
        ///
        /// <para><b>不变文化</b>：剧本里的数字是<b>数据</b>而不是界面文本，绝不能跟随运行机器的区域设置。
        /// 用不带 <c>IFormatProvider</c> 的重载时，逗号小数点区域（de / fr / ru / es / pt-BR 等）下
        /// <c>"1.5"</c> 会解析失败——角色瞬移到原点、缩放塌成 0、延迟消失，而且不报任何错。
        /// Pixel Crushers 自己也是这么处理的（见其 <c>ConversationView</c>）。</para>
        ///
        /// <para><b>失败时不改写</b>：<c>float.TryParse</c> 失败会把 out 参数写成 0，
        /// 那会冲掉调用方预先设好的默认值（哨兵 -1）。故这里用 <c>ref</c>，只在解析成功时才赋值。</para>
        /// </summary>
        private static void ParseFloat(string text, ref float value)
        {
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                value = parsed;
        }

        /// <summary>
        /// 解析字符串为字符串数组。
        /// </summary>
        /// <param name="arrayString"></param>
        /// <param name="values"></param>
        /// <returns></returns>
        private static void ParseStringArray(string arrayString, out string[] values)
        {
            values = Array.Empty<string>();
            if (string.IsNullOrEmpty(arrayString)) return;

            // 按 | 分割
            values = arrayString.Split('|', StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>
        /// 按 <c>|</c> 拆开剧本参数。<b>保留空段</b>：中间留空表示「这一项用默认值」，丢掉它后面的参数会整体前移一位。
        /// </summary>
        private static string[] SplitParam(string paramString)
            => string.IsNullOrEmpty(paramString) ? Array.Empty<string>() : paramString.Split('|');

        /// <summary>
        /// 取第 <paramref name="index"/> 段的数值。没写到这一段、留空或不是数字时保持 <paramref name="value"/> 原值。
        /// </summary>
        private static void ParseFloatAt(string[] values, int index, ref float value)
        {
            if (index < values.Length) ParseFloat(values[index], ref value);
        }

        /// <summary>
        /// 解析 <c>字符串|数值</c>。
        /// </summary>
        /// <param name="paramString"></param>
        /// <param name="outString">第一段。整串为空时为 null，只有第一段留空时为空串。</param>
        /// <param name="outFloat">第二段，没填时为 <paramref name="defaultFloat"/>。</param>
        /// <param name="defaultFloat"></param>
        private static void ParseStringAndFloat(string paramString, out string outString, out float outFloat,
            float defaultFloat = -1f)
        {
            var values = SplitParam(paramString);
            outString = values.Length > 0 ? values[0] : null;
            outFloat = defaultFloat;
            ParseFloatAt(values, 1, ref outFloat);
        }

        /// <summary>
        /// 解析 <c>X|Y|Z|数值</c>，没填的分量保持默认值。
        /// </summary>
        /// <param name="paramString"></param>
        /// <param name="outVector3"></param>
        /// <param name="outFloat"></param>
        /// <param name="defaultVec3">默认 Vector3值</param>
        /// <param name="defaultFloat"></param>
        private static void ParseVector3AndFloat(string paramString, out Vector3 outVector3, out float outFloat,
            Vector3 defaultVec3, float defaultFloat = -1f)
        {
            var values = SplitParam(paramString);
            outVector3 = defaultVec3;
            outFloat = defaultFloat;
            ParseFloatAt(values, 0, ref outVector3.x);
            ParseFloatAt(values, 1, ref outVector3.y);
            ParseFloatAt(values, 2, ref outVector3.z);
            ParseFloatAt(values, 3, ref outFloat);
        }

        /// <summary>
        /// 解析 <c>字符串|数值|数值|数值</c>。
        /// </summary>
        /// <param name="paramString"></param>
        /// <param name="outString">第一段。</param>
        /// <param name="outFloat1">没填时为哨兵 -1，调用方据此区分「没配」与「配了 0」。下同。</param>
        /// <param name="outFloat2"></param>
        /// <param name="outFloat3"></param>
        /// <returns>有没有第一段。整串为空、或第一段留空时为 false。</returns>
        private static bool ParseStringAndThreeFloat(string paramString, out string outString, out float outFloat1, out float outFloat2, out float outFloat3)
        {
            var values = SplitParam(paramString);
            outString = values.Length > 0 ? values[0] : null;
            outFloat1 = -1f;
            outFloat2 = -1f;
            outFloat3 = -1f;
            ParseFloatAt(values, 1, ref outFloat1);
            ParseFloatAt(values, 2, ref outFloat2);
            ParseFloatAt(values, 3, ref outFloat3);
            return !string.IsNullOrEmpty(outString);
        }
        #endregion

        #region 多语言
#if ATK_LOCALIZATION
        /// <summary>
        /// 初始化 多语言
        /// </summary>
        private void AwakeLocalization()
        {
            // 注册 多语言 变更 事件
            LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
            
            // 立刻更新 当前语言
            OnSelectedLocaleChanged(null);
        }
        
        /// <summary>
        /// 销毁 多语言
        /// </summary>
        private void OnDestroyLocalization()
        {
            // 注销 多语言 变更 事件
            LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        }
        
        /// <summary>
        /// 多语言 变更 事件处理。把 Unity Localization 选中的语言代码同步给 Dialogue System。
        ///
        /// <para>⚠️ 这里的 <c>Localization</c> 是 <c>PixelCrushers.DialogueSystem.Localization</c>，
        /// 不是 <c>UnityEngine.Localization</c>。给它赋值有个从调用点看不出来的副作用：
        /// DS 的 setter 会在 DialogueManager 物体上<b>自动挂一个 <c>UILocalizationManager</c> 组件</b>
        /// （若尚未存在），并把它的 currentLanguage 一并设过去。</para>
        ///
        /// <para>Unity Localization 只负责提供这个语言代码字符串；真正的取值全在 DS 内部完成——
        /// 对白按<b>裸语言代码</b>字段查找，其余字段按「标题 + 空格 + 语言代码」查找。</para>
        /// </summary>
        /// <param name="locale">变更后的语言。为 null 时（如初始化时的主动调用）从 LocalizationSettings 现取。</param>
        protected virtual void OnSelectedLocaleChanged(Locale locale)
        {
            // 可用语言表为空、或 Localization 尚未初始化完成时，SelectedLocale 会是 null，
            // 直接取 .Identifier.Code 会抛 NRE。取不到语言代码就维持 DS 的现状（默认语言）。
            var code = (locale ?? LocalizationSettings.SelectedLocale)?.Identifier.Code;
            if (string.IsNullOrEmpty(code)) return;

            // 更新 当前语言 代码
            Localization.language = code;
        }
#endif
        #endregion

        #region 剧情回放
        // 回放前的快照。还原之后为 null，此时回放可能还在淡出
        private VnStoryReplay _replay;

        /// <summary>
        /// 当前这场是不是回放（<see cref="ReplayVnStory"/>）。自动存档、解锁与任务推进应先查它。
        /// 从开播起一直为真，直到 <see cref="StoryEnded"/> 发完，或接着开了下一段普通剧情。
        /// </summary>
        public bool IsReplaying { get; private set; }

        /// <summary>
        /// 回放一段看过的剧情，用于剧情回顾。播完、停掉或作废后，已读记录、剧情库里的全部变量与对话历史都还原成回放前的样子。
        ///
        /// <para>只播这一段，流到会话边界就停；入口节点的条件不判定——能不能看由宿主决定。</para>
        /// <para>回放期间 <see cref="GetSaveData"/> 取到的仍是回放前的内容；<see cref="ConversationEntered"/> 与
        /// <see cref="ConversationCompleted"/> 不触发，<see cref="RegisterGameplaySystem(string, Action{string})"/> 的回调照常，
        /// 要不要响应由宿主查 <see cref="IsReplaying"/> 决定。</para>
        /// <para>⚠️ 剧本脚本改到变量以外的东西（任务状态、宿主自己的 Lua 函数）还原不了。</para>
        /// </summary>
        /// <param name="conversationName">会话标题。</param>
        /// <param name="onFinished">结束后的回调，此时已经还原。自然播完与被停掉都会触发，作废的不触发。</param>
        /// <returns>是否开始了回放。会话不存在、已有对话在进行时为 <c>false</c>，什么都不改。</returns>
        public bool ReplayVnStory(string conversationName, Action onFinished = null)
        {
            // 上一场还在淡出：当场收完。它的回调里可能又开了别的，所以之后才判断
            FinishStop();
            if (IsReplaying || DialogueManager.IsConversationActive)
            {
                Debug.LogWarning($"剧情演出 >> 已有对话在进行，不能回放 '{conversationName}'。", this);
                return false;
            }
            if (DialogueManager.masterDatabase == null || DialogueManager.masterDatabase.GetConversation(conversationName) == null)
            {
                Debug.LogWarning($"剧情演出 >> 找不到要回放的会话 '{conversationName}'。", this);
                return false;
            }

            _replay = new VnStoryReplay(this, CollectSavedVariables());
            IsReplaying = true;
            Backlog.Clear();
            SetConversationFence(new[] { conversationName });
            bool isStarted = false;
            try { return isStarted = StartVnStory(conversationName, onFinished, true, true); }
            finally
            {
                // 宿主的变量取值器抛异常时也要收回，否则之后的存档都是这份旧快照
                if (!isStarted)
                {
                    ClearConversationFence();
                    EndReplay();
                    IsReplaying = false;
                }
            }
        }

        private void EndReplay()
        {
            var replay = _replay;
            if (replay == null) return;
            _replay = null;
            replay.Restore();
        }
        #endregion

        #region 会话进出与结束原因
        /// <summary>
        /// 一段会话的第一句播出来之后触发，参数是会话标题。顺着跨会话链接流进来的也算（Dialogue System 对这种情况不发任何消息）；
        /// 被会话围栏拦下的那段不算，剧情回放（<see cref="ReplayVnStory"/>）也不触发。
        /// </summary>
        public event Action<string> ConversationEntered;

        /// <summary>
        /// 一段会话走完时触发，参数是会话标题：流进了下一段、撞上会话围栏，或整场自然播完。
        /// 中途被停掉、作废的与剧情回放不触发。整场播完时，在 <see cref="StartVnStory"/> 登记的播完回调之后。
        /// </summary>
        public event Action<string> ConversationCompleted;

        /// <summary>
        /// 整场演出停妥时触发：对话已停、画面与对话框已淡完、演出资源已清。参数是结束原因。
        /// <para>接着连播的段与段之间不触发；只是暂时离开（<c>StopVnStory(false)</c>，对话还留着）也不触发。
        /// 登记时选了不自动收场的，等到调用 <see cref="StopVnStory"/> 收场后才触发。</para>
        /// </summary>
        public event Action<EVnStoryEndReason> StoryEnded;

        /// <summary>
        /// 最近一次结束的原因。在 <see cref="StartVnStory"/> 的播完回调里就能查到，用来区分自然播完与被停掉。
        /// </summary>
        public EVnStoryEndReason LastEndReason { get; internal set; }

        // 正在播的是哪段会话。null = 没有，或刚被停掉。
        private string _currentConversationTitle;
        // 有对话开播过、还没有报过 StoryEnded。
        private bool _isStoryRunning;
        // 这次收场是撞上围栏引起的，StopVnStory 不要把原因改成“被停掉”。
        private bool _isStoppedByFence;

        // 会话 ID 变了说明上一段已经走完：跨会话链接是无缝流过去的，不会有结束消息
        private void TrackConversation(Subtitle subtitle)
        {
            var database = DialogueManager.hasInstance ? DialogueManager.masterDatabase : null;
            var conversation = database != null ? database.GetConversation(subtitle.dialogueEntry.conversationID) : null;
            if (conversation == null || conversation.Title == _currentConversationTitle) return;

            string completedTitle = _currentConversationTitle;
            _currentConversationTitle = conversation.Title;
            if (IsReplaying) return;
            if (completedTitle != null) RaiseConversationEvent(ConversationCompleted, completedTitle);
            // 上面的回调里可能已经停掉或换播了别的
            if (_currentConversationTitle == conversation.Title) RaiseConversationEvent(ConversationEntered, conversation.Title);
        }

        private void RaiseStoryEnded()
        {
            if (!_isStoryRunning) return;
            _isStoryRunning = false;
            _isStoppedByFence = false;
            if (Playback) Playback.HandleStoryEnded();
            RaiseConversationEvent(StoryEnded, LastEndReason);
            if (!_isStoryRunning) IsReplaying = false;   // 事件里又开了一场的，由那一场自己定
        }

        // 宿主回调抛异常不能穿出去：调用点在 Dialogue System 的广播与收场流程里，后半截会因此不执行
        private void RaiseConversationEvent<T>(Action<T> handlers, T argument)
        {
            try { handlers?.Invoke(argument); }
            catch (Exception e) { Debug.LogException(e, this); }
        }
        #endregion

        #region 会话围栏
        // Des：
        // Dialogue System 的跨会话链接是无缝穿行的：一段播完会直接流进下一段，
        // 不发 OnConversationEnd。这对「主线一路播到底」正合适，但当调用方只想播
        // 指定的那几段时（如新游戏的开场剧情），就需要在会话边界上把它拦住。
        //
        // 围栏就是这道闸：非空时，演出只允许留在这些会话里；跨会话链接流到围栏外的
        // 那一行会被 OnConversationLine 拦停。⚠️ 那一行已经被 DS 走到并标记了已读状态，
        // 只是不会被播出来——需要「零副作用」的场景（如剧情回顾）用 ReplayVnStory。

        // 围栏内的会话名。空 = 不设限。
        private readonly HashSet<string> _conversationFence = new HashSet<string>();
        // 用函数判定的围栏：传入会话标题，返回能不能播。与名单二选一。
        private Func<string, bool> _conversationFenceRule;

        /// <summary>
        /// 当前是否设了会话围栏。
        /// </summary>
        public bool HasConversationFence => _conversationFence.Count > 0 || _conversationFenceRule != null;

        /// <summary>
        /// 设置会话围栏：演出只允许留在这些会话里，跨会话链接流到围栏外时自动停。
        /// <para>传 null 或空集合等同于 <see cref="ClearConversationFence"/>。
        /// 围栏在 <see cref="StopVnStory"/> 时自动撤销，不会留到下一次播放。</para>
        /// </summary>
        public void SetConversationFence(IList<string> conversationNames)
        {
            // 上一次收场的收尾会撤围栏：还没做的话先做完，免得过会儿把新架的这道一起撤掉
            FinishStop();
            ClearConversationFence();
            if (conversationNames == null) return;
            for (int i = 0; i < conversationNames.Count; i++)
            {
                if (!string.IsNullOrEmpty(conversationNames[i]))
                    _conversationFence.Add(conversationNames[i]);
            }
        }

        /// <summary>
        /// 用函数设置会话围栏，适合“遇到这几段就停”“播过的不再播”这类名单写不出来的边界。
        /// 其余与 <see cref="SetConversationFence"/> 相同：流到不许播的会话时自动停，收场时自动撤销，两种围栏后设的顶掉先设的。
        /// </summary>
        /// <param name="canPlay">传入会话标题，返回能不能播。每播一句问一次，要快。传 null 等同于撤销。</param>
        public void SetConversationFenceRule(Func<string, bool> canPlay)
        {
            FinishStop();   // 理由同 SetConversationFence
            ClearConversationFence();
            _conversationFenceRule = canPlay;
        }

        /// <summary>
        /// 换上新的围栏，返回把原来那道装回去的方法，供开播失败时还原。
        /// </summary>
        internal Action SwapConversationFence(IList<string> conversationNames)
        {
            FinishStop();   // 同 SetConversationFence：先收完，否则记下的是一道即将被撤掉的旧围栏
            var previousRule = _conversationFenceRule;
            var previousNames = new string[_conversationFence.Count];
            _conversationFence.CopyTo(previousNames);
            SetConversationFence(conversationNames);
            return () =>
            {
                if (previousRule != null) SetConversationFenceRule(previousRule);
                else SetConversationFence(previousNames);
            };
        }

        /// <summary>
        /// 撤销会话围栏，恢复「跟着跨会话链接一路播下去」的默认行为。
        /// </summary>
        public void ClearConversationFence()
        {
            _conversationFence.Clear();
            _conversationFenceRule = null;
        }

        /// <summary>
        /// 这一行是否越出了会话围栏。没设围栏时恒为 <c>false</c>。
        /// <para>覆写 <see cref="OnConversationLine"/> 的子类若在 base 之后还有自己的
        /// 记账逻辑（已读、解锁之类），应当先查它——越界的那一行不该被算作「到达过」。</para>
        /// </summary>
        public bool IsOutsideConversationFence(Subtitle subtitle)
        {
            if (!HasConversationFence) return false;
            if (subtitle == null || subtitle.dialogueEntry == null) return false;

            var database = DialogueManager.hasInstance ? DialogueManager.masterDatabase : null;
            var conversation = database != null
                ? database.GetConversation(subtitle.dialogueEntry.conversationID)
                : null;
            // 查不到会话名时不拦：宁可多播，也别把演出静默掐死在一个查不出所以然的地方。
            if (conversation == null || string.IsNullOrEmpty(conversation.Title)) return false;

            return _conversationFenceRule != null
                ? !_conversationFenceRule(conversation.Title)
                : !_conversationFence.Contains(conversation.Title);
        }
        #endregion

        #region 变量注册
        // Key变量名:Value变量值的获取方法
        private readonly Dictionary<string, Func<object>> _variableGetterRegistryMap = new Dictionary<string, Func<object>>();
        // 遍历用的快照缓冲，理由同 _gameplaySystemScratch。
        private readonly List<KeyValuePair<string, Func<object>>> _variableGetterScratch =
            new List<KeyValuePair<string, Func<object>>>();

        /// <summary>
        /// 注册 变量与变量值获取器
        /// </summary>
        /// <param name="variableName">DialogueSystem中的变量名</param>
        /// <param name="valueGetter">变量值获取器</param>
        public void RegisterVariableGetter(string variableName, Func<object> valueGetter)
        {
            if (_variableGetterRegistryMap.ContainsKey(variableName))
            {
                Debug.LogWarning($"[VnStoryManager] RegisterVariable >> 变量名 '{variableName}' 已经注册过了。将覆盖之前的注册。");
                _variableGetterRegistryMap[variableName] = valueGetter;
            }
            else
            {
                _variableGetterRegistryMap.Add(variableName, valueGetter);
            }
        }

        /// <summary>
        /// 注销 变量与变量值获取器。变量在 Dialogue System 里的当前值保持不变。
        /// </summary>
        /// <param name="variableName">DialogueSystem中的变量名</param>
        /// <returns>原先是否注册过。</returns>
        public bool UnregisterVariableGetter(string variableName)
            => !string.IsNullOrEmpty(variableName) && _variableGetterRegistryMap.Remove(variableName);

        /// <summary>
        /// 设置 所有的变量值 到 DialogueSystem。
        /// </summary>
        public void SetAllVariablesToDialogueSystem()
        {
            if (_variableGetterRegistryMap.Count == 0) return;

            // 同 OnConversationLineGamePlaySystem：getter 是宿主代码，可能在其中调 RegisterVariableGetter，
            // 直接对字典 foreach 会抛 InvalidOperationException。先快照。
            _variableGetterScratch.Clear();
            foreach (var kvp in _variableGetterRegistryMap) _variableGetterScratch.Add(kvp);

            foreach (var kvp in _variableGetterScratch)
            {
                string varName = kvp.Key;
                // 执行委托，实时获取外部系统的当前值
                Func<object> getter = kvp.Value;
                if (getter == null) continue;
                object varValue = getter.Invoke();
                if (varValue == null) continue;

                // 调用 DialogueLua 写入 DialogueSystem（内部会根据运行时类型转换为对应的 Lua 值）
                DialogueLua.SetVariable(varName, varValue);
            }
            _variableGetterScratch.Clear();
        }
        #endregion
    }
}