using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>自动播放、播放设置与隐藏 UI。</summary>
    public class VnPlaybackControlTests
    {
        private VnTestRig _rig;
        private VnPlaybackController _playback;
        private GameObject _eventSystem;

        [SetUp]
        public void SetUp()
        {
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", VnTestRig.Line("Background", "bg1"), VnTestRig.Line()));
            _playback = _rig.Manager.gameObject.AddComponent<VnPlaybackController>();
            _eventSystem = new GameObject("EventSystem", typeof(EventSystem));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_eventSystem);
            _rig.Dispose();
        }

        private static FieldInfo Field(string name)
            => typeof(VnPlaybackController).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

        // 有没有人盯着当前这一行、到点替玩家点继续
        private bool IsWatchingLine => Field("_advanceRoutine").GetValue(_playback) != null;

        [UnityTest]
        public IEnumerator AutoPlayWithoutDelay_WaitsForLoadingThenAdvances()
        {
            _rig.Assets.IsManual = true;
            Field("typewriterStartGrace").SetValue(_playback, 0f);
            _playback.AutoPlayDelay = 0f;
            _playback.AutoPlay = true;
            _rig.Player.Play("A");
            yield return new WaitForSeconds(0.2f);
            Assert.IsTrue(_rig.Manager.IsLoadingAssets);
            Assert.IsTrue(IsWatchingLine, "资源还在加载，应继续等");

            Assert.AreEqual(1, _rig.Manager.Backlog.Entries.Count);

            _rig.Assets.CompletePending();
            yield return null;
            yield return null;
            Assert.AreEqual(2, _rig.Manager.Backlog.Entries.Count, "加载完应当推进");
        }

        [UnityTest]
        public IEnumerator ReenabledDuringLine_KeepsAutoPlaying()
        {
            _playback.AutoPlay = true;
            _rig.Player.Play("A");
            yield return null;
            _playback.enabled = false;
            Assert.IsFalse(IsWatchingLine);
            _playback.enabled = true;
            Assert.IsTrue(IsWatchingLine);
        }

        [Test]
        public void NewGame_RestoresInspectorSettings()
        {
            var defaults = _playback.GetSettings();
            _rig.Manager.LoadSaveData(new VnStorySaveData
            {
                settings = new VnPlaybackSettingsData { autoPlayDelay = 3f, fastForwardRate = 2f, fastForwardTypewriterRate = 4f },
            });
            Assert.AreEqual(3f, _playback.AutoPlayDelay);

            _rig.Manager.ResetAll();
            Assert.AreEqual(defaults.autoPlayDelay, _playback.AutoPlayDelay);
            Assert.AreEqual(defaults.fastForwardRate, _playback.FastForwardRate);
            Assert.AreEqual(defaults.fastForwardTypewriterRate, _playback.FastForwardTypewriterRate);
        }

        [Test]
        public void SaveDefaults_MatchComponentDefaults()
        {
            var data = new VnPlaybackSettingsData();
            Assert.AreEqual(_playback.AutoPlayDelay, data.autoPlayDelay);
            Assert.AreEqual(_playback.FastForwardRate, data.fastForwardRate);
            Assert.AreEqual(_playback.FastForwardTypewriterRate, data.fastForwardTypewriterRate);
        }

        [UnityTest]
        public IEnumerator HiddenUi_ComesBack_EvenIfRegisteredTwice([Values] bool isStoppedWhileHidden)
        {
            var canvas = new GameObject("Canvas").AddComponent<Canvas>();
            canvas.transform.SetParent(_rig.Manager.transform);
            _rig.Set("uiCanvas", canvas);
            var hider = _rig.Manager.gameObject.AddComponent<VnUiHider>();
            hider.RegisterCanvas(canvas);
            _rig.Player.Play("A");
            yield return new WaitForSeconds(0.6f);

            hider.Hide();
            Assert.IsFalse(canvas.enabled);
            if (isStoppedWhileHidden)
            {
                _rig.Manager.StopVnStory();
                yield return new WaitForSeconds(0.6f);
            }
            else
            {
                hider.Show();
            }
            Assert.IsFalse(hider.IsHidden);
            Assert.IsTrue(canvas.enabled);
        }

        [UnityTest]
        public IEnumerator HiddenUi_CanvasUnregisteredWhileHidden_IsRestoredAtOnce()
        {
            var shown = new GameObject("Shown").AddComponent<Canvas>();
            var closed = new GameObject("Closed").AddComponent<Canvas>();
            shown.transform.SetParent(_rig.Manager.transform);
            closed.transform.SetParent(_rig.Manager.transform);
            closed.enabled = false;
            var hider = _rig.Manager.gameObject.AddComponent<VnUiHider>();
            hider.RegisterCanvas(shown);
            hider.RegisterCanvas(closed);
            yield return null;

            hider.Hide();
            Assert.IsTrue(hider.UnregisterCanvas(shown));
            Assert.IsTrue(hider.UnregisterCanvas(closed));
            Assert.IsTrue(shown.enabled);
            Assert.IsFalse(closed.enabled, "本来就关着的不应被打开");
            hider.Show();
        }

        [UnityTest]
        public IEnumerator HiddenUi_CanvasAlsoListedInInspector_StaysHiddenUntilShown()
        {
            var canvas = new GameObject("Hud").AddComponent<Canvas>();
            canvas.transform.SetParent(_rig.Manager.transform);
            var hider = _rig.Manager.gameObject.AddComponent<VnUiHider>();
            typeof(VnUiHider).GetField("extraCanvases", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(hider, new[] { canvas });
            hider.RegisterCanvas(canvas);
            yield return null;
            hider.Hide();
            hider.UnregisterCanvas(canvas);
            Assert.IsFalse(canvas.enabled, "Inspector 里也配了它，仍然隐藏着");
            hider.Show();
            Assert.IsTrue(canvas.enabled);
        }
    }
}
