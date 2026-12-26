using System.Collections;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>开播与收场：任何一步失败或重叠，都不能把玩家留在空对话框或黑屏上。</summary>
    public class VnStoryStartStopTests
    {
        private const float FadeTime = 0.6f;   // 对话框淡入淡出 0.5 秒，留一点余量

        private VnTestRig _rig;

        [SetUp]
        public void SetUp()
        {
            var gated = VnTestRig.Conversation(3, "Gated", VnTestRig.Line());
            gated.dialogueEntries[1].conditionsString = "false";
            _rig = new VnTestRig(
                VnTestRig.Conversation(1, "A", VnTestRig.Line(), VnTestRig.Line()),
                VnTestRig.Conversation(2, "B", VnTestRig.Line(), VnTestRig.Line()),
                gated);
        }

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private void AssertDialogueBoxGone()
        {
            Assert.AreEqual(0f, _rig.UiGroup.alpha, 0.001f, "对话框应已透明");
            Assert.IsFalse(_rig.UiGroup.blocksRaycasts, "对话框不应再挡点击");
        }

        // 简体中文系统上勾了「跟随系统语言」就是这个状态
        [UnityTest]
        public IEnumerator NullLanguage_FallsBackToDefault_AndAlertsWork()
        {
            _rig.Dispose();
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", VnTestRig.Line()));
            var table = ScriptableObject.CreateInstance<PixelCrushers.TextTable>();
            DialogueManager.displaySettings.localizationSettings.textTable = table;
            Localization.language = null;
            yield return null;

            Assert.AreEqual(string.Empty, Localization.language);
            Assert.DoesNotThrow(() => DialogueManager.ShowAlert("提示"));
            Object.Destroy(table);
        }

        [UnityTest]
        public IEnumerator StartFails_DialogueBoxIsWithdrawn_AndNextPlayWorks([Values("NoSuch", "Gated")] string conversation)
        {
            bool isFinished = false;
            _rig.Player.Play(conversation, () => isFinished = true);
            Assert.IsFalse(_rig.Player.IsPlaying);
            yield return new WaitForSeconds(FadeTime);

            AssertDialogueBoxGone();
            Assert.IsFalse(isFinished, "没播起来不触发播完回调");

            _rig.Player.Play("A");
            Assert.IsTrue(_rig.Player.IsPlaying);
            yield return new WaitForSeconds(FadeTime);
            Assert.AreEqual("A", VnTestRig.Playing);
            Assert.IsTrue(_rig.UiGroup.blocksRaycasts);
        }

        [UnityTest]
        public IEnumerator StartFails_WhileAnotherPlays_KeepsItsCallback()
        {
            int finishedA = 0;
            _rig.Manager.StartVnStory("A", () => finishedA++);
            yield return new WaitForSeconds(FadeTime);

            Assert.IsFalse(_rig.Manager.StartVnStory("B"));
            Assert.AreEqual("A", VnTestRig.Playing);

            _rig.Manager.StopVnStory();
            yield return new WaitForSeconds(FadeTime);
            Assert.AreEqual(1, finishedA);
        }

        [UnityTest]
        public IEnumerator IntroMask_DoesNotWaitForStoryThatNeverStarted()
        {
            _rig.UseScreenMask(timeout: 30f);
            bool isDone = false;
            _rig.Manager.PlayStoryIntroTransition(() => _rig.Player.Play("NoSuch"), () => isDone = true);
            yield return new WaitForSecondsRealtime(2f);

            Assert.IsTrue(isDone, "黑幕应当揭开，不等超时");
            Assert.AreEqual(0f, _rig.MaskGroup.alpha, 0.001f);
        }

        [UnityTest]
        public IEnumerator StartDuringFadeOut_FinishesOldThenPlaysNew()
        {
            int stopped = 0, finishedA = 0;
            _rig.Manager.StartVnStory("A", () => finishedA++);
            yield return new WaitForSeconds(FadeTime);
            _rig.Manager.StopVnStory(true, () => stopped++);
            yield return new WaitForSeconds(0.1f);

            Assert.IsTrue(_rig.Manager.StartVnStory("B"));
            Assert.AreEqual(1, stopped);
            Assert.AreEqual(1, finishedA);

            yield return new WaitForSeconds(FadeTime * 2f);
            Assert.AreEqual("B", VnTestRig.Playing);
            Assert.AreEqual(1f, _rig.UiGroup.alpha, 0.001f);
            Assert.IsTrue(_rig.UiGroup.blocksRaycasts);
            Assert.AreEqual(1, stopped, "收场回调只触发一次");
        }

        [UnityTest]
        public IEnumerator StopAgainDuringFadeOut_CallsBackOnlyWhenReallyStopped()
        {
            _rig.Manager.StartVnStory("A");
            yield return new WaitForSeconds(FadeTime);
            _rig.Manager.StopVnStory();
            yield return new WaitForSeconds(0.1f);

            float alphaAtCallback = -1f;
            bool isActiveAtCallback = true;
            _rig.Manager.StopVnStory(true, () =>
            {
                alphaAtCallback = _rig.UiGroup.alpha;
                isActiveAtCallback = VnTestRig.IsActive;
            });
            Assert.AreEqual(-1f, alphaAtCallback, "还在淡出，不应立刻回调");

            yield return new WaitForSeconds(FadeTime);
            Assert.AreEqual(0f, alphaAtCallback, 0.001f);
            Assert.IsFalse(isActiveAtCallback);
        }

        [UnityTest]
        public IEnumerator StopDuringFadeIn_DoesNotLeaveInvisibleBlocker()
        {
            _rig.Manager.StartVnStory("A");
            yield return new WaitForSeconds(0.2f);
            _rig.Manager.StopVnStory();
            yield return new WaitForSeconds(FadeTime * 2f);

            AssertDialogueBoxGone();
        }

        [UnityTest]
        public IEnumerator StartNextInFinishedCallback_Survives([Values] bool isStopped)
        {
            _rig.Manager.StartVnStory("A", () => _rig.Manager.StartVnStory("B"));
            yield return new WaitForSeconds(FadeTime);

            if (isStopped)
            {
                _rig.Manager.StopVnStory();
            }
            else
            {
                _rig.Continue();
                yield return null;
                _rig.Continue();
            }
            yield return new WaitForSeconds(FadeTime * 2f);

            Assert.AreEqual("B", VnTestRig.Playing);
            Assert.AreEqual(1, _rig.Manager.GetComponents<ConversationView>().Length, "不应留下没人管的会话视图");
            Assert.AreEqual(1f, _rig.UiGroup.alpha, 0.001f);
        }

        [UnityTest]
        public IEnumerator LeavingTemporarily_KeepsConversationAndFence()
        {
            _rig.Manager.SetConversationFence(new[] { "A" });
            _rig.Manager.StartVnStory("A");
            yield return new WaitForSeconds(FadeTime);
            _rig.Manager.StopVnStory(false);
            _rig.Manager.StopVnStory();   // 宿主物体随后停用，又触发一次普通停止
            yield return new WaitForSeconds(FadeTime);
            AssertDialogueBoxGone();
            Assert.AreEqual("A", VnTestRig.Playing);
            Assert.IsTrue(_rig.Manager.HasConversationFence);

            _rig.Manager.StartVnStory();
            yield return new WaitForSeconds(FadeTime);
            Assert.AreEqual("A", VnTestRig.Playing);
            Assert.AreEqual(1f, _rig.UiGroup.alpha, 0.001f);
        }

        [UnityTest]
        public IEnumerator AbortInFinishedCallback_CancelsStoppedCallback()
        {
            bool isStoppedCalled = false;
            _rig.Manager.StartVnStory("A", () => _rig.Manager.AbortVnStory());
            yield return new WaitForSeconds(FadeTime);
            _rig.Manager.StopVnStory(true, () => isStoppedCalled = true);
            yield return new WaitForSeconds(FadeTime);
            Assert.IsFalse(isStoppedCalled);
            Assert.IsFalse(VnTestRig.IsActive);
        }

        [UnityTest]
        public IEnumerator Sequence_StopsWhenOneSegmentFails()
        {
            int finished = 0;
            _rig.Player.PlaySequence(new[] { "A", "NoSuch", "B" }, () => finished++);
            yield return new WaitForSeconds(FadeTime);
            _rig.Continue();
            yield return null;
            _rig.Continue();
            yield return new WaitForSeconds(FadeTime * 2f);

            Assert.AreEqual(1, finished);
            Assert.IsFalse(_rig.Player.IsPlayingSequence);
            Assert.IsFalse(VnTestRig.IsActive);
            AssertDialogueBoxGone();
        }

        [UnityTest]
        public IEnumerator Sequence_BackgroundFadesOutTogetherWithDialogueBox()
        {
            _rig.Dispose();
            _rig = new VnTestRig(
                VnTestRig.Conversation(1, "A", VnTestRig.Line("Background", "bg1")),
                VnTestRig.Conversation(2, "B", VnTestRig.Line("Background", "bg1")));
            var texture = new Texture2D(4, 4);
            _rig.Assets.Available["bg1"] = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero);

            _rig.Player.PlaySequence(new[] { "A", "B" });
            yield return new WaitForSeconds(FadeTime);
            _rig.Continue();
            yield return new WaitForSeconds(FadeTime);
            Assert.AreEqual("B", VnTestRig.Playing);
            Assert.AreEqual(1f, _rig.Background.color.a, 0.001f);

            _rig.Manager.StopVnStory();
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(0f, _rig.Background.color.a, 0.001f, "背景 0.3 秒就该淡完，不能等对话框");
        }

        [UnityTest]
        public IEnumerator FenceSetDuringFadeOut_StillHolds()
        {
            _rig.Dispose();
            var a = VnTestRig.Conversation(1, "A", VnTestRig.Line());
            a.dialogueEntries[1].outgoingLinks.Add(new Link(1, 1, 2, 1));   // A 的末行直接链到 B
            _rig = new VnTestRig(a, VnTestRig.Conversation(2, "B", VnTestRig.Line(), VnTestRig.Line()));

            _rig.Manager.StartVnStory("B");
            yield return new WaitForSeconds(FadeTime);
            _rig.Manager.StopVnStory();
            yield return new WaitForSeconds(0.1f);
            _rig.Player.enabled = false;
            _rig.Player.enabled = true;
            _rig.Player.PlaySequence(new[] { "A" }, stopAtConversationBoundary: true);
            yield return new WaitForSeconds(FadeTime);
            Assert.IsTrue(_rig.Manager.HasConversationFence);

            _rig.Continue();
            yield return new WaitForSeconds(FadeTime * 2f);
            Assert.IsFalse(VnTestRig.IsActive, "越过边界应当停下");
            AssertDialogueBoxGone();
        }
    }
}
