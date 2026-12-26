using System;
using System.Collections.Generic;
using Ale.Toolkit.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace Ale.VnFramework
{
    /// <summary>
    /// <see cref="ToolkitTween"/> 的倍率感知包装。演出层的补间与延时**一律走这里**，
    /// 只有菜单 chrome（如 <see cref="VnResponseButton"/> 的选项染色）才直接用 <see cref="ToolkitTween"/>——
    /// 选项菜单弹出时快进已被强制关闭，倍率恒为 1，走哪个都一样，分开是为了让这条边界清晰。
    ///
    /// <para><b>签名与 <see cref="ToolkitTween"/> 逐字一致</b>——参数名、顺序、默认值全同。
    /// 所以改造既有调用点是纯文本替换 <c>ToolkitTween.</c> → <c>VnTween.</c>，不必动实参。
    /// 唯一差别：作业按 <see cref="VnPlaybackRate.Playback"/> 的速度推进，时长参数一律是「倍率 1 下的秒数」。</para>
    ///
    /// <para><b>倍率变化与全局暂停都只动句柄</b>（<c>SetSpeed</c> / <c>Pause</c>），不杀掉重起：
    /// 调用方存着的句柄（角色、音频的延时等）必须一直有效，否则换行、清场时打不断它们，
    /// 上一行的延时语音会在后面的行里响起来。</para>
    /// </summary>
    public static class VnTween
    {
        #region 登记表

        // 在途作业。结束的（自然完成、被 Kill、目标销毁）靠 IsActive 惰性摘除，
        // 调用方绕过本类直接操作句柄或 ToolkitTween.Kill(target) 也不需要额外接线。
        private static readonly List<ToolkitTweenHandle> Handles = new List<ToolkitTweenHandle>();

        // 全局暂停中（VnStoryManager.Pause）。在途作业与暂停中新起的作业都停着。
        private static bool s_paused;

        // 关闭 Reload Domain 时静态表会跨播放会话存活，留着上一次运行的已销毁目标。
        // 与 VnStoryAudio.ResetStatics / VnConditionSources.ResetOnPlay 同一约定。
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Handles.Clear();
            s_paused = false;
        }

        private static void Prune() => Handles.RemoveAll(h => !h.IsActive);

        // 登记新起的作业。无效句柄有三种情形：目标为空、时长 ≤ 0 的快路径（已同步完成）、runner 不可用，都不必登记。
        private static ToolkitTweenHandle Track(ToolkitTweenHandle handle)
        {
            if (!handle.IsActive) return handle;

            Prune();
            Handles.Add(handle);
            handle.SetSpeed(VnPlaybackRate.Playback);
            if (s_paused) handle.Pause();   // 暂停中起的作业先停着，继续时再走
            return handle;
        }

        /// <summary>倍率变化时调整全部在途作业的速度。由 <see cref="VnPlaybackRate.Set"/> 调用。</summary>
        internal static void ApplyRate(float rate)
        {
            Prune();
            foreach (var handle in Handles) handle.SetSpeed(rate);
        }

        /// <summary>
        /// 暂停 / 继续全部在途作业，由 <see cref="VnStoryManager.Pause"/> / <see cref="VnStoryManager.Resume"/> 调用。
        /// 暂停中新起的作业也先停着，继续时一起走。与 <c>Time.timeScale</c> 无关。
        /// </summary>
        internal static void SetPaused(bool paused)
        {
            if (s_paused == paused) return;
            s_paused = paused;

            Prune();
            foreach (var handle in Handles)
            {
                if (paused) handle.Pause();
                else handle.Resume();
            }
        }

        #endregion

        #region 补间（签名与 ToolkitTween 对齐）

        /// <inheritdoc cref="ToolkitTween.FadeCanvasGroup"/>
        public static ToolkitTweenHandle FadeCanvasGroup(
            CanvasGroup target, float endAlpha, float duration,
            EToolkitEase ease = EToolkitEase.OutQuad, bool unscaled = true,
            Action onComplete = null)
        {
            return Track(ToolkitTween.FadeCanvasGroup(target, endAlpha, duration, ease, unscaled, onComplete));
        }

        /// <inheritdoc cref="ToolkitTween.FadeGraphic"/>
        public static ToolkitTweenHandle FadeGraphic(
            Graphic target, float endAlpha, float duration,
            EToolkitEase ease = EToolkitEase.OutQuad, bool unscaled = true,
            Action onComplete = null)
        {
            return Track(ToolkitTween.FadeGraphic(target, endAlpha, duration, ease, unscaled, onComplete));
        }

        /// <inheritdoc cref="ToolkitTween.TintGraphic"/>
        public static ToolkitTweenHandle TintGraphic(
            Graphic target, Color endColor, float duration,
            EToolkitEase ease = EToolkitEase.OutQuad, bool unscaled = true,
            Action onComplete = null)
        {
            return Track(ToolkitTween.TintGraphic(target, endColor, duration, ease, unscaled, onComplete));
        }

        /// <inheritdoc cref="ToolkitTween.FadeSpriteRenderer"/>
        public static ToolkitTweenHandle FadeSpriteRenderer(
            SpriteRenderer target, float endAlpha, float duration,
            EToolkitEase ease = EToolkitEase.OutQuad, bool unscaled = true,
            Action onComplete = null)
        {
            return Track(ToolkitTween.FadeSpriteRenderer(target, endAlpha, duration, ease, unscaled, onComplete));
        }

        /// <inheritdoc cref="ToolkitTween.MoveTransform"/>
        public static ToolkitTweenHandle MoveTransform(
            Transform target, Vector3 endPosition, float duration,
            EToolkitEase ease = EToolkitEase.OutQuad, bool unscaled = true,
            Action onComplete = null)
        {
            return Track(ToolkitTween.MoveTransform(target, endPosition, duration, ease, unscaled, onComplete));
        }

        /// <inheritdoc cref="ToolkitTween.RotateTransform"/>
        public static ToolkitTweenHandle RotateTransform(
            Transform target, Vector3 endEulerAngles, float duration,
            EToolkitEase ease = EToolkitEase.OutQuad, bool unscaled = true,
            Action onComplete = null)
        {
            return Track(ToolkitTween.RotateTransform(target, endEulerAngles, duration, ease, unscaled, onComplete));
        }

        /// <inheritdoc cref="ToolkitTween.ScaleTransform"/>
        public static ToolkitTweenHandle ScaleTransform(
            Transform target, Vector3 endScale, float duration,
            EToolkitEase ease = EToolkitEase.OutQuad, bool unscaled = true,
            Action onComplete = null)
        {
            return Track(ToolkitTween.ScaleTransform(target, endScale, duration, ease, unscaled, onComplete));
        }

        /// <inheritdoc cref="ToolkitTween.DelayedCall"/>
        public static ToolkitTweenHandle DelayedCall(
            float delay, Action onComplete,
            bool unscaled = true, UnityEngine.Object owner = null)
        {
            return Track(ToolkitTween.DelayedCall(delay, onComplete, unscaled, owner));
        }

        /// <inheritdoc cref="ToolkitTween.Kill"/>
        public static int Kill(UnityEngine.Object target, bool complete = false) => ToolkitTween.Kill(target, complete);

        #endregion
    }
}
