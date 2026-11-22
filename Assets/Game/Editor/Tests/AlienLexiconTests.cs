using System;
using System.Collections.Generic;
using GroundingGame.Companion;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.World;
using NUnit.Framework;

namespace GroundingGame.EditorTests
{
    public class AlienLexiconTests
    {
        private static AlienLexicon With(params string[] words)
        {
            return new AlienLexicon(() => words);
        }

        private static List<string> Tokens(params string[] tokens)
        {
            return new List<string>(tokens);
        }

        private static ObjectDescriptor Item(ShapeTag shape, ColorTag color, SizeTag size = SizeTag.Medium, CategoryTag category = CategoryTag.None)
        {
            return new ObjectDescriptor { shape = shape, color = color, size = size, category = category };
        }

        [Test]
        public void TiersFollowVocabularySize()
        {
            Assert.AreEqual(0, AlienLexicon.TierFor(0));
            Assert.AreEqual(1, AlienLexicon.TierFor(1));
            Assert.AreEqual(1, AlienLexicon.TierFor(3));
            Assert.AreEqual(2, AlienLexicon.TierFor(4));
            Assert.AreEqual(2, AlienLexicon.TierFor(8));
            Assert.AreEqual(3, AlienLexicon.TierFor(9));
            Assert.AreEqual(3, AlienLexicon.TierFor(14));
            Assert.AreEqual(4, AlienLexicon.TierFor(15));
            Assert.AreEqual(new[] { 3, 6, 8, 10, 12 }, new[]
            {
                AlienLexicon.MaxTokens(0), AlienLexicon.MaxTokens(1), AlienLexicon.MaxTokens(2),
                AlienLexicon.MaxTokens(3), AlienLexicon.MaxTokens(4)
            });
        }

        [Test]
        public void HelpersUnlockByTierToAboutEighty()
        {
            Assert.AreEqual(0, new List<string>(AlienLexicon.HelpersUpTo(0)).Count);
            CollectionAssert.AreEquivalent(new[] { "me", "you", "yes", "no", "not", "this", "good", "bad" }, new List<string>(AlienLexicon.HelpersUpTo(1)));
            CollectionAssert.Contains(new List<string>(AlienLexicon.HelpersUpTo(2)), "give");
            CollectionAssert.Contains(new List<string>(AlienLexicon.HelpersUpTo(3)), "because");
            int all = new List<string>(AlienLexicon.HelpersUpTo(4)).Count;
            Assert.That(all, Is.InRange(75, 85));
            CollectionAssert.AllItemsAreUnique(new List<string>(AlienLexicon.HelpersUpTo(4)));
        }

        [Test]
        public void AllowedHoldsScreenedTaughtWordsHelpersNoisesAndPunctuation()
        {
            AlienLexicon lexicon = With("Blork", "shit", "glow cube");
            List<string> allowed = lexicon.Allowed();

            CollectionAssert.Contains(allowed, "blork");
            CollectionAssert.Contains(allowed, "glow cube", "phrases stay one token");
            CollectionAssert.DoesNotContain(allowed, "shit");
            CollectionAssert.Contains(allowed, "good");
            CollectionAssert.DoesNotContain(allowed, "want", "tier 2 helpers stay locked with two words");
            CollectionAssert.Contains(allowed, "glorp");
            foreach (string mark in new[] { "!", "?", ",", "..." })
            {
                CollectionAssert.Contains(allowed, mark);
            }
        }

        [Test]
        public void NoWordsMeansNoisesOnly()
        {
            AlienLexicon lexicon = With();
            Assert.AreEqual(0, lexicon.Tier);
            Assert.IsNull(lexicon.Validate(Tokens("blip", "?", "zzk", "!"), (string)null));
            StringAssert.StartsWith("uses a word it was never taught", lexicon.Validate(Tokens("me", "good"), (string)null));
        }

        [Test]
        public void ValidLinesPass()
        {
            AlienLexicon lexicon = With("blork");
            Assert.IsNull(lexicon.Validate(Tokens("blork", "!", "good", "!"), "blork"));
            Assert.IsNull(lexicon.Validate(Tokens("glorp", "?"), (string)null));
        }

        [Test]
        public void InvalidLinesAreCaught()
        {
            AlienLexicon lexicon = With("blork", "zib");
            StringAssert.StartsWith("uses a word it was never taught", lexicon.Validate(Tokens("blork", "banana"), (string)null));
            Assert.AreEqual("does not use a focus word", lexicon.Validate(Tokens("blork", "good"), "zib"));
            Assert.AreEqual("repeats \"blork\"", lexicon.Validate(Tokens("blork", "!", "blork", "!", "blork"), (string)null));
            Assert.AreEqual("too long for what it knows", lexicon.Validate(Tokens("me", "you", "yes", "no", "this", "good", "bad"), (string)null));
            Assert.AreEqual("starts with punctuation", lexicon.Validate(Tokens("!", "blork"), (string)null));
            Assert.AreEqual("empty", lexicon.Validate(Tokens(), (string)null));
        }

        [Test]
        public void AnyOneFocusWordIsEnough()
        {
            AlienLexicon lexicon = With("mug", "lamp", "zib");
            var focus = new[] { "mug", "lamp" };
            Assert.IsNull(lexicon.ValidateAround(Tokens("lamp", "?", "no", "!"), focus));
            Assert.AreEqual("does not use a focus word", lexicon.ValidateAround(Tokens("zib", "!"), focus));
            Assert.IsNull(lexicon.ValidateAround(Tokens("zib", "!"), new[] { "never-taught" }), "an unspeakable focus word is not required");
        }

        [Test]
        public void OnlyOneNoiseFromTierTwo()
        {
            Assert.IsNull(With("blork").Validate(Tokens("glorp", "blip", "blork"), (string)null), "T1 may still babble");
            AlienLexicon lexicon = With("blork", "zib", "wub", "fen");
            Assert.AreEqual("more than one noise", lexicon.Validate(Tokens("glorp", "blork", "blip"), "blork"));
            Assert.IsNull(lexicon.Validate(Tokens("glorp", "!", "blork", "is", "good"), "blork"));
        }

        [Test]
        public void WordSaladIsRejected()
        {
            AlienLexicon lexicon = With("blork", "zib", "wub", "fen");
            Assert.AreEqual("word salad", lexicon.Validate(Tokens("blork", "is", "zib", "and", "wub", "fen"), "blork"));
            Assert.IsNull(lexicon.Validate(Tokens("blork", "is", "zib", "and", "wub"), "blork"), "two other taught words are fine");
        }

        [Test]
        public void EveryTemplateIsValidAtItsTier()
        {
            var vocabularies = new[]
            {
                new string[0],
                new[] { "blork", "mug" },
                new[] { "blork", "zib", "wub", "mug" },
                new[] { "blork", "zib", "wub", "fen", "ka", "lo", "mi", "nu", "mug" },
                new[] { "blork", "zib", "wub", "fen", "ka", "lo", "mi", "nu", "po", "qa", "ri", "su", "tu", "vo", "mug" }
            };

            for (int tier = 0; tier < vocabularies.Length; tier++)
            {
                AlienLexicon lexicon = With(vocabularies[tier]);
                Assert.AreEqual(tier, lexicon.Tier);

                foreach (SpeechTone tone in Enum.GetValues(typeof(SpeechTone)))
                {
                    foreach (bool focus in new[] { false, true })
                    {
                        foreach (bool item in new[] { false, true })
                        {
                            if ((focus || item) && tier == 0)
                            {
                                continue;
                            }

                            foreach (string[] template in AlienLexicon.Templates(tone, tier, focus, item))
                            {
                                var tokens = new List<string>();
                                foreach (string token in template)
                                {
                                    tokens.Add(token == "{w}" ? "blork" : token == "{i}" ? "mug" : token);
                                }

                                Assert.IsNull(lexicon.ValidateAround(tokens, focus ? new[] { "blork", "mug" } : null),
                                    "tier " + tier + " " + tone + " focus " + focus + " item " + item + ": " + string.Join(" ", tokens));
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void SpecTemplatesExist()
        {
            Assert.AreEqual("Blip? Zzk!", AlienLexicon.Render(AlienLexicon.Templates(SpeechTone.Neutral, 0, false)[0], SpeechTone.Neutral));
            Assert.AreEqual("Wib! Me good!", AlienLexicon.Render(Fill(AlienLexicon.Templates(SpeechTone.Happy, 1, true)[0], "wib", null), SpeechTone.Happy));
            Assert.AreEqual("Mug not lamp. Hrrm…", AlienLexicon.Render(Fill(AlienLexicon.Templates(SpeechTone.Sad, 2, true, true)[0], "lamp", "mug"), SpeechTone.Sad));
            Assert.AreEqual("Me think wib red. Wib good!", AlienLexicon.Render(Fill(AlienLexicon.Templates(SpeechTone.Neutral, 3, true, true)[0], "wib", "red"), SpeechTone.Neutral));
        }

        private static List<string> Fill(string[] template, string focus, string item)
        {
            var tokens = new List<string>();
            foreach (string token in template)
            {
                tokens.Add(token == "{w}" ? focus : token == "{i}" ? item : token);
            }

            return tokens;
        }

        [Test]
        public void TranslateBuildsAroundTheTaughtWordInTheLine()
        {
            AlienLexicon lexicon = With("blork");
            List<string> tokens = lexicon.Translate("Ah, \"Blork\"! I will remember that.", SpeechTone.Happy, 3);
            CollectionAssert.Contains(tokens, "blork");
            Assert.IsNull(lexicon.Validate(tokens, "blork"));

            List<string> none = lexicon.Translate("Nothing taught here.", SpeechTone.Sad, 1);
            CollectionAssert.DoesNotContain(none, "blork");
            Assert.IsNull(lexicon.Validate(none, (string)null));
        }

        [Test]
        public void TranslateAvoidsItsRecentLines()
        {
            AlienLexicon lexicon = With("blork");
            string first = AlienLexicon.Render(lexicon.Translate("blork", SpeechTone.Happy, 0), SpeechTone.Happy);
            string second = AlienLexicon.Render(lexicon.Translate("blork", SpeechTone.Happy, 0), SpeechTone.Happy);
            Assert.AreNotEqual(first, second);
        }

        [Test]
        public void RenderAttachesPunctuationCapitalisesAndEndsByTone()
        {
            Assert.AreEqual("Blork! Good! Yes!", AlienLexicon.Render(Tokens("blork", "!", "good", "!", "yes", "!"), SpeechTone.Happy));
            Assert.AreEqual("No… blork not bad…", AlienLexicon.Render(Tokens("no", "...", "blork", "not", "bad", "..."), SpeechTone.Sad));
            Assert.AreEqual("Blork good!", AlienLexicon.Render(Tokens("blork", "good"), SpeechTone.Happy));
            Assert.AreEqual("Blork bad…", AlienLexicon.Render(Tokens("blork", "bad"), SpeechTone.Sad));
            Assert.AreEqual("Blork red?", AlienLexicon.Render(Tokens("blork", "red", "."), SpeechTone.Neutral, true));
            Assert.AreEqual("Blork, good.", AlienLexicon.Render(Tokens("blork", ",", "good"), SpeechTone.Neutral));
            Assert.AreEqual("I think this is blork?", AlienLexicon.Render(Tokens("i", "think", "this", "is", "blork"), SpeechTone.Nonsense));
        }

        [Test]
        public void HighlightMarksTaughtWordsAndEscapesMarkup()
        {
            AlienLexicon lexicon = With("blork");
            Assert.AreEqual("<color=#00FFFF>Blork</color>! Good!", lexicon.Highlight("Blork! Good!", "#00FFFF"));
            Assert.AreEqual("Blorky good.", lexicon.Highlight("Blorky good.", "#00FFFF"));
            Assert.AreEqual("<noparse><</noparse>b<noparse>></noparse><color=#00FFFF>blork</color>",
                lexicon.Highlight("<b>blork", "#00FFFF"), "stray markup is shown, never parsed");
        }

        [Test]
        public void SchemaListsExactlyTheAllowedTokens()
        {
            string schema = With("blork").Schema();
            StringAssert.Contains("\"blork\"", schema);
            StringAssert.Contains("\"glorp\"", schema);
            StringAssert.Contains("\",\"", schema);
            StringAssert.DoesNotContain("\"want\"", schema);
            StringAssert.DoesNotContain("meaning", schema);
            StringAssert.Contains("\"required\":[\"words\"]", schema);
        }

        [Test]
        public void ItsWordForAnItemComesFromItsBeliefsNotTheName()
        {
            var knowledge = new KnowledgeBase(7);
            ObjectDescriptor blueCube = Item(ShapeTag.Cube, ColorTag.Blue);
            ObjectDescriptor blueBall = Item(ShapeTag.Sphere, ColorTag.Blue);
            ObjectDescriptor redBall = Item(ShapeTag.Sphere, ColorTag.Red);
            knowledge.Teach("blork", "cube-1", blueCube);
            knowledge.StageBelief("blork", GeneralizationAxis.Color, true);
            var lexicon = new AlienLexicon(knowledge);

            Assert.AreEqual("blork", lexicon.WordFor("cube-1", blueCube));
            Assert.AreEqual("blork", lexicon.WordFor("ball-2", blueBall), "it generalises along its belief");
            Assert.IsNull(lexicon.WordFor("ball-3", redBall));
            CollectionAssert.AreEqual(new[] { "this", "...", "zzk" }, lexicon.ItemTokens("ball-3", redBall));

            knowledge.Teach("zib", "ball-2", blueBall);
            Assert.AreEqual("zib", lexicon.WordFor("ball-2", blueBall), "a word taught on the item itself wins");
        }

        [Test]
        public void ACachedLineWithAForgottenWordIsNeverSpoken()
        {
            var knowledge = new KnowledgeBase(3);
            ObjectDescriptor cube = Item(ShapeTag.Cube, ColorTag.Blue);
            knowledge.Teach("blork", "cube-1", cube);
            knowledge.Teach("zib", "cube-2", Item(ShapeTag.Sphere, ColorTag.Red));
            var lexicon = new AlienLexicon(knowledge);

            var evidence = new GuessEvidence { askedWord = "zib", itemId = "cube-1", item = cube };
            FlavourPrompt prompt = AlienPrompts.InTaughtWords(AlienPrompts.Gloat(1, evidence), lexicon, evidence, SpeechTone.Happy, "Nailed it.");
            FlavourLine line = prompt.extract("{\"words\":[\"zib\",\"!\",\"blork\",\"good\",\"!\"]}");
            Assert.IsNull(prompt.validate(line));
            Assert.AreEqual("Nailed it.", line.subtitle, "the subtitle is the game's English, not the model's");

            string key = prompt.key;
            knowledge.Forget("blork");
            StringAssert.StartsWith("uses a word it was never taught", prompt.validate(line));
            Assert.AreNotEqual(key, AlienPrompts.InTaughtWords(AlienPrompts.Gloat(1, evidence), lexicon, evidence, SpeechTone.Happy).key,
                "the cache key moves with the lexicon version");
        }

        [Test]
        public void ThePromptPutsTheFactsLastWithFocusWords()
        {
            var knowledge = new KnowledgeBase(3);
            ObjectDescriptor cube = Item(ShapeTag.Cube, ColorTag.Blue);
            knowledge.Teach("blork", "cube-1", cube);
            var lexicon = new AlienLexicon(knowledge);
            var evidence = new GuessEvidence { askedWord = "blork", itemId = "cube-1", item = cube };

            FlavourPrompt prompt = AlienPrompts.InTaughtWords(AlienPrompts.Explain(1, evidence), lexicon, evidence, SpeechTone.Confident);
            Assert.AreEqual(AlienPrompts.ZibSystem, prompt.system);
            StringAssert.StartsWith("{\"situation\":", prompt.user);
            StringAssert.Contains("\"focus_words\":[\"blork\"]", prompt.user);
            Assert.AreEqual(2, prompt.examples.Count);
            Assert.That(prompt.temperature, Is.InRange(0.8f, 0.9f));
        }
    }
}
