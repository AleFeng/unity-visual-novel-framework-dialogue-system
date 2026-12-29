using System.Collections;
using System.Reflection;
using Ale.AnimSimulatorSystem;
using Ale.Toolkit.Runtime;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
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
        public IEnumerator Actor_FadesInOverItsDuration_ThenStaysShown(
            [Values("没写", "smile", "", "写错的")] string anim, [Values(1f, 4f)] float rate)
        {
            const float duration = 0.8f;
            FakeAnimator.AddActor(_hero, out var prefab);
            prefab.StateInitList = new[] { "idle" };
            prefab.FadeDuration = duration * rate; // 快进时实际用时不变，免得太短、一卡顿就量不准
            Build(VnTestRig.Line(),
                anim == "没写" ? VnTestRig.Line("Actor1Prefab", "hero") : VnTestRig.Line("Actor1Prefab", "hero", "Actor1Anim", anim),
                VnTestRig.Line("Actor1Prefab", "hero"));
            yield return null;
            _rig.Manager.SetPlaybackRate(rate, rate);
            _rig.Continue();

            var animator = Hero().GetComponent<FakeAnimator>();
            Assert.AreEqual(0f, animator.Alpha);
            while (!animator.IsInitComplete) yield return null;
            float start = Time.unscaledTime, alpha = 0f;
            int steps = 0;
            while (alpha < 1f && Time.unscaledTime - start < 2f)
            {
                Assert.That(animator.Alpha, Is.GreaterThanOrEqualTo(alpha));
                alpha = animator.Alpha;
                if (alpha > 0f && alpha < 1f) steps++;
                if (alpha < 1f) yield return null;
            }
            Assert.Greater(steps, 2, "应当看得到淡入的过程");
            Assert.AreEqual(duration, Time.unscaledTime - start, 0.25f);

            _rig.Continue();   // 同一个角色换下一句：不重新淡入
            for (float t = 0f; t < 0.2f; t += Time.deltaTime)
            {
                Assert.AreEqual(1f, animator.Alpha);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator ActorRemovedInTheFrameItAppears_NeverPopsUp([Values("普通", "带粒子", "带粒子且自动初始化", "初始化时显示")] string kind)
        {
            var actor = FakeAnimator.AddActor(_hero, out var prefab);
            prefab.StateInitList = new[] { "idle" };
            prefab.IsDisplayOnInit = kind == "初始化时显示";
            prefab.FadeDuration = 0.8f;
            bool hasParticles = kind.StartsWith("带粒子");
            if (kind == "带粒子且自动初始化")
                typeof(VnActorAnimator).GetField("autoInit", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(actor, true);
            if (hasParticles)
            {
                var particles = _hero.AddComponent<ParticleSystem>();
                var main = particles.main;
                main.startLifetime = 0.5f;
                typeof(VnActorAnimator).GetField("particleSystemRoot", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(actor, particles);
            }
            Build(VnTestRig.Line(), VnTestRig.Line("Actor1Prefab", "hero"), VnTestRig.Line("Actor1Prefab", ""));
            yield return new WaitForSeconds(0.1f); // 躲开刚加载完卡顿的那一帧
            _rig.Continue();
            var hero = Hero();
            var animator = hero.GetComponent<FakeAnimator>();
            Assert.IsTrue(hero.activeSelf);
            Assert.IsFalse(animator.IsInitComplete, "还没初始化完，才是要测的情形");
            _rig.Continue();

            float start = Time.time, alpha = animator.Alpha;
            Assert.AreEqual(kind == "初始化时显示" ? 1f : 0f, alpha);
            int steps = 0;
            yield return null;
            while (hero && Time.time - start < 2f)
            {
                Assert.That(animator.Alpha, Is.LessThanOrEqualTo(alpha), "退场的角色又冒出来了");
                alpha = animator.Alpha;
                if (alpha > 0f && alpha < 1f) steps++;
                yield return null;
            }
            Assert.IsFalse(hero, "应当已经销毁");
            Assert.Less(alpha, 0.25f, "没淡完就消失了");
            if (kind == "初始化时显示") Assert.Greater(steps, 2, "应当看得到淡出的过程");
            if (hasParticles) Assert.AreEqual(0.5f, Time.time - start, 0.15f, "粒子播完才销毁");
            Assert.AreEqual(0, _rig.Assets.RefCount("hero"));
        }

        // 画面上看得到多少：不在场、未激活算 0，没有动画的激活着就算 1
        private float Shown()
        {
            var hero = Hero();
            if (!hero || !hero.activeInHierarchy) return 0f;
            var animator = hero.GetComponent<FakeAnimator>();
            if (animator) return animator.Alpha;
            var particles = hero.GetComponent<ParticleSystem>();
            return !particles || particles.isEmitting || particles.particleCount > 0 ? 1f : 0f;
        }

        // 等一段时间，期间一直不该看得到角色
        private IEnumerator StaysHidden(float seconds, string message)
        {
            for (float start = Time.time; Time.time - start < seconds;)
            {
                yield return null;
                Assert.AreEqual(0f, Shown(), message);
            }
        }

        private static readonly string[] s_idle = { "idle" };

        private void AddAnimator()
        {
            FakeAnimator.AddActor(_hero, out var prefab);
            prefab.StateInitList = s_idle;
        }

        [UnityTest]
        public IEnumerator ActorNotOnStageYet_StaysHiddenWhileLeavingOrStopping(
            [Values("延时没到点", "还在加载", "刚激活的同一帧")] string when, [Values("普通", "只有粒子", "有动画", "有动画且自动初始化")] string kind, [Values("离开", "收场", "离开后作废")] string how)
        {
            bool hasAnimator = kind.StartsWith("有动画"), isLeave = how != "收场";
            if (kind == "只有粒子")
            {
                var particles = _hero.AddComponent<ParticleSystem>();
                var main = particles.main;
                main.startLifetime = 0.3f; // 退场要等一个粒子寿命
                typeof(VnActorAnimator).GetField("particleSystemRoot", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_hero.AddComponent<VnActorAnimator>(), particles);
            }
            if (hasAnimator) AddAnimator();
            if (kind == "有动画且自动初始化")
                typeof(VnActorAnimator).GetField("autoInit", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_hero.GetComponent<VnActorAnimator>(), true);
            Build(VnTestRig.Line(), VnTestRig.Line("Actor1Prefab", when == "延时没到点" ? "hero|0.3" : "hero", "Actor1Pos", "3|0|0", "Actor1Anim", "smile"), VnTestRig.Line());
            yield return new WaitForSeconds(0.1f); // 躲开刚加载完卡顿的那一帧
            _rig.Assets.IsManual = when == "还在加载";
            _rig.Continue();
            if (when != "刚激活的同一帧") yield return null;

            bool isDone = false;
            _rig.Manager.StopVnStory(!isLeave, () => isDone = true);
            if (when == "还在加载")
            {
                yield return StaysHidden(0.1f, "加载完之前");
                _rig.Assets.CompletePending();
            }
            yield return StaysHidden(1f, "离开、收场之后不该冒出来");
            Assert.IsTrue(isDone);
            if (how == "离开后作废")
            {
                _rig.Manager.AbortVnStory();
                yield return StaysHidden(0.5f, "作废之后");
            }
            if (how != "离开")
            {
                Assert.IsFalse(Hero());
                Assert.AreEqual(0, _rig.Assets.RefCount("hero"));
                yield break;
            }

            _rig.Manager.StartVnStory();
            Assert.IsTrue(Hero().activeSelf, "回来就出场，不重新等延时");
            Assert.AreEqual(3f, Hero().transform.position.x, 0.001f);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown());
            if (hasAnimator) CollectionAssert.AreEqual(new[] { "smile" }, Hero().GetComponent<FakeAnimator>().Played);
            Assert.AreEqual(1, _rig.Assets.RefCount("hero"));
            _rig.Manager.AbortVnStory();
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(0, _rig.Assets.RefCount("hero"));
        }

        [UnityTest]
        public IEnumerator BackBeforeTheDelayEnds_ActorStillWaitsForIt([Values] bool hasAnimator)
        {
            if (hasAnimator) AddAnimator();
            Build(VnTestRig.Line("Actor1Prefab", "hero|1.2", "Actor1Pos", "3|0|0"), VnTestRig.Line());
            yield return new WaitForSeconds(0.1f);
            _rig.Manager.StopVnStory(false);
            yield return StaysHidden(0.2f, "离开着");
            _rig.Manager.StartVnStory();
            yield return StaysHidden(0.5f, "回来了，但延时还没到");
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(1f, Shown());
            Assert.AreEqual(3f, Hero().transform.position.x, 0.001f);
        }

        [UnityTest]
        public IEnumerator LinesPlayedWhileAway_ShowOnlyTheLatestOnReturn(
            [Values("已经出场", "延时没到点", "离开后才加")] string when, [Values("普通", "空组件", "有动画")] string kind, [Values("留着", "重写同一个", "换掉")] string last)
        {
            bool hasAnimator = kind == "有动画", isReplaced = last == "换掉";
            if (hasAnimator) AddAnimator();
            if (kind == "空组件") _hero.AddComponent<VnActorAnimator>();
            var other = new GameObject("other");
            other.SetActive(false);
            var hero = VnTestRig.Line("Actor1Prefab", when == "延时没到点" ? "hero|0.5" : "hero", "Actor1Pos", "3|4|0");
            bool isAddedAway = when == "离开后才加";
            Build(isAddedAway ? VnTestRig.Line() : hero, isAddedAway ? hero : VnTestRig.Line(),
                VnTestRig.Line("Actor1Pos", "7", "Actor1Anim", "smile"),
                last == "留着" ? VnTestRig.Line() : VnTestRig.Line("Actor1Prefab", isReplaced ? "other" : "hero", "Actor1Pos", "7", "Actor1Anim", "smile"), VnTestRig.Line());
            _rig.Assets.Available["other"] = other;
            yield return new WaitForSeconds(when == "已经出场" ? 0.5f : 0.1f);
            _rig.Manager.StopVnStory(false);
            yield return new WaitForSeconds(0.3f);
            for (int i = 0; i < 3; i++)
            {
                _rig.Continue();
                yield return StaysHidden(0.3f, $"离开期间往下走了 {i + 1} 句");
            }

            if (isReplaced)
            {
                Assert.IsFalse(Hero());
                Assert.AreEqual(0, _rig.Assets.RefCount("hero"), "换掉的照常卸载");
                var otherInstance = _rig.Manager.transform.Find("other(Clone)").gameObject;
                Assert.IsFalse(otherInstance.activeSelf);
                _rig.Manager.StartVnStory();
                Assert.IsTrue(otherInstance.activeSelf);
            }
            else
            {
                _rig.Manager.StartVnStory();
                yield return new WaitForSeconds(0.4f);
                Assert.AreEqual(1f, Shown());
                Assert.AreEqual(new Vector3(7f, 4f, 0f), Hero().transform.position, "只写了 X 的，Y 沿用上一句");
                if (hasAnimator) Assert.AreEqual("smile", Hero().GetComponent<FakeAnimator>().Played[^1]);
            }
            Object.DestroyImmediate(other);
        }

        // 第 1 句：位置 1|2|3、动画 idle。后面几句怎么写、最后该是什么样，加载完再翻与加载途中翻都一样
        private static readonly string[] s_turnCases =
        {
            "什么都没写", "只写位置X", "旋转与缩放", "换动画", "换两次动画", "动画写空", "动画写空又写上", "再写同一个",
            "换动画后再写同一个", "再写同一个且动画写空", "从空的开始又换过动画写空"
        };

        private static string[][] LinesOf(string turnCase, string slot)
        {
            var again = VnTestRig.Line(slot + "Prefab", "hero");
            var smile = VnTestRig.Line(slot + "Anim", "smile");
            var empty = VnTestRig.Line(slot + "Anim", "");
            switch (turnCase)
            {
                case "只写位置X": return new[] { VnTestRig.Line(slot + "Pos", "1.5"), VnTestRig.Line(slot + "Pos", "|2.5") };
                case "旋转与缩放": return new[] { VnTestRig.Line(slot + "Rotate", "0|0|45"), VnTestRig.Line(slot + "Scale", "1.2|1.2") };
                case "换动画": return new[] { smile };
                case "换两次动画": return new[] { smile, VnTestRig.Line(slot + "Anim", "idle") };
                case "动画写空": return new[] { smile, empty, VnTestRig.Line(slot + "Pos", "1.5") };
                case "动画写空又写上": return new[] { empty, smile };
                case "从空的开始又换过动画写空": return new[] { VnTestRig.Line(slot + "Prefab", "hero", slot + "Anim", ""), smile, empty };
                case "再写同一个": return new[] { again };
                case "换动画后再写同一个": return new[] { smile, again };
                case "再写同一个且动画写空": return new[] { smile, VnTestRig.Line(slot + "Prefab", "hero", slot + "Anim", "") };
                default: return new[] { VnTestRig.Line() };
            }
        }

        private void AssertLatest(string turnCase)
        {
            var hero = Hero().transform;
            Assert.AreEqual(turnCase == "只写位置X" ? new Vector3(1.5f, 2.5f, 3f) : new Vector3(turnCase == "动画写空" ? 1.5f : 1f, 2f, 3f), hero.position, "没写的分量沿用前面的");
            Assert.AreEqual(turnCase == "旋转与缩放" ? 45f : 0f, hero.eulerAngles.z, 0.01f);
            Assert.AreEqual(turnCase == "旋转与缩放" ? new Vector3(1.2f, 1.2f, 1f) : Vector3.one, hero.localScale);
        }

        [UnityTest]
        public IEnumerator LinesTurnedWhileLoading_LookTheSameAsTurnedAfter([ValueSource(nameof(s_turnCases))] string turnCase,
            [Values("加载完再翻", "加载途中翻")] string when, [Values("角色", "角色配了延时", "没有动画的特效配了延时")] string kind)
        {
            bool hasAnimator = kind.StartsWith("角色"), isLoading = when == "加载途中翻";
            string slot = hasAnimator ? "Actor1" : "Effect1";
            if (hasAnimator) AddAnimator();
            var next = LinesOf(turnCase, slot);
            var lines = new System.Collections.Generic.List<string[]> { VnTestRig.Line() };
            lines.Add(VnTestRig.Line(slot + "Prefab", kind.EndsWith("延时") ? "hero|5" : "hero", slot + "Pos", "1|2|3", slot + "Anim", "idle"));
            lines.AddRange(next);
            Build(lines.ToArray());
            yield return new WaitForSeconds(0.1f); // 躲开刚加载完卡顿的那一帧
            _rig.Assets.IsManual = true;
            _rig.Continue();
            if (!isLoading) _rig.Assets.CompletePending();
            foreach (var _ in next)
            {
                yield return new WaitForSeconds(isLoading ? 0.05f : 0.3f);
                Assert.AreEqual(isLoading, _rig.Manager.IsLoadingAssets);
                _rig.Continue();
            }
            if (isLoading)
            {
                foreach (var requests in _rig.Get<System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<System.Action<Object>>>>("_dicPendingCallbacks").Values)
                    Assert.AreEqual(1, requests.Count, "不重新加载");
                _rig.Assets.CompletePending();
                Assert.IsTrue(Hero().activeSelf, "已经翻过页，不再等延时");
                AssertLatest(turnCase); // 直接在最新的位置出场，不从旧位置滑过来
            }

            bool isHidden = hasAnimator && (turnCase == "动画写空" || turnCase == "从空的开始又换过动画写空");
            if (isLoading && isHidden) yield return StaysHidden(0.5f, "写空了动画的不该露面");
            else yield return new WaitForSeconds(0.5f);
            AssertLatest(turnCase);
            Assert.AreEqual(isHidden ? 0f : 1f, Shown());
            if (hasAnimator)
            {
                var states = typeof(AnimatorBase).GetField("_listStateCurrent", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Hero().GetComponent<FakeAnimator>());
                CollectionAssert.AreEqual(turnCase.EndsWith("动画写空") ? new string[0] : turnCase == "换动画" || turnCase == "动画写空又写上" ? new[] { "smile" } : s_idle,
                    (System.Collections.IEnumerable)states);
            }
            Assert.AreEqual(1, _rig.Assets.RefCount("hero"));

            _rig.Manager.AbortVnStory();
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(Hero());
            Assert.AreEqual(0, _rig.Assets.RefCount("hero"));
        }

        [UnityTest]
        public IEnumerator LeaveWhileLoading_ReturnShowsTheLatestLine([Values("翻页、离开、加载完", "离开、翻页、加载完", "离开、加载完、翻页")] string order,
            [Values("普通", "有动画", "有动画且写空")] string kind)
        {
            bool isEmpty = kind == "有动画且写空";
            if (kind != "普通") AddAnimator();
            Build(VnTestRig.Line(), VnTestRig.Line("Actor1Prefab", "hero|0.2", "Actor1Pos", "1|2|3", "Actor1Anim", "idle"),
                VnTestRig.Line("Actor1Pos", "5"), VnTestRig.Line("Actor1Anim", isEmpty ? "" : "smile"), VnTestRig.Line());
            yield return new WaitForSeconds(0.1f);
            _rig.Assets.IsManual = true;
            _rig.Continue();
            foreach (var step in order.Split('、'))
            {
                if (step == "翻页") for (int i = 0; i < 2; i++) _rig.Continue();
                else if (step == "离开") _rig.Manager.StopVnStory(false);
                else _rig.Assets.CompletePending();
                yield return StaysHidden(0.3f, step);
            }
            Assert.IsFalse(Hero().activeSelf);

            _rig.Manager.StartVnStory();
            Assert.AreEqual(new Vector3(5f, 2f, 3f), Hero().transform.position);
            if (isEmpty) yield return StaysHidden(0.4f, "最新一句把动画写空了");
            else yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(isEmpty ? 0f : 1f, Shown());
            if (kind == "有动画") Assert.AreEqual("smile", Hero().GetComponent<FakeAnimator>().Played[^1]);
            Assert.AreEqual(1, _rig.Assets.RefCount("hero"));

            _rig.Manager.AbortVnStory();
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(0, _rig.Assets.RefCount("hero"));
        }

        [UnityTest]
        public IEnumerator SlotChangedWhileLoading_DropsWhatWasRecorded([Values("写空", "换掉", "作废", "换掉又换回来", "写空又写回来")] string how)
        {
            AddAnimator();
            var other = new GameObject("other");
            other.SetActive(false);
            var change = VnTestRig.Line("Actor1Prefab", how.StartsWith("换掉") ? "other" : "");
            Build(VnTestRig.Line("Actor1Prefab", "hero", "Actor1Pos", "1|2|3", "Actor1Anim", "smile"), VnTestRig.Line("Actor1Pos", "5"),
                how == "作废" ? VnTestRig.Line() : change, how.EndsWith("回来") ? VnTestRig.Line("Actor1Prefab", "hero", "Actor1Pos", "|7") : VnTestRig.Line());
            _rig.Assets.Available["other"] = other;
            _rig.Manager.AbortVnStory();
            yield return new WaitForSeconds(0.5f);
            _rig.Assets.IsManual = true;
            _rig.Player.Play("A");
            for (int i = 0; i < 3; i++)
            {
                yield return null;
                _rig.Continue();
            }
            if (how == "作废") _rig.Manager.AbortVnStory();
            _rig.Assets.CompletePending();
            yield return new WaitForSeconds(0.4f);

            bool isBack = how.EndsWith("回来");
            Assert.AreEqual(isBack, (bool)Hero());
            Assert.AreEqual(isBack ? 1 : 0, _rig.Assets.RefCount("hero"));
            Assert.AreEqual(how == "换掉" ? 1 : 0, _rig.Assets.RefCount("other"));
            if (isBack)
            {
                Assert.AreEqual(new Vector3(0f, 7f, 0f), Hero().transform.position, "作废的那一次写过的位置不算");
                CollectionAssert.AreEqual(s_idle, Hero().GetComponent<FakeAnimator>().Played, "动画也不算");
            }
            Object.DestroyImmediate(other);
        }

        [UnityTest]
        public IEnumerator LoadFailed_LaterLineLoadsAgainFromScratch()
        {
            Build(VnTestRig.Line(), VnTestRig.Line("Actor1Prefab", "hero", "Actor1Pos", "1|2|3"), VnTestRig.Line("Actor1Pos", "5"),
                VnTestRig.Line("Actor1Scale", "2"), VnTestRig.Line("Actor1Prefab", "hero", "Actor1Pos", "|7"));
            yield return null;
            _rig.Assets.Available.Remove("hero");
            _rig.Assets.IsManual = true;
            _rig.Continue();
            _rig.Continue();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("hero.*加载失败"));
            _rig.Assets.CompletePending();
            _rig.Assets.Available["hero"] = _hero;
            _rig.Continue();
            Assert.IsFalse(_rig.Manager.IsLoadingAssets, "没写预制体名的不会去加载");
            _rig.Continue();
            _rig.Assets.CompletePending();
            Assert.IsTrue(Hero().activeSelf);
            Assert.AreEqual(new Vector3(0f, 7f, 0f), Hero().transform.position);
            Assert.AreEqual(Vector3.one, Hero().transform.localScale);
            Assert.AreEqual(1, _rig.Assets.RefCount("hero"));
        }

        [UnityTest]
        public IEnumerator HeadWrittenAgainWhileLoading_LooksTheSameAsAfter([Values(null, "idle", "")] string anim, [Values] bool isLoading, [Values(-1f, 5f)] float delay)
        {
            AddAnimator();
            Build(VnTestRig.Line());
            var first = new GameObject("first").transform;
            var second = new GameObject("second").transform;
            first.SetParent(_rig.Manager.transform);
            second.SetParent(_rig.Manager.transform);
            var load = typeof(VnStoryManager).GetMethod("LoadDialogueHeadPrefab", BindingFlags.Instance | BindingFlags.NonPublic);
            yield return new WaitForSeconds(0.1f);
            _rig.Assets.IsManual = true;
            load.Invoke(_rig.Manager, new object[] { "hero", "hero", first, "smile", delay });
            if (!isLoading) _rig.Assets.CompletePending();
            yield return new WaitForSeconds(0.3f);
            load.Invoke(_rig.Manager, new object[] { "hero", "hero", second, anim, delay });
            _rig.Assets.CompletePending();
            yield return new WaitForSeconds(0.4f);

            Assert.AreEqual(0, first.childCount);
            Assert.AreEqual(1, second.childCount, "挂在最新一句的位置");
            var head = second.GetChild(0).GetComponent<FakeAnimator>();
            Assert.IsTrue(head.gameObject.activeSelf);
            Assert.AreEqual(anim == "" ? 0f : 1f, head.Alpha);
            Assert.AreEqual(anim == "idle" ? "idle" : "smile", head.Played[^1], "没写动画的沿用上一句");
            Assert.AreEqual(1, _rig.Assets.RefCount("hero"));

            load.Invoke(_rig.Manager, new object[] { "other", "other", second, null, -1f });
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(0, _rig.Assets.RefCount("hero"));
        }

        [UnityTest]
        public IEnumerator ContinueButton_IsLeftToDialogueSystem([Values] bool isShown)
        {
            Build(VnTestRig.Line(), VnTestRig.Line("Actor1Prefab", "hero"));
            yield return null;
            var button = new GameObject("Continue").AddComponent<UnityEngine.UI.Button>();
            button.transform.SetParent(_rig.Manager.transform, false);
            button.gameObject.SetActive(isShown);
            _rig.Get<System.Collections.Generic.List<UnityEngine.UI.Button>>("_dialogueContinueButtons").Add(button);
            _rig.Assets.IsManual = true;
            _rig.Continue();
            Assert.IsTrue(_rig.Manager.IsLoadingAssets);
            Assert.AreEqual(isShown, button.gameObject.activeSelf, "加载时不去藏");
            _rig.Assets.CompletePending();
            Assert.IsFalse(_rig.Manager.IsLoadingAssets);
            Assert.AreEqual(isShown, button.gameObject.activeSelf, "加载完也不去亮");
        }

        [UnityTest]
        public IEnumerator ActorOnStage_LeaveAndReturn_FadesWithoutRestarting()
        {
            AddAnimator();
            _hero.GetComponent<FakeAnimator>().FadeDuration = 0.3f;
            Build(VnTestRig.Line("Actor1Prefab", "hero"), VnTestRig.Line());
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(1f, Shown());
            _rig.Manager.StopVnStory(false);
            float alpha = 1f;
            int steps = 0;
            for (float start = Time.time; Time.time - start < 1f;)
            {
                Assert.That(Shown(), Is.LessThanOrEqualTo(alpha));
                alpha = Shown();
                if (alpha > 0f && alpha < 1f) steps++;
                yield return null;
            }
            Assert.AreEqual(0f, alpha);
            Assert.Greater(steps, 0, "看得到淡出的过程");
            steps = 0;
            _rig.Manager.StartVnStory();
            for (float start = Time.time; Time.time - start < 0.6f;)
            {
                Assert.That(Shown(), Is.GreaterThanOrEqualTo(alpha));
                alpha = Shown();
                if (alpha > 0f && alpha < 1f) steps++;
                yield return null;
            }
            Assert.AreEqual(1f, alpha);
            Assert.Greater(steps, 0, "看得到淡入的过程");
            CollectionAssert.AreEqual(s_idle, Hero().GetComponent<FakeAnimator>().Played, "动画不重头播");
        }

        // H=写预制体，A=只写动画，P=只写位置，冒号后面是动画、空着就是写空；X=离开，R=回来；末尾 ! 表示紧接着下一步、不等
        private static readonly string[] s_emptiedThenReturn =
        {
            "H:idle A: X R", "H:idle X A: R", "H A: X R", "H:idle A: P X R", "H:idle A: X P R", "H:idle A: X R X R", "H: A:smile A: X R",
            "H:idle X A:smile A: R", "H:idle X H:idle A: R", "H:idle A: X R P", "H:idle A:! X R", "H:idle A:! X! R", "H:idle X! A:! R", "H:idle! A:! X R"
        };
        private static readonly string[] s_shownThenReturn =
        {
            "H: X R", "H: A: X R", "H: X A: R", "H:idle X H: R", "H:idle A: X A:smile R", "H:idle X A: A:smile R", "H:idle A: X H:idle R", "H:idle A: X H R", "H:idle A: H: X R"
        };

        private IEnumerator Play(string script, string slot)
        {
            AddAnimator();
            var steps = script.Split(' ');
            var lines = new System.Collections.Generic.List<string[]> { VnTestRig.Line() };
            foreach (var step in steps)
            {
                if (step[0] == 'X' || step[0] == 'R') continue;
                var fields = new System.Collections.Generic.List<string>();
                if (step[0] == 'H') fields.AddRange(new[] { slot + "Prefab", "hero" });
                if (step[0] == 'P') fields.AddRange(new[] { slot + "Pos", "5|0|0" });
                if (step.Contains(":")) fields.AddRange(new[] { slot + "Anim", step.TrimEnd('!').Split(':')[1] });
                lines.Add(fields.ToArray());
            }
            lines.Add(VnTestRig.Line(slot + "Anim", "smile"));
            Build(lines.ToArray());
            yield return new WaitForSeconds(0.1f); // 躲开刚加载完卡顿的那一帧
            foreach (var step in steps)
            {
                if (step[0] == 'X') _rig.Manager.StopVnStory(false);
                else if (step[0] == 'R') _rig.Manager.StartVnStory();
                else _rig.Continue();
                if (step[0] != 'R' && !step.EndsWith("!")) yield return new WaitForSeconds(0.4f);
            }
        }

        [UnityTest]
        public IEnumerator EmptiedActor_LeaveAndReturn_StaysHiddenUntilItGetsAnAnim([ValueSource(nameof(s_emptiedThenReturn))] string script, [Values("Actor1", "Effect1")] string slot)
        {
            yield return Play(script, slot);
            float alpha = Shown();
            for (float start = Time.time; Time.time - start < 0.6f;)
            {
                yield return null;
                Assert.That(Shown(), Is.LessThanOrEqualTo(alpha), "写空了动画的又冒出来了");
                alpha = Shown();
            }
            Assert.AreEqual(0f, alpha);

            int played = Hero().GetComponent<FakeAnimator>().Played.Count;
            _rig.Continue(); // 写了动画，照常淡入
            int steps = 0;
            for (float start = Time.time; Time.time - start < 0.6f;)
            {
                yield return null;
                Assert.That(Shown(), Is.GreaterThanOrEqualTo(alpha));
                alpha = Shown();
                if (alpha > 0f && alpha < 1f) steps++;
            }
            Assert.AreEqual(1f, alpha);
            Assert.Greater(steps, 0, "看得到淡入的过程");
            Assert.AreEqual(played + 1, Hero().GetComponent<FakeAnimator>().Played.Count);
            Assert.AreEqual("smile", Hero().GetComponent<FakeAnimator>().Played[^1]);

            _rig.Manager.StopVnStory(false);
            yield return new WaitForSeconds(0.4f);
            _rig.Manager.StartVnStory();
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown(), "又有了动画的，再离开再回来照常出现");
        }

        [UnityTest]
        public IEnumerator ActorNotEmptied_LeaveAndReturn_Shows([ValueSource(nameof(s_shownThenReturn))] string script, [Values("Actor1", "Effect1")] string slot)
        {
            yield return Play(script, slot);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown());
        }

        [UnityTest]
        public IEnumerator LastStateRemoved_FadeInRestoresOnlyParticles([Values("切换到空", "逐个移除", "还没就绪就移除")] string how, [Values] bool isSubRenderer)
        {
            _rig = new VnTestRig();
            _hero.transform.SetParent(_rig.Manager.transform, false);
            _hero.name = "hero(Clone)";
            AddAnimator();
            var actor = _hero.GetComponent<VnActorAnimator>();
            var model = new GameObject("model");
            model.transform.SetParent(_hero.transform, false);
            if (isSubRenderer) _hero.GetComponent<FakeAnimator>().SubRenderer = model.transform;
            var particles = _hero.AddComponent<ParticleSystem>();
            typeof(VnActorAnimator).GetField("particleSystemRoot", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(actor, particles);
            actor.ExecuteInit(Vector3.zero, Vector3.zero, Vector3.one, null);
            if (how != "还没就绪就移除") yield return new WaitForSeconds(0.4f);
            if (how == "切换到空") actor.SwitchStateArray(new string[0]);
            else if (how == "还没就绪就移除") actor.RemoveState("idle");
            else
            {
                actor.AddState("smile");
                actor.RemoveState("idle");
                yield return new WaitForSeconds(0.4f);
                Assert.AreEqual(1f, Shown(), "还剩一个状态");
                actor.RemoveState("没加过的");
                actor.RemoveState("smile");
            }
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(0f, Shown());

            actor.FadeOut();
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(particles.isEmitting);
            Assert.IsTrue(actor.FadeIn(), "照旧算已处理，外部不用再激活");
            Assert.IsTrue(particles.isEmitting, "粒子照常恢复");
            yield return StaysHidden(0.4f, "没有状态的角色");
            Assert.AreEqual(!isSubRenderer, model.activeSelf);

            actor.AddState("idle");
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown());
            Assert.IsTrue(model.activeSelf);
            actor.RemoveState("idle");
            yield return new WaitForSeconds(0.4f);
            actor.ExecuteInit(Vector3.zero, Vector3.zero, Vector3.one, new string[0]);
            actor.FadeOut();
            yield return new WaitForSeconds(0.4f);
            actor.FadeIn();
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown(), "重新初始化的，没有状态也照常出现");
        }

        // 宿主在动画后端的事件里又写空或换状态：外层那一组照样加上了，角色看得见，回来也要看得见
        [UnityTest]
        public IEnumerator ChangedInsideASwitch_LeaveAndReturn_StillShows([Values] bool isInit, [Values("", "idle")] string inside)
        {
            _rig = new VnTestRig();
            _hero.transform.SetParent(_rig.Manager.transform, false);
            _hero.name = "hero(Clone)";
            AddAnimator();
            var actor = _hero.GetComponent<VnActorAnimator>();
            var animator = _hero.GetComponent<FakeAnimator>();
            actor.ExecuteInit(Vector3.zero, Vector3.zero, Vector3.one, null);
            yield return new WaitForSeconds(0.4f);
            int count = 0;
            animator.OnStopped = () =>
            {
                if (count++ == 0) actor.SwitchStateArray(new[] { inside });
            };
            if (isInit) actor.ExecuteInit(Vector3.zero, Vector3.zero, Vector3.one, new[] { "smile" });
            else actor.SwitchStateArray(new[] { "smile" });
            Assert.Greater(count, 0);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown());

            actor.FadeOut();
            yield return new WaitForSeconds(0.4f);
            actor.FadeIn();
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown());

            actor.RemoveState("idle"); // 还剩外层那一个
            yield return new WaitForSeconds(0.4f);
            actor.FadeOut();
            yield return new WaitForSeconds(0.4f);
            actor.FadeIn();
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown(), "还有状态的角色");

            actor.SwitchStateArray(new string[0]); // 之后正常写空，照样要记得
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(0f, Shown());
            actor.FadeOut();
            yield return new WaitForSeconds(0.4f);
            actor.FadeIn();
            yield return StaysHidden(0.4f, "后来又正常写空的角色");
        }

        [UnityTest]
        public IEnumerator StartRefusedDuringHostConversation_EmptiedActorStaysHidden()
        {
            AddAnimator();
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", VnTestRig.Line("Actor1Prefab", "hero"), VnTestRig.Line("Actor1Anim", ""), VnTestRig.Line()),
                VnTestRig.Conversation(2, "B", VnTestRig.Line()));
            _rig.Assets.Available["hero"] = _hero;
            DialogueManager.StartConversation("A");
            yield return new WaitForSeconds(0.4f);
            _rig.Continue();
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(0f, Shown());
            Assert.IsFalse(_rig.Manager.StartVnStory("B"));
            yield return StaysHidden(0.6f, "被拒播之后");
        }

        // 宿主不经 StartVnStory、自己用 Dialogue System 开对话
        [UnityTest]
        public IEnumerator HostStartsConversationItself_ActorShows([Values("从没开过剧情", "离开之后", "收场之后")] string when, [Values] bool hasAnimator, [Values(0f, 0.2f)] float delay)
        {
            if (hasAnimator) AddAnimator();
            var line = VnTestRig.Line("Actor1Prefab", "hero|" + delay, "Actor1Pos", "3|0|0");
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", line, VnTestRig.Line()), VnTestRig.Conversation(2, "B", line, VnTestRig.Line()));
            _rig.Assets.Available["hero"] = _hero;
            if (when != "从没开过剧情")
            {
                _rig.Player.Play("A");
                yield return new WaitForSeconds(0.6f);
                _rig.Manager.StopVnStory(when == "收场之后");
                yield return new WaitForSeconds(0.8f);
                DialogueManager.StopConversation();
            }
            DialogueManager.StartConversation("B");
            Assert.AreEqual("B", VnTestRig.Playing);
            yield return new WaitForSeconds(0.6f);
            int count = 0;
            foreach (Transform child in _rig.Manager.transform) if (child.name == "hero(Clone)") count++;
            Assert.AreEqual(1, count, "上一段的已经清掉");
            Assert.AreEqual(1f, Shown());
            Assert.AreEqual(3f, Hero().transform.position.x, 0.001f);
            Assert.AreEqual(1, _rig.Assets.RefCount("hero"));
        }

        // 宿主自己开的对话还在进行，这时开剧情会被拒播：不能把那段对话的角色藏起来
        [UnityTest]
        public IEnumerator StartRefusedDuringHostConversation_ItsActorsStillShow([Values] bool hasAnimator, [Values] bool isOnStage)
        {
            if (hasAnimator) AddAnimator();
            var line = VnTestRig.Line("Actor1Prefab", "hero");
            _rig = new VnTestRig(VnTestRig.Conversation(1, "A", isOnStage ? line : VnTestRig.Line(), isOnStage ? VnTestRig.Line() : line, VnTestRig.Line()),
                VnTestRig.Conversation(2, "B", VnTestRig.Line()));
            _rig.Assets.Available["hero"] = _hero;
            DialogueManager.StartConversation("A");
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(_rig.Manager.StartVnStory("B"));
            yield return new WaitForSeconds(0.4f);
            _rig.Continue();
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual("A", VnTestRig.Playing);
            Assert.AreEqual(1f, Shown());
        }

        [UnityTest]
        public IEnumerator HiddenActor_StateChanged_StaysHiddenUntilFadeIn([Values] bool isAdd)
        {
            _rig = new VnTestRig();
            _hero.transform.SetParent(_rig.Manager.transform, false);
            _hero.name = "hero(Clone)";
            AddAnimator();
            var actor = _hero.GetComponent<VnActorAnimator>();
            actor.ExecuteInit(Vector3.zero, Vector3.zero, Vector3.one, null);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown());
            actor.FadeOut();
            yield return new WaitForSeconds(0.4f);

            if (isAdd)
            {
                actor.RemoveState("idle");
                actor.AddState("smile");
            }
            else actor.SwitchStateArray(new[] { "smile" });
            yield return StaysHidden(0.5f, "隐藏着时换状态");
            CollectionAssert.AreEqual(new[] { "idle", "smile" }, _hero.GetComponent<FakeAnimator>().Played, "动画照常切换");

            actor.FadeIn();
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown());
            Assert.AreEqual(2, _hero.GetComponent<FakeAnimator>().Played.Count);

            actor.FadeOut();
            yield return new WaitForSeconds(0.4f);
            actor.ExecuteInit(Vector3.zero, Vector3.zero, Vector3.one, null);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, Shown(), "重新初始化的照常出现");
        }

        [UnityTest]
        public IEnumerator ExecuteDestroyTwice_CompletesOnce([Values] bool isShown)
        {
            _rig = new VnTestRig();
            _hero.transform.SetParent(_rig.Manager.transform, false);
            AddAnimator();
            var actor = _hero.GetComponent<VnActorAnimator>();
            if (isShown)
            {
                actor.ExecuteInit(Vector3.zero, Vector3.zero, Vector3.one, null);
                yield return new WaitForSeconds(0.4f);
            }
            int first = 0, second = 0;
            actor.ExecuteDestroy(() => first++);
            actor.ExecuteDestroy(() => second++);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(1, first);
            Assert.AreEqual(0, second);
            Assert.IsFalse(actor);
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

        // 只有写了环境音字段的句子才切换：写新的就换，写空就停，没写的一直放着；三个字段各管各的
        [UnityTest]
        public IEnumerator Ambient_ChangesOnlyOnLinesThatConfigureIt()
        {
            Build(VnTestRig.Line("AudioAmbient1", "wind", "AudioSFX1", "bang", "AudioVoice1", "hello"), VnTestRig.Line(),
                VnTestRig.Line("AudioAmbient1", "wind", "AudioAmbient2", "birds"), VnTestRig.Line("AudioAmbient1", "rain"),
                VnTestRig.Line("AudioAmbient2", ""), VnTestRig.Line());
            yield return null;
            var channels = _rig.Audio.Channels;
            var calls = _rig.Audio.Calls;
            Assert.AreEqual("wind", channels["AudioAmbient1"]);

            calls.Clear();
            _rig.Continue();
            yield return null;
            CollectionAssert.AreEquivalent(new[] { "stop bang", "stop hello" }, calls, "没写环境音：环境音不动，音效与语音照旧停下");

            calls.Clear();
            _rig.Continue();
            yield return null;
            CollectionAssert.AreEqual(new[] { "channel birds" }, calls, "重复写同一条不从头放");

            calls.Clear();
            _rig.Continue();
            yield return null;
            CollectionAssert.AreEqual(new[] { "channel rain" }, calls);
            Assert.AreEqual("birds", channels["AudioAmbient2"], "另一个字段不受影响");

            calls.Clear();
            _rig.Continue();
            yield return null;
            CollectionAssert.AreEqual(new[] { "stopchannel AudioAmbient2" }, calls);

            _rig.Continue();
            yield return null;
            Assert.AreEqual("rain", channels["AudioAmbient1"]);
            _rig.Manager.AbortVnStory();
            Assert.IsEmpty(channels, "收场后停下");
        }

        [UnityTest]
        public IEnumerator AmbientThatEnded_PlaysAgainWhenRepeated()
        {
            Build(VnTestRig.Line("AudioAmbient1", "bird"), VnTestRig.Line("AudioAmbient1", "bird"));
            yield return null;
            _rig.Audio.Channels.Clear();   // 不循环的一声鸟叫，响完了
            _rig.Continue();
            yield return null;
            Assert.AreEqual(2, _rig.Audio.Calls.FindAll(c => c == "channel bird").Count);
        }

        [UnityTest]
        public IEnumerator DelayedAmbient_StartsAtOnceWhenLineIsSkipped()
        {
            Build(VnTestRig.Line("AudioAmbient1", "wind|1|1|5"), VnTestRig.Line());
            yield return null;
            Assert.IsEmpty(_rig.Audio.Channels);
            _rig.Continue();
            yield return null;
            Assert.AreEqual("wind", _rig.Audio.Channels["AudioAmbient1"]);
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

        [UnityTest]
        public IEnumerator Head_FadesItself_NotTheDialogueUi([Values] bool hasOwnGroup)
        {
            // 真的预制体是激活着的，实例化时动画播放器当场就认定往哪写透明度：挂到未激活的父物体下来模拟
            var folder = new GameObject("prefabs");
            folder.SetActive(false);
            var prefab = new GameObject("head", typeof(RectTransform));
            prefab.transform.SetParent(folder.transform, false);
            FakeAnimator.AddActor(prefab, out var animator);
            animator.WritesCanvasGroup = true;
            animator.FadeDuration = 0.3f;
            if (hasOwnGroup) prefab.AddComponent<CanvasGroup>();
            Build(VnTestRig.Line(), VnTestRig.Line());
            _rig.Assets.Available["head"] = prefab;
            yield return new WaitForSeconds(0.1f); // 躲开刚加载完卡顿的那一帧
            var dialogue = new GameObject("Dialogue", typeof(RectTransform)).AddComponent<CanvasGroup>();
            dialogue.transform.SetParent(_rig.Manager.transform, false);
            typeof(VnStoryManager).GetMethod("LoadDialogueHeadPrefab", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_rig.Manager, new object[] { "head", "head", dialogue.transform, null, -1f });

            var head = dialogue.transform.GetChild(0).GetComponent<FakeAnimator>();
            bool isFading = false;
            for (float t = 0f; t < 1f; t += Time.deltaTime)
            {
                Assert.AreEqual(1f, dialogue.alpha, "对话界面不该跟着头像变暗");
                isFading |= head.Alpha > 0f && head.Alpha < 1f;
                yield return null;
            }
            Assert.IsTrue(isFading, "头像自己照常淡入");
            Assert.AreEqual(1f, head.Alpha);
            Assert.AreEqual(1, head.GetComponents<CanvasGroup>().Length);
            Assert.AreEqual(1f, head.GetComponent<CanvasGroup>().alpha);

            head.GetComponent<VnActorAnimator>().ExecuteDestroy();
            while (head)
            {
                Assert.AreEqual(1f, dialogue.alpha, "头像退场时也一样");
                yield return null;
            }
            Assert.AreEqual(1f, dialogue.alpha);
            Object.DestroyImmediate(folder);
        }

        [UnityTest]
        public IEnumerator HeadRemovedBeforeItsPanelEverShows_LeavesNoSubscription()
        {
            FakeAnimator.AddActor(_hero, out _);
            Build(VnTestRig.Line(), VnTestRig.Line());
            yield return null;
            // 字幕面板一直没打开：头像自己是激活的，却从没真的激活过，销毁时不会来 OnDestroy
            var panel = new GameObject("Panel");
            panel.SetActive(false);
            panel.transform.SetParent(_rig.Manager.transform, false);
            typeof(VnStoryManager).GetMethod("LoadDialogueHeadPrefab", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_rig.Manager, new object[] { "hero", "hero", panel.transform, null, -1f });
            var head = panel.transform.GetChild(0).GetComponent<VnActorAnimator>();
            Assert.IsTrue(head.gameObject.activeSelf);
            head.ExecuteDestroy();
            yield return null;
            Assert.IsFalse(head);
            _rig.Manager.SetPlaybackRate(2f, 2f); // 留着订阅的话这里会报错
        }

        [UnityTest]
        public IEnumerator HeadAnimAlone_ChangesTheHeadOnStage_WithoutReloading()
        {
            FakeAnimator.AddActor(_hero, out _);
            Build(VnTestRig.Line(), VnTestRig.Line());
            // 标准字幕面板只用来给头像预制体找锚点，界面组件保持未激活
            var uiObject = new GameObject("Ui", typeof(RectTransform));
            uiObject.SetActive(false);
            uiObject.transform.SetParent(_rig.Manager.transform, false);
            var anchor = new GameObject("Anchor", typeof(RectTransform)).transform;
            anchor.SetParent(_rig.Manager.transform, false);
            var portrait = new GameObject("Portrait").AddComponent<UnityEngine.UI.Image>();
            portrait.transform.SetParent(anchor, false);
            var ui = uiObject.AddComponent<StandardDialogueUI>();
            var panel = uiObject.AddComponent<StandardUISubtitlePanel>();
            panel.portraitImage = portrait;
            if (ui.conversationUIElements == null) ui.conversationUIElements = new StandardUIDialogueControls();
            ui.conversationUIElements.standardSubtitleControls.ForceOverrideSubtitlePanel(panel);
            DialogueManager.instance.dialogueUI = ui;

            Head("DialogueHeadAnim", "smile");
            Assert.AreEqual(1, anchor.childCount, "场上没有头像时忽略");

            Head("DialogueHeadPrefab", "hero", "DialogueHeadAnim", "idle");
            var head = anchor.GetChild(1).GetComponent<FakeAnimator>();
            yield return null;
            CollectionAssert.AreEqual(new[] { "idle" }, head.Played);

            Head("DialogueHeadAnim", "smile");
            CollectionAssert.AreEqual(new[] { "idle", "smile" }, head.Played);
            Assert.AreSame(head.transform, anchor.GetChild(1), "不应重新创建");

            Head("DialogueHeadAnim", "");
            Head("DialogueHeadAnim", "smile");
            CollectionAssert.AreEqual(new[] { "idle", "smile" }, head.Played, "模板里留着的空字段不算：表情还在，同一个不会重新起播");

            Head("DialogueHeadPrefab", "");
            Head("DialogueHeadAnim", "idle");
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(1, anchor.childCount, "清掉头像之后只写动画，不应把它叫回来");
        }

        // 按给定的演出字段走一遍头像预制体的处理
        private void Head(params string[] fields)
        {
            var entry = VnTestRig.Conversation(9, "Head", fields).dialogueEntries[1];
            var speaker = DialogueManager.currentConversationState.subtitle.speakerInfo;
            var subtitle = new Subtitle(speaker, speaker, FormattedText.Parse("x"), "", "", entry);
            typeof(VnStoryManager).GetMethod("OnConversationLineDialogueHeadPrefabChange", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_rig.Manager, new object[] { subtitle });
        }

        [UnityTest]
        public IEnumerator BackgroundFadeDurationField_TakesEffectAndStays()
        {
            Build(VnTestRig.Line("BackgroundFadeDuration", "1.5"), VnTestRig.Line(), VnTestRig.Line("BackgroundFadeDuration", "快"));
            yield return null;
            Assert.AreEqual(1.5f, _rig.Manager.backgroundFadeDuration);
            _rig.Continue();
            _rig.Continue();
            Assert.AreEqual(1.5f, _rig.Manager.backgroundFadeDuration, "认不出的数字保持原值");
        }

        [UnityTest]
        public IEnumerator GameplayField_EveryLine_TellsMissingFromEmpty()
        {
            Build(VnTestRig.Line("Guide", "door"), VnTestRig.Line("Guide", ""), VnTestRig.Line());
            var everyLine = new System.Collections.Generic.List<string>();
            var onlyValues = new System.Collections.Generic.List<string>();
            _rig.Manager.StopVnStory();
            yield return new WaitForSeconds(0.6f);
            _rig.Manager.RegisterGameplaySystem("Guide", everyLine.Add, true);
            _rig.Player.Play("A");
            _rig.Continue();
            _rig.Continue();
            CollectionAssert.AreEqual(new[] { "door", "", null }, everyLine);

            _rig.Manager.StopVnStory();
            yield return new WaitForSeconds(0.6f);
            _rig.Manager.UnregisterGameplaySystem("Guide");
            _rig.Manager.RegisterGameplaySystem("Guide", onlyValues.Add);
            _rig.Player.Play("A");
            _rig.Continue();
            _rig.Continue();
            CollectionAssert.AreEqual(new[] { "door" }, onlyValues);
            Assert.AreEqual(3, everyLine.Count, "注销后不应再回调");
        }

        [Test]
        public void VariableGetter_CanBeUnregistered()
        {
            Build(VnTestRig.Line());
            _rig.Manager.RegisterVariableGetter("Gold", () => 5);
            _rig.Manager.SetAllVariablesToDialogueSystem();
            Assert.IsTrue(_rig.Manager.UnregisterVariableGetter("Gold"));
            Assert.IsFalse(_rig.Manager.UnregisterVariableGetter("Gold"));

            DialogueLua.SetVariable("Gold", 7);
            _rig.Manager.SetAllVariablesToDialogueSystem();
            Assert.AreEqual(7, DialogueLua.GetVariable("Gold").asInt, "注销后不应再被覆盖");
        }
    }
}
