using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace Ale.VnFramework.Tests
{
    /// <summary>已读记录编解码：往返不丢信息；坏数据一律返回失败，不抛异常、不留半份结果。</summary>
    public class VnReadHistoryCodecTests
    {
        private const byte None = VnReadHistoryCodec.StatusUntouched;
        private const byte Displayed = VnReadHistoryCodec.StatusDisplayed;
        private const byte Offered = VnReadHistoryCodec.StatusOffered;

        private static FVnReadRecord Record(int id, params byte[] statuses)
        {
            var bits = new byte[VnReadHistoryCodec.ByteLengthFor(statuses.Length)];
            for (int i = 0; i < statuses.Length; i++) VnReadHistoryCodec.SetStatus(bits, i, statuses[i]);
            return new FVnReadRecord { conversationId = id, titleHash = (uint)id * 31u, capacity = statuses.Length, bits = bits };
        }

        private static byte[] StatusesOf(FVnReadRecord record)
        {
            var statuses = new byte[record.capacity];
            for (int i = 0; i < statuses.Length; i++) statuses[i] = VnReadHistoryCodec.GetStatus(record.bits, i);
            return statuses;
        }

        private static string Bytes(Action<BinaryWriter> write)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                write(w);
                w.Flush();
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        private static void AssertRejected(string encoded, string because)
        {
            var ok = VnReadHistoryCodec.TryDecode(encoded, out var records, out var error);
            Assert.IsFalse(ok, because);
            Assert.IsEmpty(records, because + "：失败时不应留下半份记录");
            Assert.IsNotEmpty(error, because + "：应给出原因");
        }

        [Test]
        public void RoundTrip_KeepsEveryStatus()
        {
            // 第一条混合三种状态且容量不是 4 的倍数；第二条除 START 外全部一致，走塌缩分支
            var source = new List<FVnReadRecord>
            {
                Record(7, None, Displayed, Offered, None, Displayed, Offered, Displayed),
                Record(12, None, Displayed, Displayed, Displayed, Displayed),
            };

            Assert.IsTrue(VnReadHistoryCodec.TryDecode(VnReadHistoryCodec.Encode(source), out var decoded, out var error), error);

            Assert.AreEqual(source.Count, decoded.Count);
            foreach (var expected in source)
            {
                var actual = decoded.Find(r => r.conversationId == expected.conversationId);
                Assert.AreEqual(expected.titleHash, actual.titleHash);
                CollectionAssert.AreEqual(StatusesOf(expected), StatusesOf(actual), $"会话 {expected.conversationId}");
            }
        }

        [Test]
        public void FullyReadConversation_CollapsesToFixedSize()
        {
            var statuses = new byte[4000];
            for (int i = 1; i < statuses.Length; i++) statuses[i] = Displayed;

            var raw = Convert.FromBase64String(VnReadHistoryCodec.Encode(new List<FVnReadRecord> { Record(1, statuses) }));
            Assert.AreEqual(2 + 4 + 13 + 4, raw.Length, "版本 + 段数 + 一段 13 字节 + 段数，不应带 1000 字节的位图");
        }

        [Test]
        public void NothingRead_IsEmptyString_AndDecodesBack()
        {
            Assert.AreEqual(string.Empty, VnReadHistoryCodec.Encode(new List<FVnReadRecord> { Record(1, None, None, None) }));

            Assert.IsTrue(VnReadHistoryCodec.TryDecode(string.Empty, out var records, out _));
            Assert.IsEmpty(records);
        }

        [Test]
        public void TruncatedAtAnyByte_IsRejected()
        {
            var raw = Convert.FromBase64String(VnReadHistoryCodec.Encode(new List<FVnReadRecord>
            {
                Record(1, None, Displayed, Displayed),
                Record(2, None, Displayed, Offered, Displayed, Displayed),
                Record(3, None, Offered, Displayed, Displayed, Displayed),
            }));

            for (int length = 1; length < raw.Length; length++)
                AssertRejected(Convert.ToBase64String(raw, 0, length), $"截断到 {length}/{raw.Length} 字节");
        }

        [Test]
        public void UnknownVersion_IsRejected()
        {
            var raw = Convert.FromBase64String(VnReadHistoryCodec.Encode(new List<FVnReadRecord> { Record(1, None, Displayed) }));
            BitConverter.GetBytes((ushort)(VnReadHistoryCodec.Version + 1)).CopyTo(raw, 0);

            AssertRejected(Convert.ToBase64String(raw), "版本号不认识");
        }

        [Test]
        public void MalformedData_IsRejected()
        {
            AssertRejected("不是Base64", "不是 Base64");
            AssertRejected(Bytes(w => { w.Write(VnReadHistoryCodec.Version); w.Write(-1); }), "段数为负");
            AssertRejected(Bytes(w => { w.Write(VnReadHistoryCodec.Version); w.Write(int.MaxValue); }), "段数远超实际数据");

            foreach (var capacity in new[] { 0, -1, VnReadHistoryCodec.MaxCapacity + 1 })
            {
                AssertRejected(Bytes(w =>
                {
                    w.Write(VnReadHistoryCodec.Version);
                    w.Write(1);
                    w.Write(5);
                    w.Write(0u);
                    w.Write(capacity);
                    w.Write(Displayed);
                }), $"容量 {capacity}");
            }

            AssertRejected(Bytes(w =>
            {
                w.Write(VnReadHistoryCodec.Version);
                w.Write(0);
                w.Write(1);
                w.Write(5);
                w.Write(0u);
                w.Write(4);
                w.Write(2);     // 容量 4 只需要 1 字节
                w.Write(new byte[2]);
            }), "位图比容量长");
        }
    }
}
