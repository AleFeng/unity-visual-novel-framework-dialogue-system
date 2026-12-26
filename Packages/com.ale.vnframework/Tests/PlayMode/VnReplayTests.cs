using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>剧情回放：看完、中途退出、途中存档，都不留下痕迹。</summary>
    public class VnReplayTests
    {
        private const float FadeTime = 0.6f;

        private VnTestRig _rig;
        private int _events;

        [SetUp]
        public void SetUp()
        {
            _events = 0;
            var a = VnTestRig.Conversation(1, "A", VnTestRig.Line(), VnTestRig.Line());
            a.dialogueEntries[1].conditionsString = "false";                // 准入条件不成立，回放照样能看
            a.dialogueEntries[1].userScript = "Variable[\"Love\"] = Variable[\"Love\"] + 1; Variable[\"Met\"] = true; Variable[\"Nick\"] = \"新\"";
            a.dialogueEntries[2].outgoingLinks.Add(new Link(1, 2, 2, 1));
            _rig = new VnTestRig(a, VnTestRig.Conversation(2, "B", VnTestRig.Line(), VnTestRig.Line()));
            AddVariable("Love", FieldType.Number, 5f);
            AddVariable("Met", FieldType.Boolean, false);
            AddVariable("Nick", FieldType.Text, "旧");
            _rig.Set("savedVariables", new[] { "Love" });
        }

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private static void AddVariable(string name, FieldType type, object value)
        {
            var variables = DialogueManager.masterDatabase.variables;
            variables.Add(Template.FromDefault().CreateVariable(variables.Count + 100, name, value.ToString(), type));
            DialogueLua.SetVariable(name, value);
        }

        /// <summary>先正常看完 B：留下已读与历史，用来核对回放之后还在。</summary>
        private IEnumerator WatchB()
        {
            _rig.Manager.StartVnStory("B");
            yield return null;
            _rig.Continue();
            _rig.Continue();
            yield return new WaitForSeconds(FadeTime);
            _rig.Manager.ConversationEntered += _ => _events++;
            _rig.Manager.ConversationCompleted += _ => _events++;
        }

        private bool IsRead(int conversation, int entry)
            => !_rig.Manager.ReadHistory.IsUnread(DialogueManager.masterDatabase.GetConversation(conversation).GetDialogueEntry(entry));

        private void AssertUntouched()
        {
            Assert.IsFalse(_rig.Manager.IsReplaying);
            Assert.AreEqual(5, DialogueLua.GetVariable("Love").asInt);
            Assert.IsFalse(DialogueLua.GetVariable("Met").asBool);
            Assert.AreEqual("旧", DialogueLua.GetVariable("Nick").asString);
            Assert.IsFalse(IsRead(1, 1), "回放过的不算读过");
            Assert.IsFalse(IsRead(1, 2));
            Assert.IsTrue(IsRead(2, 1), "原来读过的还在");
            Assert.AreEqual(0, _events, "回放不推进剧情进度");
        }

        [UnityTest]
        public IEnumerator Replay_LeavesNoTrace([Values] bool isStoppedMidway)
        {
            yield return WatchB();
            bool isUntouchedInCallback = false;
            int finished = 0;
            Assert.IsTrue(_rig.Manager.ReplayVnStory("A", () =>
            {
                finished++;
                isUntouchedInCallback = !_rig.Manager.IsReplaying && DialogueLua.GetVariable("Love").asInt == 5;
            }));
            Assert.IsTrue(_rig.Manager.IsReplaying);
            Assert.AreEqual(6, DialogueLua.GetVariable("Love").asInt, "回放中脚本照常执行");
            CollectionAssert.AreEqual(new[] { "A1" }, _rig.Manager.Backlog.Entries.Select(e => e.Text), "历史面板里只有正在回放的这段");
            yield return new WaitForSeconds(FadeTime);

            _rig.Continue();
            if (isStoppedMidway) _rig.Manager.StopVnStory();
            else _rig.Continue();   // 流到 B，在边界停下
            yield return new WaitForSeconds(FadeTime);
            Assert.IsFalse(VnTestRig.IsActive);
            AssertUntouched();
            CollectionAssert.AreEqual(new[] { "B1", "B2" }, _rig.Manager.Backlog.Entries.Select(e => e.Text));
            Assert.AreEqual(1, finished);
            Assert.IsTrue(isUntouchedInCallback, "回调里就应已经还原");
        }

        [UnityTest]
        public IEnumerator SavingDuringReplay_SavesTheStateBeforeIt()
        {
            yield return WatchB();
            var before = JsonUtility.ToJson(_rig.Manager.GetSaveData());
            _rig.Manager.ReplayVnStory("A");
            Assert.AreEqual(before, JsonUtility.ToJson(_rig.Manager.GetSaveData()));
            Assert.AreEqual(5, _rig.Manager.GetSaveData().choices.Single().value);
        }

        [UnityTest]
        public IEnumerator Aborted_RestoresReadHistoryAndVariables()
        {
            yield return WatchB();
            _rig.Manager.ReplayVnStory("A");
            _rig.Manager.AbortVnStory();
            AssertUntouched();
        }

        [UnityTest]
        public IEnumerator LoadingDuringReplay_IsNotOverwrittenLater()
        {
            yield return WatchB();
            DialogueLua.SetVariable("Love", 8);
            var save = _rig.Manager.GetSaveData();
            DialogueLua.SetVariable("Love", 5);
            _rig.Manager.ReplayVnStory("A");
            _rig.Manager.LoadSaveData(save);
            _rig.Manager.AbortVnStory();
            Assert.AreEqual(8, DialogueLua.GetVariable("Love").asInt);
        }

        [UnityTest]
        public IEnumerator Refused_ChangesNothing()
        {
            LogAssert.Expect(LogType.Warning, new Regex("找不到要回放的会话"));
            Assert.IsFalse(_rig.Manager.ReplayVnStory("没有这段"));
            _rig.Manager.StartVnStory("B");
            yield return null;
            LogAssert.Expect(LogType.Warning, new Regex("已有对话在进行"));
            Assert.IsFalse(_rig.Manager.ReplayVnStory("A"));
            Assert.AreEqual("B", VnTestRig.Playing);
            Assert.IsFalse(_rig.Manager.IsReplaying);
            Assert.AreEqual(1, _rig.Manager.Backlog.Entries.Count);
        }
    }
}
