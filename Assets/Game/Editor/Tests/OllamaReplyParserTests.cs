using GroundingGame.Language;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class OllamaReplyParserTests
    {
        private const int Slots = 3;

        private static ActionProposal Parse(string content)
        {
            return OllamaReplyParser.ParseExtraction(content, "raw", Slots);
        }

        private static string Reply(bool delivery, string target, bool any, string color, int slot)
        {
            return "{\"is_delivery\":" + (delivery ? "true" : "false") +
                   ",\"target\":\"" + target + "\",\"any_target\":" + (any ? "true" : "false") +
                   ",\"color\":\"" + color + "\",\"slot\":" + slot + "}";
        }

        [Test]
        public void PlainOrderKeepsEveryField()
        {
            ActionProposal p = Parse(Reply(true, "lamp", false, "red", 2));

            Assert.IsTrue(p.IsActionable);
            Assert.AreEqual("lamp", p.targetWord);
            Assert.AreEqual("red", p.color);
            Assert.AreEqual(2, p.recipientSlot);
            Assert.IsFalse(p.anyTarget);
            Assert.AreEqual(InputSource.Typed, p.source);
        }

        [Test]
        public void ColorRepeatedInTargetIsRemoved()
        {
            ActionProposal p = Parse(Reply(true, "the red lamp", false, "red", 0));

            Assert.AreEqual("lamp", p.targetWord);
            Assert.AreEqual("red", p.color);
        }

        [Test]
        public void ColorLeftOnlyInTargetMovesToColor()
        {
            ActionProposal p = Parse(Reply(true, "purple flarn", false, "", 1));

            Assert.AreEqual("flarn", p.targetWord);
            Assert.AreEqual("purple", p.color);
        }

        [Test]
        public void UntaughtWordsAreCopiedAsTyped()
        {
            Assert.AreEqual("glorp", Parse(Reply(true, "glorp", false, "", 2)).targetWord);
            Assert.AreEqual("big zib", Parse(Reply(true, "big zib", false, "", 0)).targetWord);
        }

        [Test]
        public void AnythingBecomesAnyTarget()
        {
            ActionProposal p = Parse(Reply(true, "anything", true, "blue", 3));

            Assert.IsTrue(p.anyTarget);
            Assert.IsNull(p.targetWord);
            Assert.AreEqual("blue", p.color);
            Assert.AreEqual(3, p.recipientSlot);
            Assert.IsTrue(p.IsActionable);
        }

        [Test]
        public void EmptyTargetWithColorOrSlotMeansAny()
        {
            Assert.IsTrue(Parse(Reply(true, "", false, "purple", 0)).anyTarget);
            Assert.IsTrue(Parse(Reply(true, "", false, "", 2)).anyTarget);
            Assert.IsTrue(Parse(Reply(true, "one", false, "yellow", 0)).anyTarget);
        }

        [Test]
        public void EmptyTargetWithNothingElseIsNotAnOrder()
        {
            ActionProposal p = Parse(Reply(true, "", false, "", 0));

            Assert.IsFalse(p.IsActionable);
            Assert.AreEqual(InterpretFailure.NoTargetWord, p.failureReason);
        }

        [Test]
        public void NotADeliveryIsRejected()
        {
            ActionProposal p = Parse(Reply(false, "lamp", false, "", 0));

            Assert.IsFalse(p.IsActionable);
            Assert.AreEqual(InterpretFailure.NoRecognisedAction, p.failureReason);
        }

        [Test]
        public void OutOfRangeSlotIsDropped()
        {
            Assert.AreEqual(0, Parse(Reply(true, "lamp", false, "", 7)).recipientSlot);
            Assert.AreEqual(0, Parse(Reply(true, "lamp", false, "", -1)).recipientSlot);
        }

        [Test]
        public void UnknownColorIsDropped()
        {
            ActionProposal p = Parse(Reply(true, "lamp", false, "crimson", 0));

            Assert.AreEqual("lamp", p.targetWord);
            Assert.IsNull(p.color);
        }

        [Test]
        public void BrokenJsonIsUnparseable()
        {
            Assert.AreEqual(InterpretFailure.UnparseableReply, Parse("FETCH|lamp|red|2").failureReason);
            Assert.AreEqual(InterpretFailure.UnparseableReply, Parse("").failureReason);
            Assert.AreEqual(InterpretFailure.UnparseableReply,
                OllamaReplyParser.ParseChat("not json", "raw", Slots).failureReason);
        }

        [Test]
        public void ChatEnvelopeIsUnwrapped()
        {
            string body = "{\"model\":\"m\",\"message\":{\"role\":\"assistant\",\"content\":" +
                          OllamaInterpreter.Quote(Reply(true, "cup", false, "green", 3)) + "},\"done\":true}";

            ActionProposal p = OllamaReplyParser.ParseChat(body, "raw", Slots);

            Assert.AreEqual("cup", p.targetWord);
            Assert.AreEqual("green", p.color);
            Assert.AreEqual(3, p.recipientSlot);
        }

        [Test]
        public void QuoteEscapesControlCharacters()
        {
            Assert.AreEqual("\"a\\\"b\\\\c\\n\\t\\u0001\"", OllamaInterpreter.Quote("a\"b\\c\n\t\u0001"));
        }
    }
}
