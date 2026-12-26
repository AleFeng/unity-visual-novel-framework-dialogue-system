using System.Collections;
using Ale.AnimSimulatorSystem;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>变速：在途的补间与延时平滑换速，调用方存着的句柄一直有效。</summary>
    public class VnPlaybackRateTests
    {
        private VnTestRig _rig;

        [TearDown]
        public void TearDown() => _rig.Dispose();

        [UnityTest]
        public IEnumerator DelayedVoice_IsCancelledByNextLine_EvenAfterRateChanged()
        {
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A",
                VnTestRig.Line("AudioVoice1", "voice1|1|1|0.5"),
                VnTestRig.Line("AudioVoice1", "voice2")));
            _rig.Player.Play("A");
            yield return new WaitForSeconds(0.1f);

            _rig.Manager.SetPlaybackRate(2f, 2f);   // 按下快进
            _rig.Manager.SetPlaybackRate(1f, 1f);   // 松开
            _rig.Continue();
            yield return new WaitForSeconds(1f);

            CollectionAssert.AreEqual(new[] { "play voice2" }, _rig.Audio.Calls, "上一行的延时语音不应再响");
        }

        [UnityTest]
        public IEnumerator RateChange_ContinuesFromCurrentValue_AtNewSpeed()
        {
            _rig = new VnTestRig();
            _rig.UiGroup.alpha = 0f;
            bool isDone = false;
            var handle = VnTween.FadeCanvasGroup(_rig.UiGroup, 1f, 2f, Ale.Toolkit.Runtime.EToolkitEase.Linear, false, () => isDone = true);
            yield return new WaitForSeconds(1f);

            float before = _rig.UiGroup.alpha;
            _rig.Manager.SetPlaybackRate(10f, 1f);
            Assert.AreEqual(before, _rig.UiGroup.alpha, "换速当刻不应跳变");
            Assert.IsTrue(handle.IsActive, "句柄应仍有效");

            yield return new WaitForSeconds(0.2f);   // 剩余 1 秒按 10 倍速只要 0.1 秒
            Assert.IsTrue(isDone);
            Assert.AreEqual(1f, _rig.UiGroup.alpha);
        }

        [UnityTest]
        public IEnumerator RateChangedWhilePaused_AppliesAfterResume()
        {
            _rig = new VnTestRig();
            bool isDone = false;
            VnTween.DelayedCall(2f, () => isDone = true, unscaled: false);
            _rig.Manager.Pause();
            _rig.Manager.SetPlaybackRate(10f, 1f);
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(isDone, "暂停中不应推进");

            _rig.Manager.Resume();
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(isDone);
        }

        /// <summary>只有时长、没有画面的动画后端：每条动画都是 2 秒。</summary>
        private class FakeAnimator : AnimatorBase
        {
            public float Alpha = 1f;
            protected override Component ResolveDefaultRenderer() => transform;
            protected override bool PlayAnimOnRenderer(Component rendererParam, AnimData animData, int trackIndex) => true;
            protected override float GetAnimDuration(Component rendererParam, string animName) => 2f;
            protected override float GetRendererAlpha(Component rendererParam) => Alpha;
            protected override void SetRendererAlpha(Component rendererParam, float alpha) => Alpha = alpha;
        }

        private VnActorAnimator Actor(out FakeAnimator animator)
        {
            _rig = new VnTestRig();
            var go = new GameObject("Actor");
            go.transform.SetParent(_rig.Manager.transform, false);
            go.SetActive(false);
            animator = go.AddComponent<FakeAnimator>();
            var actor = go.AddComponent<VnActorAnimator>();
            typeof(VnActorAnimator).GetField("actorAnimator", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(actor, animator);
            return actor;
        }

        [UnityTest]
        public IEnumerator ActorAppearsDuringFastForward_AnimationRunsAtRate()
        {
            var actor = Actor(out var animator);
            actor.OnVnPlaybackRateChanged(5f);   // 还没激活就先收到倍率，与加载处的顺序一致
            actor.ExecuteInit(Vector3.zero, Vector3.zero, Vector3.one, null);
            bool isDone = false;
            actor.PlayAnim("act", speed: 0.5f, onComplete: () => isDone = true);   // 2 秒 ÷ 0.5 ÷ 5 = 0.8 秒

            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(5f, animator.PlaybackRate);
            Assert.IsFalse(isDone, "还没播完就触发了完成回调");
            yield return new WaitForSeconds(0.35f);
            Assert.IsTrue(isDone, "播完了却没有回调");
        }

        [UnityTest]
        public IEnumerator RateChangedMidAnimation_CompletesOnTime_AndFadeFollows()
        {
            var actor = Actor(out var animator);
            actor.ExecuteInit(Vector3.zero, Vector3.zero, Vector3.one, null);
            yield return new WaitForSeconds(0.5f);
            bool isDone = false;
            actor.PlayAnim("act", onComplete: () => isDone = true);
            yield return new WaitForSeconds(1f);

            actor.OnVnPlaybackRateChanged(5f);   // 剩 1 秒，只要 0.2 秒
            yield return new WaitForSeconds(0.35f);
            Assert.IsTrue(isDone);

            actor.FadeOut();                     // 0.2 秒的淡出只要 0.04 秒
            yield return new WaitForSeconds(0.1f);
            Assert.AreEqual(0f, animator.Alpha, 0.001f);

            actor.OnVnPlaybackRateChanged(1f);
            Assert.AreEqual(1f, animator.PlaybackRate);
        }
    }
}
