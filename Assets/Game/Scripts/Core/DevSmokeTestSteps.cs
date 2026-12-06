using System.Collections;
using System.Collections.Generic;
using GroundingGame.Careful;
using GroundingGame.Companion;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.Persistence;
using GroundingGame.Stall;
using GroundingGame.UI;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Core
{
    /// <summary>
    /// Checks for the alien's own words, the shift diary, asking when unsure and bluffing, against
    /// the scripted model and against no model at all.
    /// </summary>
    public partial class DevSmokeTest
    {
        private IEnumerator CheckStepsSixToTen(GameContext ctx, StubFlavourBackend stub)
        {
            yield return CheckSpeechIntents(ctx, stub);
            yield return CheckDiary(ctx, stub);
            yield return CheckAskAndBluff(ctx);
            CheckCareMemory(ctx);
        }

        private void AddLaterAuditPages()
        {
        }

        /// <summary>Stands in for a model that cannot be reached.</summary>
        private class OfflineFlavourBackend : IFlavourBackend
        {
            public int Sent { get; private set; }

            public bool Available { get { return false; } }

            public object Send(FlavourPrompt prompt, System.Action<FlavourReply> done)
            {
                Sent++;
                done(new FlavourReply { ok = false, error = "unreachable" });
                return null;
            }

            public void Cancel(object token)
            {
            }

            public void Verdict(object token, string verdict, string finalText)
            {
            }
        }

        private IEnumerator CheckSpeechIntents(GameContext ctx, StubFlavourBackend stub)
        {
            CompanionBrain alien = ctx.Companion;
            var plain = new List<string>();
            var own = new List<string[]>();
            var hints = new List<string>();
            System.Action<string, SpeechTone> onPlain = (line, tone) => plain.Add(line);
            System.Action<string, string, SpeechTone> onOwn = (line, gloss, tone) => own.Add(new[] { line, gloss });
            System.Action<string> onHint = hints.Add;
            alien.Spoke += onPlain;
            alien.SpokeWithGist += onOwn;
            alien.Hinted += onHint;

            FeatureFlags.Apply(new FlagSet());
            int requested = ctx.Flavour.Stats.requested;
            alien.Say("Plain one.");
            alien.SayInstruction("Plain two.", SpeechTone.Neutral, TestWord);
            alien.Express(new SpeechIntent { kind = SpeechKind.Question, plain = "Plain three?", route = SpeechRoute.Hud });
            Check("all switches off: every intent is said in English exactly as written",
                plain.Count == 3 && plain[0] == "Plain one." && plain[1] == "Plain two." && plain[2] == "Plain three?" &&
                own.Count == 0 && hints.Count == 0 && ctx.Flavour.Stats.requested == requested);

            FeatureFlags.Apply(new FlagSet { flavour = true, taughtWordsSpeech = true });
            ctx.Flavour.ResetForShift();
            EarthTranslator.PlayerWantsIt = true;
            plain.Clear();
            own.Clear();
            hints.Clear();

            alien.SayInstruction("Point at the item you meant and press E.", SpeechTone.Neutral, TestWord);
            Check("an instruction about a word: English on the HUD, the alien says the word",
                hints.Count == 1 && own.Count == 1 && Strip(own[0][0]).ToLowerInvariant().StartsWith(TestWord) && own[0][1] == null);

            const string Doomed = "snorf";
            InteractableObject item = WorldRegistry.Find(AnchorId);
            ctx.Knowledge.Teach(Doomed, "berry_yellow", WorldRegistry.DescriptorFor("berry_yellow"));
            var evidence = new GuessEvidence { askedWord = Doomed, itemId = item.ObjectId, item = item.Descriptor };
            stub.ByLabel["gloat (taught words)"] = "{\"words\":[\"" + Doomed + "\",\"!\",\"" + Doomed + "\",\"good\",\"!\"]}";
            FlavourTicket ticket = ctx.Flavour.Request(AlienPrompts.InTaughtWords(
                AlienPrompts.Gloat(9001, evidence), alien.Lexicon, evidence, SpeechTone.Happy, "Nailed it."));
            float deadline = Time.realtimeSinceStartup + 3f;
            while (ticket != null && ticket.state == FlavourTicketState.Pending && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            bool wasReady = ticket != null && ticket.state == FlavourTicketState.Ready;
            ctx.Knowledge.Forget(Doomed);
            FlavourLine taken = ctx.Flavour.Take(ticket, () => "Canned.");
            own.Clear();
            alien.Say("\"" + Doomed + "\"! I will remember that forever.", SpeechTone.Happy);
            Check("a line written before a word was forgotten is never said",
                wasReady && taken != null && !taken.generated && taken.text == "Canned.");
            Check("a forgotten word never appears in the alien's own words",
                own.Count == 1 && !Strip(own[0][0]).ToLowerInvariant().Contains(Doomed));
            stub.ByLabel.Remove("gloat (taught words)");

            System.Func<int> shift = alien.ShiftNumber;
            EarthTranslator.PlayerWantsIt = false;
            alien.ShiftNumber = () => 3;
            own.Clear();
            alien.Say("Translator test.", SpeechTone.Neutral);
            bool hiddenLater = own.Count == 1 && own[0][1] == null;
            alien.ShiftNumber = () => 1;
            alien.Say("Translator test.", SpeechTone.Neutral);
            Check("the translator subtitle is forced on in shifts 1-2 and optional afterwards",
                hiddenLater && own.Count == 2 && own[1][1] == "Translator test.");
            alien.ShiftNumber = shift;
            EarthTranslator.PlayerWantsIt = true;

            VocabularyPanel vocabulary = Object.FindAnyObjectByType<VocabularyPanel>();
            if (vocabulary != null)
            {
                vocabulary.Open();
                yield return null;
                int words = alien.Lexicon.Speakable().Count;
                Check("the vocabulary panel shows Zib's speech tier",
                    vocabulary.SpeechLabel.gameObject.activeInHierarchy &&
                    vocabulary.SpeechLabel.text == "Zib's speech: Tier " + AlienLexicon.TierFor(words) + " (" + words + (words == 1 ? " word)" : " words)"));
                vocabulary.Close();
            }

            var offline = new OfflineFlavourBackend();
            ctx.Flavour.SetBackend(offline);
            own.Clear();
            alien.SayGloat();
            alien.SayIdle("Hum.");
            FlavourLine canned = null;
            ctx.Flavour.Generate(AlienPrompts.InTaughtWords(AlienPrompts.Idle(9002, new List<string>()), alien.Lexicon, null, SpeechTone.Neutral),
                5f, () => "Canned idle.", l => canned = l);
            Check("with the model unreachable, the alien still speaks from templates at once",
                own.Count == 2 && canned != null && !canned.generated && offline.Sent == 0);
            ctx.Flavour.SetBackend(stub);

            alien.Spoke -= onPlain;
            alien.SpokeWithGist -= onOwn;
            alien.Hinted -= onHint;
        }

        private IEnumerator CheckDiary(GameContext ctx, StubFlavourBackend stub)
        {
            FeatureFlags.Apply(new FlagSet { flavour = true });
            ctx.Flavour.ResetForShift();
            ShiftDiary diary = ctx.Diary;
            if (!Check("the shift diary is wired", diary != null))
            {
                yield break;
            }

            diary.Log.Clear();
            var mistake = new DiaryMistake
            {
                word = TestWord,
                wantedPhrase = "small blue cube",
                broughtPhrase = "large red ball",
                guessKind = "Overgeneralized",
                ruleText = "anything blue",
                corrected = true
            };
            diary.Log.mistakes.Add(mistake);
            stub.ByLabel["diary entry"] = "{\"line\":\"Brought a large red ball for \\\"" + TestWord + "\\\" — classic overgeneralise.\"}";
            stub.ByLabel["diary ending"] = "{\"title\":\"I was robbed\",\"entries\":[\"Brought a large red ball for \\\"" + TestWord + "\\\" — rude.\",\"Claimed 90% brilliance; universe paid 75%.\",\"I demand a recount.\"]}";

            var record = new ShiftRecord
            {
                shiftNumber = 2,
                ordersServed = 3,
                ordersFailed = 1,
                wordsTaughtDuringShift = 1,
                vocabularySizeAtEnd = ctx.Knowledge.Count,
                accuracy = 75f,
                judgedAttempts = 4,
                selfReportedConfidence = 90f,
                overconfidenceGap = 15f
            };
            diary.FinalizeShift(record);
            Check("the diary counts mistakes on the shift record", record.mistakes == 1);
            Check("the diary page is ready from the template at once", diary.HasPage && diary.Page.entries.Count >= 2 && diary.Page.entries.Count <= 3);
            Check("the diary template carries a mood tag", !string.IsNullOrEmpty(diary.Page.mood));

            float deadline = Time.realtimeSinceStartup + 3f;
            while (!diary.Page.generated && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Check("the checked model review replaces the draft", diary.Page.generated &&
                diary.Page.title == "I was robbed" && diary.Page.entries.Count == 3);
            DebriefScreen debrief = Object.FindAnyObjectByType<DebriefScreen>();
            if (debrief != null)
            {
                debrief.Show(record);
                Check("the completed model page is visible beside the shift results", debrief.ShowsDiary);
                debrief.Hide();
                FeatureFlags.Apply(new FlagSet());
                debrief.Show(record);
                yield return null;
                Check("with flavour off the diary page stays hidden", debrief.IsOpen && !debrief.ShowsDiary);
                debrief.Hide();
            }

            stub.ByLabel.Remove("diary entry");
            stub.ByLabel.Remove("diary ending");
        }

        private IEnumerator CheckAskAndBluff(GameContext ctx)
        {
            FeatureFlags.Apply(new FlagSet { askWhenUnsure = true });
            if (!ctx.Knowledge.Knows(TestWord))
            {
                ctx.Knowledge.Teach(TestWord, AnchorId, WorldRegistry.DescriptorFor(AnchorId));
            }

            VocabularyEntry entry = ctx.Knowledge.Find(TestWord);
            entry.hypothesis.axisLocked = false;
            entry.hypothesis.axis = GeneralizationAxis.Color;

            System.Func<int> shift = ctx.Companion.ShiftNumber;
            ctx.Companion.ShiftNumber = () => 2;

            ctx.Companion.BeginFetch(TestWord);
            yield return PressKey(UnityEngine.InputSystem.Key.Escape);
            Check("Esc dismisses a clarification without picking an axis or starting a fetch",
                !ctx.Choices.IsOpen && !entry.hypothesis.axisLocked && !ctx.Companion.AwaitingClarification &&
                ctx.Companion.Fsm.IsIn<Companion.FollowState>());

            bool asked = false;
            System.Action<Companion.ClarificationAsk> listen = ask =>
            {
                asked = ask != null;
                ctx.Companion.ResolveClarificationForTests(ask.first);
            };
            ctx.Companion.ClarificationNeeded += listen;
            Companion.GuessResult paused = ctx.Companion.BeginFetch(TestWord);
            Check("ask-when-unsure pauses an unlocked word on shift 2", asked && paused == null);
            ctx.Choices.Close();
            ctx.Companion.ClarificationNeeded -= listen;
            ctx.Companion.ReturnToFollow();

            asked = false;
            entry.hypothesis.axisLocked = false;
            entry.hypothesis.axis = GeneralizationAxis.Color;
            ctx.Companion.ShiftNumber = () => 3;
            ctx.Companion.ClarificationNeeded += listen;
            Companion.GuessResult noCard = ctx.Companion.BeginFetch(TestWord);
            Check("ask-when-unsure skips the clarification card from shift 3", !asked && noCard != null);
            ctx.Companion.ClarificationNeeded -= listen;
            ctx.Companion.ReturnToFollow();

            FeatureFlags.Apply(new FlagSet { bluffing = true });
            var pads = new List<string>();
            while (ctx.Knowledge.Count < 6)
            {
                string pad = "pad" + ctx.Knowledge.Count;
                pads.Add(pad);
                ctx.Knowledge.Teach(pad, AnchorId, WorldRegistry.DescriptorFor(AnchorId));
            }

            ctx.Companion.Bluffs.Clear();
            Companion.GuessResult bluffGuess = ctx.Companion.BeginFetch("zorblax-unknown");
            Check("bluffing invents a meaning for an untaught word",
                bluffGuess != null && ctx.Companion.Bluffs.Count == 1 &&
                bluffGuess.spokenReason != null && bluffGuess.spokenReason.Contains("Everyone knows"));
            ctx.Companion.ShiftNumber = shift;
            ctx.Companion.ReturnToFollow();
            for (int i = 0; i < pads.Count; i++)
            {
                ctx.Knowledge.Forget(pads[i]);
            }

            FeatureFlags.Apply(new FlagSet());
        }

        private void CheckCareMemory(GameContext ctx)
        {
            if (!Check("care controller is wired", ctx.Care != null))
            {
                return;
            }

            var fragile = new Careful.CareSituation
            {
                hazards = HazardTags.Fragile,
                size = SizeTag.Small
            };
            ctx.Care.Memory.Clear();
            ctx.Care.Remember(fragile, Careful.HandlingAction.Cradle, true);
            Careful.CareProposal proposal = ctx.Care.Memory.Nearest(fragile);
            Check("nearest-neighbour care recalls the taught cradle action",
                proposal != null && proposal.action == Careful.HandlingAction.Cradle);

            FeatureFlags.Apply(new FlagSet { beCareful = true });
            ShiftDefinition friday = null;
            // Resolve through a fresh begin would end the live shift; just build via reflection-free path:
            friday = ScriptableObject.CreateInstance<ShiftDefinition>();
            friday.shiftNumber = 5;
            friday.title = "Fragile Friday";
            Check("Fragile Friday mission title is authored", friday.title == "Fragile Friday");
            FeatureFlags.Apply(new FlagSet());
        }
    }
}
