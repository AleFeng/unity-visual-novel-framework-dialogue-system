using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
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

        public enum ERequest { Play, FencedSequence, LongSequence }

        // Dialogue System 默认不打断进行中的对话，所以甲在播时乙必定播不起来
        [UnityTest]
        public IEnumerator FailedRequestFromAnotherPlayer_LeavesTheRunningStoryAlone([Values] ERequest request)
        {
            _rig.Dispose();
            var a = VnTestRig.Conversation(1, "A", VnTestRig.Line(), VnTestRig.Line());
            a.dialogueEntries[2].outgoingLinks.Add(new Link(1, 2, 2, 1));
            _rig = new VnTestRig(a, VnTestRig.Conversation(2, "B", VnTestRig.Line()), VnTestRig.Conversation(3, "C", VnTestRig.Line()));
            _rig.Player.PlaySequence(new[] { "A" }, () => _finished++, stopAtConversationBoundary: true);
            yield return new WaitForSeconds(0.6f);

            var other = new GameObject("OtherPlayer").AddComponent<VnStoryPlayer>();
            other.transform.SetParent(_rig.Player.transform);
            LogAssert.Expect(LogType.Warning, new Regex("'C' 没有播起来"));
            if (request == ERequest.Play) other.Play("C");
            else if (request == ERequest.FencedSequence) other.PlaySequence(new[] { "C" }, stopAtConversationBoundary: true);
            else other.PlaySequence(new[] { "C", "B" });
            Assert.IsFalse(other.IsPlaying);

            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual("A", VnTestRig.Playing);
            Assert.AreEqual(1f, _rig.UiGroup.alpha, 0.001f, "正在播的剧情不该被收掉");
            _rig.Continue();
            yield return null;
            Assert.AreEqual("A", VnTestRig.Playing, "A 自己的第二句应照常播");
            _rig.Continue();
            yield return new WaitForSeconds(0.6f);
            Assert.IsNull(VnTestRig.Playing, "应停在 A 的边界");
            Assert.AreEqual(2, _rig.Manager.Backlog.Entries.Count, "A 的两句都播，B 的首句不播");
            Assert.AreEqual(1, _finished);
        }

        [UnityTest]
        public IEnumerator FailedStart_FadesTheOldStageInsteadOfDroppingIt()
        {
            _rig.Dispose();
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", VnTestRig.Line("AudioBGM1", "bgm1")));
            _rig.Player.Play("A", null, autoStopOnFinished: false);
            yield return new WaitForSeconds(0.6f);
            _rig.Continue();
            yield return null;
            LogAssert.Expect(LogType.Warning, new Regex("'没有这段' 没有播起来"));
            _rig.Player.Play("没有这段");
            Assert.AreEqual("bgm1", _rig.Audio.Channels["AudioBGM1"], "淡出走完之前，场上的东西要留着");
            yield return new WaitForSeconds(0.7f);
            Assert.IsEmpty(_rig.Audio.Channels);
        }

        [UnityTest]
        public IEnumerator FailedStart_LeavesNoFence()
        {
            LogAssert.Expect(LogType.Warning, new Regex("'没有这段' 没有播起来"));
            _rig.Player.PlaySequence(new[] { "没有这段" }, stopAtConversationBoundary: true);
            Assert.IsFalse(_rig.Manager.HasConversationFence);
            yield return null;
        }

        [UnityTest]
        public IEnumerator StopThenPlayAtOnce_Works()
        {
            _rig.Player.Play("A", () => _finished++);
            yield return new WaitForSeconds(0.6f);
            _rig.Player.Stop();
            _rig.Player.Play("B");
            Assert.AreEqual("B", VnTestRig.Playing);
            Assert.AreEqual(1, _finished);

            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual("B", VnTestRig.Playing);
            Assert.AreEqual(1f, _rig.UiGroup.alpha, 0.001f);
        }

        [UnityTest]
        public IEnumerator NewSequenceDuringOldFadeOut_DoesNotInheritOldCallback()
        {
            int finishedNew = 0;
            _rig.Player.PlaySequence(new[] { "A", "B" }, () => _finished++);
            yield return new WaitForSeconds(0.6f);
            _rig.Player.enabled = false;   // 默认停用即收场，淡出 0.5 秒
            yield return new WaitForSeconds(0.1f);
            _rig.Player.enabled = true;
            _rig.Player.PlaySequence(new[] { "C", "B" }, () => finishedNew++);

            Assert.AreEqual(1, _finished, "旧队的回调归旧队");
            Assert.AreEqual("C", VnTestRig.Playing);
            yield return NextSegment();
            Assert.AreEqual("B", VnTestRig.Playing);
            yield return NextSegment();
            Assert.AreEqual(1, finishedNew);
            Assert.IsFalse(_rig.Player.IsPlaying);
        }

        [UnityTest]
        public IEnumerator PlayNextInPlayEndedEvent_Survives([Values] bool isStopped)
        {
            bool isChained = false;
            _rig.Player.OnPlayEnded.AddListener(() =>
            {
                if (isChained) return;
                isChained = true;
                _rig.Player.Play("B");
            });
            _rig.Player.Play("A", () => _finished++);
            yield return new WaitForSeconds(0.6f);
            if (isStopped) _rig.Player.Stop();
            else _rig.Continue();
            yield return new WaitForSeconds(1.2f);

            Assert.AreEqual("B", VnTestRig.Playing);
            Assert.AreEqual(1, _finished);
            Assert.IsTrue(_rig.Player.IsPlaying);
            Assert.AreEqual(1f, _rig.UiGroup.alpha, 0.001f);
        }

        [UnityTest]
        public IEnumerator Aborted_DropsTheRestOfTheQueue([Values] bool isBetweenSegments)
        {
            _rig.Player.PlaySequence(new[] { "A", "B" }, () => _finished++);
            yield return null;
            if (isBetweenSegments) _rig.Continue();
            _rig.Manager.AbortVnStory();
            Assert.IsFalse(_rig.Player.IsPlayingSequence);
            yield return null;
            yield return null;

            Assert.IsNull(VnTestRig.Playing);
            Assert.AreEqual(0, _finished, "作废的回调不兑现");
            _rig.Player.Play("C");
            Assert.AreEqual("C", VnTestRig.Playing);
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
