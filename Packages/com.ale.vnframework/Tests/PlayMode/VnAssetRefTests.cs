using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>头像与背景的引用计数：不管加载途中发生什么，收场后都归零，正在用的不提前放掉。</summary>
    public class VnAssetRefTests
    {
        private VnTestRig _rig;

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private void Build(Conversation conversation)
        {
            _rig = new VnTestRig(conversation);
            foreach (var name in new[] { "head1", "head2" })
                _rig.Assets.Available[name] = new Texture2D(4, 4) { name = name };
            foreach (var name in new[] { "bg1", "bg2" })
                _rig.Assets.Available[name] = Sprite.Create(new Texture2D(4, 4), new Rect(0, 0, 4, 4), Vector2.zero);
        }

        private void Build(params string[][] lines) => Build(VnTestRig.Conversation(1, "A", lines));

        private static PixelCrushers.DialogueSystem.CharacterInfo Speaker => DialogueManager.currentConversationState.subtitle.speakerInfo;

        private void AssertAllReleased()
        {
            foreach (var kv in _rig.Assets.RefCounts) Assert.AreEqual(0, kv.Value, kv.Key);
        }

        [UnityTest]
        public IEnumerator HeadSetAndCleared_ReleasesEveryTime()
        {
            Build(VnTestRig.Line("DialogueHead", "head1"), VnTestRig.Line("DialogueHead", ""),
                VnTestRig.Line("DialogueHead", "head1"), VnTestRig.Line("DialogueHead", ""));
            _rig.Player.Play("A");
            for (int i = 0; i < 2; i++)
            {
                yield return null;
                Assert.AreEqual(1, _rig.Assets.RefCount("head1"));
                Assert.IsTrue(Speaker.portrait);
                _rig.Continue();
                yield return null;
                Assert.AreEqual(0, _rig.Assets.RefCount("head1"));
                Assert.IsFalse(Speaker.portrait);
                _rig.Continue();
            }
        }

        [UnityTest]
        public IEnumerator HeadClearedWhileLoading_StaysEmpty()
        {
            Build(VnTestRig.Line("DialogueHead", "head1"), VnTestRig.Line("DialogueHead", ""));
            _rig.Assets.IsManual = true;
            _rig.Player.Play("A");
            yield return null;
            _rig.Continue();
            yield return null;
            _rig.Assets.CompletePending();

            Assert.IsFalse(Speaker.portrait);
            Assert.AreEqual(0, _rig.Assets.RefCount("head1"));
            Assert.IsFalse(_rig.Manager.IsLoadingAssets);
        }

        [UnityTest]
        public IEnumerator OtherActorsHead_IsNotReleased([Values("head1", "head2")] string otherHead)
        {
            // Npc 开口 → Npc2 开口带自己的头像 → Npc 再开口，这一行没写头像
            var conversation = VnTestRig.Conversation(1, "A",
                VnTestRig.Line("DialogueHead", "head1"), VnTestRig.Line("DialogueHead", otherHead), VnTestRig.Line());
            conversation.dialogueEntries[2].ActorID = 3;
            Build(conversation);
            _rig.Player.Play("A");
            yield return null;
            _rig.Continue();
            yield return null;
            Assert.AreEqual("Npc2", Speaker.nameInDatabase);
            Assert.IsTrue(Speaker.portrait);

            _rig.Continue();
            yield return null;
            Assert.AreEqual("Npc", Speaker.nameInDatabase);
            Assert.IsTrue(Speaker.portrait, "Npc 的头像应还在");
            Assert.AreEqual(1, _rig.Assets.RefCount("head1"));

            _rig.Manager.AbortVnStory();
            AssertAllReleased();
        }

        [UnityTest]
        public IEnumerator MissingHead_WarnsAndRetriesNextTime()
        {
            Build(VnTestRig.Line("DialogueHead", "later"), VnTestRig.Line("DialogueHead", "later"));
            LogAssert.Expect(LogType.Warning, new Regex("无法加载对话头像.*later"));
            _rig.Player.Play("A");
            yield return null;

            _rig.Assets.Available["later"] = new Texture2D(4, 4);
            _rig.Continue();
            yield return null;
            Assert.IsTrue(Speaker.portrait);
        }

        [UnityTest]
        public IEnumerator BackgroundSwitchedBackWhileLoading_KeepsOneReference()
        {
            Build(VnTestRig.Line("Background", "bg1"), VnTestRig.Line("Background", "bg2"), VnTestRig.Line("Background", "bg1"));
            _rig.Assets.IsManual = true;
            _rig.Player.Play("A");
            yield return null;
            _rig.Continue();
            yield return null;
            _rig.Continue();
            yield return null;
            _rig.Assets.CompletePending();
            yield return new WaitForSeconds(0.4f);

            Assert.AreSame(_rig.Assets.Available["bg1"], _rig.Background.sprite);
            Assert.AreEqual(1, _rig.Assets.RefCount("bg1"));
            Assert.AreEqual(0, _rig.Assets.RefCount("bg2"));

            _rig.Manager.AbortVnStory();
            yield return new WaitForSeconds(0.4f);
            AssertAllReleased();
        }

        [UnityTest]
        public IEnumerator BackgroundCrossfadeInterrupted_ReleasesOldOnes()
        {
            Build(VnTestRig.Line("Background", "bg1"), VnTestRig.Line("Background", "bg2"), VnTestRig.Line("Background", "bg1"));
            _rig.Player.Play("A");
            yield return new WaitForSeconds(0.1f);
            _rig.Continue();
            yield return new WaitForSeconds(0.1f);
            _rig.Continue();
            yield return new WaitForSeconds(0.4f);

            Assert.AreEqual(1, _rig.Assets.RefCount("bg1"));
            Assert.AreEqual(0, _rig.Assets.RefCount("bg2"));
        }

        [UnityTest]
        public IEnumerator BackgroundClearedTwice_DoesNotWipeTheNextStory()
        {
            Build(VnTestRig.Line("Background", "bg1"));
            _rig.Player.Play("A");
            yield return new WaitForSeconds(0.4f);
            _rig.Manager.AbortVnStory();
            yield return new WaitForSeconds(0.1f);
            _rig.Manager.AbortVnStory();
            _rig.Player.Play("A");
            yield return new WaitForSeconds(0.8f);

            Assert.AreSame(_rig.Assets.Available["bg1"], _rig.Background.sprite);
            Assert.AreEqual(1f, _rig.Background.color.a, 0.001f);
            Assert.AreEqual(1, _rig.Assets.RefCount("bg1"));
        }

        [UnityTest]
        public IEnumerator BackgroundLoadedAfterAbort_DoesNotShow()
        {
            Build(VnTestRig.Line("Background", "bg1"));
            _rig.Assets.IsManual = true;
            _rig.Player.Play("A");
            yield return null;
            _rig.Manager.AbortVnStory();
            _rig.Assets.CompletePending();
            yield return new WaitForSeconds(0.4f);

            Assert.IsNull(_rig.Background.sprite);
            AssertAllReleased();
        }
    }
}
