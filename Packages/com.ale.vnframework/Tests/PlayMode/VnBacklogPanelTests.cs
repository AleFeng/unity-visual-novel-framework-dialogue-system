using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Ale.VnFramework.Tests
{
    /// <summary>对话历史面板：暂停与恢复剧情、内容刷新、语音重听、整局作废时关闭。</summary>
    public class VnBacklogPanelTests
    {
        private VnTestRig _rig;
        private VnBacklogPanel _panel;
        private RectTransform _content;

        [SetUp]
        public void SetUp()
        {
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A",
                VnTestRig.Line("AudioVoice1", "v1|0.5|1.2|0.05", "AudioVoice2", "v2|1|1|0.2"), VnTestRig.Line(), VnTestRig.Line()));

            var root = new GameObject("Panel", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            root.SetActive(false);
            root.transform.SetParent(_rig.Manager.transform, false);
            var scroll = Child("Scroll", root.transform).gameObject.AddComponent<ScrollRect>();
            _content = Child("Content", scroll.transform);
            scroll.content = _content;
            var item = Child("Item", _content);
            item.gameObject.SetActive(false);
            var voice = Child("Voice", item).gameObject.AddComponent<Button>();
            var itemComponent = item.gameObject.AddComponent<VnBacklogItem>();
            Assign(itemComponent, "voiceButton", voice);
            _panel = root.AddComponent<VnBacklogPanel>();
            Assign(_panel, "scrollRect", scroll);
            Assign(_panel, "itemTemplate", itemComponent);
        }

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private static RectTransform Child(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return (RectTransform)child.transform;
        }

        private static void Assign(Object target, string field, Object value)
        {
            var info = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(info, $"{target.GetType().Name}.{field} 不存在，改名后要同步本测试");
            info.SetValue(target, value);
        }

        private IEnumerator PlayUntilReady()
        {
            _rig.Player.Play("A");
            yield return new WaitForSeconds(0.6f);
        }

        private int ShownItems
        {
            get
            {
                int count = 0;
                foreach (Transform child in _content) if (child.gameObject.activeSelf) count++;
                return count;
            }
        }

        private Button VoiceButton(int item) => _content.GetChild(item + 1).GetComponentInChildren<Button>(true);

        [UnityTest]
        public IEnumerator Open_PausesStoryAndListsLines_CloseResumes()
        {
            yield return PlayUntilReady();
            _panel.Open();
            Assert.IsTrue(_rig.Manager.IsPaused);
            Assert.AreEqual(1, ShownItems);
            _panel.Close();
            Assert.IsFalse(_rig.Manager.IsPaused);

            _rig.Continue();
            yield return null;
            _panel.Toggle();
            Assert.AreEqual(2, ShownItems, "再次打开要带上新的一句，旧条目不重复");
            _panel.Toggle();
            Assert.IsFalse(_panel.IsOpen);
        }

        [UnityTest]
        public IEnumerator PausedByHost_StaysPausedAfterClose()
        {
            yield return PlayUntilReady();
            _rig.Manager.Pause();
            _panel.Open();
            _panel.Close();
            Assert.IsTrue(_rig.Manager.IsPaused);
        }

        [UnityTest]
        public IEnumerator Voice_ReplaysWithOriginalSettings_AndStopsOnClose()
        {
            yield return PlayUntilReady();
            _rig.Continue();
            yield return null;
            _panel.Open();
            Assert.IsTrue(VoiceButton(0).gameObject.activeSelf);
            Assert.IsFalse(VoiceButton(1).gameObject.activeSelf, "没有语音的条目不显示按钮");

            _rig.Audio.Calls.Clear();
            VoiceButton(0).onClick.Invoke();
            CollectionAssert.AreEqual(new[] { "play v1" }, _rig.Audio.Calls, "最早的一条立刻放，后一条按剧本的间隔");
            Assert.AreEqual(1.2f, _rig.Audio.Pitch["v1"]);
            yield return new WaitForSecondsRealtime(0.3f);
            CollectionAssert.AreEqual(new[] { "play v1", "play v2" }, _rig.Audio.Calls);

            _rig.Audio.Calls.Clear();
            _panel.Close();
            CollectionAssert.AreEquivalent(new[] { "stop v1", "stop v2" }, _rig.Audio.Calls);
        }

        [UnityTest]
        public IEnumerator Keyboard_MovesReplaysAndCloses()
        {
            var eventSystem = new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
            eventSystem.transform.SetParent(_rig.Manager.transform);
            var before = new GameObject("Before");
            before.transform.SetParent(_rig.Manager.transform);
            var mark = Child("Mark", _content.GetChild(0));
            mark.gameObject.SetActive(false);
            Assign(_content.GetChild(0).GetComponent<VnBacklogItem>(), "cursorMark", mark.gameObject);
            yield return PlayUntilReady();
            _rig.Continue();
            yield return null;
            eventSystem.SetSelectedGameObject(before);
            _panel.Open();
            Assert.AreSame(_panel.gameObject, eventSystem.currentSelectedGameObject);
            bool IsMarked(int item) => _content.GetChild(item + 1).Find("Mark").gameObject.activeSelf;
            void Press<T>(ExecuteEvents.EventFunction<T> handler, BaseEventData data = null) where T : IEventSystemHandler
                => ExecuteEvents.Execute(eventSystem.currentSelectedGameObject, data ?? new BaseEventData(eventSystem), handler);
            void Move(MoveDirection direction) => Press(ExecuteEvents.moveHandler, new AxisEventData(eventSystem) { moveDir = direction });

            _rig.Audio.Calls.Clear();
            Press(ExecuteEvents.submitHandler);
            Assert.IsEmpty(_rig.Audio.Calls, "还没移到任何一句");
            Assert.IsFalse(IsMarked(0) || IsMarked(1), "没动过键盘就不显示");
            Move(MoveDirection.Up);
            Assert.IsTrue(IsMarked(1), "第一下落在最新一句");
            Move(MoveDirection.Up);
            Move(MoveDirection.Up);
            Assert.IsTrue(IsMarked(0) && !IsMarked(1));
            Press(ExecuteEvents.submitHandler);
            CollectionAssert.AreEqual(new[] { "play v1" }, _rig.Audio.Calls);

            eventSystem.SetSelectedGameObject(null);   // 鼠标点了空白处
            yield return null;
            Assert.AreSame(_panel.gameObject, eventSystem.currentSelectedGameObject);
            Press(ExecuteEvents.cancelHandler);
            Assert.IsFalse(_panel.IsOpen);
            Assert.AreSame(before, eventSystem.currentSelectedGameObject, "焦点还给打开前的物体");
        }

        public enum EEnd { Abort, Stop, OutroTransition, StopAndPlayAgain }

        // 面板在对话画布里、又让剧情暂停着：不跟着关掉的话，淡出走不动，关闭按钮也点不到
        [UnityTest]
        public IEnumerator StoryEndingWhileOpen_ClosesPanel_AndFinishesNormally([Values] EEnd end)
        {
            _rig.UseScreenMask(2f);
            yield return PlayUntilReady();
            _panel.Open();
            switch (end)
            {
                case EEnd.Abort: _rig.Manager.AbortVnStory(); break;
                case EEnd.Stop: _rig.Manager.StopVnStory(); break;
                case EEnd.OutroTransition: _rig.Manager.PlayStoryOutroTransition(null); break;
                case EEnd.StopAndPlayAgain: _rig.Player.Stop(); _rig.Player.Play("A"); break;
            }
            Assert.IsFalse(_panel.IsOpen);
            Assert.IsFalse(_rig.Manager.IsPaused);

            yield return new WaitForSeconds(1.6f);
            Assert.AreEqual(end == EEnd.StopAndPlayAgain ? "A" : null, VnTestRig.Playing);
            Assert.AreEqual(end == EEnd.StopAndPlayAgain ? 1f : 0f, _rig.UiGroup.alpha, 0.001f);
        }

        [UnityTest]
        public IEnumerator NotReady_DoesNotOpenNorPause()
        {
            _panel.Open();
            Assert.IsFalse(_panel.IsOpen, "没有演出");
            _rig.Player.Play("A");
            yield return null;
            _panel.Open();
            Assert.IsFalse(_panel.IsOpen, "对话界面还在淡入");
            Assert.IsFalse(_rig.Manager.IsPaused);
            yield return new WaitForSeconds(0.6f);
            _rig.Manager.StopVnStory();
            _panel.Open();
            Assert.IsFalse(_panel.IsOpen, "正在收场");
        }

        [UnityTest]
        public IEnumerator HostResumingBehindPanel_KeepsStoryPaused([Values] bool isPausedByHostFirst)
        {
            yield return PlayUntilReady();
            if (isPausedByHostFirst) _rig.Manager.Pause();
            _panel.Open();
            _rig.Manager.Pause();
            _rig.Manager.Resume();
            yield return null;
            Assert.IsTrue(_rig.Manager.IsPaused, "面板还开着");
            _panel.Close();
            Assert.IsFalse(_rig.Manager.IsPaused);
        }
    }
}
