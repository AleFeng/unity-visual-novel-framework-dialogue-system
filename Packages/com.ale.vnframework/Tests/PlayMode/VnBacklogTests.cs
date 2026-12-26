using System.Collections;
using System.Linq;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>对话历史：记哪些、不记哪些、何时清空。</summary>
    public class VnBacklogTests
    {
        private VnTestRig _rig;

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private VnBacklog Backlog => _rig.Manager.Backlog;
        private string[] Texts => Backlog.Entries.Select(e => e.Text).ToArray();

        [UnityTest]
        public IEnumerator Lines_AreRecordedInOrder_WithSpeakerAndVoice()
        {
            var a = VnTestRig.Conversation(1, "A",
                VnTestRig.Line("AudioVoice1", "v1|0.5|1.2", "AudioVoice2", "v2"), VnTestRig.Line(), VnTestRig.Line());
            a.dialogueEntries[2].DialogueText = "<color=red>红</color>\\.停顿<sprite=1>";
            a.dialogueEntries[3].DialogueText = "";
            _rig = new VnTestRig(a);
            _rig.Player.Play("A");
            yield return null;
            _rig.Continue();
            yield return null;
            _rig.Continue();
            yield return null;

            CollectionAssert.AreEqual(new[] { "A1", "<color=red>红</color>停顿<sprite=1>" }, Texts, "没有台词的第三行不该记");
            var first = Backlog.Entries[0];
            Assert.AreEqual("Npc", first.Speaker);
            Assert.AreEqual(1, first.ConversationId);
            Assert.AreEqual(1, first.EntryId);
            Assert.IsFalse(first.IsChoice);
            Assert.AreEqual(2, first.Voices.Count);
            Assert.AreEqual("v1", first.Voices[0].Key);
            Assert.AreEqual(0.5f, first.Voices[0].Volume);
            Assert.AreEqual(1.2f, first.Voices[0].Pitch);
            Assert.AreEqual(1f, first.Voices[1].Volume);
            Assert.IsEmpty(Backlog.Entries[1].Voices);
        }

        [UnityTest]
        public IEnumerator ChosenOption_IsMarked_AndOnlyThatOne()
        {
            _rig = new VnTestRig(VnTestRig.Choice(1, "A"));
            _rig.Player.Play("A");
            yield return null;
            _rig.Continue();
            yield return null;
            _rig.Choose(1);
            yield return null;
            _rig.Continue();
            yield return null;

            CollectionAssert.AreEqual(new[] { "A1", "A-Option2", "A-End" }, Texts);
            CollectionAssert.AreEqual(new[] { false, true, false }, Backlog.Entries.Select(e => e.IsChoice).ToArray());
        }

        [UnityTest]
        public IEnumerator LineOutsideFence_IsNotRecorded()
        {
            var a = VnTestRig.Conversation(1, "A", VnTestRig.Line());
            a.dialogueEntries[1].outgoingLinks.Add(new Link(1, 1, 2, 1));
            _rig = new VnTestRig(a, VnTestRig.Conversation(2, "B", VnTestRig.Line()));
            _rig.Player.PlaySequence(new[] { "A" }, stopAtConversationBoundary: true);
            yield return null;
            _rig.Continue();
            yield return null;
            CollectionAssert.AreEqual(new[] { "A1" }, Texts);
        }

        [UnityTest]
        public IEnumerator StaysAcrossStories_ClearedByAbortLoadAndNewGame()
        {
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", VnTestRig.Line()), VnTestRig.Conversation(2, "B", VnTestRig.Line()));
            _rig.Player.PlaySequence(new[] { "A", "B" });
            yield return null;
            _rig.Continue();
            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { "A1", "B1" }, Texts);

            var save = _rig.Manager.GetSaveData();
            _rig.Manager.AbortVnStory();
            Assert.IsEmpty(Backlog.Entries, "整局作废");

            foreach (var clear in new System.Action[] { () => _rig.Manager.LoadSaveData(save), () => _rig.Manager.LoadSaveData(null), _rig.Manager.ResetAll })
            {
                Backlog.Add(new VnBacklogEntry(1, 1, "", "旧", false, null));
                clear();
                Assert.IsEmpty(Backlog.Entries);
            }
        }

        [UnityTest]
        public IEnumerator OverCapacity_DropsOldest()
        {
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", VnTestRig.Line(), VnTestRig.Line(), VnTestRig.Line()));
            _rig.Set("backlogCapacity", 2);
            _rig.Player.Play("A");
            for (int i = 0; i < 2; i++)
            {
                yield return null;
                _rig.Continue();
            }
            yield return null;
            CollectionAssert.AreEqual(new[] { "A2", "A3" }, Texts);

            Backlog.Capacity = 1;
            CollectionAssert.AreEqual(new[] { "A3" }, Texts);
        }
    }
}
