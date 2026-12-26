using System.Collections;
using System.Reflection;
using Ale.Toolkit.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>角色、特效、头像与音频：延时、变速与换行叠在一起时仍按剧本出现、消失。</summary>
    public class VnStageTests
    {
        /// <summary>数一共被激活过几次。</summary>
        private sealed class EnableCounter : MonoBehaviour
        {
            public static int Count;
            private void OnEnable() => Count++;
        }

        private VnTestRig _rig;
        private GameObject _hero;

        [SetUp]
        public void SetUp()
        {
            EnableCounter.Count = 0;
            // 当预制体用：保持未激活，实例化出来也是未激活的
            _hero = new GameObject("hero");
            _hero.SetActive(false);
            _hero.AddComponent<EnableCounter>();
        }

        [TearDown]
        public void TearDown()
        {
            _rig.Dispose();
            Object.DestroyImmediate(_hero);
        }

        private void Build(params string[][] lines)
        {
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", lines));
            _rig.Assets.Available["hero"] = _hero;
            _rig.Player.Play("A");
        }

        private GameObject Hero()
        {
            var hero = _rig.Manager.transform.Find("hero(Clone)");
            return hero ? hero.gameObject : null;
        }

        [UnityTest]
        public IEnumerator DelayedActor_AppearsWhenPlayerAdvancesEarly([Values] bool hasAnimator)
        {
            if (hasAnimator) _hero.AddComponent<VnActorAnimator>();
            Build(VnTestRig.Line("Actor1Prefab", "hero|2", "Actor1Pos", "3|0|0"), VnTestRig.Line());
            yield return null;
            Assert.IsFalse(Hero().activeSelf, "延时未到");

            _rig.Continue();
            yield return null;
            Assert.IsTrue(Hero().activeSelf, "翻页时应立即出场");
            Assert.AreEqual(3f, Hero().transform.position.x, 0.001f, "应落在上一行配的位置");
        }

        [UnityTest]
        public IEnumerator DelayedActor_RemovedByNextLine_NeverFlashes()
        {
            Build(VnTestRig.Line("Actor1Prefab", "hero|0.3"), VnTestRig.Line("Actor1Prefab", ""));
            yield return null;
            _rig.Continue();
            yield return new WaitForSeconds(0.6f);

            Assert.IsNull(Hero());
            Assert.AreEqual(0, EnableCounter.Count);
            Assert.AreEqual(0, _rig.Assets.RefCount("hero"));
        }

        [UnityTest]
        public IEnumerator DelayedActor_ConversationEnds_NeverFlashes()
        {
            Build(VnTestRig.Line("Actor1Prefab", "hero|0.8"));
            yield return null;
            _rig.Manager.AbortVnStory();
            yield return new WaitForSeconds(1f);

            Assert.IsNull(Hero());
            Assert.AreEqual(0, EnableCounter.Count);
        }

        [UnityTest]
        public IEnumerator ActorLoadedDuringFastForward_FollowsRate_AndRecoversAuthoredSpeed()
        {
            var authored = _hero.AddComponent<ParticleSystem>().main;
            authored.simulationSpeed = 0.5f;
            _hero.AddComponent<VnActorAnimator>();
            Build(VnTestRig.Line(), VnTestRig.Line("Effect1Prefab", "hero"));
            yield return null;

            _rig.Manager.SetPlaybackRate(4f, 4f);
            _rig.Continue();
            yield return null;
            Assert.AreEqual(2f, Hero().GetComponent<ParticleSystem>().main.simulationSpeed, 0.001f);

            _rig.Manager.SetPlaybackRate(1f, 1f);
            Assert.AreEqual(0.5f, Hero().GetComponent<ParticleSystem>().main.simulationSpeed, 0.001f);
        }

        [UnityTest]
        public IEnumerator SlowParticles_AreNotCutShortWhenRemoved()
        {
            var authored = _hero.AddComponent<ParticleSystem>().main;
            authored.startLifetime = 0.5f;
            authored.simulationSpeed = 0.5f;   // 0.5 秒寿命的粒子实际要 1 秒才播完
            Build(VnTestRig.Line("Effect1Prefab", "hero"), VnTestRig.Line("Effect1Prefab", ""));
            yield return new WaitForSeconds(0.1f);

            _rig.Continue();
            yield return new WaitForSeconds(0.75f);
            Assert.IsNotNull(Hero(), "粒子还没播完");
            yield return new WaitForSeconds(0.5f);
            Assert.IsNull(Hero());
        }

        [UnityTest]
        public IEnumerator SameBgmOnEveryLine_IsPlayedOnce()
        {
            Build(VnTestRig.Line("AudioBGM1", "bgm1"), VnTestRig.Line("AudioBGM1", "bgm1"), VnTestRig.Line(),
                VnTestRig.Line("AudioBGM1", "bgm1|1|1|0.5"), VnTestRig.Line("AudioBGM1", "bgm1|0.5"),
                VnTestRig.Line("AudioBGM1", ""), VnTestRig.Line("AudioBGM1", "bgm1|0.5"));
            var expected = new[] { 1, 1, 1, 1, 2, 2, 3 };   // 换音量算新请求；停过之后同一首要重新放
            for (int i = 0; i < expected.Length; i++)
            {
                yield return null;
                Assert.AreEqual(expected[i], _rig.Audio.Calls.FindAll(c => c == "channel bgm1").Count, $"第 {i + 1} 行");
                _rig.Continue();
            }
        }

        [UnityTest]
        public IEnumerator VoicePitch_SurvivesFastForward()
        {
            Build(VnTestRig.Line("AudioVoice1", "voice1|1|0.9"));
            yield return null;
            Assert.AreEqual(0.9f, _rig.Audio.Pitch["voice1"], 0.001f);

            _rig.Manager.SetPlaybackRate(2f, 2f);
            Assert.AreEqual(1.8f, _rig.Audio.Pitch["voice1"], 0.001f);
            _rig.Manager.SetPlaybackRate(1f, 1f);
            Assert.AreEqual(0.9f, _rig.Audio.Pitch["voice1"], 0.001f);
        }

        [UnityTest]
        public IEnumerator DelayedHead_ShowsAtOnceWhenNextLineKeepsIt()
        {
            Build(VnTestRig.Line(), VnTestRig.Line());
            var anchor = new GameObject("anchor").transform;
            anchor.SetParent(_rig.Manager.transform);
            // 头像锚点来自标准对话 UI，测试环境没有，直接调加载方法
            var load = typeof(VnStoryManager).GetMethod("LoadDialogueHeadPrefab", BindingFlags.Instance | BindingFlags.NonPublic);

            load.Invoke(_rig.Manager, new object[] { "hero", "hero", anchor, null, 0.5f });
            yield return null;
            Assert.IsFalse(anchor.GetChild(0).gameObject.activeSelf);

            load.Invoke(_rig.Manager, new object[] { "hero", "hero", anchor, null, -1f });
            Assert.IsTrue(anchor.GetChild(0).gameObject.activeSelf);
            Assert.IsFalse(_rig.Get<ToolkitTweenHandle>("_dialogueHeadPrefabDelayTween").IsActive, "到点后不应再改回上一行的表情");
        }
    }
}
