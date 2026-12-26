using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PixelCrushers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>键盘与手柄：播放按钮按确认生效、焦点留得住也让得开，隐藏界面后回得来。</summary>
    public class VnKeyboardTests
    {
        private VnTestRig _rig;
        private VnPlaybackController _playback;
        private EventSystem _events;
        private Canvas _canvas;
        private GameObject _continueButton;
        private InputDeviceManager _devices;

        private sealed class LateGrabber : MonoBehaviour
        {
            public GameObject Target;
            private void LateUpdate() => EventSystem.current.SetSelectedGameObject(Target);
        }

        /// <summary>记下 EventSystem 派发按键那一刻的焦点。</summary>
        private sealed class ProbeInputModule : BaseInputModule
        {
            public readonly List<GameObject> Seen = new List<GameObject>();
            public override void Process() => Seen.Add(eventSystem.currentSelectedGameObject);
        }

        [SetUp]
        public void SetUp()
        {
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", VnTestRig.Line(), VnTestRig.Line(), VnTestRig.Line(), VnTestRig.Line()));
            _playback = _rig.Manager.gameObject.AddComponent<VnPlaybackController>();
            _playback.StopOnUnread = false;
            _events = new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
            _canvas = new GameObject("Canvas").AddComponent<Canvas>();
            _canvas.transform.SetParent(_rig.Manager.transform);
            _rig.Set("uiCanvas", _canvas);
            // 对话界面自己的按钮：Dialogue System 在键盘、手柄模式下会反复选中它，确认就翻到下一句
            _continueButton = Child("Continue");
            var continueButton = _continueButton.AddComponent<UnityEngine.UI.Button>();
            continueButton.onClick.AddListener(_rig.Continue);
            _rig.Get<List<UnityEngine.UI.Button>>("_dialogueContinueButtons").Add(continueButton);
            _devices = _events.gameObject.AddComponent<InputDeviceManager>();
            _devices.alwaysAutoFocus = true;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_events.gameObject);
            _rig.Dispose();
        }

        private IEnumerator PlayUntilReady()
        {
            _rig.Player.Play("A");
            yield return new WaitForSeconds(0.6f);
        }

        private GameObject Child(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_canvas.transform, false);
            return go;
        }

        private GameObject Button(EVnPlaybackButtonKind kind)
        {
            var go = Child(kind.ToString());
            go.SetActive(false);
            var button = go.AddComponent<VnPlaybackButton>();
            typeof(VnPlaybackButton).GetField("kind", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(button, kind);
            go.AddComponent<VnPlaybackSelectable>();
            go.SetActive(true);
            return go;
        }

        private GameObject Selected => _events.currentSelectedGameObject;
        private void Submit() => ExecuteEvents.Execute(Selected, new BaseEventData(_events), ExecuteEvents.submitHandler);

        [UnityTest]
        public IEnumerator Submit_WorksLikeClick_AndFastForwardToggles()
        {
            yield return PlayUntilReady();
            _events.SetSelectedGameObject(Button(EVnPlaybackButtonKind.AutoPlay));
            Submit();
            Assert.IsTrue(_playback.AutoPlay);
            Submit();
            Assert.IsFalse(_playback.AutoPlay);

            _events.SetSelectedGameObject(Button(EVnPlaybackButtonKind.FastForward));
            Submit();
            Assert.IsTrue(_playback.IsFastForwarding);
            yield return null;
            Assert.IsTrue(_playback.IsFastForwarding, "没有松开这一说，再按一下才停");
            Submit();
            Assert.IsFalse(_playback.IsFastForwarding);
        }

        [UnityTest]
        public IEnumerator Submit_NeverFallsOnTheContinueButton_WhileDialogueSystemKeepsGrabbing()
        {
            yield return PlayUntilReady();
            var button = Button(EVnPlaybackButtonKind.AutoPlay);
            _events.SetSelectedGameObject(button);
            yield return null;
            var grabber = _canvas.gameObject.AddComponent<LateGrabber>();   // Dialogue System 每句都在帧末抢一次
            grabber.Target = _continueButton;
            var probe = _events.gameObject.AddComponent<ProbeInputModule>();
            yield return null;
            yield return null;
            probe.Seen.Clear();
            for (int i = 0; i < 5; i++) yield return null;
            Assert.GreaterOrEqual(probe.Seen.Count, 4);
            CollectionAssert.AreEqual(new[] { button }, probe.Seen.Distinct(), "派发按键的那一刻，焦点应在播放按钮上");
        }

        [UnityTest]
        public IEnumerator Focus_YieldsToEverythingElse()
        {
            yield return PlayUntilReady();
            var button = Button(EVnPlaybackButtonKind.AutoPlay);
            var hostMenu = new GameObject("HostMenu");
            hostMenu.transform.SetParent(_rig.Manager.transform);
            var inputField = Child("InputField");   // 台词里弹出的输入框，在对话画布里
            foreach (var other in new[] { hostMenu, inputField })
            {
                _events.SetSelectedGameObject(button);
                yield return null;
                _events.SetSelectedGameObject(other);
                yield return null;
                Assert.AreSame(other, Selected);
                _events.SetSelectedGameObject(_continueButton);
                yield return null;
                Assert.AreSame(_continueButton, Selected, "让出去之后不再来抢");
            }

            _events.SetSelectedGameObject(button);
            yield return null;
            ExecuteEvents.Execute(button, new AxisEventData(_events) { moveDir = MoveDirection.Up }, ExecuteEvents.moveHandler);
            _events.SetSelectedGameObject(_continueButton);
            yield return null;
            Assert.AreSame(_continueButton, Selected, "玩家自己移开的不拿回来");

            _events.SetSelectedGameObject(button);
            yield return null;
            _devices.alwaysAutoFocus = false;
            _devices.inputDevice = InputDevice.Mouse;
            _events.SetSelectedGameObject(_continueButton);   // 改用鼠标点了铺满全屏的继续按钮
            yield return null;
            Assert.AreSame(_continueButton, Selected, "鼠标点的不拿回来");
        }

        [UnityTest]
        public IEnumerator Submit_DoesNothing_WhenMouseCouldNotReachItEither([Values] bool isPaused)
        {
            yield return PlayUntilReady();
            var button = Button(EVnPlaybackButtonKind.AutoPlay);
            _events.SetSelectedGameObject(button);
            yield return null;
            if (isPaused) _rig.Manager.Pause();
            else _rig.Manager.StopVnStory();
            Submit();
            Assert.IsFalse(_playback.AutoPlay);
            yield return null;
            Assert.IsNull(Selected, "收起之后不应还占着焦点");
        }

        [UnityTest]
        public IEnumerator PointerDown_DoesNotTakeFocus()
        {
            var button = Button(EVnPlaybackButtonKind.AutoPlay);
            yield return null;
            ExecuteEvents.Execute(button, new PointerEventData(_events), ExecuteEvents.pointerDownHandler);
            Assert.IsNull(Selected);
            ExecuteEvents.Execute(button, new PointerEventData(_events), ExecuteEvents.pointerClickHandler);
            Assert.IsTrue(_playback.AutoPlay, "点击照常");
        }

        [UnityTest]
        public IEnumerator HiddenUi_ComesBackBySubmitOrCancel_WithoutTouchingTheLine([Values] bool isSubmit)
        {
            var hider = _rig.Manager.gameObject.AddComponent<VnUiHider>();
            yield return PlayUntilReady();
            var button = Button(EVnPlaybackButtonKind.HideUi);
            _events.SetSelectedGameObject(button);
            yield return null;
            Submit();
            Assert.IsTrue(hider.IsHidden);

            _events.SetSelectedGameObject(_continueButton);   // Dialogue System 每 0.2 秒抢一次
            yield return null;
            Assert.AreNotSame(_continueButton, Selected, "确认会落到看不见的继续按钮上");
            if (isSubmit) Submit();
            else ExecuteEvents.Execute(Selected, new BaseEventData(_events), ExecuteEvents.cancelHandler);
            Assert.IsFalse(hider.IsHidden);
            Assert.AreSame(button, Selected, "焦点回到隐藏前的按钮");
            Assert.AreEqual(1, _rig.Manager.Backlog.Entries.Count);
        }
    }
}
