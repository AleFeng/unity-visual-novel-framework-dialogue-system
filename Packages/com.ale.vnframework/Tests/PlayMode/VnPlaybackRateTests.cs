using System.Collections;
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
    }
}
