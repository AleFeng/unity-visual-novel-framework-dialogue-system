using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>已读记录：读过的不丢，没读过的不误判，剧本更新后仍然成立。</summary>
    public class VnReadHistoryTests
    {
        private VnTestRig _rig;

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private static Conversation Lines(int id, string title, int count)
        {
            var lines = new string[count][];
            for (int i = 0; i < count; i++) lines[i] = VnTestRig.Line();
            return VnTestRig.Conversation(id, title, lines);
        }

        private void Rebuild(params Conversation[] conversations)
        {
            _rig?.Dispose();
            _rig = new VnTestRig(conversations);
        }

        /// <summary>播完整段并取存档。</summary>
        private IEnumerator PlayThrough(string conversation, bool skipStartEntryConditions = false)
        {
            _rig.Manager.StartVnStory(conversation, null, true, skipStartEntryConditions);
            for (int i = 0; i < 20 && VnTestRig.IsActive; i++)
            {
                yield return null;
                _rig.Continue();
            }
            Assert.IsFalse(VnTestRig.IsActive, "没有播完");
        }

        private bool IsRead(int conversation, int entry)
            => !_rig.Manager.ReadHistory.IsUnread(DialogueManager.masterDatabase.GetConversation(conversation).GetDialogueEntry(entry));

        [UnityTest]
        public IEnumerator LinkedConversation_SurvivesSaveAndLoad()
        {
            var a = Lines(1, "A", 1);
            a.dialogueEntries[1].outgoingLinks.Add(new Link(1, 1, 2, 1));
            Rebuild(a, Lines(2, "B", 2));

            yield return PlayThrough("A");
            var save = _rig.Manager.GetSaveData();
            _rig.Manager.ResetAll();
            Assert.IsFalse(IsRead(2, 1), "重置后应为未读");

            _rig.Manager.LoadSaveData(save);
            Assert.IsTrue(IsRead(1, 1));
            Assert.IsTrue(IsRead(2, 1), "跨会话链接进入的那段");
            Assert.IsTrue(IsRead(2, 2));
        }

        [UnityTest]
        public IEnumerator SkippedStartConditions_FirstLineIsRecorded()
        {
            Rebuild(Lines(1, "A", 2));
            yield return PlayThrough("A", skipStartEntryConditions: true);

            _rig.Manager.LoadSaveData(_rig.Manager.GetSaveData());
            Assert.IsTrue(IsRead(1, 1));
        }

        [UnityTest]
        public IEnumerator AppendedContent_KeepsOldRecords()
        {
            Rebuild(Lines(1, "A", 2));
            yield return PlayThrough("A");
            var save = _rig.Manager.GetSaveData();

            Rebuild(Lines(1, "A", 3), Lines(2, "New", 1));
            _rig.Manager.LoadSaveData(save);
            Assert.IsTrue(IsRead(1, 1));
            Assert.IsTrue(IsRead(1, 2));
            Assert.IsFalse(IsRead(1, 3), "追加的节点是未读");
            Assert.IsFalse(IsRead(2, 1), "追加的会话是未读");
        }

        [UnityTest]
        public IEnumerator RenumberedConversation_OnlyThatOneIsDropped()
        {
            Rebuild(Lines(1, "A", 1), Lines(2, "B", 1));
            yield return PlayThrough("A");
            yield return PlayThrough("B");
            var save = _rig.Manager.GetSaveData();

            Rebuild(Lines(1, "Other", 1), Lines(2, "B", 1));
            _rig.Manager.LoadSaveData(save);
            LogAssert.Expect(LogType.Warning, new Regex("标题与存档时不同"));
            Assert.IsFalse(IsRead(1, 1), "同 ID 换成了别的会话，不能算读过");
            Assert.IsTrue(IsRead(2, 1));
        }

        [UnityTest]
        public IEnumerator ConversationNotLoaded_IsWrittenBackUnchanged()
        {
            Rebuild(Lines(1, "Chapter1", 1), Lines(2, "Chapter2", 1));
            yield return PlayThrough("Chapter1");
            yield return PlayThrough("Chapter2");
            var save = _rig.Manager.GetSaveData();

            // 只加载了第一章时读档、再存档
            Rebuild(Lines(1, "Chapter1", 1));
            _rig.Manager.LoadSaveData(save);
            save = _rig.Manager.GetSaveData();

            Rebuild(Lines(1, "Chapter1", 1), Lines(2, "Chapter2", 1));
            _rig.Manager.LoadSaveData(save);
            Assert.IsTrue(IsRead(1, 1));
            Assert.IsTrue(IsRead(2, 1));
        }

        [UnityTest]
        public IEnumerator PlayerLineOnlyOffered_IsUnread()
        {
            var a = Lines(1, "A", 2);
            a.dialogueEntries[2].ActorID = 1;   // 第 2 行是玩家台词，播第 1 行时就会被标成「列出过」
            Rebuild(a);
            _rig.Manager.StartVnStory("A");
            yield return null;
            Assert.IsTrue(IsRead(1, 1));
            Assert.IsFalse(IsRead(1, 2));
        }

        [Test]
        public void CorruptedSave_IsTreatedAsUnread()
        {
            Rebuild(Lines(1, "A", 1));
            LogAssert.Expect(LogType.Warning, new Regex("已读记录解析失败"));
            _rig.Manager.LoadSaveData(new VnStorySaveData { readHistory = "AAECAwQ=" });
            Assert.IsFalse(IsRead(1, 1));
        }
    }
}
