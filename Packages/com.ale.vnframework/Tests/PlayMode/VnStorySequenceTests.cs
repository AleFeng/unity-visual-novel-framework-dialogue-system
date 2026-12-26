using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>连播：登记、推进与中止的每个时机都不跳段、不挂起，整队回调恰好一次。</summary>
    public class VnStorySequenceTests
    {
        private VnTestRig _rig;
        private int _finished;

        [SetUp]
        public void SetUp()
        {
            _finished = 0;
            _rig = new VnTestRig(
                VnTestRig.Conversation(1, "A", VnTestRig.Line()),
                VnTestRig.Conversation(2, "B", VnTestRig.Line()),
                VnTestRig.Conversation(3, "C", VnTestRig.Line()));
        }

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private static void ExpectRejection() => LogAssert.Expect(LogType.Warning, new Regex("忽略播放"));

        /// <summary>点完当前这段，等到下一段开播。</summary>
        private IEnumerator NextSegment()
        {
            yield return null;
            _rig.Continue();
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayedInOrder_AfterStop()
        {
            _rig.Player.Play("A");
            yield return null;
            _rig.Player.Stop();
            yield return new WaitForSeconds(0.6f);

            _rig.Player.PlaySequence(new[] { "B", "", "C" }, () => _finished++);
            Assert.AreEqual("B", VnTestRig.Playing);
            yield return NextSegment();
            Assert.AreEqual("C", VnTestRig.Playing);
            yield return NextSegment();
            Assert.IsNull(VnTestRig.Playing);
            Assert.AreEqual(1, _finished);
            Assert.IsFalse(_rig.Player.IsPlayingSequence);
        }

        [UnityTest]
        public IEnumerator SequenceRequestedWhilePlaying_IsRejected()
        {
            _rig.Player.Play("A");
            yield return null;
            ExpectRejection();
            _rig.Player.PlaySequence(new[] { "B", "C" });
            Assert.IsFalse(_rig.Player.IsPlayingSequence);

            yield return NextSegment();
            Assert.IsNull(VnTestRig.Playing);
            Assert.IsFalse(_rig.Player.IsPlaying);
        }

        [UnityTest]
        public IEnumerator RequestDuringSequence_KeepsQueueAndFence([Values] bool isSequence)
        {
            _rig.Player.PlaySequence(new[] { "A", "B" }, () => _finished++, stopAtConversationBoundary: true);
            yield return null;
            ExpectRejection();
            if (isSequence) _rig.Player.PlaySequence(new[] { "C" });
            else _rig.Player.Play("C");
            Assert.IsTrue(_rig.Manager.HasConversationFence);

            yield return NextSegment();
            Assert.AreEqual("B", VnTestRig.Playing);
            yield return NextSegment();
            Assert.AreEqual(1, _finished);
        }

        [UnityTest]
        public IEnumerator StoppedBetweenSegments_WithdrawsAndCallsBackOnce([Values] bool isDisabled)
        {
            // 宿主在「播完一段」的事件里关界面，正好落在两段之间
            _rig.Player.OnPlayEnded.AddListener(() =>
            {
                if (isDisabled) _rig.Player.enabled = false;
                else _rig.Player.Stop();
            });
            _rig.Player.PlaySequence(new[] { "A", "B" }, () => _finished++);
            yield return new WaitForSeconds(0.6f);
            _rig.Continue();
            yield return new WaitForSeconds(0.8f);

            Assert.IsNull(VnTestRig.Playing);
            Assert.AreEqual(1, _finished);
            Assert.AreEqual(0f, _rig.UiGroup.alpha, 0.001f);
            Assert.IsFalse(_rig.UiGroup.blocksRaycasts);
        }
    }
}
