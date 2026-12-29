# 更新日志（Changelog）

本文件记录 VN Framework（`com.ale.vnframework`）的所有重要变更。

格式参考 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.0.0/)，版本号遵循 [语义化版本](https://semver.org/lang/zh-CN/)。

> 迁移说明（2026-08-13）：插件位置由 `Assets/VnStoryManager` 迁移至内嵌 UPM 包 `Packages/com.ale.vnframework`；
> 运行时代码由 `Assembly-CSharp` 独立为程序集 `Ale.VnFramework`；命名空间
> `PixelCrushers.DialogueSystem.VnStoryFramework` → `Ale.VnFramework`。脚本 `.meta` 的 GUID 全部保留，
> 既有场景与预制体的组件引用不受影响。**升级前请先读下方「⚠ 前置条件」。**

## [1.12.4] - 2026-12-29

**动画写空藏起来的角色与特效，离开剧情再回来不再自己冒出来**。剧本不用改，最低依赖版本不变；自己调 `VnActorAnimator.FadeIn()` 的宿主看下面的「变更」。

### 变更

- **动画状态已经清空、角色因此消失的，再调 `VnActorAnimator.FadeIn()` 不会让它出现**：以前会淡入一个没有动画的角色。
  要让它出现，加上状态（`AddState` / `SwitchStateArray`）或重新 `ExecuteInit`。粒子照常恢复，返回值不变。
  角色现在的动画名本来就不在动画播放器里的（写错，或没有配状态数据），写空时不会消失，离开再回来却会不见。剧本里写错的名字，剧本检查工具能查出来。

### 修复

- **角色或特效被后面的句子把动画写空、已经消失的，用 `StopVnStory(false)` 暂时离开剧情再回来，会重新出现**，一直站到后面有一句又写它的动画、或把它卸载为止。
  现在一直不出现，等后面的句子写了动画才淡入；离开期间才写空的也一样。身上带的粒子照常恢复。
  登场那一句就写空动画的照旧显示，离开再回来也看得见。
- **宿主自己用 Dialogue System 开的对话里，角色已经把动画写空，这时调 `StartVnStory` 被拒播，角色会重新出现**：现在保持不出现。

## [1.12.3] - 2026-12-29

**角色还没加载完就翻到后面的句子，后面几句的改动不再丢**。没有要改用法的地方，最低依赖版本不变。

### 变更

- **继续按钮的显隐全部交给 Dialogue System**，框架不再在加载时藏起、加载完再亮出来：以前藏了也会在同一帧被重新亮出来，没有起作用。
  `IsLoadingAssets` 照常可用，自动播放、快进与跳到选项照常等加载完。

### 修复

- **角色、特效还在加载时翻到后面的句子，那几句写的位置、旋转、缩放与动画会丢**：表情停在上一句，动画写空该消失的一直留在画面上。
  现在加载完直接以最新一句的样子出场，与加载完再翻的结果一样；配了延时出场的，已经翻过页就不再等。
  写空了动画的要完全不露面，得配 `com.ale.animsimulatorsystem` 2.18.0 或更新的版本；配更早的会闪一下再隐藏。
- **加载途中又写了一遍同一个角色或特效，没写位置的会回到预制体自己的位置**：现在沿用上一句，也不再重新加载。
- **头像预制体还在加载时，下一句又写了同一个、没写动画的，会丢掉上一句的表情**：现在沿用。
- **选项弹出之后资源才加载完，继续按钮会跟着亮出来**，按钮在上层的界面里会挡住选项：现在不会。
- **离开剧情期间，还没出场的角色后来把动画写空的，回来时仍会出现**：现在保持不出现。后来又写了同一个预制体、没写动画的，回到它出场时的动画，与不离开时一样。

## [1.12.2] - 2026-12-29

**暂时离开剧情后，还没出场的角色与特效不再自己冒出来**。没有要改用法的地方，最低依赖版本不变。

### 修复

- **用 `StopVnStory(false)` 暂时离开剧情后，还没出场的角色与特效会自己冒出来**，盖在别的界面上，直到回来：在等延时的、还在加载的、刚激活的、离开期间对话在后台往下走时新加的，都会这样。
  现在离开期间一直不出现，回来时照常出场。延时在离开期间到点的，回来直接出场；还没到点的，接着等剩下的时间，以前一回来就提前出场。
  完全不露面要配 `com.ale.animsimulatorsystem` 2.18.0 或更新的版本；配更早的，离开期间换了动画的角色会闪一下再隐藏。
- **宿主自己用 Dialogue System 开的对话还在进行时调 `StartVnStory`，被拒播之后那段对话的角色跟着消失**：现在照常显示。
- **正常收场时，还没出场的角色会在界面淡出的半秒里闪一下**，例如加载没完就跳过：现在不出现，资源照常卸载。
- **离开期间对话在后台往下走时，已经隐藏的角色会重新出现**：没有动画的每走一句就出现，有动画的换状态时出现。现在等回来再出现，动画照常切换。
- **`VnActorAnimator` 被 `FadeOut()` 隐藏着时换状态，会自己冒出来**：现在保持隐藏，到 `FadeIn()` 或重新 `ExecuteInit` 才出现。
- **连续调两次 `VnActorAnimator.ExecuteDestroy`，两次的完成回调都会来**，宿主在回调里卸载资源的会多卸载一次：现在只算第一次，之后再调的忽略。

## [1.12.1] - 2026-12-29

**角色与头像进场改为淡入，刚出现就退场的不再冒出来，头像淡入淡出时不再带暗整个对话界面**。没有要改用法的地方，最低依赖版本不变。

### 变更

- **角色、头像与挂了动画播放器的特效，进场有淡入了**，时长是预制体上动画播放器的 `Anim Fade Duration`（默认 0.2 秒），快进时跟着变快。以前多数是直接出现。
  要配 `com.ale.animsimulatorsystem` 2.18.0 或更新的版本，配更早的照常工作，仍是直接出现。
  不想要进场淡入的，勾上动画播放器的「Is Display On Init」：只管默认模型，退场照常淡出，初始化完成前会先露出一帧初始姿势。进场、退场都不要淡的，把时长调成 0。

### 修复

- **同一帧里进场又退场的角色，带粒子系统的会冒出来**，全显着停留到粒子播完；勾了动画播放器「Is Display On Init」的不淡出，到时间突然消失。快进时刚加载好就被下一句换掉会碰到。
  现在带粒子的不出现，粒子播完后照常销毁；勾了的照常淡出。
- **头像预制体用 Unity 动画、自己没有 `CanvasGroup` 时，头像淡入淡出会带着整个对话界面一起变暗**，有的界面在头像退场后就一直看不见：现在自动给头像补一个，只有头像自己淡。
  已经自己挂了 `CanvasGroup` 的不受影响。
- **头像所在的字幕面板一直没显示过、头像又换掉时，之后每次变速控制台都可能报错**：现在不再报。

## [1.12.0] - 2026-12-27

### 新增

- **玩法字段可以每句都回调**：`RegisterGameplaySystem(字段, 回调, true)`，没写该字段传 `null`，写了空值传空字符串，能做出“写空值就停、没写就收起”的玩法。原来的用法不变。
- **`UnregisterVariableGetter`**：注销已登记的变量取值器。
- **会话进出事件与结束原因**：`ConversationEntered`、`ConversationCompleted`、`StoryEnded` 与 `LastEndReason`。顺着跨会话链接流过去的也能知道到了哪段、哪段读完了；播完回调里能分清是播完、撞上围栏、被停掉还是被作废。
- **用函数设会话围栏**：`SetConversationFenceRule`，能写“遇到这几段就停”这类边界。
- **跳过整段剧情**：`VnPlaybackController.SkipStory()` / `IsSkippingStory`。不停在没读过的台词，连播时跨段继续，直到弹出选项或整场结束；脚本、变量、已读与会话事件照常。
  `EVnPlaybackButtonKind` 新增 `SkipStory`（加在末尾，已有预制体不受影响）。另外公开了 `IsResponseMenuOpen`。
- **剧情变量随剧情存档**：在 `VnStoryManager` 的「存档」里填变量名或以 `*` 结尾的前缀，框架负责收集、写回与新游戏还原，宿主不用再自己采集。默认留空，行为不变。
- **播放设置可以不跟着剧情存档走**：关掉「Save Playback Settings」后，读档与开新游戏不再改掉玩家的自动播放与倍速。默认开着，行为不变。
- **剧情回放**：`VnStoryManager.ReplayVnStory()` / `IsReplaying`，用于剧情回顾。结束后已读、变量与对话历史都还原，途中存档也不会带上回放的内容。
- **键盘与手柄操作**：播放按钮能用方向键选中、按“确认”生效；隐藏界面后按“确认”或“取消”恢复，以前只用手柄的玩家隐藏后回不来；对话历史面板可以逐句移动、重听与关闭。
  新增组件 `VnPlaybackSelectable`，样例已配好。自己的界面按 README「键盘与手柄」加两处配置即可，不加也照常工作。
- **剧本检查窗口**：菜单 `Tools > Ale Toolkit > VN Framework > Check Story`，不用播放就能查出写错的字段名、找不到的资源、认不出的参数、不存在的动画状态与音频 Key、断开的链接与没声明的变量，点一条跳到对应节点。
  检查方法 `VnStoryChecker.Check` 公开，可以接进自己的自检或出包流程。

### 变更

- 读档与开新游戏时总会收回快进与跳过。以前存档里没有播放设置时不会。
- 撞上会话围栏时，围栏外那一句的文字不再在淡出的半秒里露出来，画面停在上一句。

### 修复

- **音频库条目配的音调在剧情里不生效**（内置的 Fs 后端）：剧本没写音调时，以前会被强制成原速，现在沿用条目自己的；剧本写了的照旧以剧本为准。
- **只写 `DialogueHeadAnim` 不会换表情**：以前必须连 `DialogueHeadPrefab` 一起重写。现在单独写也会切换场上那个头像的动画。
- **隐藏界面期间注销画布，画布一直关着**：`VnUiHider.UnregisterCanvas` 现在会当场把它还原。
- **角色退场时按下快进，没淡完就消失**。
- **节点上写 `BackgroundFadeDuration` 没有作用**：说明里一直写着这个字段，实际从来没有读取过。现在从写了的那一句起生效，与同名的 Lua 函数一致。
- **开新游戏后字速与按钮显示不一致**：默认倍速档位不是 1x 时，字速会掉回 1 倍。
- **在选项上按取消键结束剧情，被当成了播完**：现在 `LastEndReason` 为 `Stopped`，也不报读完。

## [1.11.0] - 2026-12-26

**快进时角色动画一起加速**，剧情放背景音乐时场景音乐改为淡出，样例在 Unity 2022.3 上也能正常播放，安装下载量再降三分之一。
需要同时更新动画模拟器，见下面的「破坏性变更」。最低 `com.ale.toolkit` 版本不变（2.9.0）。

### 破坏性变更

- ⚠️ **最低 `com.ale.animsimulatorsystem` 版本升至 2.12.0**（用到新增的 `AnimatorBase.PlaybackRate`），更早的版本编译不过。先更新它，再更新本包。

### 变更

- **剧情放背景音乐时，场景音乐改为淡出后再停**，收场后淡入（默认各 1 秒），不再当场断掉。淡变做在 `com.fs.gameframework` 里，要用 0.15.8 之后的版本；配更早的版本照常工作，仍是当场停住。本包接口与最低 Fs 版本不变。
- **快进与跳过时，角色动画一起加速**：Spine、Live2D 与 Unity 三个动画后端都跟随，之前只有直接挂 `Animator` 的预制体会加速。
  与动画自己配的速度相乘，角色的淡入淡出与单条动画的完成回调也按倍率走，松开后回到原速。Live2D 的物理、呼吸与眨眼保持原速。
- **用 git 安装时的下载量从 50 MB 降到 32 MB**：移出了仓库里没有用到的多语言字体与资产表。包内容不受影响。
- **使用手册新增「播放控制」一章**：图文说明右下角七个按钮、对话历史面板与可以调整的设置。

### 修复

- **简体 / 繁体中文系统上弹消息提示报错**：Dialogue System 勾了“跟随系统语言”时认不出中文系统，把语言设成空值，没装 Unity Localization 的工程第一次弹消息提示就抛 `ArgumentNullException`。
  现在取不到语言时按默认语言处理。样例正是这样配的，中文系统上照说明装好就会碰到。
- **样例在 Unity 2022.3 上只播第一句就停，长台词不换行**：样例是用 Unity 6 存的，TextMesh Pro 的几个字段在 2022.3 里是另一个名字，读不到。现在新旧名字都写，2022.3 与 6000.3 都能从头播到尾。
- **样例缺图**：示例场景的两个圆点用的是 `com.unity.2d.sprite` 里的图片，没装这个包就丢失，改用样例自带的。
- **安装说明补全**：前置清单写明 Dialogue System 自带演示要 Input System 才编译得过，以及只启用新输入系统时要开 `USE_NEW_INPUT`。

## [1.10.0] - 2026-12-26

新增**对话历史**与**跳到下一个选项**，环境音可以跨句持续播放，剧本参数中间可以留空，安装下载量减半。
环境音的行为与接口都有变化，升级前先看下面的「破坏性变更」。最低 `com.ale.toolkit` 版本不变（2.9.0）。

### 破坏性变更

- ⚠️ **环境音跨句保持播放**。只有写了 `AudioAmbient1` ~ `3` 的句子才切换：写新的就换，写空值就停，没写的一直放着，重复写同一条也不会从头放。
  以前每换一句就停，循环的环境音要逐句重复写。依赖“换句自动停”的剧本，要在该停的那句把字段写成空值。
- ⚠️ **环境音改走通道接口**：自己实现 `IVnAudioBackend` 的，环境音现在从 `PlayWithChannel` / `StopWithChannel` 进来（类别为 `Ambient`，通道名为字段标题），
  不再走 `Play` / `Stop`。只有一条音乐声道的后端要按类别或通道名分开，否则环境音会把背景音乐顶掉。内置的 Fs 后端不用改。

### 新增

- **对话历史**：`VnStoryManager.Backlog` 逐句记下玩家看过的台词，含说话人、富文本台词、是否为玩家所选与本行语音。
  条数上限在 Inspector 配（默认 200）。连播与前后几段剧情之间保留，读档、开新游戏与 `AbortVnStory` 时清空，不写进存档。
- **对话历史面板** `VnBacklogPanel` / `VnBacklogItem`：滚动回看、重听语音，打开期间剧情整体暂停，关闭后从原处接着播。
  `EVnPlaybackButtonKind` 新增 `Backlog`（加在末尾，已有预制体不受影响）。样例的对话界面加了面板、按钮与图标。
- **跳到下一个选项**：`VnPlaybackController.SkipToNextChoice()` / `CancelSkip()` / `IsSkipping`。点一下，每帧推进一句，直到弹出选项、本段对话结束，
  或（「新对话停止」开着时）遇到没读过的台词。脚本、变量与玩法回调照常执行，舞台、背景音乐与环境音逐句更新，途中不放音效与语音。
  `EVnPlaybackButtonKind` 新增 `SkipToChoice`（加在末尾），样例的按钮条加了按钮与图标。
- **剧情放背景音乐时自动暂停场景音乐**，收场停妥后从原处接着放，免得两首叠在一起。经可选音频能力 `IVnAudioHostMusic`
  （`VnStoryAudio.PauseHostMusic` / `ResumeHostMusic` / `SupportsHostMusic`）实现，内置的 Fs 后端已支持；自己写的后端不实现就和以前一样。
  剧情没有配背景音乐时不动场景音乐，连播的段与段之间不恢复。

### 变更

- **剧本参数中间可以留空**：`音频Key||1.2` 现在是“音量默认、音调 1.2”，位置 `1||2` 只改 X 与 Z。以前空段会被丢掉、后面的参数前移一位，
  错了也不报。只填前几项的写法结果不变；依赖旧的错位写法的剧本要改。音频参数缺少 Key（如 `|0.5`）时告警并跳过，不再把 `0.5` 当成 Key。
- **条件函数生成器补齐英文与日文**：菜单 `Generate Condition Lua Functions` 的对话框、报告与跳过原因跟随编辑器语言设置。
  函数在条件向导里的菜单路径（`Ale 条件/…`）不翻译——它写在登记资产里，翻了会让资产随每个人的编辑器语言变化。
- **安装包瘦身**：手册截图转为 WebP，示例视频降到 720p 重新编码，去掉一张没被引用的截图。手册素材从 55 MB 降到 17 MB；仓库同时移除了没用到的 Live2D 目录。用 git 安装时的下载量从约 105 MB 降到约 50 MB。

### 修复

- **剧情没停就切场景，声音会留下**：`VnStoryManager` 被销毁时，排着的延迟语音与音效照样会响，背景音乐也一直放着没人停。现在销毁时一并停掉。
- **别的播放器播不起来，会连累正在播的剧情**：甲带边界在播时乙请求播放（Dialogue System 默认不打断，乙必定失败），甲的会话围栏会被撤掉或换成乙的，
  于是甲越过边界流进下一段，或提前停下；乙是多段连播时，甲的画面还会被整个淡出。现在乙失败后甲不受任何影响。
- **自己实现 `IDialogueUI` 的宿主，自动播放与快进不会推进**：以前只认 Dialogue System 的 `AbstractDialogueUI`。现在别的对话 UI 直接通知 Dialogue System 继续。
- **按着快进时收场，会多推进好几句**：`StopVnStory` 只是开始淡出，快进没有收回，淡出的半秒里还在一句句往下推；走收场转场时更久。
  现在一开始收场就收回快进与跳过。

## [1.9.0] - 2026-12-26

修掉一批会让剧情卡死、丢已读、漏资源的问题，已读记录换了存档格式。升级前先看下面的「破坏性变更」。

**剧情演出可以全局暂停。** 原先只能靠 `Time.timeScale = 0` 停住随时间缩放的补间：Dialogue System 按真实时间走，
打字机与字幕计时照跑；黑幕转场不随时间缩放，暂停中照样走完、转场回调照样触发；语音照放。

⚠️ **最低 `com.ale.toolkit` 版本提至 2.9.0**（用到 `ToolkitTweenHandle.Pause()` / `Resume()` / `SetSpeed()`），旧版编译不过。

### 破坏性变更

- ⚠️ **已读记录的存档格式升到 v2，旧存档里的已读读不出来**，按「什么都没读过」处理并告警一次；播放设置与分支选择不受影响。
  移除 `VnStorySaveData.readHistoryStamp` 与 `VnReadHistory.BuildStamp()`：剧本指纹改为逐会话存进已读记录本身。
  宿主引用了这两个的，直接删掉即可。

### 新增

- `VnStoryManager.Pause()` / `Resume()` / `IsPaused`：重复调用无副作用，与 `Time.timeScale` 无关。停住 Dialogue System
  （`DialogueManager.Pause`，它早已被别处暂停的话不碰）、自动播放与快进（先收回快进）、`VnTween` 的全部演出补间与背景交叉淡
  （暂停中新起的也先停着）、黑幕转场（等资源的超时不计暂停时长）、本行语音，以及对话画布的点击（关掉射线投射器）。
  暂停中照样可以 `StopVnStory()`；管理器在暂停中被销毁时自动放开。
- `VnPlaybackController.SetStoryPaused(bool)`：暂停中不自动推进，自动、倍速、新对话停止、快进的按钮操作不响应（`ApplySettings` 等不受影响）。
- 可选音频能力 `IVnAudioPauseControl`（按 Key 暂停 / 继续）与 `VnStoryAudio.Pause` / `Resume` / `SupportsPauseControl`。
  后端不实现时语音照放并告警一次。内置的 `FsVnAudioBackend` 经 `AudioManager.Pause(key)` / `UnPause(key)` 实现。
- `VnStoryManager.AbortVnStory()`：立即终止，给宿主回标题、读档这类整局作废的时刻用。作废 `StartVnStory` 登记的播完回调（不触发）、
  停黑幕转场并揭掉黑幕、停 Dialogue System 的对话、撤会话围栏、对话框立刻透明且不挡点击、清舞台、隐藏 UI 的恢复。
  原先只有 `StopVnStory(false)`（淡出、保留对话）与 `StopVnStory()`（淡出完再停、触发播完回调）：前者之后对话一直留在
  Dialogue System 里，后者因已不在演出中直接返回——自动播放开着时那段对话在后台自己往下走，Dialogue System 默认不打断
  进行中的对话，下一段剧情被拒播。

### 变更

- `VnTween` 的在途作业改用句柄暂停（`ToolkitTweenHandle.Pause`）实现全局暂停，句柄不变，调用方存着的句柄暂停中、继续后照样能 Kill。
- 隐藏 UI 的点击捕获器：对话画布被宿主挂进别的画布（如 UI 管理器的某一层）时，建在它旁边（同一父节点、紧跟其后），
  排序随那一层，不再是独立的覆盖画布——原先它会盖在宿主更上层的界面（如暂停菜单）上，隐藏 UI 时第一下点击被它吃掉。
  对话画布是独立根画布时照旧。`VnUiHider` 销毁时一并销毁建在别处的捕获器。剧情演出暂停中不响应隐藏。
  判断「挂没挂进别的画布」看上面有没有画布，不用 `isRootCanvas`（画布组件被关掉时它恒为 true），且捕获器在关画布之前建。
- `VnStoryManager.StartVnStory` 返回 `bool`：指定的对话是否真的开始了。原先是 `void`，调用处不必改；
  把它当方法组赋给 `Action` 的要改成 lambda。
- `VnTween` 变速改为调整在途作业的速度（`ToolkitTweenHandle.SetSpeed`），不再杀掉重起；代码少了一半多。
- `VnStoryPlayer` 已在播放时再次 `Play` / `PlaySequence` 会告警并忽略，不再动正在排的队列与会话围栏。原先请求同样不会播，
  却悄悄清掉了队列。要换播先调 `Stop()`。
- 快进倍率的存档默认值（`VnPlaybackSettingsData.fastForwardRate`）由 5 改为 10，与组件、样例一致；文档同步。
- **演示样例不再依赖宿主工程的资源**：对话框换用随包的 `NotoSansSC-Demo SDF`（只含演示用字，OFL 授权），
  去掉指向宿主本地化表的字体切换。README 补上导入前要备齐的东西。
- 样例的两个特效改为自制粒子，**移除 Cartoon FX Remaster 的全部文件**：Asset Store 的素材不能在公开仓库里再分发。
  预制体的路径与 GUID 不变。
- 写明的 `com.ale.toolkit` 最低版本由 1.7.10 更正为 **2.9.0**：1.7.10 早就编译不过了
  （`ISaveableRuntime` 从 2.0.0 才有，本版又用到 `ToolkitTweenHandle.Pause` / `SetSpeed`）。
- 使用手册：更正失效的场景路径、字段名与测试入口，补上「富文本图标的导入」与「头像预制体」，写明角色 / 特效字段的延迟。
- `VnStoryPlayer.OnPlayEnded` 推迟到结束后的下一帧触发，可以在里面直接播下一段。
- `VnReadHistory.IsUnread` 只认「显示过」：只在选项里列出过、没被选中的玩家台词现在算未读。

### 修复

- `VnReadHistoryCodec.TryDecode` 失败时不再带回已解析的前几段：存档串在某段位图中间被截断、或某段容量非法时，
  原先返回 `false` 的同时 `records` 里还留着之前的段，与注释承诺的「失败时为空列表」不符。
  包内的 `VnReadHistory.Load` 失败时不读它，玩家不受影响；直接调用编解码器的宿主以前可能拿到半份记录。
- **会话播不起来时空对话框卡在屏幕上。** 会话名写错、或首句条件不成立时，Dialogue System 直接返回、不发任何消息：
  对话框照样淡入并挡住点击，`VnStoryPlayer.IsPlaying` 一直为真，`Stop()` 无效，之后的播放请求全被忽略。
  现在告警写明原因、收回对话框、返回 `false`，之后可以正常再播；开场黑幕也不再等满超时；连播时整队中止并收场。
- **收场淡出的半秒内开新剧情，新剧情被拒播并留下空对话框。** 现在先当场收完上一次再开。
- 淡出途中再次 `StopVnStory(onComplete)` 时回调立刻触发，当时对话还没停。现在并进正在进行的那次收场。
- 淡入途中就收场时，淡入补间走完会把对话框改回可点击，留下一张看不见却拦着点击的对话框。
- 由 `StopVnStory` 触发的 `onFinished` 里直接开下一段，那一段会当场丢失。现在等对话停妥之后才触发回调。
- 连播收场时背景要等对话框淡完才开始退场。现在一起淡出。
- 收场淡出途中架的会话围栏会被那次收场的收尾撤掉。
- **跨会话链接进入的对话，已读不进存档。** 主线靠链接从序章串到第一章时，读档后第一章全部变回未读，快进一按就停。
  只有 `OnConversationStart` 会恢复与登记已读，而链接进入时不发这条消息。改在新增的 `OnPrepareConversationLine` 里做
  （每行都有、早于打标）。`skipStartEntryConditions` 开播时首句不进已读，是同一个原因。
- **追加一个节点，老存档的已读就全部清空。** 剧本指纹把节点数也算了进去，与注释和文档写的「追加剧情不受影响」相反。
  现在逐会话校验标题，对不上只丢那一段。
- 按章节动态加载剧情库时，没加载的章节的已读会在下一次存档时丢失。现在原样写回。
- 整段读完的会话现在真的会塌缩成 13 字节；原先因为 START 节点恒为未读，这条分支从没生效过。
- **快进按下或松开之后，延时中的语音、BGM、角色出场就打不断了**：变速会杀掉在途补间再重起，管理器手里的句柄随之失效。
  表现为上一行的延时语音在下一行响起、旧 BGM 盖掉新 BGM。现在句柄一直有效。
- **延时出场的角色，玩家提前翻页就再也不出现。** 换行时会取消所有延时出场，而下一行没写角色字段是最常见的写法。
  现在本行还留着这个角色就立刻出场，要卸载或换掉它才取消。特效同理。
- 头像预制体延迟显示期间翻页切了表情，到点后又被改回上一行的表情。
- 快进途中加载出来的角色与特效按常速播放，头像预制体从不跟随倍率。
- 剧本给语音配的音调，快进一次之后就丢了，变回 1。`IVnAudioPlaybackInfo.SetPlaybackRate` 传入的值现在已乘上这个音调。
- 卸载慢速粒子（`simulationSpeed` 小于 1）时等待时间没算上它的速度，在途粒子被提前截断。
- **每清空一次头像就漏一份引用**，那张图到退出都不会释放；用预制体头像接管图片头像时也会。
- 加载途中清空或更换头像，旧图加载完仍会显示出来，并漏一份引用。
- 一个角色换头像会释放另一个角色正绑着的头像：打包后那个角色再开口、而那一行没写 `DialogueHead` 时，头像是空的。
  现在各角色的头像各自持有引用，收场时一起放掉。两个角色用同一张图时也不再互相影响。
- 加载途中背景按 A → B → A 切换会漏一份 A 的引用；收场后才加载完的背景不再显示出来。
- 头像、背景加载失败后，下一次配同一张会重试；此前会被当成「已经是这张」而跳过。失败时继续显示原来那张。
- 播放途中登记连播：单段播放中登记的整队不会播，`IsPlayingSequence` 一直为真；连播中换队会跳过新队的第一段。
- 连播正夹在两段之间时停止或停用播放器（在 `OnPlayEnded` 里关界面就会碰上），对话框留在屏幕上、整队回调不触发。
- **同一首 BGM 写在连续多行上，每行都从头重播。** 文档与 `IVnAudioBackend` 都写着跨行去重由 `VnStoryManager` 负责，
  实际没有这段。现在同一通道的 Key、音量、音调都没变就跳过；停过之后再配同一首会重新放。
- **条件的数值或布尔参数取不到值时被当成 0 / false**，变量名写错时「好感度 大于等于 空值」会静默通过。
  现在与整数参数一样告警一次并判不成立。⚠️ 以前靠误判通过的条件会变成不成立。
- 停留时长为 0 时，自动播放碰上资源还在加载就停在那一行，之后不再推进。
- 读档后开新游戏，停留时长与两个快进倍率仍是上个存档的。`ResetToDefaults` 现在恢复 Inspector 上的值。
- 同一画布登记了两次（既是对话画布又在附加列表里）时，隐藏 UI 之后再也恢复不了。
- 隐藏 UI 期间收场，宿主画布仍不可见，下一次点击被全屏捕获器吃掉。现在收场时恢复显示。
- `VnPlaybackController` 禁用再启用后，当前这一行的自动播放不恢复。
- 样例台词里的表情图标显示成 `<sprite=22>` 这样的文字：对话框没有指定图集。现在指定了随包的 `EmojiDefault`。
- 条件登记资产自动同步时只保存它自己。原先用 `AssetDatabase.SaveAssets()`，每次重编译都可能把工程里没保存的资产一起写盘。
- **「新对话停止」拦不住没读过的玩家台词**：Dialogue System 播到上一行时就会给它打上「列出过」的标记，此前被当成已读。
- 在 `OnPlayEnded` 里接着播下一段，新对话会当场丢失，或沾上上一段的角色、头像不显示。
- 收场淡出途中换一队连播，旧队的回调会算到新队头上，新队跳过一段、播放器卡在「正在播放」。
- `Stop()` 之后紧接着 `Play()` 会被当成「正在播放」而忽略。现在可以紧接着播。
- 连播中 `AbortVnStory()` 后 `IsPlayingSequence` 一直为真；正夹在两段之间时下一段还会开播。
- `StopVnStory(false)` 暂时离开后回来续播，会话围栏已经没了，剧情会流出边界。
- 短时间内清场两次，之后新剧情的背景会被前一次的延时清掉。

### 工程

- 新增测试程序集 `Ale.VnFramework.Tests`（EditMode：已读记录编解码与剧本参数解析）与
  `Ale.VnFramework.PlayModeTests`（PlayMode：演出流程）。经 git URL 安装的工程默认不编译它们，
  要跑的话把本包加进 manifest 的 `testables`。

## [1.8.2] - 2026-11-26

### 修复

- **最后一句在收场淡出之前就变了样。** 对话一结束，`OnConversationEnd` 就当场清掉头像、背景、角色与特效、音频，
  而收场淡出要等到这之后才开始：玩家先看见头像消失、立绘与背景退场、特效撤掉，然后才是对话框淡出。
  现在对话结束时只登记清场，演出资源留在场上，等 `StopVnStory` 的 UI 淡出走完（与 UI 一起淡出），
  或下一段对话开播（`OnConversationStart`，赶在新一段首行之前）时再清。连播时新一段的角色 / 背景不受影响；
  `autoStopOnFinished: false` 播完又不收场、也不接着播的话，最后一句的画面一直留着，直到调用方收场。

## [1.8.1] - 2026-11-22

### 修复

- **槽位在加载途中被卸载，加载回来后仍挂出实例，成了没人回收的孤儿。** 角色槽、特效槽与头像预制体都是异步加载，
  在途期间槽位的映射表里还没有条目：此时发出的卸载（字段写空）、换成别的预制体或对话结束都扫不到它，
  加载回来照样实例化——画面上留着不该在的角色或特效，直到场景卸载都不会消失。同一帧里连推多句时必现。
  现在每个槽位（含头像）的加载与卸载请求都带递增序号，加载回来时序号已变就丢弃结果、放掉这次加的引用计数。
  背景早有同类的过期判定，不受影响。

## [1.8.0] - 2026-11-21

**条件桥可以按键名前缀排除判定器。** 不配置就完全不生效，既有工程升级后表现不变。

### 新增

- **`VnConditionBridgeSettings`**（`Create ▸ Ale Toolkit ▸ VN Framework ▸ Condition Bridge Settings`）：放在任一 `Resources/` 下、资产名 `VnConditionBridgeSettings`，`excludedKeyPrefixes` 里列出的键前缀（区分大小写）对应的判定器**既不注册成 Lua 函数，也不进条件向导的登记资产**。用于只在某个系统内部有意义、对话里恒判不成立的判定器（如求值主体是「正在派遣的任务」的）。
- 运行时桥与登记资产生成器共用同一规则；排除是有意为之，运行时不告警，生成报告里列出被排除的键。
- 设置资产被导入、删除或移走时自动同步一次登记资产（排除名单改了不会触发脚本重编译，不补这一步向导里会留着运行期已不注册的函数）。

## [1.7.0] - 2026-11-18

**跟进 `com.ale.toolkit` 2.0.0 的存档接口改名。** 行为没有变化。

### 破坏性变更

- ⚠️ **最低 `com.ale.toolkit` 版本提至 2.0.0**：`VnStoryManager` 改为实现非泛型的 `ISaveableRuntime`。宿主若按 `ISaveable` 引用它，改用 `ISaveableRuntime`；宿主框架自己的 `ISaveable`（如 Fs 存档系统的）不受影响。

### 变更

- README 的存档契约一节同步改名。

## [1.6.6] - 2026-08-27

一场演出的开场与收场各遮一层黑幕。**不配黑幕就完全不生效**，既有工程升级后表现不变。

### 新增

- **`VnStoryManager` 新增「演出黑幕」**：三个 Inspector 设置项（`screenMaskCanvasGroup` /
  `screenMaskFadeDuration` / `screenMaskTimeout`）与两个转场方法。

  ```csharp
  // 开场：黑幕淡入 → 全黑后才开播 → 演出铺好了才揭幕
  VnStoryManager.Instance.PlayStoryIntroTransition(() => player.Play("Chapter01/Prologue"));

  // 收场：黑幕淡入 → 全黑后停演出、等它真正停妥 → 关界面 → 揭幕
  VnStoryManager.Instance.PlayStoryOutroTransition(() => storyView.Close());
  ```

  遮的是这两段本来就不该被看见的过程：**开场**时 Dialogue System 的对话框会先于背景与角色亮相，
  还要等演出资源陆续加载回来才铺齐；**收场**时对话框又会比宿主界面晚一步淡完，
  于是半透明的对话框会浮在下一层界面上。

  ⚠️ **黑幕必须挂在一张 `ScreenSpaceOverlay`、且 `sortingOrder` 高于对话画布的画布上。**
  Dialogue System 的对话画布正是 Overlay，它永远盖在所有相机输出之上——宿主工程的 UI 分层
  若是 `ScreenSpaceCamera` / `WorldSpace`，无论排多前都盖不住对话框。

  ⚠️ **黑幕要挂在本管理器（常驻）身上，不能挂在宿主界面上。** 收场时界面会先关掉，
  幕布跟着一起消失的话，遮了等于没遮。

- **`VnStoryManager.IsStoryPresentationReady`** —— 演出是否已经「铺好」：UI 淡入已**走完**
  （对话框真的显示出来了，而不是还停在 alpha 0.2 上）且没有演出资源在加载中。
  开场转场等的就是它。

  刻意**不**要求「对话处于激活状态」：会话被入口条件拦下时它永远为 false，
  那样只会让玩家干瞪着黑幕直到超时。

- **`FadeInScreenMask` / `FadeOutScreenMask` / `HasScreenMask` / `IsScreenMaskOpaque` /
  `IsPlayingScreenMaskTransition`** —— 低层原语与状态查询，正常的开场 / 收场直接用上面两个转场即可。

### 变更

- **`StopVnStory` 新增可选参数 `onComplete`**：收场**真正完成**（对话已停、UI 已淡到全透明）后触发。
  本方法一直都只是**开始**收场，需要「等它彻底停妥」的调用方从此不必自己数帧。
  本来就没在演出时立刻兑现——「已经是收场状态」也是一种完成。

### 说明

- **连播不会插进黑幕**：两个转场由**宿主界面的开与关**驱动，而连播全程界面既不开也不关。
- 黑幕的补间直接走 `ToolkitTween` 而非 `VnTween`：它是转场 chrome，不跟演出倍速走
  （快进时把转场也压成 1/5 秒，画面只会在两次闪烁之间来回跳）；且用 unscaled 时间，
  暂停菜单把 `timeScale` 压到 0 时转场仍然走得完。
- 两处等待都有超时（`screenMaskTimeout`，默认 8 秒）：超时只告警不抛错。
  转场的任何一环出问题，代价都不该是把玩家永久留在全黑里。

## [1.6.5] - 2026-08-27

连播多了一个「只播点名的这几段」的开关。纯新增，默认行为不变。

### 新增

- **`VnStoryPlayer.PlaySequence` 新增第五个可选参数 `stopAtConversationBoundary`**（默认 `false`）：

  ```csharp
  player.PlaySequence(new[] { "序章：入职-1" }, stopAtConversationBoundary: true);
  ```

  Dialogue System 的跨会话链接是**无缝穿行**的：一段播完会直接流进下一段，不发
  `OnConversationEnd`。剧本里的主线正是靠它一路串到底的，这对「从头播到尾」很合适，
  但当调用方只想播指定的那几段时（新游戏的开场剧情、某个玩法节点触发的一小段），
  不拦住就会一口气把后面的剧情全播了。

  传 `true` 后，每一段开播前会给管理器架一道**会话围栏**，流出这一段的那一行被拦停。
  围栏一次只圈当前这一段——把整个列表都圈进去反而会让段间的跨会话链接无缝流过去、
  再被队列重播一次。

- **`VnStoryManager` 新增会话围栏 API**：`SetConversationFence` / `ClearConversationFence` /
  `HasConversationFence` / `IsOutsideConversationFence`。`PlaySequence` 用的就是它，
  也可以直接调用来圈定任意一组会话。

  ⚠️ **围栏外的那一行已经被 DS 走到并标记了已读状态**，只是不会被播出来（`OnConversationLine`
  在最前面就拦掉了）。宿主若在覆写 `OnConversationLine` 时还有自己的记账逻辑（已读、解锁之类），
  应当先查 `IsOutsideConversationFence` 再记——不然会凭空记下一段玩家根本没看到的剧情。
  需要「零副作用」的场景（剧情回顾）仍应自行做状态快照。

### 变更

- **`Play` 会撤掉可能留下的会话围栏**：它的语义就是「跟着链接一路播下去」。
- **围栏在 `StopVnStory` 的淡出结束后才撤，而不是方法一进门就撤。** `StopVnStory` 只是
  **开始**收场，对话要等淡出完成才真正停；在开头就撤的话，这半秒里玩家再点几下，
  后续那些行就成了「没围栏」的普通行——会被播出来、也会被宿主记进已读与解锁。

## [1.6.4] - 2026-08-27

`VnStoryPlayer` 能一段接一段地连播了。纯新增，既有调用点零改动。

### 新增

- **`VnStoryPlayer.PlaySequence(IList<string>, Action, bool, bool)`** —— 按顺序连播多段剧情：

  ```csharp
  player.PlaySequence(new[] { "序章：入职", "第一章：紧急事件-1" },
      onFinished: () => Debug.Log("开场剧情播完"));
  ```

  段与段之间的时序细节全部在组件内部消化，调用方只管给一个名称列表：

  - **前 N-1 段不收场**（`autoStopOnFinished: false` 交给 `StartVnStory`），UI 与背景留在场上等下一段接手；
    **最后一段透传调用方传入的收场方式** —— 于是「连播一队」与「播一段」的收尾表现完全一致。
  - **段间跨一帧再播下一段。** 完成回调跑在 Dialogue System 的 `ConversationController.Close()` 广播里，
    此刻 `IsPlaying` 还没被 `conversationEnded` 事件复位，直接接着播会被 `Play` 开头那句
    「已在播放中则不重复播放」**静默吞掉**；在 DS 的收尾调用栈里重入开新对话本身也不稳。等一帧两件事一起解决。
  - **`Stop()` / `OnDisable()` 中止整队。** 完成回调「自然播完」与「中途被停止」都会触发、框架无从区分，
    所以中止只能由这两处主动清队列来表达。不然玩家一返回，排在后面的那一段照样会在一帧后凭空开播。
  - 空项会被跳过；只有一段时等价于 `Play`，不留下任何队列状态。
  - 整队的 `onFinished` **只兑现一次**（不是每段一次）。与单段一致：自然播完与中途停止**都会**触发。

- **`VnStoryPlayer.IsPlayingSequence`** —— 是否正在连播。

### 变更

- **`Play(string, Action, bool, bool)` 会先中止在排的连播队列。** 单段播放是一次全新的播放请求，
  不清队列的话，排在后面的那一段会在一帧后把这次请求顶掉。连播的各段走内部的 `PlayInternal`，不受影响。
- **连播队列不跨组件启停**：`OnDisable` 时协程会被 Unity 一并停掉，队列留着也再无人推进，故一并清空。
  需要续播由调用方重新登记。

## [1.6.3] - 2026-08-25

把快进的**打字机倍率**从演出倍率里拆出来单独配置。

### 新增

- **`FastForwardTypewriterRate`**（组件上是 `fastForwardTypewriterRate`），**默认 30 倍**：
  快进时台词打字机专用的倍率（字速与标点停顿）。原本的 `FastForwardRate`（默认 5 倍）
  从此只管补间、延时、角色 Animator、粒子与语音，**不再管打字机**。
  分开是因为快进时台词是唯一需要「一眼扫过」的东西，而演出跟着 30 倍走只会糊成一片。

### 变更

- **快进时的观感会变**：此前打字机与演出同为 5 倍，现在文字快得多。
  想要旧表现，把 `fastForwardTypewriterRate` 也调成 5 即可。
- 「快进与速度档取 `Max`」的取舍不变，只是基准换成了新的那条倍率：
  默认值下 `Max(3, 30)` 仍等价于覆盖，3 档速按下快进不会拿到 90 倍。

### 存档兼容

- `VnPlaybackSettingsData` 随之多一个字段，**1.6.2 及更早的存档可以直接读**。
  载入方把**非正数当作「字段缺失」**，保留组件上配好的默认值——而不是照搬兄弟字段的
  `Mathf.Max(1f, ...)` 夹成 1。夹成 1 会让快进时打字机完全不提速，
  表现为「按住快进，演出快了、字还是一个个蹦」，是那种不报错、只能靠肉眼发现的降级。
  JsonUtility 反序列化缺字段时保留字段初始值 30，本就无碍；这条防的是零初始化的自定义二进制格式。

## [1.6.2] - 2026-08-24

两件事：能跳过「会话入口条件」开播了；多了一个判断剧情选项的判定器。

### 新增

- **`StartVnStory` 新增第四个可选参数 `skipStartEntryConditions`**（默认 `false`，既有调用点无需改动）：

  ```csharp
  public void StartVnStory(string conversationName = null, Action onFinished = null,
      bool autoStopOnFinished = true, bool skipStartEntryConditions = false)
  ```

  Dialogue System 的条件挂在**节点**上、在**遍历出边时**求值。会话的 START 指向首个真实节点，
  于是那个节点的条件顺带充当了「本会话的准入门」：条件不成立时（`falseConditionAction` 为 Block）
  START 没有任何有效出边，`StartConversation` 原地返回——**一行都不播，也不发 `OnConversationEnd`**，
  调用方只看到「点了没反应」，等待中的完成回调也永远不会兑现。

  传 `true` 改为直接以**首个真实节点**作为入口开播（`initialDialogueEntryID`），那道门便不再被求值。
  用于「剧情回顾」这类**准入已由外部判定**的场景——能不能看由存档说了算，不该再受当前存档槽的选择变量影响。
  **只影响入口这一步**：开播之后各节点出边上的条件（含跨会话链接的分支选择）照常求值。

  配套：`VnStoryPlayer.Play(string, Action, bool, bool)` 同步加参数直通；新增
  `VnStoryManager.ResolveFirstEntryId(string)`（静态）解析会话首个真实节点的 id，解析不出返回 `-1`
  并由调用方回落到常规开播 —— 宁可让那道门继续拦着，也不静默播错位置。

- **判定器 `Vn.StoryChoiceIs`**：判断某个分支点当时选了第几项。参数
  `dialogue`（对话编号，String，**不含变量名前缀**）、`op`（比较符下拉，复用 toolkit 的 `ConditionCompare`）、
  `index`（选项序号，Int，**1 起**）。数据来自宿主实现并注册的新接口
  **`IVnStoryChoiceSource { int GetChoice(string dialogueNumber); }`**
  （`VnConditionSources.RegisterService<IVnStoryChoiceSource>(impl)`）。

  取不到数据源时**一律不成立**并去重告警，不会当作「没选过」放行。因数据源约定「没选过 = 0」，
  `等于 0` 天然表达「这个分支点还没做过选择」、`大于等于 1` 表达「做过任何选择」。

  与手写 `Variable["选项_xxx"] == n` 的区别：变量只是运行时的一份工作副本（回放会污染、切场景会重置、
  读档要靠推送才同步），而判定器求值当刻回调宿主，拿到的是存档里的权威值。同一个判定器在对话库
  （经 `AleCond_Vn_StoryChoiceIs` 桥接）与外部系统（如节点树的解锁条件）里通用。

### 注意

- ⚠️ **`Vn.StoryChoiceIs` 的 Key 与参数（id / 顺序 / 个数）自本版起冻结**——它们序列化进了各方已配置的
  条件资产，也决定了 Lua 桥接的实参顺序。需要新语义请另开一个键。
- 本包的判定器都会被 `VnConditionBridge` 自动注册成 Lua 全局函数，因此**所有使用本包的工程**都会多出一个
  `AleCond_Vn_StoryChoiceIs`。工程内的 `CustomLuaFunctionInfo` 登记资产会在脚本重编译时自动补上这一项
  （从未生成过登记资产的工程不受影响）。

### API

- `VnStoryManager` 新增 `public static int ResolveFirstEntryId(string conversationName)`；
  `StartVnStory` 新增可选参数 `bool skipStartEntryConditions = false`。
- `VnStoryPlayer.Play` 新增可选参数 `bool skipStartEntryConditions = false`。
- 新增 `Ale.VnFramework.Conditions.IVnStoryChoiceSource` 与 `VnStoryChoiceIsEvaluator`
  （公开常量 `ParamDialogueNumber` / `ParamIndex`）。

## [1.6.1] - 2026-08-23

给 `StartVnStory` 补上「这段播完之后怎么办」：一个完成回调，和一个是否自动收场的开关。
**含一处行为变更**，见下方「变更」。

### 新增

- **`StartVnStory` 新增两个可选参数**，既有调用点无需改动：

  ```csharp
  public void StartVnStory(string conversationName = null, Action onFinished = null,
      bool autoStopOnFinished = true)
  ```

  - `onFinished`：这段对话**播放完成后**触发。
  - `autoStopOnFinished`：播完后是否自动调用 `StopVnStory()`，默认 `true`。
    传 `false` 用于「一段接一段连播」——UI 与背景留在场上，由调用方自行决定何时收场。
  - 回调里若接着开了下一段对话，自动收场会**自动跳过**，不会把刚起头的新剧情立刻淡出。
  - ⚠️ 回调经 `OnConversationEnd` 派发，**覆写该方法的子类必须调用 base**，否则回调不会触发
    （与该方法既有的「不调 base 会造成句柄泄漏」是同一条约定）。
  - 只在传了对话名时才有意义：`StartVnStory()` 不带对话名却传了 `onFinished` 会告警一次，
    因为此时没有任何「播放完成」可等，回调永远不会兑现。

### 修复

- **读档后播放控制按钮的图标停在旧状态。** `LoadSaveData` / `ResetAll` 按 `ISaveable` 契约
  不触发变更事件，于是设置已经写进控制器、按钮却没人通知——现象是「读了档，自动播放明明是关的，
  按钮还亮着」。这两个方法现在会自动补一次 `Playback.NotifyStateChanged()`。
  契约里「不触发变更事件」针对的是**玩法**事件（避免读档层层级联），而按钮换图是纯视图刷新、
  不会回流进任何玩法逻辑，故作为例外放行。直接调底层的 `Playback.ApplySettings()` /
  `ResetToDefaults()` 仍不发事件，需要自己刷。
- **`VnPlaybackButton` 的订阅不再可能一次建不成就永久失效。** 此前订阅只在 `OnEnable` 建立，
  而按钮条是字幕面板的**兄弟节点**、不随对话开关激活，`OnEnable` 整局只跑一次——
  若那一刻 `VnStoryManager.Instance` 尚未就绪（这套 UI 由 Dialogue System 运行时实例化，
  时机不由本包决定），订阅就建不起来，该按钮此后再也不会刷新，且**不报任何错**。
  现在 `Start`（必定晚于场上所有 `Awake`）会再绑一次，`Refresh()` 每次也都先确认订阅
  仍挂在当前控制器上——后者顺带覆盖「管理器被重建、而这套 UI 活了下来」的情形，
  但那需要一次 `Refresh` 作为触发（例如点一下该按钮），不是无条件自愈。

### 变更

- **剧情自然播完现在会自动收场**——`autoStopOnFinished` 默认 `true` 的直接后果。
  此前自然结束**不经过** `StopVnStory`，`_isVnStoryStarted` 播完一次后就永远留在 `true`，
  之后每一段剧情都不再走淡入；现在播完即淡出 UI 并复位状态，下一段能重新淡入。
  要保持旧表现的调用点，显式传 `autoStopOnFinished: false`。

### 三条必须知道的语义

**① 回调分不清「播完」与「被打断」。** 自然播完与中途 `StopVnStory` 都经 Dialogue System
同一个 `OnConversationEnd` 收口，框架层面无从区分——两种情况都会触发 `onFinished`。
需要区分就在调用 `StopVnStory` 之前自行置标记。

**② 自动收场时，角色与背景其实已经被硬清除了。** 收尾挂在 `OnConversationEnd` 的**末尾**，
而同方法前半段的 `ClearAllActors()` / `ClearAllBackground()` 已经执行完毕，
所以这次 `StopVnStory` 实际只淡出 UI 并复位状态。挂到前面看似能让角色淡出，
实则紧随其后的那些 Clear 会把正在淡出的对象当场销毁，比现在更糟。

**③ 回调运行在 `ConversationController.Close()` 内部，异常必须就地吞掉。**
收尾是 `Close()` 发出的 `BroadcastMessage` 的一环，宿主回调抛出的异常若穿出去，
会让 `Close()` 的后半段（把本次会话从活动列表移除）不再执行，Dialogue System 就此进入坏状态。
故 `onFinished` 外面包了 try/catch：异常记日志，不阻断收尾。
判断「结束的是不是本次这段」用的是 `DialogueManager.lastConversationEnded`——
它由 `Close()` 在广播的**前一行**写入，此刻取到的必然是刚结束的那段；
`OnConversationEnd` 对任何对话都会触发，包括剧本链去的其它对话与别处启动的联动对话。

### 文档

- 根 README 的安装章节补上两个前置依赖的 git URL（`com.ale.toolkit` 与
  `com.ale.animsimulatorsystem`），省得使用者自己翻仓库地址。

## [1.6.0] - 2026-08-21

### 新增

- **预制体动画头像**：节点字段 `DialogueHeadPrefab`（`预制体名称|延迟显示`）与
  `DialogueHeadAnim`（`动画Key1|动画Key2|…`）。与 `DialogueHead`（图片头像）**两套并存**，
  按节点上配了哪个字段选用，同一个剧情库里可逐节点混用。把在 Canvas 下做好的 UI 预制体
  实例化到当前字幕面板 `portraitImage` 的**父节点**下；预制体上挂 `VnActorAnimator` 即可用
  `DialogueHeadAnim` 切换动画状态（会动的表情头像），不挂则按静态头像降级（无淡入淡出与状态切换）。
  - 同一预制体连续行**不重新实例化**，只更新锚点与动画状态——连续几行同一个人说话是最常见的写法，
    每行重实例化会让头像逐行闪一下，也会让 Spine / Live2D 的循环动画不断从头拉起。
    字幕在 NPC / PC 两块面板间切换时，把实例移到新面板的锚点下（保留局部变换）。
  - 值为空＝卸载当前头像；字段缺失＝本行不由预制体头像接管，交给 `DialogueHead` 那一路。
  - 配了预制体头像而没配图片头像的行，会把 actor 上绑着的 portrait **绑定**清掉——
    而不是直接关 Image：面板按 `sprite != null` 自管 Image 显隐，直接改激活状态会被下一次
    `SetContent` 覆盖回来。这是为了防止上一行的图片头像与预制体头像同框。
  - `ATK_ADDRESSABLE` 下新增两个设置项：`DialogueHeadPrefabAddressableFolder`（默认
    `VNFrameworkDemo/Assets/ActorsHead/`）与 `DialogueHeadPrefabExtension`（默认 `.prefab`）。
  - 卸载经 `VnActorAnimator.ExecuteDestroy` 淡出收尾，静态头像直接销毁；两条路都执行 `UnloadAsset`，
    Addressable 句柄不泄漏。对话结束时随其它演出对象一并清除，延迟显示的在途补间也会被掐掉。
- **存档：分支选择字段与覆写点**（为宿主子类记录「剧情选择」开的口）：
  - `VnStorySaveData.choices`：`List<VnStoryChoiceData>`（Dialogue System 全局变量名 → 取值）。
    基类的 `GetSaveData` / `LoadSaveData` **不填不读**这块——采集哪些变量算「剧情选择」、何时回填，
    归宿主子类；按名字寻址，**不受**剧本指纹校验约束（指纹不一致丢弃的只是按节点 ID 寻址的已读位图）。
  - `GetSaveData` / `LoadSaveData` / `ResetAll` 改为 `virtual`，`Start` 改为 `protected virtual`。
  - 新钩子 `protected virtual OnConversationChoiceSelected(Subtitle)`：玩家选中一个分支选项、
    该节点的 Script 已执行完毕后触发（判定依据＝节点配了「选项按钮已读变量」字段；
    DS 的 `ConversationModel.GetState` 先 `ExecuteEntry` 后才广播，钩子里读选择变量拿到的必然是新值）。
    基类空实现，覆写无须调 base。

### 变更

- **`VnStoryPlayer.Play` 在播放中一律静默忽略后续调用**：此前只拦「同名对话连点」（带一条告警日志），
  播放中传入**不同**对话名会直接再次启动；现在只要 `IsPlaying` 就忽略，告警也一并移除。
  播放中想切换剧情，先 `Stop()` 再 `Play(...)`。

### 三条反直觉的事实（备查）

**① `DialogueHeadAnim` 字段缺失 ≠ 空值。** 缺失（null）＝沿用当前动画状态、什么都不做；
不能图省事对缺失也传空数组——`SwitchStateArray` 收到空数组会把渲染器的状态使用计数减到 0，
按 `AnimatorBase`「可见性绑在计数上」的既有语义，头像会**淡出消失**。
现象是「本行没写 `DialogueHeadAnim`，头像却凭空不见了」。

**② 头像预制体挂在 `portraitImage` 的父节点下，不是 Image 底下。** 面板在
`SetPortraitImage` 里按 `sprite != null` 反复 SetActive 那个 Image——挂在它下面，
本行一旦没有图片头像，预制体头像会跟着一起被关掉。做兄弟节点则不受影响。

**③ `Start` 必须 `protected virtual`，子类不能各自声明 private 的。** Unity 的魔法方法只认
**最派生**的那份声明：子类若自己写一个 `private Start`，基类的会被**静默跳过**——SimStatus
的开关随之失效，「新对话停止」fail-open 成全量误报。覆写时调用 `base.Start()`，
与 `Awake` / `OnDestroy` 同一约定。

## [1.5.1] - 2026-08-15

只动样例与元数据的收尾发布。**`Runtime/` 下没有任何 `.cs` 改动**——公开 API、序列化字段与
运行时行为与 1.5.0 逐字一致，升级不需要改代码，也不会影响既有场景与存档。

### 修复

- **还原 6 个被误重新生成的 `.meta` GUID**：`README.md`、`Runtime/` 目录，以及
  `VnActorAnimator.cs` / `VnResponseButton.cs` / `VnStoryManager.cs` / `VnStoryPlayer.cs`。
  GUID 是 Unity 认资产的唯一凭据，**换了 GUID 等于换了一个资产**——使用者工程里所有指向这些脚本的
  组件引用都会变成 Missing，且预制体与场景无法自动找回。这批 GUID 已全部回到 1.5.0 时的原值，
  **从 1.5.0 直升 1.5.1 不会经历这个状态**；只有在这两次提交之间拉过 `main` 的人需要重新拉一次。

### 变更

- **样例瘦身**：删掉 Cartoon FX Remaster 中三个**未被任何预制体或脚本引用**的文件——
  `CFXR_EmissionBySurface.cs`、`CFXR_ParticleText.cs`、`CFXR_ParticleTextFontAsset.cs`（合计约 740 行）。
  样例实际在用的 `CFXR_Effect.cs` 与 `CFXR_Effect.CameraShake.cs` 保留，两个特效预制体
  （`EF_Magic_Aura`、`EF_Bouncing_Glows_Bubble`）表现不变。`Third Party Notices.md` 的脚本计数已同步。
- **样例角色预制体重新序列化**：`SP_Actor_Test_1/2.prefab` 上 `VnActorAnimator` 的 9 个字段由
  `m_ActorPosSpeed` 一类的旧名迁移到 `actorPosSpeed`——这是 1.5.0 重命名序列化字段的连带结果，
  在 Unity 打开工程时自动完成。数值与对象引用逐项保留，`actorAnimator` 的指向未丢失。
- 样例场景的 `VnStoryPlayer` 实例记下了一条 `conversationName: Conversation 1` 覆写。
  该值与预制体默认值相同，**无行为变化**。

## [1.5.0] - 2026-08-15

补上文字冒险游戏右下角那排**播放控制**按钮：自动播放、播放速度、快进、新对话停止、隐藏 UI，
以及背后的已读记录与存档接口。**Dialogue System 一行代码都没改**（它是 gitignore 的付费资产），
全部走它自带的公开接缝。

### 新增

- **`VnPlaybackController`**（与 `VnStoryManager` 同物体）——五个功能的状态持有者：
  - **自动播放**（默认关）：一句台词「打字机显示完 **且** 语音播完」，再等停留时长（默认 1 秒）后自动推进。
  - **播放速度** 1x / 2x / 3x（默认 1x，点击循环）：只影响台词打字机。
  - **快进**：长按生效、松开退出，倍率可配（默认 5x），覆盖打字机、补间、延时、角色 Animator、粒子与语音。
  - **新对话停止**（默认开）：快进中遇到从未出现过的对话节点即中止快进。
  - **隐藏 UI**：藏起全部界面，点屏幕任意位置恢复。
- **`VnPlaybackRate` + `VnTween`**：倍率权威与倍率感知的补间层。演出层 25 处 `ToolkitTween` 调用改道，
  背景交叉淡的手写协程、角色 `Animator.speed`、粒子 `simulationSpeed` 一并接入。
- **`VnReadHistory` / `VnReadHistoryCodec`**：已读判定复用 DS 的 `SimStatus`，持久化用自研位图编码。
- **存档 Get / Set**：`VnStoryManager` 实现 `ISaveable`，提供 `GetSaveData` / `LoadSaveData` / `ResetAll`。
  **本包不落盘**，Load / Save 归宿主的存档系统。
- **`IVnAudioPlaybackInfo`**：可选的音频后端能力（查询是否在播 + 设置倍速）。不实现不报错，
  只是自动播放退化为「打字机结束 + 停留时长」、快进时语音不倍速。Fs 后端已实现
  （需要 `com.fs.gameframework` ≥ 0.9.4，本次一并给它加了 `IsPlaying` / `SetPitch`）。
- **`VnPlaybackButton` / `VnUiHider`** 与 14 张白色简约图标（每个功能开 / 关两态，开态带外发光），
  样例的 `DialogueUI_Main` 右下角已接好。图标由 `Tools~/icons/generate_icons.py` 程序化生成、可重跑。
- **`VnActorAnimator` 的 `Reset()` 自动补齐引用**：把组件添加到物体上、或在 Inspector 里点 Reset 时，
  从自身与子物体上自动填好 `actorAnimator` 与 `particleSystemRoot`，省掉手工拖拽。
  只在字段为空时才填（主动重置组件时不覆盖已有配置），查找含未激活子物体。
  整段包在 `UNITY_EDITOR` 内，不进发行版程序集。

### 变更

- **修正一处历史误述**：`package.json` 描述与根 README 特性表此前写着「自动播放与跳过」，
  但代码里唯一的 auto play 是 `VnStoryPlayer.AutoPlayTiming`——它管的是**何时开始一段对话**，
  与本次的逐句自动推进不是一回事。文档已把两者分开叙述，包内 README 的
  `### 播放控制（VnStoryPlayer）` 也改名为 `### 剧情启停（VnStoryPlayer）`。
- 样例的 `VnStoryManagerBase` 预制体勾上了 Dialogue Manager 的 **Include SimStatus**（见下）。

### 四条反直觉的事实（备查）

**① 不勾 `Include SimStatus` 会 fail-open 成全量误报，不是「功能不生效」。**
`DialogueLua.GetSimStatus` 在开关关闭时**对任何节点都返回 `Untouched`**，于是每一行都被判成未读，
「新对话停止」会在快进按下的第一行就触发——现象是「快进一按就停」，很容易误判成快进坏了。
代码里有运行时补开 + 告警一次，但那段设置**必须放在 `Start` 而不是 `Awake`**：
`DialogueSystemController` 与本管理器在同一个物体上，两者 `Awake` 先后未定义，
而它的 `Awake` 里会把 `DialogueLua.includeSimStatus` 覆写回 Inspector 的值。

**② 勾上 `Include SimStatus` 的副作用是 DS 存档暴涨，必须同时把 `PersistentDataManager.includeSimStatus` 关掉。**
`DialogueSystemController.Awake` 会做 `PersistentDataManager.includeSimStatus = DialogueLua.includeSimStatus`，
不关的话 DS 会为**每个节点**再往自己的存档串写一份 `Conversation[N].SimX="..."`——
与本包的位图是同一份数据的两次存储，而且是最啰嗦的那种编码。正确答案是「勾上 + 代码里关掉后者」。

**③ 自动播放不能只写 `while (typewriter.isPlaying)`，会整行跳过。**
调用顺序是 `NotifyParticipantsOnConversationLine`（我们的处理器在此被拉起）→ `ShowSubtitle`
→ `SetContent` → `StartTyping`，**我们跑在打字机起播之前**，那一刻 `isPlaying` 还是 false。
必须用「观察到在播」作闩，配合起播宽限窗兜底。
同理也**不能用 `OnConversationLineEnd` 当「本行播完」的信号**：DS 的 `FinishSubtitle()` 开头就是
`if (!waitForContinue)`，而 `continueButton = Always` 时每行都在等继续，那个消息要等玩家点了才发——
正好是我们要产生的动作，用它会成环。

**④ 标点停顿不跟着缩放的话，速度档基本是假的。**
打字机的 `fullPauseDuration` / `quarterPauseDuration` 是**绝对秒数**，不随字速变。
样例配的是句号停 1 秒、逗号停 0.3 秒——一句 30 字的中文台词打字 1.5 秒、标点却要停 1.6 秒，
只调字速的话 3 档速实际只有约 1.48 倍。好在这两个值是每次逐字循环重读的，可以中途改且不跳变；
但基准值**只能在收集打字机时采一次**，等倍率非 1 时再读就已经被污染了。

### 已知限制

- **Spine / Live2D 的状态动画吃不到倍率**。`AnimatorBase` 没有实时时间缩放 API，
  速度在起播时就被烘进后端轨道项了。Unity `Animator.speed` 与粒子 `simulationSpeed` 正常跟随。
  补齐的位置在 `com.ale.animsimulatorsystem`，不在本包。
- **剧本 `Sequence` 里手写的 `Delay()` / `AudioWait()` 不会被压缩**（理由见下节）。
- **已读记录以「会话 ID + 节点 ID」为下标**，整库重导入（Chat Mapper / articy / CSV）会让 ID 重编号。
  存档里带了剧本结构指纹，不匹配时丢弃记录并告警，而不是静默错位。日常追加剧情、删节点不受影响。
- **中途改字速会跳字**（DS 打字循环的行为）。本包只在行边界写字速、进快进时先 `Stop()` 当前行，
  正常使用中看不到。
- 没有 `EventSystem` 时**隐藏 UI 会被拒绝**并报错——藏起来之后点不了任何东西，那是软锁。
- **没挂 `VnActorAnimator` 的纯图片 / 纯粒子预制体走绝对赋值**（`simulationSpeed = 倍率`）而非
  「作者基准 × 倍率」，因为管理器不为这类实例缓存基准，相乘会在连续变速时累乘。
  需要保住自定义基准速度的，给预制体挂上 `VnActorAnimator`。
- **资源加载门在直接模式下测不出来**：未开 `ATK_ADDRESSABLE` 时 `ToolkitAssets` 是同步回调，
  计数器在 `LoadAsset` 返回前就已清空，`IsLoadingAssets` 恒为 false。接异步 Addressables 后端后需重验。

### 评估后决定不做

- **接管 `DialogueTime`（`TimeMode.Custom`）来做全局倍速。** 它能让 DS 的全部时序——包括剧本里
  手写的 `Delay()` / `AudioWait()`——平滑倍速，且中途变速不跳字，确实比逐项乘算更彻底。
  但 `DialogueTime` 是 DS 的**全局静态量**，接管之后必须每帧驱动；组件被禁用、销毁或抛异常导致
  驱动中断，DS 时间就会冻结、对话彻底卡死。为了压缩少数手写 `Delay()` 而引入一个「一失手就卡死」
  的全局依赖，不划算。
- **复用 DS 自带的 `ConversationControl.SkipAll()` 做快进。** 它的实现是往每行 sequence 前插
  `"Continue(); "`，是**瞬间跳过**而非倍速——与需求要的「5 倍速播放」是两种东西。
  但它的 `stopSkipAllOnUnreadSubtitle` 那套 `preparingConversationLine` + SimStatus 的机制是对的，
  本包复用了**机制**、没有复用组件。
- **给已读记录做「按字段做稳定 ID」**（DS 为自己的存档提供了 `saveConversationSimStatusWithField`）。
  那会让编码从紧凑位图退回「每条一个字符串键值对」，把省下的一个数量级又赔回去。
  改用剧本指纹校验 + 丢弃告警，成本几十字节。
- **快进时给 BGM / 环境音也变调。** pitch 变速必然变调，音乐拉成 5 倍速就是噪音，
  主流 VN 的快进也不动音乐。只给语音倍速（需求点名的也只有「语音播放速度」）。

## [1.4.0] - 2026-08-14

把 **Ale Toolkit 的条件系统**接进对话节点的 Conditions：任何系统只要实现了判定器，
就会自动出现在节点的条件下拉里，可与既有的手写 Lua 条件自由组合。

**不改 Dialogue System 一行代码**（它在本工程里是 git-ignore 的第三方付费资产，改了既提交不进去、
重装即失，别人装了本包也没有），全部经它自带的两个扩展点接入。
**无破坏性变更**：既有的 `Variable["…"]` 条件、剧本配置格式、公开 API 均未改动。

### 新增

- **条件系统接入。** 两个新程序集 `Ale.VnFramework.Condition`（运行时）与
  `Ale.VnFramework.Condition.Editor`（编辑器），由 `versionDefines` 从 `com.ale.toolkit` ≥ 1.4.0
  自动推出 `VNS_HAS_CONDITION` 门控——**不给使用者增加一个要记得去勾的开关**，
  toolkit 若降级则功能连同程序集静默消失，工程不会编译失败。
  两个核心程序集 `Ale.VnFramework` / `Ale.VnFramework.Editor` **一行未动**。
- **`VnConditionSources`** —— 宿主接线数值 / 标记 / 领域服务的公开入口。
- **登记资产的生成与自动同步** —— 菜单
  `Tools ▸ Ale Toolkit ▸ VN Framework ▸ Generate Condition Lua Functions` 首次创建（弹框征得同意），
  此后每次脚本重编译比对内容、**有差异才写**。
  - 为什么必须自动同步：第三方新增判定器后若还要使用者记得来点一次按钮，漏点的表现是
    「新条件不出现在下拉里」，**没有任何提示**。

### 设计要点

- **数值 / 标记只来自宿主的实时 getter，不读 Dialogue System 的 Variable。**
  求值当刻才回调宿主，故对话**中途**宿主的值变了会立刻生效。这是与
  `RegisterVariableGetter` 的关键差异——后者只在每段对话开始时推一次
  （`SetAllVariablesToDialogueSystem`），对话进行中取到的是旧值。
- **未接线的 id 返回 `NaN` 而不是 `0`。** `NumberCompareEvaluator` 的五个分支
  （`>` `≥` `=` `≤` `<`）对 NaN 全部为假，于是「忘了接线」表现为节点进不去。
  若回落成 `0`，`时间段 ≤ 5` 这类条件会**静默通过**，判定形同虚设——那是最难查的一类 bug。
  （实测：阈值取 0、五种比较全部判 false；告警按 id 去重，只出一条。）
- **Lua 函数名保留完整的判定器 Key、且只用 ASCII。** 这些字符串会存进使用者的对话库，
  命名规则一改，已存的条件就静默失效；而缩短规则依赖「当前有哪些判定器」这个全集，
  日后新增一个就可能撞名、迫使旧名字改写。难看但永不漂移。
- **带固定选项的参数传标签而非索引**（`"大于等于"` 而不是 `1`）。Dialogue System 没有通用枚举下拉，
  传标签至少让生成的 Lua 一眼看得懂，也扛得住日后调整选项顺序。拼错会告警并列出全部合法选项。
- **命名与跳过规则由 `VnConditionNaming.TryPlan` 单点决定**，运行时桥与编辑器生成器共用。
  两边若各写一遍并漂移，登记资产会列出桥没注册的函数——向导里能选、运行期报
  `attempt to call nil`，而编辑期毫无征兆。

### 三条反直觉的事实（备查）

- **条件向导认的是「资产扫描」而不是 Lua 环境。** 它走
  `AssetDatabase.FindAssets("t:CustomLuaFunctionInfo")`，**从不读 `Lua.Environment`**。
  所以函数注册得再好，工程里没有那份资产，下拉里一个都不会出现。
  （另：资产名叫 `DialogueSystemLuaFunctionInfo` 会被当成内置表、跑进 **Misc** 而非 **Custom**。）
- **`functionName` 只有最后一段是真函数名。** 它支持用 `/` 分子菜单，但生成调用语句时走
  `Tools.GetAllAfterSlashes` 只取末段。所以菜单叶子段**同时就是** Lua 标识符，
  分类只能塞在前面几段——这也是菜单里显示 `AleCond_*` 而不是中文显示名的原因。
- **Lua 传进来的数字是装箱 `float`，不是 `double`。** 见
  `LuaInterpreterExtensions.LuaValueToObject`。反射绑定只允许加宽，声明 `int` 形参会当场抛异常；
  且实参个数必须与 C# 签名**严格一致**（无变参、无默认值），差一个就是
  `TargetParameterCountException`。故形参一律 `object`、并按元数准备 `Eval0`…`Eval8` 一族方法。

### 已知限制

- 条件求值是**同步**的：`Lua.IsTrue` 没有异步扩展点，判定器里不能等 IO。
- 参数超过 8 个的判定器会被跳过并告警。
- 手改剧本里的实参个数会抛 `TargetParameterCountException`，增删参数请用向导重新生成。
- 返回值必须是真 `bool`：`Lua.Result.asBool` 对非 boolean 走 `ToString() == "True"`，
  `return 1` 会被判成 false。生成的记录一律声明 `returnValue = Bool`，向导据此自动补 `== true`。

### 评估后决定不做

- **在节点 Inspector 里内嵌 Toolkit 原版的两级 AND/OR 条件抽屉。** 接缝确实存在且可用
  （`DialogueEditorWindow.customDrawDialogueEntryInspector` 是可跨程序集订阅的 `static event`，
  求值可挂 `DialogueManager.isDialogueEntryValid`），但有两条硬伤：
  ① 条件不在 Conditions 框里——**框里空着、节点却进不去**，比手写 Lua 更难排查；
  ② `isDialogueEntryValid` 是**单一全局委托**，宿主若也用就互相覆盖，且它对**每个候选节点**都触发，
  还要 `Field.LookupValue` 取自定义字段（1.3.0 刚量过这类查找的量级）。
  若将来确有配置复杂表达式的需求，应在现方案**之上追加**而不是替换。
- **把 Script（`userScript`）侧也接上 Toolkit 的效果系统。** 结构完全对称
  （`CustomLuaFunctionInfo.scriptFunctions` + `LuaScriptWizard`），但本次诉求只涉及 Conditions。
- **自定义 Field 绘制器。** `CustomFieldTypeService.CreateClassFromString` 硬拼
  `PixelCrushers.DialogueSystem` 命名空间，且只在 `DialogueSystemEditor` / `Assembly-CSharp-Editor`
  等三个程序集里找类型，放进本包 asmdef 会**静默降级成纯文本框**。

## [1.3.0] - 2026-08-14

清掉 1.2.0 留下的四条「本次不做」。**逐条调查后发现其中三条的前提写错了**，
且错的方向各不相同——所以本次真正做的事与当初记下的并不一样。

**无破坏性变更**：公开 API 与剧本配置格式均未改动，四个消息处理器由 `private` 提升为
`public virtual` 属于纯加法。

### 修复

- **同一地址并发加载会让 Addressable 句柄永久滞留。** 同一行里两个槽位配了同一个预制体时
  （3 个角色槽 + 3 个特效槽，很现实），两次 `LoadAsset` 都在回调之前发生、都未命中缓存，
  于是各向后端请求一次。后端（`AddressableManager`）**按地址去重，并不会重复取句柄**，
  但它的引用计数被加了两次，而本包只在自己的计数归零时释放**一次**——
  计数 2 → 1，永远到不了 0，句柄与资源就此常驻。
  现确立不变式：**同一地址同时只有一次在途加载**，后续请求只排队不重发，
  排空时各自补齐计数，使「一次获取 ↔ 一次释放」重新成立。
  （实测：并发 2 次与 3 次，后端引用计数均为 1，卸载相同次数后条目消失、`LoadedCount` 归零。）

### 变更

- **演出流水日志改为编译期可裁。** 切头像 / 切背景 / 加载角色这 4 条 `Debug.Log` 逐行对话都会刷，
  发行版里会淹掉玩家的日志文件。现改走 `LogVerbose`，由
  `[Conditional("UNITY_EDITOR")]` + `[Conditional("VNS_VERBOSE_LOG")]` 门控：
  编辑器内照常输出，发行版默认静默，需要时定义 `VNS_VERBOSE_LOG` 即可打开。
  18 条 `LogWarning` 是真告警，一条未动。
  - ⚠️ 关键在于**为什么不是运行时开关**：`Debug.Log($"…")` 的插值串在**调用之前**就构造好了，
    `Debug.unityLogger` 的过滤、乃至 `if (flag)` 守卫都救不了实参求值。
    `[Conditional]` 是**调用点**消除，连实参一起从 IL 里消失。
    （实测：同一份源码只差一个 `/define`，未定义时实参求值 **0 次**、方法体 IL 只剩 1 字节。）
- **Dialogue System 的 4 个消息处理器改为 `public virtual` 并加 `[Preserve]`。**
  它们只被 `BroadcastMessage` **按方法名字符串**调用，代码里零引用——对 IL2CPP 的静态分析器
  而言是「没有任何调用方的私有方法」，教科书级的裁剪目标。
  Pixel Crushers 自己的组件正是 `public virtual`（其插件内有 32 处），本包此前比任何一个都严。
  顺带成为正经的覆写点，XML 注释里写明了**不调 `base` 的后果**
  （`OnConversationLine` 不调等于关掉全部演出；`OnConversationEnd` 不调会漏掉资源回收）。
  六个分发子方法仍保持 `private`，不扩大公开面。
  - 现状是**潜伏而非发作**：`managedStrippingLevel` 未设、走默认 Low，不裁用户程序集；
    调到 Medium / High 才会发作（Android 已是 IL2CPP）。
- **头像与背景重复设为同一资源时不再重复加载。** 两者此前都不与当前值比对，
  连续几行配同一张就会重走「加载 → 计数增减 → 重启协程 → 对自己做一次交叉淡入」。
  - ⚠️ 头像按 **「地址 + `actorName`」** 比对，不能只比地址：`SetActorPortraitSprite` 是按角色绑定的，
    同一张图给另一个角色时仍需重新绑一次，只比地址会漏绑。
  - ⚠️ 背景还要求**没有待触发的清理**：`ClearAllBackground` 是延时执行的，
    若在那个窗口内又请求同一张背景就直接早退，稍后清理照样落下来、背景会消失。

### 评估后决定不做

- **把每行对话的 `Field.LookupValue` 换成字典 —— 已评估，永久关闭。**
  实测数据（样例库 33 个节点、每节点 21–33 个字段）：**每行 44.5 次查找、约 1050 次
  `string.Equals`、约 89 次分配（3.9 KB）、10–20 µs**。
  确实全是线性扫描 + 每次分配一个捕获闭包，但**本包不存在逐帧代码**
  （`Update` / `LateUpdate` / `FixedUpdate` / `OnGUI` 一个都没有），
  这是每 2–4 秒随对话行推进一次的离散事件——约合一帧预算的 0.1%。
  - 1.2.0 记的「穿透十几个方法的签名重构」也是错的：18 处查找全在 6 个**单调用点**私有方法里，
    不需要改任何签名，约 30 行即可。**范围小不构成理由**——收益近乎为零，
    而引入字典会多出一条语义细节（重名字段时 `List.Find` 取第一个，字典必须 keep-first）
    与一条新约束（那 6 个方法只能从 `OnConversationLine` 调）。
  - 若将来槽位数组从 3 扩到 8、或多语言字段大幅增加，可重新评估：那两个方向会同时放大
    查找次数与扫描长度。顺带一提，Dialogue System 自己每行也在做同样的事，这部分开销去不掉。

### 已知限制（1.3.0 现状）

- **默认仍不接任何音频后端**：`VnStoryAudio.Backend` 默认是 `NullVnAudioBackend`，剧情全程无声。
  音频系统本就该独立，本包只提供开放接口由第三方对接。
- `VnActorAnimator` 的单条动画播放与换装接口只能从 C# 调用，尚无对应的剧本字段标题。
- 循环环境音每行对话都会被 `ClearAllSfx` 停掉，需要每行重复声明。

## [1.2.0] - 2026-08-14

对整个包做了一次全量扫描（运行时约 3300 行、编辑器约 700 行、包元数据与文档），
修掉的问题比预期多，**其中几条命中的是主线用例而非边角情况**。
另新增你点名的 **Addressables 样例条目一键登记**。

**无破坏性变更**，公开 API 与剧本配置格式均未改动。

### 新增

- **欢迎窗口新增「演示样例」区块：一键把样例文件夹登记进 Addressables**，
  地址自动设为固定短名 `VNFrameworkDemo`，替代此前写在 README 里的手工拖拽步骤。
  - **幂等**：已登记且地址正确时只报告现状、不动配置（实测：点击前后 `AddressableAssetSettings.asset`
    与分组资产的 MD5 完全一致）。
  - **写入前弹确认框**。`com.ale.toolkit` 的既定策略是「绝不改写使用者的 Addressables 配置」，
    本按钮是这套生态里第一个写入方，因此必须让使用者明确点头。
  - 样例路径**靠枚举获得而非按版本号拼接**——落地路径盖的是**导入当时**的包版本，
    与升级后的 `package.json` 不是一回事（本仓库就正好是 `…/1.0.0/…` 而包已是 1.1.0）。
    「未导入」与「多版本并存」两种情况都会明确报出。
  - 预扫描出此前被**单独**登记过的资源：它们会被文件夹条目静默跳过、保留旧地址，
    不报出来的话使用者只会看到「个别资源加载不到」而毫无线索。
  - 实现位于独立程序集 `Ale.VnFramework.Addressables.Editor`，经静态 `Action` 钩子注入欢迎窗口；
    **核心编辑器程序集对 Addressables 零引用**，宏关闭时整块界面自动消失。
    除 `ATK_ADDRESSABLE` 外另加一道由 `versionDefines` 推出的 `VNS_HAS_ADDRESSABLES`——
    前者是手工宏，光有它不能证明包装了。
- **`Third Party Notices.md`**：逐项声明 `Samples~` 内的第三方内容
  （Cartoon FX Remaster、Spine 骨骼数据）与前置依赖 Dialogue System 各自的许可。
  `LICENSE.md` 的 MIT 只覆盖本包自己的代码与文档。
- `VnFrameworkDefineChecker` 增加**宏与运行时的一致性告警**：
  `VNS_FS_GAMEFRAMEWORK` 开着但 Fs 音频系统缺席时给出可读提示，
  而不是让使用者直接吃 `FsVnAudioBackend.cs` 的一堆 `CS0246`。

### 修复

**这三条是必现的，且都在主线路径上：**

- **剧情自然播完后，再播任何一段都是静默空操作。** `StartVnStory` 整个方法被
  `_isVnStoryStarted` 早退守卫罩着，而该标记只由 `StopVnStory` 清除——自然结束走不到那里
  （`VnStoryPlayer.Stop` 因 `IsConversationActive` 已为 false 而早退，其结束回调也只翻自己的 `IsPlaying`）。
  现把「会话级淡入」与「启动对话」拆开：前者仍幂等，后者不再被吞掉。
- **`FadeOutUI` 的兜底分支必然 NRE。** 该分支的前提就是 `uiCanvasGroup` 为空，却又去解引用它；
  且异常发生在 `onComplete` 之前，`StopStoryConversation` 因此永远执行不到、对话停不下来。
  改为关闭 `GraphicRaycaster`（`blocksRaycasts` 的对应物）而不是 `SetActive(false)`——
  同方法上方已注明 Dialogue System 需要 `uiCanvas` 保持激活。并补上两者皆空时缺失的回调。
- **`ClearAllBGM` 用错了后端原语。** BGM 由 `PlayWithChannel` 按通道播出，这里却用 Key 路径的
  `Stop` 去停。任何合规的 `IVnAudioBackend` 实现都找不到那个 Key，**BGM 会在对话结束后继续播**。
  内置的空后端掩盖了它，接入真实后端才会暴露。

**资源与生命周期：**

- **`SetBackgroundImageCoroutine` 的两条 `yield break` 快路径跳过了上一张背景的卸载**，
  而下次换背景会覆写 `_backgroundAssetNameLast`，那个地址的句柄再也放不掉——
  `backgroundFadeDuration` 设 0 时**每换一次背景漏一个**。头像的失败分支同形。
  现把卸载移进 `try/finally`，正常结束、每条 `yield break`、外部 `StopCoroutine` 全部覆盖。
- **背景加载的迟到回调会让「最后完成的」而不是「最后请求的」胜出**，快进时画面停在中间某一张。
  回调改为携带发起时的地址，与当前地址不符即释放并丢弃。背景协程同时改为持句柄、启动新的之前先停旧的。
- **`Sprite.Create` 产生的运行时 Sprite 从未销毁**（`UnloadAsset` 释放的只是背后的纹理句柄），
  每换一次头像 / 背景各泄漏一个。现以地址为键登记，在释放纹理之前销毁——
  顺序不能反，且早一步销毁会让交叉淡出中的旧图凭空消失。
  两处 `Sprite.Create` 合并为一个 `ResolveSprite`，顺带修掉背景那处把 pivot 传成**像素中心**的错误
  （该参数是相对 rect 归一化的；此路径当前不可达，属潜在缺陷）。
- **`ClearAllActors` 抵消了它自己刚触发的优雅销毁**：紧随 `UnloadActorPrefab` 的第二个循环
  把所有实例同帧 `Destroy`，Spine 淡出与在途粒子的延迟回收全部作废。已删除该循环。
- **`OnDestroy` 补 `Lua.UnregisterFunction`。** Dialogue System 的 `RegisterFunction` **不是覆盖语义**
  （实测：不反注册时第二次注册被忽略、旧绑定保留），不反注册会让下一个实例的注册失效，
  剧本里的 `BackgroundFadeDuration()` 从此驱动已销毁的对象。
- **`VnStoryAudio` 与 `NullVnAudioBackend` 的静态字段补 `SubsystemRegistration` 重置。**
  关闭「Reload Domain」后它们会跨播放会话存活，且残留的后端会让 `FsVnAudioBackend.Install`
  的自动注册**永久跳过**。
- **`VnActorAnimator.MarkActorReady` 不可重入**：排空队列用的是实例暂存表，
  而挂起操作可以合法地同步触发重入，重入会 `Clear` 掉外层正在枚举的同一张表。改为摘表到局部。
- `ExecuteInit` 在动画播放器未激活时不再留下**永不排空**的待办闭包（此前逐行对话无限堆积）。
- **玩法系统与变量 getter 的回调改为先快照再遍历**：回调是宿主代码，在其中注册 / 反注册
  会当场抛 `InvalidOperationException`——对「小游戏结束后登记后续处理器」这类用法太自然了。
- `VnStoryPlayer` 的结束事件**校验对话名**（`conversationEnded` 对任何对话都触发，
  别人结束会误清本组件的 `IsPlaying` 并误发 `onPlayEnded`）；`Play` 补重入守卫。
- `FsVnAudioBackend` 补 `AudioManager` 空值守卫，兑现接缝「不报错、不出声、不抛异常」的契约。

**数值解析（影响所有非英语区域的使用者）：**

- **剧本里的全部数值改用 `CultureInfo.InvariantCulture` 解析。** 此前 18 处 `float.TryParse`
  都不带 `IFormatProvider`，跟随运行机器的区域设置。实测两种失败模式：
  **de-DE / pt-BR 下 `"1.5"` 会解析成 `15`（`.` 是千位分隔符）且 `TryParse` 返回 `true`**，
  ru-RU / fr-FR 下解析失败得 `0`。前者更隐蔽——配 `x=1.5` 的角色会跑到 `x=15`，
  而任何「检查返回值」的防御都拦不住。
- **解析失败不再冲掉默认值。** `float.TryParse` 失败会把 out 参数写成 `0`，把调用方预设的哨兵 `-1`
  抹掉，于是「配错了」与「配了 0」变得无法区分。
- **音量 / 音调的判据由 `<= 0` 改为 `< 0`**（哨兵本就是 `-1`）。此前 `音量=0`（本意静音）
  会被当成未配置而放成满音量；负音调（倒放）也表达不出来。
- **位移 / 旋转 / 缩放的时长补除零与 NaN 守卫。** 速度为 0 得 `Infinity`（补间永不完成）；
  已在目标点且速度为 0 得 `NaN`，而 `ToolkitTween` 只挡 `duration <= 0`，
  **`NaN <= 0` 为 `false`**，NaN 会一路写进 `transform` 污染整条子层级。

**编辑器：**

- **`Ale.VnFramework.Editor.asmdef` 删掉零引用的 `Ale.VnFramework` 与 `Ale.Toolkit.Runtime`。**
  这条引用是**反向承重**的：Dialogue System 没补 asmdef 时运行时程序集编译失败，
  Unity 连带跳过编辑器程序集 → 菜单项消失 → 使用者**恰好在最需要的时候**看不到那句
  「怎么补 asmdef」的说明。本次性价比最高的一处改动。
- **文档按钮改用 `PackageInfo.resolvedPath` 解析路径。** 此前用的
  `Path.GetFullPath("Packages/com.ale.vnframework/…")` 是纯 .NET 字符串拼接，只有**内嵌包**才碰巧成立；
  经 git URL 安装时包位于 `Library/PackageCache/…@<hash>/`，三个文档按钮**全部**弹「文档未找到」。
- 删除指向不存在目录、恒返回 `null` 的 Logo 读取代码（整块从未渲染过任何东西）。
- 补两个此前只因隔壁包共用全局译表而「看起来正常」的 L10n 键——干净工程里只装 toolkit + 本包会回落中文。
- 修 `_pendingRecompile` 在 Layout / Repaint 之间控件数错配导致的 `ArgumentException`。

### 变更

- `Ale.VnFramework.asmdef` 移除已无引用的 `Unity.TextMeshPro`（1.1.0 已清空包内的 TMP 专属类型）。
  **`Fs.Utility` 保留**——`AudioManager.Instance` 是继承自其中 `MonoBehaviourSingleton<T>` 的成员，
  宏开启时编译器需要该程序集才看得见它。
- 四个字符串参数解析器改为 `static`（它们不触碰任何实例状态）。
- 删除样例中不应随包发布的 `Data/StoryDatabase (Auto-Backup).asset`（Dialogue System 的自动备份）。
- 文档同步：根 README 的固定版本示例跟进到当前 tag、登记说明改为指向欢迎窗口按钮（保留手工兜底）；
  订正包内 README 中「唯一程序集（无编辑器代码）」与同段落下方并列的 `Editor/` 自相矛盾。

### 评估后决定不做

- **压缩 `Docs~` 下的 65 张截图。** 无损再压确实可行（34.02 → 29.04 MB，省 14.6%，
  65 张全部通过对照 git HEAD 的逐像素校验），但**提交它是负收益**：git 保留每个版本、旧 blob 不会消失，
  于是 `clone` 与 UPM 安装要**多下约 29 MB**，只换来工作区少 5 MB——而「减小下载量」正是这件事的初衷。
  唯一有效的做法是重写历史，那已另行决定不做。
  - 附带两条实测结论，供日后参考：**降尺寸不是省体积的办法**——缩到 1920px 反而**变大**到 31.46 MB，
    重采样把截图里大片纯色块变成渐变，破坏了 PNG 最擅长压的游程结构；
    这些截图颜色数远超 256，无损调色板转换用不上，只剩 deflate 层面的收益。

### 已知限制（1.2.0 现状）

- **默认仍不接任何音频后端**：`VnStoryAudio.Backend` 默认是 `NullVnAudioBackend`，剧情全程无声。
  音频系统本就该独立，本包只提供开放接口（`IVnAudioBackend` 四个方法）由第三方对接。
- **暂无一键 Demo 向导**（欢迎窗口已就位）。
- 每行对话约 45 次 `Field.LookupValue`，每次都是带闭包的线性扫描；热路径上另有无条件 `Debug.Log`。
  收敛这两条需要穿透十几个方法的重构，等有实测的性能问题再动。
- `VnActorAnimator` 的单条动画播放与换装接口只能从 C# 调用，尚无对应的剧本字段标题。
- 循环环境音每行对话都会被 `ClearAllSfx` 停掉，需要每行重复声明。

## [1.1.0] - 2026-08-14

把两个宏归一到 Ale Toolkit，并修掉一个会让资源地址「永久失效」的缓存缺陷。
**功能与 API 无破坏性变更**——除非你的工程正靠 `com.fs.gameframework` 定义的
`HAS_TMPRO` / `HAS_LOCALIZATION` 来开启本包的对应路径（见「升级指引」）。

### 变更

- **不再使用 `HAS_TMPRO`，该宏被整个删除**（不是改名）。它此前只门控 `VnResponseButton.stateTxtArray`
  一个字段，而该字段唯一的用途是 `ToolkitTween.TintGraphic` 染色——包内**从未读写过 `.text`**。
  字段类型放宽为 `Graphic[]`（`TextMeshProUGUI` 与 `UnityEngine.UI.Text` 都派生自它），
  TMP 装没装都能用，无需编译宏。**已实测既有预制体的序列化引用不丢失**（「收窄 → 放宽」）。
- **`HAS_LOCALIZATION` → `ATK_LOCALIZATION`**（4 处，仅 `VnStoryManager`）。纯改名，
  包内只用到 `Locale` 与 `LocalizationSettings` 两个类型，无 API 变化。
- **打字机组件改用基类 `AbstractTypewriterEffect`**（原为 `TextMeshProTypewriterEffect`）。
  该处本就裸露在宏外：未装 TextMeshPro 时面板挂的是 `UnityUITypewriterEffect`，
  取具体子类会漏掉它、**打字机调速静默失效**。改用基类后两种实现都能收集与调速。
- 至此包内**再无 TextMeshPro 专属类型**；`ATK_ADDRESSABLE`（8 处）本就正确，未改动；
  `ATK_INPUT_SYSTEM` 无事可做——全包对输入系统零引用。
- **样例资源改用固定短地址 `VNFrameworkDemo/…`，不再用完整资产路径。**
  完整路径里含包版本号（样例落地于 `Assets/Samples/{包名}/{版本}/…`），本次升到 1.1.0 就会让
  1.0.0 时写死的四个前缀全部失效、使用者导入样例后资源全部加载不到。
  现在 Addressables 文件夹条目挂在 `VN Framework Demo` 文件夹本身、地址取固定名 `VNFrameworkDemo`，
  四个前缀相应变为 `VNFrameworkDemo/Assets/{ActorsHead,Backgrounds,Actors,Effects}/`，
  **与版本号和样例落地路径彻底解耦，此后发版不必再改**。
  ⚠️ 使用者登记 Addressables 条目时，需把该条目的 Address 改成 `VNFrameworkDemo`。

### 修复

- **`LoadAsset` 会把加载失败的 `null` 写进缓存**，导致该地址被永久毒化：
  `Dictionary` 存了 `null` 值后 `TryGetValue` 仍返回 `true`，于是此后同一地址的每次请求都命中缓存、
  直接回传 `null` 并 `return`，**再也不会真正发起加载**；每次命中还会累加已加载计数，
  进而在卸载时对一个从未持有过句柄的地址调用 `ReleaseAddress`。
  现改为：失败不入缓存、不计数、不释放，但仍回调 `null` 让调用方走自己的失败分支。
- **缓存命中处增加 Unity 语义判活**：已销毁的对象在托管层仍是有效引用、但 `==` 判定为 null
  （所谓「假 null」），此前同样会造成永久毒化。现在死条目视为未命中，清理后重新加载。
- **待卸载路径仅在确实加载成功时才 `ReleaseAddress`**，避免对未持有的句柄空放。
- `OnSelectedLocaleChanged` 增加 `SelectedLocale` 空值守卫。可用语言表为空或 Localization
  尚未初始化完成时它会是 `null`（编辑模式下实测如此），原代码取 `.Identifier.Code` 会抛 NRE。
  优先使用事件传入的 `locale`，取不到语言代码则维持 Dialogue System 现状。签名保持不变。
- 修正错位的打字机告警：真正「没找到打字机组件」的分支原本不打日志，而该文案却挂在
  「字幕文本组件为空」的分支上。两条均已归位并带上面板名。
- 修正使用文档中失效的资源导入链接（原指向 Fs 的私有仓库）与 `#字段条目名称` 的锚点错配。

### 文档

- 使用文档新增 **「多语言的导出与导入」** 小节：说明 Dialogue System 自带的
  `Database → Localization Export/Import` 流程——语言列表与 `Find Languages`、额外字段、四个开关、
  按语言生成 `Actors_` / `Dialogue_` / `Quests_` / `Items_` 四组 CSV、以及编码是**带 BOM 的 UTF-8**
  （Excel 双击直接打开不乱码）。**逐个节点手工填多语言文本效率很低，这才是推荐做法。**
- 订正包内 README 的多语言表述：Unity Localization 只提供**语言代码**，取值由 Dialogue System 自己完成，
  且只作用于它自己的字段——对白按**裸语言代码**、其余按「标题 + 空格 + 语言代码」；
  本框架的演出字段（`Background`、`Actor1Prefab` 等）不参与多语言。

### 升级指引

- 若你的工程此前**依赖 `com.fs.gameframework` 定义的 `HAS_LOCALIZATION`** 来开启多语言路径，
  升级后请改在 **Ale Toolkit 欢迎窗口**（`Tools > Ale Toolkit > Welcome`）勾选 `ATK_LOCALIZATION`。
- `HAS_TMPRO` 无需任何替代——该路径已不再需要编译宏。
- 若你在自有代码里覆写过 `VnResponseButton`，注意 `stateTxtArray` 的类型已由
  `TextMeshProUGUI[]` / `Text[]` 变为 `Graphic[]`。

### 依赖要求

- **`com.ale.toolkit` 需 ≥ 1.7.10。** 本次的加载重试要端到端成立，还依赖 toolkit 侧的同类修复：
  1.7.10 之前的 `AddressableManager` 会把加载失败的条目以 `Done = true, Result = null`
  长驻静态表，把同地址的后续请求直接短路回 `null`——本包这一层修好了，请求也到不了 Addressables。
  两侧都修好后，失败地址才真正可重试（已实测）。

## [1.0.0] - 2026-08-13

首个以 UPM 包形式发布的版本。**功能本身与迁移前一致，本条目是对现有能力的一次完整登记**，
真正的变化只有三处：包化、程序集独立、命名空间归位。

### ⚠ 前置条件（重要）

本包的代码位于独立程序集 `Ale.VnFramework`，而 asmdef 程序集**无法引用预定义程序集 `Assembly-CSharp`**。
Dialogue System 默认没有 asmdef、其代码正落在 `Assembly-CSharp` 里，因此：

- **必须先为 Dialogue System 补上 Assembly Definitions，本包才能编译。**
  官方在 Asset Store 下载包内提供了 `CommonAssemblyDefinitions.unitypackage` 与
  `DialogueSystemAssemblyDefinitions.unitypackage`（见 `Dialogue System/Scripts/_README.txt`）。
  本包在 `Docs~/Setup/PixelCrushers/` 附了一份按官方内容整理、可直接复制到位的副本。
- 官方那套 asmdef 有一处遗漏：`DialogueSystem.asmdef` 放在 `Dialogue System/` 根目录，
  会把 `Templates/Scripts/Editor/` 下 3 个纯编辑器脚本卷进**运行时**程序集。
  这三个文件用了 `UnityEditor` 且没有 `#if UNITY_EDITOR` 保护，**编辑器下编译不报错，只在出包时失败**。
  副本里额外附了一个 `DialogueSystemTemplatesEditor.asmdef` 修掉它。详见 `Docs~/Setup/PixelCrushers/README.md`。

### 新增

- **UPM 包结构**：`package.json`（1.0.0）、`CHANGELOG.md`、中文 `README.md`、MIT `LICENSE.md`；
  `Samples~/VN Framework Demo` 登记为可从 Package Manager 导入的样例（剧情库、管理器与播放器预制体、Spine 角色与特效资源、对话 UI 与示例场景）。
  开发副本 `Assets/Samples/Ale VN Framework/1.0.0/VN Framework Demo` 与样例落地路径一致，
  故 `VnStoryManager` 的四个资源地址前缀对两者通用、导入后无需订正。
- **独立程序集 `Ale.VnFramework`**（`Runtime/Ale.VnFramework.asmdef`），引用
  `PixelCrushers` / `DialogueSystem` / `Ale.Toolkit.Runtime` / `Ale.AnimSimulatorSystem` /
  `Unity.TextMeshPro` / `Unity.Localization` / `Fs.GameFramework.Common.AudioSystem` / `Fs.Utility`。
  后两条是为 `VNS_FS_GAMEFRAMEWORK` 常驻的——`Fs.Utility` 容易漏，因为
  `AudioManager` 的基类 `MonoBehaviourSingleton<T>` 在那里，而 asmdef 引用不传递。
  Unity 对按名字解析不到的 asmdef 引用静默跳过，故没装 Fs 的工程不会收到警告。
- **包内 README 末尾新增「API 参考」章节** —— 供二次开发查阅：逐条列出五个运行时类型与音频后端的
  公开签名、默认参数与行为陷阱（`StartVnStory` 重入是空操作、`PlayAnim` 回调不触发的 5 种情形、
  `SwitchStateArray` 传空数组会隐藏角色、位移接口是速度制且未激活时瞬置等）。
  只做剧情配置的使用者无需阅读。
- **可替换的音频后端** —— `IVnAudioBackend` 接口 + `VnStoryAudio` 静态门面 +
  `NullVnAudioBackend` 默认空实现。**接入自己的音频系统只需实现四个原语并赋值给
  `VnStoryAudio.Backend`，不需要定义任何编译宏、也不需要改动本包源码。**
  四个原语带 `EVnAudioCategory`（`Bgm` / `Ambient` / `Sfx` / `Voice`）参数，便于按类别路由到
  不同 Mixer 组。演出语义（解析 `Key|音量|音调|延迟`、延迟播放、切行清理、空值即停、跨行去重）
  仍由 `VnStoryManager` 负责，后端不必重复实现。
  与 `com.ale.toolkit` 的 `ToolkitAssets` / `IAssetLoader` 是同一套模式。
  原先写死的 Fs 支持改为 `FsVnAudioBackend`，仍由 `VNS_FS_GAMEFRAMEWORK` 门控，
  启动时经 `[RuntimeInitializeOnLoadMethod]` 自动注册，并兼作接入范例；
  显式赋值优先于自动注册。
- **编辑器程序集 `Ale.VnFramework.Editor` 与欢迎窗口**（`Tools > Ale Toolkit > VN Framework > Welcome`）：
  - **前置条件自检** —— 按运行时程序集 `DialogueSystem` 的源文件列表判定
    `Templates/Scripts/Editor/` 下的纯编辑器脚本是否被卷了进去。这条**编辑器编译不报错、只在出包时失败**，
    「控制台零错误」拦不住，故单独检测；判定与 Pixel Crushers 装在哪个目录无关。
  - **插件支持（编译宏）** —— `VNS_FS_GAMEFRAMEWORK` 一键开关，经 toolkit 的 `DefineUtils.ApplyDefine` 写入；
    未检测到 Fs 时勾选会先弹确认框。
  - 版本号从 `PackageInfo` 动态读取，不写死常量。
  - 界面语言与 `ATK_*` 宏仍归 Ale Toolkit 欢迎窗口统一管理，本窗口只提供跳转按钮。

### 变更

- **命名空间 `PixelCrushers.DialogueSystem.VnStoryFramework` → `Ale.VnFramework`**，不再寄生在第三方命名空间下。
  用到 Dialogue System 类型的三个文件（`VnStoryManager` / `VnStoryPlayer` / `VnResponseButton`）改为显式
  `using PixelCrushers.DialogueSystem;`；`VnStoryManager` 另需 `using PixelCrushers;`
  （`StandardSceneTransitionManager` 位于 Common 而非 DialogueSystem 命名空间）。
  ⚠️ 对下游是**破坏性变更**：引用了这些类型的自有代码需要改 `using`。
  场景与预制体按 GUID 引用，不受影响。

### 本版本已具备的能力（登记）

- **剧情演出**（`VnStoryManager`）：背景切换（可经 Dialogue System 的 `StandardSceneTransitionManager` 做淡入淡出）、
  角色与特效预制体的加载 / 定位 / 缩放 / 卸载及补间、对话头像切换、消息提示、分支选项、
  富文本符号与打字机、多语言条目。
- **播放控制**（`VnStoryPlayer`）：按对话名启动 / 停止某段剧情，可在 Inspector 配置自动播放时机，
  也可由 `Button.OnClick` 或其他脚本触发。
- **角色动画对接**（`VnActorAnimator`）：经 `com.ale.animsimulatorsystem` 的 `AnimatorBase` 抽象，
  **后端无关**（Spine / Live2D / Unity 动画均可）。提供单条动画播放与播完回调、按名停止、换装皮肤、
  状态切换；所有播放 / 状态 / 皮肤接口一律经就绪门控，不依赖帧序。
- **无动画组件的预制体降级**：角色与特效走同一套预制体流程，没有 `VnActorAnimator` 组件的
  纯图片、纯粒子预制体同样能正常实例化与销毁（粒子按最大生命期延迟回收），不会残留实例或泄漏 Addressable 句柄。
- **对外扩展点**：`RegisterGameplaySystem` / `UnregisterGameplaySystem`（按字段标题接管玩法系统回调）、
  `RegisterVariableGetter` / `SetAllVariablesToDialogueSystem`（把宿主变量同步进 Dialogue System 的 Lua 环境）。

### 已知限制

- ~~**`HAS_TMPRO` / `HAS_LOCALIZATION` 由 `com.fs.gameframework` 维护**，不是本包也不是 Ale Toolkit 维护的。
  没装 Fs 的工程里这两个宏不会被自动定义，TextMeshPro 与 Unity Localization 的代码路径会静默关闭——
  即使 `Ale.VnFramework.asmdef` 已经引用了 `Unity.TextMeshPro` / `Unity.Localization`。
  临时办法是在 Project Settings 手工添加；后续版本考虑改用 Ale Toolkit 的 `ATK_TMP` / `ATK_LOCALIZATION`
  （二者在本仓库中同时定义，故本仓库无感）。~~ **（已在 1.1.0 解决）**
- **默认不接任何音频后端**：`VnStoryAudio.Backend` 默认为 `NullVnAudioBackend`，
  四个播放 / 停止接口是空操作，剧情全程无声。接入自己的音频系统见 README「音频接缝」；
  内置的 Fs 后端还需在 Fs 的音频系统中配置好 `AudioLibrary` 才会真正出声。
- ~~**启用 `ATK_ADDRESSABLE` 时，导入后的样例文件夹需自行加入 Addressables 分组**。
  本包无法替使用者写入其工程的 Addressables 配置。（1.1.0 起条目地址改用固定短名 `VNFrameworkDemo`。）~~
  **（已在 1.2.0 解决：欢迎窗口提供一键登记）**
- **暂无一键 Demo 向导**（欢迎窗口已就位）。
