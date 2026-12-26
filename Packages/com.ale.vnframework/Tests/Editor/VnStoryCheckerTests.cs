using System;
using System.Collections.Generic;
using System.Linq;
using Ale.AnimSimulatorSystem;
using Ale.VnFramework.Editor.StoryCheck;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Ale.VnFramework.Tests
{
    /// <summary>剧本检查：每条规则写错时恰好报一条，写对时不报。</summary>
    public class VnStoryCheckerTests
    {
        private const string PrefabPath = "Assets/__VnStoryCheckerTests.prefab";
        private const string AudioPath = "Assets/__VnStoryCheckerTests.asset";
        private const string ResourcesParent = "Assets/__VnStoryCheckerTests";

        private DialogueDatabase _database;
        private Conversation _conversation;
        private GameObject _managerObject;
        private Func<Dictionary<string, string>> _originalAddresses;
        private readonly Dictionary<string, string> _addresses = new Dictionary<string, string>();

        [SetUp]
        public void SetUp()
        {
            _originalAddresses = VnStoryChecker.CollectAddresses;
            VnStoryChecker.CollectAddresses = () => _addresses;
            _addresses.Clear();
            _managerObject = new GameObject("Manager");
            _managerObject.SetActive(false);
            _managerObject.AddComponent<VnStoryManager>();

            // START → 1 → 2
            _database = ScriptableObject.CreateInstance<DialogueDatabase>();
            var template = Template.FromDefault();
            _conversation = template.CreateConversation(1, "A");
            for (int i = 0; i < 3; i++)
            {
                var entry = template.CreateDialogueEntry(i, 1, "Line" + i);
                if (i < 2) entry.outgoingLinks.Add(new Link(1, i, 1, i + 1));
                _conversation.dialogueEntries.Add(entry);
            }
            _database.conversations.Add(_conversation);
            _database.variables.Add(template.CreateVariable(1, "好感 度", "0", FieldType.Number));
        }

        [TearDown]
        public void TearDown()
        {
            VnStoryChecker.CollectAddresses = _originalAddresses;
            Object.DestroyImmediate(_managerObject);
            Object.DestroyImmediate(_database);
            AssetDatabase.DeleteAsset(PrefabPath);
            AssetDatabase.DeleteAsset(AudioPath);
            AssetDatabase.DeleteAsset(ResourcesParent);
        }

        private List<VnStoryIssue> Check(params string[] ignored)
            => VnStoryChecker.Check(_database, _managerObject.GetComponent<VnStoryManager>(), ignored);

        private void Write(string title, string value, int entry = 1)
            => Field.SetValue(_conversation.dialogueEntries[entry].fields, title, value);

        /// <summary>按管理器上配的前后缀登记一个资源。</summary>
        private void AddAsset(string kind, string name, string path = "x")
        {
            var manager = new SerializedObject(_managerObject.GetComponent<VnStoryManager>());
            _addresses[manager.FindProperty(kind + "AddressableFolder")?.stringValue + name + manager.FindProperty(kind + "AddressableExtension")?.stringValue] = path;
        }

        private void AssertOnly(string field, string inMessage)
        {
            var issue = Check().Single();
            Assert.AreEqual(field, issue.FieldTitle);
            StringAssert.Contains(inMessage, issue.Message);
            Assert.AreEqual(1, issue.Entry.id);
        }

        [Test]
        public void WellWrittenStory_HasNoIssues()
        {
            AddAsset("background", "bg1");
            AddAsset("actor", "hero");
            Write("Background", "bg1");
            Write("Actor1Prefab", "hero|0.5");
            Write("Actor1Pos", "1||2|1.5");
            Write("Actor2Prefab", "");                    // 写空值是清掉，不是写错
            Write("DialogueTypewriterSpeed", "30");
            Write("DialogueHead", "nil");                 // 图片写 nil 是不换
            _conversation.dialogueEntries[1].conditionsString = "Variable[\"好感_度\"] > 1 and Variable[\"ActorIndex\"] == \"Player\"";
            _conversation.dialogueEntries[1].fields.Add(new Field("ja", "x", FieldType.Localization));
            CollectionAssert.IsEmpty(Check());
        }

        [TestCase("Actor1Postion", "Actor1Pos")]
        [TestCase("actor1prefab", "Actor1Prefab")]
        [TestCase("Actor1Rotation", "Actor1Rotate")]
        [TestCase("Backgroud", "Background")]
        [TestCase("Actor4Prefab", "Actor")]
        public void MisspelledField_IsReportedWithASuggestion(string title, string suggestion)
        {
            Write(title, "1");
            AssertOnly(title, suggestion);
            CollectionAssert.IsEmpty(Check(title), "加进忽略名单就不再报");
        }

        [TestCase("Weather")]
        [TestCase("Time")]
        [TestCase("ElapsedMinutes")]
        [TestCase("AudioBGMMain")]
        [TestCase("AudioAmbientLoop")]
        [TestCase("BackgroundMusic")]
        public void CustomField_IsNotReported(string title)
        {
            Write(title, "1");
            CollectionAssert.IsEmpty(Check());
        }

        [Test]
        public void MissingAsset_IsReported()
        {
            Write("Background", "没有这张");
            AssertOnly("Background", "没有这张");
        }

        [TestCase("Actor1Pos", "1|二|3", "二")]
        [TestCase("Actor1Pos", "1|2|3|4|5", "5")]
        [TestCase("DialogueTypewriterSpeed", "快", "快")]
        public void UnreadableNumbers_AreReported(string field, string value, string inMessage)
        {
            Write(field, value);
            AssertOnly(field, inMessage);
        }

        [Test]
        public void BrokenLink_And_Orphan_AreReported()
        {
            _conversation.dialogueEntries[1].outgoingLinks[0].destinationDialogueID = 99;
            var issues = Check();
            Assert.AreEqual(2, issues.Count);
            Assert.IsTrue(issues.Any(i => i.Entry.id == 1 && i.Message.Contains("99")));
            Assert.IsTrue(issues.Any(i => i.Entry.id == 2), "没人指向的那句");
        }

        [Test]
        public void UndeclaredVariable_IsReported()
        {
            _conversation.dialogueEntries[1].userScript = "Variable[\"没声明\"] = 1";
            AssertOnly("Script", "没声明");
        }

        [Test]
        public void VariableWrittenWithItsRawName_IsReportedWithTheRightForm()
        {
            _conversation.dialogueEntries[1].conditionsString = "Variable[\"好感 度\"] > 1";   // 取到的是 nil
            AssertOnly("Conditions", "好感_度");
        }

        [Test]
        public void WithoutAddressables_NamesAreResourcesPaths()
        {
            VnStoryChecker.CollectAddresses = null;
            AssetDatabase.CreateFolder("Assets", "__VnStoryCheckerTests");
            AssetDatabase.CreateFolder(ResourcesParent, "Resources");
            var go = new GameObject("vn_test_hero");
            PrefabUtility.SaveAsPrefabAsset(go, ResourcesParent + "/Resources/vn_test_hero.prefab");
            Object.DestroyImmediate(go);
            Write("Actor1Prefab", "vn_test_hero.prefab|1");   // 运行时会去掉扩展名
            CollectionAssert.IsEmpty(Check());
            Write("Background", "vn_test_hero");
            AssertOnly("Background", "vn_test_hero");   // 有这个名字，但不是图片
        }

        [Test]
        public void UnknownAnimationState_IsReported()
        {
            Type type = TypeCache.GetTypesDerivedFrom<AnimatorBase>().FirstOrDefault(t => !t.IsAbstract && t.Assembly == typeof(AnimatorBase).Assembly
                && StateArray(t) != null);
            Assume.That(type, Is.Not.Null, "没有启用任何动画后端");
            var go = new GameObject("hero", type, typeof(VnActorAnimator));
            var animator = new SerializedObject(go.GetComponent(type));
            var states = animator.FindProperty(StateArray(type));
            states.arraySize = 1;
            states.GetArrayElementAtIndex(0).FindPropertyRelative("stateName").stringValue = "idle";
            animator.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);
            AddAsset("actor", "hero", PrefabPath);

            Write("Actor1Prefab", "hero");
            Write("Actor1Anim", "idle", 2);
            CollectionAssert.IsEmpty(Check(), "只写动画的句子按本会话用过的预制体查");
            Write("Actor1Anim", "idle|smlie");
            AssertOnly("Actor1Anim", "smlie");

            // 能从别的会话流进来：场上可能是上一段留下的，只写动画的不下结论
            Write("Actor1Prefab", "");
            Write("Actor1Prefab", "hero", 2);
            Assert.AreEqual(1, Check().Count);
            var other = Template.FromDefault().CreateConversation(2, "B");
            other.dialogueEntries.Add(Template.FromDefault().CreateDialogueEntry(0, 2, "START"));
            other.dialogueEntries[0].outgoingLinks.Add(new Link(2, 0, 1, 1));
            _database.conversations.Add(other);
            CollectionAssert.IsEmpty(Check());
            _database.conversations.Remove(other);
            Write("Actor1Prefab", "", 2);
            Write("Actor1Prefab", "hero");

            // 播放器在、状态表是空的：写什么都不会生效，也要报
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            animator = new SerializedObject(prefab.GetComponent(type));
            animator.FindProperty(StateArray(type)).arraySize = 0;
            animator.ApplyModifiedPropertiesWithoutUndo();
            Write("Actor1Anim", "", 2);
            CollectionAssert.AreEqual(new[] { "Actor1Anim", "Actor1Anim" }, Check().Select(i => i.FieldTitle), "idle 与 smlie 各一条");
        }

#if VNS_FS_GAMEFRAMEWORK
        [Test]
        public void UnknownAudioKey_IsReported()
        {
            var library = ScriptableObject.CreateInstance<Fs.GameFramework.Common.AudioSystem.AudioLibrary>();
            var so = new SerializedObject(library);
            var groups = so.FindProperty("audioGroups");
            groups.arraySize = 1;
            var entries = groups.GetArrayElementAtIndex(0).FindPropertyRelative("entries");
            entries.arraySize = 1;
            entries.GetArrayElementAtIndex(0).FindPropertyRelative("key").stringValue = "__vn_known";
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(library, AudioPath);

            Write("AudioBGM1", "__vn_known|0.5||1");
            Write("AudioSFX1", "");
            CollectionAssert.IsEmpty(Check());
            Write("AudioBGM1", "__vn_unknown");
            AssertOnly("AudioBGM1", "__vn_unknown");
        }
#endif

        private static string StateArray(Type type)
            => type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .FirstOrDefault(f => f.FieldType.IsArray && f.FieldType.GetElementType().GetField("stateName") != null)?.Name;
    }
}
