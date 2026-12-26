using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>剧情放背景音乐时暂停场景音乐，收场停妥后恢复。</summary>
    public class VnHostMusicTests
    {
        private VnTestRig _rig;

        [TearDown]
        public void TearDown() => _rig.Dispose();

        private void AssertCalls(string because, params string[] expected)
            => CollectionAssert.AreEqual(expected, _rig.Audio.HostMusic, because);

        [UnityTest]
        public IEnumerator PausedOnFirstStoryMusic_ResumedAfterWholeSequence()
        {
            _rig = new VnTestRig(
                VnTestRig.Conversation(1, "A", VnTestRig.Line("AudioAmbient1", "wind"), VnTestRig.Line("AudioBGM1", "bgm1"),
                    VnTestRig.Line("AudioBGM2", "bgm2"), VnTestRig.Line("AudioBGM1", "", "AudioBGM2", "")),
                VnTestRig.Conversation(2, "B", VnTestRig.Line("AudioBGM1", "bgm3")));
            _rig.Player.PlaySequence(new[] { "A", "B" });
            yield return new WaitForSeconds(0.6f);
            AssertCalls("环境音不算");
            _rig.Continue();
            yield return null;
            AssertCalls("第一次放出背景音乐", "pause");
            _rig.Continue();
            yield return null;
            _rig.Continue();
            yield return null;
            AssertCalls("剧情停掉音乐是要静音，场景音乐不能冒出来", "pause");
            _rig.Continue();
            yield return null;
            yield return null;
            Assert.AreEqual("B", VnTestRig.Playing);
            AssertCalls("段与段之间不恢复", "pause");

            _rig.Continue();
            yield return new WaitForSeconds(0.2f);
            AssertCalls("收场淡出还没走完", "pause");
            yield return new WaitForSeconds(0.6f);
            AssertCalls("收场停妥", "pause", "resume");
        }

        [UnityTest]
        public IEnumerator StoryWithoutMusic_LeavesHostMusicAlone()
        {
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", VnTestRig.Line("AudioAmbient1", "wind", "AudioVoice1", "v")));
            _rig.Player.Play("A");
            yield return null;
            _rig.Player.Stop();
            yield return new WaitForSeconds(0.7f);
            AssertCalls("剧情没有背景音乐");
        }

        public enum EEnd { Abort, Destroy, LeaveThenAbort }

        [UnityTest]
        public IEnumerator EndedAbruptly_StillResumes([Values] EEnd end)
        {
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", VnTestRig.Line("AudioBGM1", "bgm1"), VnTestRig.Line()));
            _rig.Player.Play("A");
            yield return new WaitForSeconds(0.6f);
            if (end == EEnd.LeaveThenAbort)
            {
                _rig.Manager.StopVnStory(false);
                yield return new WaitForSeconds(0.7f);
                AssertCalls("只是暂时离开，剧情的音乐还在放", "pause");
            }
            if (end == EEnd.Destroy) Object.DestroyImmediate(_rig.Manager.gameObject);
            else _rig.Manager.AbortVnStory();
            AssertCalls("", "pause", "resume");
        }
    }
}
