using System.Text.RegularExpressions;
using Ale.VnFramework.Conditions;
using NUnit.Framework;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ale.VnFramework.Tests
{
    /// <summary>剧本条件里的参数：取不到值时条件不成立，不能当成 0 而静默通过。</summary>
    public class VnConditionLuaTests
    {
        private VnTestRig _rig;

        [SetUp]
        public void SetUp()
        {
            _rig = new VnTestRig();
            VnConditionSources.RegisterNumber("好感度", () => 5);
        }

        [TearDown]
        public void TearDown()
        {
            VnConditionSources.UnregisterNumber("好感度");
            _rig.Dispose();
        }

        private static bool Compare(string amount)
            => Lua.IsTrue($"AleCond_Condition_NumberCompare(\"好感度\", \"大于等于\", {amount}) == true", false, false);

        [Test]
        public void Number_IsCompared()
        {
            Assert.IsTrue(Compare("5"));
            Assert.IsTrue(Compare("\"4.5\""), "写成字符串的数字也认");
            Assert.IsFalse(Compare("6"));
        }

        [Test]
        public void MissingVariable_FailsWithWarning()
        {
            LogAssert.Expect(LogType.Warning, new Regex("需要一个数值"));
            Assert.IsFalse(Compare("Variable[\"没有这个变量\"]"));
        }
    }
}
