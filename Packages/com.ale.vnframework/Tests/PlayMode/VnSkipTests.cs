using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>跳到下一个选项：停在哪、途中的声音、停下时的舞台，以及怎么取消。</summary>
    public class VnSkipTests
    {
        private const int LineCount = 12;

        private VnTestRig _rig;
        private VnPlaybackController _playback;
        private GameObject _hero;
        private GameObject _other;

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_hero);
            Object.DestroyImmediate(_other);
            _rig.Dispose();
        }

        /// <summary>十二句直线台词，最后一句后面是两个选项。</summary>
        private void Build()
        {
            var lines = new string[LineCount + 3][];
            for (int i = 0; i < lines.Length; i++) lines[i] = VnTestRig.Line();
            lines[1] = VnTestRig.Line("Actor1Prefab", "hero", "Actor1Pos", "1|2|3", "AudioBGM1", "bgm1", "AudioAmbient1", "wind");
            lines[3] = VnTestRig.Line("Actor1Pos", "4", "AudioVoice1", "voice4", "AudioSFX1", "sfx4");
            lines[5] = VnTestRig.Line("Actor1Prefab", "other", "Actor1Pos", "|7");
            lines[7] = VnTestRig.Line("AudioBGM1", "bgm2", "AudioVoice1", "voice8");
            lines[9] = VnTestRig.Line("AudioAmbient1", "");
            var conversation = VnTestRig.Conversation(1, "A", lines);
            var entries = conversation.dialogueEntries;
            for (int i = LineCount; i <= LineCount + 2; i++) entries[i].outgoingLinks.Clear();
            for (int i = LineCount + 1; i <= LineCount + 2; i++)
            {
                entries[i].ActorID = 1;
                entries[i].ConversantID = 2;
                entries[LineCount].outgoingLinks.Add(new Link(1, LineCount, 1, i));
                entries[i].outgoingLinks.Add(new Link(1, i, 1, LineCount + 3));
            }

            _rig = new VnTestRig(conversation);
            _hero = new GameObject("hero");
            _other = new GameObject("other");
            _rig.Assets.Available["hero"] = _hero;
            _rig.Assets.Available["other"] = _other;
            _playback = _rig.Manager.gameObject.AddComponent<VnPlaybackController>();
            _playback.StopOnUnread = false;
        }

        private int CurrentLine => DialogueManager.currentConversationState.subtitle.dialogueEntry.id;

        private Transform Actor => _rig.Manager.transform.Cast<Transform>().LastOrDefault(t => t.name.EndsWith("(Clone)"));

        private IEnumerator SkipUntilStopped()
        {
            _playback.SkipToNextChoice();
            Assert.IsTrue(_playback.IsSkipping);
            for (int i = 0; i < 60 && _playback.IsSkipping; i++) yield return null;
            Assert.IsFalse(_playback.IsSkipping, "没有停下");
        }

        [UnityTest]
        public IEnumerator Skip_StopsAtChoice_WithTheRightStageAndSound()
        {
            Build();
            _rig.Player.Play("A");
            yield return null;
            int startFrame = Time.frameCount;
            yield return SkipUntilStopped();

            Assert.LessOrEqual(Time.frameCount - startFrame, LineCount + 4, "约每帧一句");
            Assert.AreEqual(LineCount, CurrentLine);
            Assert.AreEqual(2, DialogueManager.currentConversationState.pcResponses.Length);
            Assert.AreEqual(LineCount, _rig.Manager.Backlog.Entries.Count, "每一句都走到，历史不缺");
            Assert.IsFalse(_playback.IsFastForwarding);
            Assert.AreEqual(1f, VnPlaybackRate.Playback);

            Assert.IsTrue(Actor.name.StartsWith("other"));
            Assert.AreEqual(7f, Actor.position.y);
            Assert.AreEqual("bgm2", _rig.Audio.Channels["AudioBGM1"]);
            Assert.IsFalse(_rig.Audio.Channels.ContainsKey("AudioAmbient1"));
            Assert.IsFalse(_rig.Audio.Calls.Any(c => c.StartsWith("play ")), "途中不放音效与语音");

            _rig.Choose(1);
            yield return null;
            Assert.AreEqual(LineCount + 2, _rig.Manager.Backlog.Entries.Single(e => e.IsChoice).EntryId, "停下后选项照常可选");
        }

        [UnityTest]
        public IEnumerator Skip_StopsAtUnreadLine_AndPlaysItsVoice()
        {
            Build();
            _playback.StopOnUnread = true;
            _rig.Player.Play("A");
            yield return null;
            // 前三句读过，第四句没读过
            for (int id = 2; id <= 3; id++) DialogueLua.MarkDialogueEntryDisplayed(DialogueManager.masterDatabase.GetConversation(1).GetDialogueEntry(id));
            yield return SkipUntilStopped();

            Assert.AreEqual(4, CurrentLine);
            Assert.AreEqual(EVnFastForwardState.Off, _playback.FastForwardState, "没有人按着，不该停在「等松手」");
            CollectionAssert.IsSubsetOf(new[] { "play voice4", "play sfx4" }, _rig.Audio.Calls);
        }

        public enum EStopBy { Cancel, HoldAndRelease, Pause, Abort, Stop, LeaveForNow, OutroTransition }

        private void StopBy(EStopBy by)
        {
            switch (by)
            {
                case EStopBy.Cancel: _playback.CancelSkip(); break;
                case EStopBy.HoldAndRelease: _playback.BeginFastForward(); Assert.IsTrue(_playback.IsFastForwarding); _playback.EndFastForward(); break;
                case EStopBy.Pause: _rig.Manager.Pause(); _rig.Manager.Resume(); break;
                case EStopBy.Abort: _rig.Manager.AbortVnStory(); break;
                case EStopBy.Stop: _rig.Manager.StopVnStory(); break;
                case EStopBy.LeaveForNow: _rig.Manager.StopVnStory(false); break;
                case EStopBy.OutroTransition: _rig.Manager.PlayStoryOutroTransition(null); break;
            }
        }

        [UnityTest]
        public IEnumerator Skip_CanBeStoppedMidway([Values] EStopBy by)
        {
            Build();
            _rig.UseScreenMask(2f);
            _rig.Player.Play("A");
            yield return null;
            _playback.SkipToNextChoice();
            yield return null;
            yield return null;
            StopBy(by);
            Assert.IsFalse(_playback.IsSkipping);
            Assert.AreEqual(1f, VnPlaybackRate.Playback);
            int recorded = _rig.Manager.Backlog.Entries.Count;
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(recorded, _rig.Manager.Backlog.Entries.Count, "停下后不再自己往下走");
        }

        // 越界的那一句已经被 Dialogue System 走到，但它后面的不能再执行
        [UnityTest]
        public IEnumerator Skip_IntoFence_RunsNothingBeyondTheFirstLine()
        {
            var a = VnTestRig.Conversation(1, "A", VnTestRig.Line(), VnTestRig.Line());
            a.dialogueEntries[2].outgoingLinks.Add(new Link(1, 2, 2, 1));
            _rig = new VnTestRig(a, VnTestRig.Conversation(2, "B", VnTestRig.Line(), VnTestRig.Line(), VnTestRig.Line(), VnTestRig.Line()));
            _playback = _rig.Manager.gameObject.AddComponent<VnPlaybackController>();
            _playback.StopOnUnread = false;
            _rig.Player.PlaySequence(new[] { "A" }, stopAtConversationBoundary: true);
            yield return new WaitForSeconds(0.6f);
            _playback.SkipToNextChoice();
            yield return new WaitForSeconds(0.8f);

            Assert.IsNull(VnTestRig.Playing);
            var beyond = DialogueManager.masterDatabase.GetConversation(2).GetDialogueEntry(2);
            Assert.IsTrue(_rig.Manager.ReadHistory.IsUnread(beyond), "围栏外的第二句不该被走到");
        }

        [UnityTest]
        public IEnumerator Skip_WaitsForLoading()
        {
            Build();
            _rig.Assets.IsManual = true;
            _rig.Player.Play("A");
            yield return null;
            _playback.SkipToNextChoice();
            for (int i = 0; i < 6; i++) yield return null;
            Assert.AreEqual(2, CurrentLine, "第二句的角色还在加载");
            _rig.Assets.IsManual = false;
            _rig.Assets.CompletePending();
            for (int i = 0; i < 30 && _playback.IsSkipping; i++) yield return null;
            Assert.AreEqual(LineCount, CurrentLine);
        }

        /// <summary>A、B、C 三段各三句，另有一段单独的 X。</summary>
        private void BuildSequence(List<string> completed)
        {
            var conversations = new List<Conversation>();
            for (int id = 1; id <= 3; id++)
                conversations.Add(VnTestRig.Conversation(id, "ABC".Substring(id - 1, 1), VnTestRig.Line(),
                    VnTestRig.Line("AudioVoice1", "voice" + id), VnTestRig.Line()));
            conversations.Add(VnTestRig.Conversation(4, "X", VnTestRig.Line()));
            _rig = new VnTestRig(conversations.ToArray());
            _playback = _rig.Manager.gameObject.AddComponent<VnPlaybackController>();
            _playback.StopOnUnread = true;
            _rig.Manager.ConversationCompleted += completed.Add;
        }

        [UnityTest]
        public IEnumerator SkipStory_GoesThroughWholeSequence_EvenUnread()
        {
            var completed = new List<string>();
            BuildSequence(completed);
            _rig.Player.PlaySequence(new[] { "A", "B", "C" });
            yield return null;
            _playback.SkipStory();
            Assert.IsTrue(_playback.IsSkippingStory);
            for (int i = 0; i < 60 && _playback.IsSkippingStory; i++) yield return null;

            Assert.IsFalse(_playback.IsSkippingStory);
            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, completed);
            Assert.IsTrue(_playback.StopOnUnread, "玩家的设置不应被改动");
            Assert.AreEqual(1f, VnPlaybackRate.Playback);
            Assert.IsFalse(_rig.Audio.Calls.Any(c => c.StartsWith("play ")), "途中不放语音");

            yield return new WaitForSeconds(0.6f);
            _rig.Player.Play("A");
            yield return null;
            yield return null;
            Assert.IsFalse(_playback.IsSkippingStory, "下次开播不应自己接着跳");
        }

        [UnityTest]
        public IEnumerator SkipStory_PassesConversationFences_OfTheSequence()
        {
            var completed = new List<string>();
            BuildSequence(completed);
            foreach (var c in DialogueManager.masterDatabase.conversations.Where(c => c.id < 4))
                c.dialogueEntries[3].outgoingLinks.Add(new Link(c.id, 3, 4, 1));
            _rig.Player.PlaySequence(new[] { "A", "B" }, stopAtConversationBoundary: true);
            yield return new WaitForSeconds(0.6f);
            _playback.SkipStory();
            yield return new WaitForSeconds(1.6f);   // 每段撞上边界都要淡出半秒
            CollectionAssert.AreEqual(new[] { "A", "B" }, completed);
            Assert.IsFalse(_playback.IsSkippingStory);
            Assert.IsFalse(VnTestRig.IsActive);
        }

        [UnityTest]
        public IEnumerator SkipStory_StopsAtChoice_AndDoesNotGoOnByItself()
        {
            Build();
            _playback.StopOnUnread = true;
            _rig.Player.Play("A");
            yield return null;
            _playback.SkipStory();
            for (int i = 0; i < 60 && _playback.IsSkippingStory; i++) yield return null;
            Assert.AreEqual(LineCount, CurrentLine);
            Assert.IsTrue(_playback.IsResponseMenuOpen);

            _rig.Choose(1);
            yield return null;
            Assert.IsFalse(_playback.IsResponseMenuOpen);
            Assert.IsTrue(VnTestRig.IsActive);
            int recorded = _rig.Manager.Backlog.Entries.Count;
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(recorded, _rig.Manager.Backlog.Entries.Count);
            Assert.IsFalse(_playback.IsSkippingStory);
        }

        [UnityTest]
        public IEnumerator SkipStory_CanBeStoppedMidway([Values] EStopBy by)
        {
            var completed = new List<string>();
            BuildSequence(completed);
            _rig.UseScreenMask(2f);
            _rig.Player.PlaySequence(new[] { "A", "B", "C" });
            yield return null;
            _playback.SkipStory();
            yield return null;
            yield return null;
            StopBy(by);
            Assert.IsFalse(_playback.IsSkippingStory);
            Assert.AreEqual(1f, VnPlaybackRate.Playback);
            int recorded = _rig.Manager.Backlog.Entries.Count;
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(recorded, _rig.Manager.Backlog.Entries.Count, "停下后不再自己往下走");
        }

        [UnityTest]
        public IEnumerator SkipStory_EndsWithTheConversation_EvenWithoutClosing([Values] bool isStartedByFramework)
        {
            BuildSequence(new List<string>());
            if (isStartedByFramework) _rig.Manager.StartVnStory("A", null, false);
            else DialogueManager.StartConversation("A");
            yield return null;
            _playback.SkipStory();
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsFalse(VnTestRig.IsActive);
            Assert.IsFalse(_playback.IsSkippingStory, "否则之后不相干的剧情会自己开始跳");
        }

        [UnityTest]
        public IEnumerator SkipStory_GoesOn_WhenHostStartsTheNextInTheCallback()
        {
            var completed = new List<string>();
            BuildSequence(completed);
            _rig.Manager.StartVnStory("A", () => _rig.Manager.StartVnStory("B"));
            yield return null;
            _playback.SkipStory();
            for (int i = 0; i < 40 && _playback.IsSkippingStory; i++) yield return null;
            CollectionAssert.AreEqual(new[] { "A", "B" }, completed);
        }

        [UnityTest]
        public IEnumerator Skip_DoesNothing_WithoutStoryOrAtChoice()
        {
            Build();
            _playback.SkipToNextChoice();
            Assert.IsFalse(_playback.IsSkipping);
            _rig.Player.Play("A");
            yield return null;
            yield return SkipUntilStopped();
            _playback.SkipToNextChoice();
            Assert.IsFalse(_playback.IsSkipping, "选项已经弹出");
        }
    }
}
