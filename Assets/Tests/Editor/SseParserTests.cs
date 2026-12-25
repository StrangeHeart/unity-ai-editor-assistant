using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>W3-01：SSE 流增量解析器（纯逻辑，不发真实网络请求）。</summary>
    public class SseParserTests
    {
        private static byte[] Utf8(string text)
        {
            return Encoding.UTF8.GetBytes(text);
        }

        private static List<SseEvent> FeedText(SseParser parser, string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            return parser.Feed(bytes, bytes.Length);
        }

        private static List<string> CollectDeltas(List<SseEvent> events)
        {
            List<string> deltas = new List<string>();
            foreach (SseEvent evt in events)
            {
                if (evt.Kind == SseEventKind.Delta)
                {
                    deltas.Add(evt.Text);
                }
            }

            return deltas;
        }

        [Test]
        public void Feed_SingleDeltaEvent_EmitsContent()
        {
            SseParser parser = new SseParser();

            List<SseEvent> events = FeedText(
                parser,
                "data: {\"choices\":[{\"index\":0,\"delta\":{\"content\":\"你好\"},\"finish_reason\":null}]}\n\n");

            CollectionAssert.AreEqual(new[] { "你好" }, CollectDeltas(events));
            Assert.IsFalse(parser.IsDone);
            Assert.IsFalse(parser.HasError);
        }

        [Test]
        public void Feed_FirstChunkWithRoleOnly_EmitsNoDelta()
        {
            SseParser parser = new SseParser();

            List<SseEvent> events = FeedText(
                parser,
                "data: {\"choices\":[{\"index\":0,\"delta\":{\"role\":\"assistant\",\"content\":\"\"},\"finish_reason\":null}]}\n\n");

            CollectionAssert.IsEmpty(events);
            Assert.IsFalse(parser.HasError);
        }

        [Test]
        public void Feed_LineSplitAcrossTwoChunks_WaitsForNewline()
        {
            SseParser parser = new SseParser();
            string line = "data: {\"choices\":[{\"delta\":{\"content\":\"SSE\"}}]}\n\n";
            int split = line.Length / 2;

            // 第一段没有换行符：不应产生事件，也不应报错（不能把半截 JSON 当坏数据）。
            List<SseEvent> first = FeedText(parser, line.Substring(0, split));
            CollectionAssert.IsEmpty(first);
            Assert.IsFalse(parser.HasError);

            // 补齐剩余部分后整行解析成功。
            List<SseEvent> second = FeedText(parser, line.Substring(split));
            CollectionAssert.AreEqual(new[] { "SSE" }, CollectDeltas(second));
        }

        [Test]
        public void Feed_Utf8CharSplitAcrossChunks_NoGarbledText()
        {
            SseParser parser = new SseParser();
            string line = "data: {\"choices\":[{\"delta\":{\"content\":\"中文\"}}]}\n";
            byte[] bytes = Utf8(line);

            // 找到「中」这个字的第一个字节位置，从它的 3 字节 UTF-8 编码中间切开。
            int charIndex = line.IndexOf('中');
            int byteIndex = Encoding.UTF8.GetByteCount(line.Substring(0, charIndex));
            Assert.Greater(bytes.Length - byteIndex, 3, "样例应包含完整的多字节字符");

            // 在「中」的 3 个字节中间切：先喂 2 个字节，再把剩下的喂进去。
            int firstLength = byteIndex + 2;
            byte[] firstChunk = new byte[firstLength];
            byte[] secondChunk = new byte[bytes.Length - firstLength];
            System.Buffer.BlockCopy(bytes, 0, firstChunk, 0, firstLength);
            System.Buffer.BlockCopy(bytes, firstLength, secondChunk, 0, secondChunk.Length);

            List<SseEvent> first = parser.Feed(firstChunk, firstChunk.Length);
            CollectionAssert.IsEmpty(first);

            List<SseEvent> second = parser.Feed(secondChunk, secondChunk.Length);
            CollectionAssert.AreEqual(new[] { "中文" }, CollectDeltas(second));
        }

        [Test]
        public void Feed_CrLfAndNonDataFields_Ignored()
        {
            SseParser parser = new SseParser();
            string text =
                ": keep-alive\r\n" +
                "event: message\r\n" +
                "id: 1\r\n" +
                "\r\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\"A\"}}]}\r\n" +
                "\r\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\"B\"}}]}\r\n" +
                "\r\n";

            List<SseEvent> events = FeedText(parser, text);

            CollectionAssert.AreEqual(new[] { "A", "B" }, CollectDeltas(events));
            Assert.IsFalse(parser.HasError);
        }

        [Test]
        public void Feed_FinishReasonAndUsage_Extracted()
        {
            SseParser parser = new SseParser();
            string text =
                "data: {\"choices\":[{\"delta\":{\"content\":\"完\"},\"finish_reason\":null}]}\n\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\"\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":18,\"completion_tokens\":97,\"total_tokens\":115}}\n\n";

            List<SseEvent> events = FeedText(parser, text);

            CollectionAssert.AreEqual(new[] { "完" }, CollectDeltas(events));
            Assert.AreEqual("stop", parser.FinishReason);
            Assert.IsTrue(parser.HasUsage);
            Assert.AreEqual(18, parser.PromptTokens);
            Assert.AreEqual(97, parser.CompletionTokens);
            Assert.AreEqual(115, parser.TotalTokens);
        }

        [Test]
        public void Feed_DoneMarker_StopsParsingFurtherData()
        {
            SseParser parser = new SseParser();
            string text =
                "data: {\"choices\":[{\"delta\":{\"content\":\"A\"}}]}\n\n" +
                "data: [DONE]\n\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\"不应再出现\"}}]}\n\n";

            List<SseEvent> events = FeedText(parser, text);

            CollectionAssert.AreEqual(new[] { "A" }, CollectDeltas(events));
            Assert.AreEqual(SseEventKind.Done, events[events.Count - 1].Kind);
            Assert.IsTrue(parser.IsDone);

            // 收到 [DONE] 之后再喂数据：一律忽略。
            List<SseEvent> more = FeedText(parser, "data: {\"choices\":[{\"delta\":{\"content\":\"late\"}}]}\n\n");
            CollectionAssert.IsEmpty(more);
        }

        [Test]
        public void Feed_InvalidJson_RecordsParseError()
        {
            SseParser parser = new SseParser();

            List<SseEvent> events = FeedText(parser, "data: {not-valid-json}\n\n");

            CollectionAssert.IsEmpty(events);
            Assert.IsTrue(parser.HasError);
            Assert.IsFalse(parser.IsApiError);
            Assert.IsNotEmpty(parser.ErrorMessage);
        }

        [Test]
        public void Feed_ApiErrorChunk_RecordsApiError()
        {
            SseParser parser = new SseParser();

            FeedText(parser, "data: {\"error\":{\"message\":\"Rate limit reached\",\"type\":\"rate_limit_error\",\"code\":\"rate_limit\"}}\n\n");

            Assert.IsTrue(parser.HasError);
            Assert.IsTrue(parser.IsApiError);
            Assert.AreEqual("Rate limit reached", parser.ErrorMessage);
        }

        [Test]
        public void Complete_FlushesLastLineWithoutTrailingNewline()
        {
            SseParser parser = new SseParser();

            // 最后一行没有换行符：Feed 阶段不能解析，Complete 时补解析。
            List<SseEvent> beforeComplete = FeedText(parser, "data: {\"choices\":[{\"delta\":{\"content\":\"尾\"}}]}");
            CollectionAssert.IsEmpty(beforeComplete);

            List<SseEvent> afterComplete = parser.Complete();
            CollectionAssert.AreEqual(new[] { "尾" }, CollectDeltas(afterComplete));
        }

        [Test]
        public void Complete_DoneWithoutTrailingNewline_SetsIsDone()
        {
            SseParser parser = new SseParser();

            List<SseEvent> beforeComplete = FeedText(parser, "data: [DONE]");
            CollectionAssert.IsEmpty(beforeComplete);
            Assert.IsFalse(parser.IsDone);

            List<SseEvent> afterComplete = parser.Complete();
            Assert.AreEqual(1, afterComplete.Count);
            Assert.AreEqual(SseEventKind.Done, afterComplete[0].Kind);
            Assert.IsTrue(parser.IsDone);
        }

        [Test]
        public void Complete_AfterDone_ReturnsEmpty()
        {
            SseParser parser = new SseParser();
            FeedText(parser, "data: [DONE]\n\n");

            CollectionAssert.IsEmpty(parser.Complete());
        }
    }
}
