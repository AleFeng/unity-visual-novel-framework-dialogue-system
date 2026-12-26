using System.Collections;
using System.Reflection;
using NUnit.Framework;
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
            _continueButton = Child("Continue");   // 对话界面自己的按钮，Dialogue System 会反复选中它
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_events.gameObject);
            _rig.Dispose();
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
            _rig.Player.Play("A");
            yield return null;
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
        public IEnumerator Focus_StaysAgainstDialogueUi_ButYieldsToOthers()
        {
            _rig.Player.Play("A");
            yield return null;
            var button = Button(EVnPlaybackButtonKind.AutoPlay);
            _events.SetSelectedGameObject(button);
            yield return null;
            _events.SetSelectedGameObject(_continueButton);
            yield return null;
            Assert.AreSame(button, Selected, "被对话界面抢走时拿回来");

            var hostMenu = new GameObject("HostMenu");
            hostMenu.transform.SetParent(_rig.Manager.transform);
            _events.SetSelectedGameObject(hostMenu);
            yield return null;
            Assert.AreSame(hostMenu, Selected, "宿主自己的界面拿走的不抢");
            _events.SetSelectedGameObject(_continueButton);
            yield return null;
            Assert.AreSame(_continueButton, Selected, "让出去之后不再来抢");

            _events.SetSelectedGameObject(button);
            yield return null;
            ExecuteEvents.Execute(button, new AxisEventData(_events) { moveDir = MoveDirection.Up }, ExecuteEvents.moveHandler);
            _events.SetSelectedGameObject(_continueButton);
            yield return null;
            Assert.AreSame(_continueButton, Selected, "玩家自己移开的不拿回来");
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
            _rig.Player.Play("A");
            yield return new WaitForSeconds(0.6f);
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
