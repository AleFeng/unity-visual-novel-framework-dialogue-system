using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>存档里的剧情变量与播放设置：存什么、读回什么，以及不归框架管的不碰。</summary>
    public class VnSaveDataTests
    {
        private VnTestRig _rig;

        [SetUp]
        public void SetUp()
        {
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", VnTestRig.Line()));
            AddVariable("选项_结局", FieldType.Number, "2");
            AddVariable("选项_已见面", FieldType.Boolean, "False");
            AddVariable("好感度", FieldType.Number, "0");
            AddVariable("名字", FieldType.Text, "无名");
        }

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private static void AddVariable(string name, FieldType type, string initial)
        {
            var variables = DialogueManager.masterDatabase.variables;
            var variable = Template.FromDefault().CreateVariable(variables.Count + 100, name, initial, type);
            variables.Add(variable);
            if (type == FieldType.Boolean) DialogueLua.SetVariable(name, variable.InitialBoolValue);
            else if (type == FieldType.Number) DialogueLua.SetVariable(name, variable.InitialFloatValue);
            else DialogueLua.SetVariable(name, initial);
        }

        private static int Number(string name) => DialogueLua.GetVariable(name).asInt;

        [Test]
        public void ListedVariables_AreSavedAndRestored()
        {
            _rig.Set("savedVariables", new[] { "选项_*", "", "好感度" });
            DialogueLua.SetVariable("选项_结局", 5);
            DialogueLua.SetVariable("选项_已见面", true);
            DialogueLua.SetVariable("好感度", 30);
            var data = JsonUtility.FromJson<VnStorySaveData>(JsonUtility.ToJson(_rig.Manager.GetSaveData()));

            DialogueLua.SetVariable("选项_结局", 9);
            DialogueLua.SetVariable("选项_已见面", false);
            DialogueLua.SetVariable("好感度", 99);
            _rig.Manager.LoadSaveData(data);
            Assert.AreEqual(5, Number("选项_结局"));
            Assert.IsTrue(DialogueLua.GetVariable("选项_已见面").asBool);
            Assert.AreEqual(30, Number("好感度"));
        }

        [Test]
        public void OldSaveAndNewGame_GoBackToInitialValues([Values] bool isNewGame)
        {
            _rig.Set("savedVariables", new[] { "选项_*" });
            DialogueLua.SetVariable("选项_结局", 9);
            DialogueLua.SetVariable("选项_已见面", true);
            DialogueLua.SetVariable("好感度", 50);
            if (isNewGame) _rig.Manager.ResetAll();
            else _rig.Manager.LoadSaveData(new VnStorySaveData());
            Assert.AreEqual(2, Number("选项_结局"));
            Assert.IsFalse(DialogueLua.GetVariable("选项_已见面").asBool);
            Assert.AreEqual(50, Number("好感度"), "不在名单上的不碰");
        }

        [Test]
        public void NothingListed_LeavesVariablesToTheHost()
        {
            DialogueLua.SetVariable("选项_结局", 9);
            var data = _rig.Manager.GetSaveData();
            Assert.IsNull(data.choices);
            _rig.Manager.LoadSaveData(data);
            _rig.Manager.ResetAll();
            Assert.AreEqual(9, Number("选项_结局"));
        }

        [Test]
        public void UnsupportedValues_AreReported()
        {
            _rig.Set("savedVariables", new[] { "名字", "好感度" });
            DialogueLua.SetVariable("好感度", 1.4f);
            LogAssert.Expect(LogType.Warning, new Regex("'好感度' 的值 1.4 不是整数"));
            LogAssert.Expect(LogType.Warning, new Regex("'名字' 是 Text 类型"));
            Assert.AreEqual(1, _rig.Manager.GetSaveData().choices.Single().value);
        }

        [Test]
        public void PlaybackSettings_FollowTheSaveOnlyWhenAsked([Values] bool isSaved)
        {
            _rig.Set("savePlaybackSettings", isSaved);
            var playback = _rig.Manager.gameObject.AddComponent<VnPlaybackController>();
            var old = new VnStorySaveData { settings = playback.GetSettings() };
            playback.SpeedTier = EVnPlaybackSpeedTier.X3;
            playback.AutoPlay = true;
            Assert.AreEqual(isSaved, _rig.Manager.GetSaveData().settings != null);

            _rig.Manager.LoadSaveData(old);
            Assert.AreEqual(isSaved ? EVnPlaybackSpeedTier.X1 : EVnPlaybackSpeedTier.X3, playback.SpeedTier);
            playback.SpeedTier = EVnPlaybackSpeedTier.X2;
            playback.AutoPlay = true;
            _rig.Manager.ResetAll();
            Assert.AreEqual(!isSaved, playback.AutoPlay);
            Assert.AreEqual(isSaved ? EVnPlaybackSpeedTier.X1 : EVnPlaybackSpeedTier.X2, playback.SpeedTier);
        }
    }
}
