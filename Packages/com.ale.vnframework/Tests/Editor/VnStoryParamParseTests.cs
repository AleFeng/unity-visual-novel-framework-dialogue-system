using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Ale.VnFramework.Tests
{
    /// <summary>
    /// 剧本节点参数（<c>a|b|c</c>）的解析。解析方法是 <see cref="VnStoryManager"/> 的私有静态方法，
    /// 经反射调用，不为测试改可见性。
    /// </summary>
    public class VnStoryParamParseTests
    {
        // out / ref 参数由反射写回 args，调用后直接从里面取
        private static object[] Parse(string method, params object[] args)
        {
            var info = typeof(VnStoryManager).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(info, $"VnStoryManager.{method} 不存在，改名后要同步本测试");
            info.Invoke(null, args);
            return args;
        }

        private static object[] ParseAudio(string text) => Parse("ParseStringAndThreeFloat", text, null, null, null, null);

        // 德语区用逗号作小数点：跟随系统区域解析的话，"1.5" 会失败
        [Test]
        public void Numbers_IgnoreSystemCulture()
        {
            // 手动切换：Unity 的测试运行器不理会 [SetCulture]
            var original = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            try
            {
                // 前提：区域确实切过去了，否则下面的断言证明不了什么
                Assert.IsFalse(float.TryParse("1.5", NumberStyles.Float, CultureInfo.CurrentCulture, out _));

                Assert.AreEqual(1.5f, Parse("ParseFloat", "1.5", -1f)[1]);

                var args = Parse("ParseVector3AndFloat", "1.5|-2.25|0|0.5", null, null, Vector3.one, 1f);
                Assert.AreEqual(new Vector3(1.5f, -2.25f, 0f), args[1]);
                Assert.AreEqual(0.5f, args[2]);
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        [Test]
        public void InvalidNumber_KeepsDefault()
        {
            Assert.AreEqual(-1f, Parse("ParseFloat", "abc", -1f)[1]);

            // 音频参数靠 -1 区分「没配」与「配了 0」
            var args = ParseAudio("bgm|abc|0");
            Assert.AreEqual("bgm", args[1]);
            Assert.AreEqual(-1f, args[2]);
            Assert.AreEqual(0f, args[3]);
            Assert.AreEqual(-1f, args[4]);
        }

        [Test]
        public void MissingTrailingParts_KeepDefault()
        {
            var vector = Parse("ParseVector3AndFloat", "3|4", null, null, new Vector3(7f, 8f, 9f), 1f);
            Assert.AreEqual(new Vector3(3f, 4f, 9f), vector[1]);
            Assert.AreEqual(1f, vector[2]);

            var prefab = Parse("ParseStringAndFloat", "Actor", null, null, -1f);
            Assert.AreEqual("Actor", prefab[1]);
            Assert.AreEqual(-1f, prefab[2]);

            var full = ParseAudio("voice|0.8|1.2|2");
            CollectionAssert.AreEqual(new object[] { "voice", 0.8f, 1.2f, 2f }, new[] { full[1], full[2], full[3], full[4] });
        }

        // 中间留空表示「这一项用默认值」，后面的参数不能前移
        [Test]
        public void EmptyMiddleParts_KeepDefault_WithoutShifting()
        {
            var pitchOnly = ParseAudio("Key||1.2");
            CollectionAssert.AreEqual(new object[] { "Key", -1f, 1.2f, -1f }, new[] { pitchOnly[1], pitchOnly[2], pitchOnly[3], pitchOnly[4] });
            var delayOnly = ParseAudio("Key|||2");
            CollectionAssert.AreEqual(new object[] { "Key", -1f, -1f, 2f }, new[] { delayOnly[1], delayOnly[2], delayOnly[3], delayOnly[4] });

            var vector = Parse("ParseVector3AndFloat", "1||2", null, null, new Vector3(7f, 8f, 9f), 1f);
            Assert.AreEqual(new Vector3(1f, 8f, 2f), vector[1]);
            var speedOnly = Parse("ParseVector3AndFloat", "|||0.5", null, null, new Vector3(7f, 8f, 9f), 1f);
            Assert.AreEqual(new Vector3(7f, 8f, 9f), speedOnly[1]);
            Assert.AreEqual(0.5f, speedOnly[2]);
        }

        // 动画状态是一串 Key，没有位置含义，空段照旧忽略
        [Test]
        public void StateList_IgnoresEmptyParts()
            => CollectionAssert.AreEqual(new[] { "Idle", "Smile" }, (string[])Parse("ParseStringArray", "Idle||Smile|", null)[1]);

        [TestCase(null)]
        [TestCase("")]
        public void EmptyText_IsNotAnError(string text)
        {
            Assert.IsNull(Parse("ParseStringAndFloat", text, null, null, -1f)[1]);
            Assert.IsNull(ParseAudio(text)[1]);
            Assert.IsEmpty((string[])Parse("ParseStringArray", text, null)[1]);
            Assert.AreEqual(Vector3.one, Parse("ParseVector3AndFloat", text, null, null, Vector3.one, 1f)[1]);
        }
    }
}
