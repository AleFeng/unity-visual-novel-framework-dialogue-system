using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>会话进出事件与结束原因：每段恰好报一次，被打断的不报读完。</summary>
    public class VnConversationEventTests
    {
        private const float FadeTime = 0.6f;

        private VnTestRig _rig;
        private readonly List<string> _log = new List<string>();

        [SetUp]
        public void SetUp()
        {
            _log.Clear();
            var a = VnTestRig.Conversation(1, "A", VnTestRig.Line(), VnTestRig.Line());
            a.dialogueEntries[2].outgoingLinks.Add(new Link(1, 2, 2, 1));   // A 的末句直接链到 B
            _rig = new VnTestRig(a, VnTestRig.Choice(4, "D"),
                VnTestRig.Conversation(2, "B", VnTestRig.Line(), VnTestRig.Line()),
                VnTestRig.Conversation(3, "C", VnTestRig.Line()));
            _rig.Manager.ConversationEntered += title => _log.Add("进 " + title);
            _rig.Manager.ConversationCompleted += title => _log.Add("完 " + title);
            _rig.Manager.StoryEnded += reason => _log.Add("停 " + reason);
        }

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private void Continue(int times)
        {
            for (int i = 0; i < times; i++) _rig.Continue();
        }

        [UnityTest]
        public IEnumerator FlowsThroughLink_ReportsEachConversationOnce()
        {
            EVnStoryEndReason reasonInCallback = EVnStoryEndReason.None;
            _rig.Player.Play("A", () => { reasonInCallback = _rig.Manager.LastEndReason; _log.Add("回调"); });
            Continue(4);
            CollectionAssert.AreEqual(new[] { "进 A", "完 A", "进 B", "回调", "完 B" }, _log);
            Assert.AreEqual(EVnStoryEndReason.Finished, reasonInCallback);

            yield return new WaitForSeconds(FadeTime);
            Assert.AreEqual("停 Finished", _log[_log.Count - 1]);
            Assert.AreEqual(6, _log.Count);
        }

        [UnityTest]
        public IEnumerator Stopped_IsNotCompleted([Values] bool isAborted)
        {
            _rig.Player.Play("A");
            yield return new WaitForSeconds(FadeTime);
            if (isAborted) _rig.Manager.AbortVnStory();
            else _rig.Manager.StopVnStory();
            yield return new WaitForSeconds(FadeTime);
            CollectionAssert.AreEqual(new[] { "进 A", isAborted ? "停 Aborted" : "停 Stopped" }, _log);

            _rig.Manager.AbortVnStory();
            Assert.AreEqual(2, _log.Count, "没有演出时不再报");
        }

        [UnityTest]
        public IEnumerator StoppedFromOutside_IsReportedAsStopped()
        {
            _rig.Player.Play("A");
            DialogueManager.StopConversation();   // 没有经过本框架
            yield return new WaitForSeconds(FadeTime);
            CollectionAssert.AreEqual(new[] { "进 A", "停 Stopped" }, _log);
        }

        [UnityTest]
        public IEnumerator Fence_CompletesTheLastOne_WithoutEnteringTheNext([Values] bool isRule)
        {
            EVnStoryEndReason reasonInCallback = EVnStoryEndReason.None;
            if (isRule) _rig.Manager.SetConversationFenceRule(title => title != "B");
            else _rig.Manager.SetConversationFence(new[] { "A" });
            Assert.IsTrue(_rig.Manager.HasConversationFence);
            _rig.Manager.StartVnStory("A", () => reasonInCallback = _rig.Manager.LastEndReason);
            Continue(2);
            yield return new WaitForSeconds(FadeTime);
            CollectionAssert.AreEqual(new[] { "进 A", "完 A", "停 Fenced" }, _log);
            Assert.AreEqual(EVnStoryEndReason.Fenced, reasonInCallback);
            Assert.IsFalse(_rig.Manager.HasConversationFence, "收场后围栏自动撤销");
        }

        [UnityTest]
        public IEnumerator FencedWhileFadingOut_KeepsStoppedReason()
        {
            _rig.Manager.SetConversationFenceRule(title => title != "B");
            _rig.Manager.StartVnStory("A");
            yield return new WaitForSeconds(FadeTime);
            _rig.Manager.StopVnStory();
            Continue(2);
            yield return new WaitForSeconds(FadeTime);
            Assert.AreEqual("停 Stopped", _log[_log.Count - 1]);
        }

        [UnityTest]
        public IEnumerator LeavingTemporarily_ReportsNothing_AndGoesOn()
        {
            _rig.Player.Play("A");
            yield return new WaitForSeconds(FadeTime);
            _rig.Manager.StopVnStory(false);
            yield return new WaitForSeconds(FadeTime);
            CollectionAssert.AreEqual(new[] { "进 A" }, _log);

            _rig.Manager.StartVnStory();
            Continue(2);
            CollectionAssert.AreEqual(new[] { "进 A", "完 A", "进 B" }, _log);
        }

        [UnityTest]
        public IEnumerator Sequence_EndsOnce()
        {
            _rig.Player.PlaySequence(new[] { "B", "C" });
            Continue(2);
            yield return null;
            yield return null;
            Continue(1);
            yield return new WaitForSeconds(FadeTime);
            CollectionAssert.AreEqual(new[] { "进 B", "完 B", "进 C", "完 C", "停 Finished" }, _log);
        }

        [UnityTest]
        public IEnumerator FailedStart_ReportsNothing()
        {
            LogAssert.Expect(LogType.Warning, new Regex("'没有这段' 没有播起来"));
            _rig.Player.Play("没有这段");
            yield return new WaitForSeconds(FadeTime);
            Assert.IsEmpty(_log);
        }

        [UnityTest]
        public IEnumerator HandlerThrows_StoryStillEnds()
        {
            _rig.Manager.ConversationCompleted += _ => throw new System.InvalidOperationException("宿主的错");
            _rig.Manager.StoryEnded += _ => throw new System.InvalidOperationException("宿主的错");
            _rig.Player.Play("C");
            for (int i = 0; i < 2; i++) LogAssert.Expect(LogType.Exception, new Regex("宿主的错"));
            Continue(1);
            yield return new WaitForSeconds(FadeTime);
            Assert.IsFalse(VnTestRig.IsActive);
            Assert.AreEqual(0f, _rig.UiGroup.alpha, 0.001f);
        }

        [UnityTest]
        public IEnumerator PlayingAnotherInTheEvents_Works([Values] bool isStoryEnded)
        {
            bool isStarted = false;
            void PlayC() { if (!isStarted) { isStarted = true; _rig.Manager.StartVnStory("C"); } }
            if (isStoryEnded) _rig.Manager.StoryEnded += _ => PlayC();
            else _rig.Manager.ConversationCompleted += _ => PlayC();
            _rig.Manager.StartVnStory("B");
            Continue(2);
            yield return new WaitForSeconds(FadeTime * 2f);
            Assert.AreEqual("C", VnTestRig.Playing);
            Assert.AreEqual(1f, _rig.UiGroup.alpha, 0.001f, "新的一场不应被上一场的收场带走");
        }

        [UnityTest]
        public IEnumerator PlayingAnotherAfterStop_KeepsBothCallbacks([Values("B", "C")] string next)
        {
            int first = 0, second = 0;
            bool isStarted = false;
            _rig.Manager.StoryEnded += _ =>
            {
                if (isStarted) return;
                isStarted = true;
                _rig.Manager.StartVnStory(next, () => second++);
            };
            _rig.Manager.StartVnStory("B", () => first++);
            yield return new WaitForSeconds(FadeTime);
            _rig.Manager.StopVnStory();
            yield return new WaitForSeconds(FadeTime);
            Assert.AreEqual(next, VnTestRig.Playing);
            Assert.AreEqual(1, first, "上一场的回调不应被顶掉");
            Assert.AreEqual(0, second, "新一场刚开播，不应被当场兑现");

            Continue(2);
            yield return new WaitForSeconds(FadeTime * 2f);
            Assert.AreEqual(1, first);
            Assert.AreEqual(1, second);
            Assert.AreEqual(0f, _rig.UiGroup.alpha, 0.001f, "新一场播完照常收场");
        }

        [UnityTest]
        public IEnumerator CancelledChoice_IsNotCompleted()
        {
            _rig.Player.Play("D");
            yield return null;
            Continue(1);
            DialogueManager.instance.conversationController.GotoState(null);   // 选项上按取消键走的就是这里
            yield return new WaitForSeconds(FadeTime);
            CollectionAssert.AreEqual(new[] { "进 D", "停 Stopped" }, _log);
        }

        [UnityTest]
        public IEnumerator FencedLine_IsNeverShown_EvenWhenAnotherStartsAtOnce([Values] bool isNextStarted)
        {
            if (isNextStarted) _rig.Manager.ConversationCompleted += title => { if (title == "A") _rig.Manager.StartVnStory("C"); };
            _rig.Manager.SetConversationFence(new[] { "A" });
            _rig.Manager.StartVnStory("A");
            yield return new WaitForSeconds(FadeTime);
            Continue(2);
            CollectionAssert.AreEqual(isNextStarted ? new[] { "A1", "A2", "C1" } : new[] { "A1", "A2" }, _rig.Ui.Shown);
            yield return new WaitForSeconds(FadeTime);
            Assert.AreEqual(isNextStarted ? "C" : null, VnTestRig.Playing);
            Assert.IsTrue(_rig.Manager.ReadHistory.IsUnread(DialogueManager.masterDatabase.GetConversation(2).GetDialogueEntry(2)), "围栏外不应继续往下走");
        }

        [UnityTest]
        public IEnumerator LeftTemporarily_ThenFinishedInBackground_StillEnds()
        {
            _rig.Manager.SetConversationFenceRule(title => title != "B");
            _rig.Manager.StartVnStory("C");
            yield return new WaitForSeconds(FadeTime);
            _rig.Manager.StopVnStory(false);
            yield return new WaitForSeconds(FadeTime);
            Continue(1);
            CollectionAssert.AreEqual(new[] { "进 C", "停 Finished", "完 C" }, _log);
            Assert.IsFalse(_rig.Manager.HasConversationFence);
        }

        [UnityTest]
        public IEnumerator SequenceStoppedBetweenSegments_IsReportedAsStopped()
        {
            _rig.Player.PlaySequence(new[] { "B", "C" });
            yield return new WaitForSeconds(FadeTime);
            Continue(2);
            _rig.Player.Stop();   // 第二段要等一帧才开播
            yield return new WaitForSeconds(FadeTime);
            CollectionAssert.AreEqual(new[] { "进 B", "完 B", "停 Stopped" }, _log);
        }
    }
}
