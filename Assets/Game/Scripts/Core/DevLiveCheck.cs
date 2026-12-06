using System.Collections;
using System.Collections.Generic;
using System.Text;
using GroundingGame.Companion;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.Language;
using GroundingGame.Persistence;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Core
{
    /// <summary>
    /// Measurements against the real local model, run with -gglive. Not part of the smoke gate,
    /// because it needs Ollama running; it reports numbers rather than pass/fail.
    /// </summary>
    public class DevLiveCheck : MonoBehaviour
    {
        private const string OrderText = "bring the yellow berry to customer 2";

        private GameBootstrap bootstrap;
        private readonly StringBuilder report = new StringBuilder();
        private int failedChecks;

        private void Start()
        {
            bootstrap = GetComponent<GameBootstrap>();
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(1f);

            GameContext ctx = bootstrap != null ? bootstrap.Context : null;
            OllamaService ollama = ctx != null ? ctx.Ollama : null;
            var parser = ctx != null ? ctx.Interpreter as OllamaInterpreter : null;

            float deadline = Time.realtimeSinceStartup + 150f;
            while (ollama != null && ollama.Status == LlmStatus.Checking && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            if (ollama == null || parser == null || !ollama.IsReady)
            {
                Line("Ollama is not ready; nothing measured.");
                failedChecks++;
                Finish();
                yield break;
            }

            Line(string.Format("model {0}, warm-up {1:0.0}s", ollama.Model, ollama.WarmUpSeconds));
            yield return CheckOrder(parser, "Please hand customer two the blue mip.", "mip", "blue", 2);
            yield return CheckOrder(parser, "Could you bring the third customer something blue?", null, "blue", 3);
            yield return CheckBlueLesson(ollama);
            yield return CheckShiftReview(ctx);
            yield return new WaitForSecondsRealtime(3f);

            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-skiplatency") >= 0)
            {
                yield return LiveReactions(ctx);
                yield return LiveTaughtWords(ctx);
                yield return RunExtraChecks(ctx);
                Finish();
                yield break;
            }

            var alone = new List<float>();
            for (int i = 0; i < 3; i++)
            {
                float seconds = 0f;
                yield return Timed(ollama, LlmLane.Instruction, parser.BuildChatBody(OrderText), s => seconds = s);
                alone.Add(seconds);
            }

            Line("parse alone: " + Join(alone));

            var queued = new List<float>();
            var preempted = new List<float>();
            for (int i = 0; i < 3; i++)
            {
                float seconds = 0f;
                yield return BehindLongLine(ollama, parser, LlmLane.Background, s => seconds = s);
                queued.Add(seconds);

                yield return BehindLongLine(ollama, parser, LlmLane.Instruction, s => seconds = s);
                preempted.Add(seconds);
            }

            Line("parse queued behind a long flavour line (no pre-emption): " + Join(queued));
            Line("parse after pre-empting a long flavour line: " + Join(preempted));
            Line("pre-emptions recorded: " + ollama.Preemptions);

            yield return LiveReactions(ctx);
            yield return LiveTaughtWords(ctx);
            yield return RunExtraChecks(ctx);

            Finish();
        }

        /// <summary>Gloat, sulk and explanation lines for a spread of real items and guess kinds.</summary>
        private IEnumerator LiveReactions(GameContext ctx)
        {
            if (ctx.Flavour == null)
            {
                yield break;
            }

            yield return ClosePanels();
            FeatureFlags.SetFlavour(true);
            ctx.Flavour.ResetForShift();

            var kinds = new[] { GuessKind.ExactMapping, GuessKind.Overgeneralized, GuessKind.PhoneticNeighbour, GuessKind.Salience };
            var samples = new List<string>();
            int serial = 9000;
            int asked = 0;
            int written = 0;

            foreach (InteractableObject item in WorldRegistry.Fetchable())
            {
                if (serial - 9000 >= 6)
                {
                    break;
                }

                GuessEvidence evidence = LiveEvidence(item, kinds[serial % kinds.Length]);
                serial++;

                FlavourPrompt[] prompts =
                {
                    AlienPrompts.Gloat(serial, evidence),
                    AlienPrompts.Sulk(serial, evidence),
                    AlienPrompts.Explain(serial, evidence)
                };

                foreach (FlavourPrompt prompt in prompts)
                {
                    FlavourLine line = null;
                    ctx.Flavour.Generate(prompt, 20f, () => "(canned)", l => line = l);
                    while (line == null)
                    {
                        yield return null;
                    }

                    asked++;
                    if (line.generated)
                    {
                        written++;
                    }

                    if (samples.Count < 9)
                    {
                        samples.Add(prompt.label + " [" + evidence.kind + ", " + evidence.itemPhrase + "]: " +
                                    (line.generated ? line.text : "(canned) " + line.text));
                    }
                }
            }

            FlavourStats stats = ctx.Flavour.Stats;
            Line(string.Format("reaction lines: {0}/{1} written by the model and accepted", written, asked));
            Line("flavour stats: " + stats.Describe().Replace("\n", " | "));
            foreach (string sample in samples)
            {
                Line("  " + sample);
            }
        }

        private static readonly string[] InventedWords =
        {
            "blork", "zib", "wub", "krell", "mip", "fonk", "dree", "sprock",
            "tull", "vash", "quib", "nerm", "plox", "grib", "yoff", "snell"
        };

        /// <summary>
        /// How often the model keeps to the words it may say, at one vocabulary size per tier. A
        /// rejected line is never shown; the alien falls back to a template.
        /// </summary>
        private IEnumerator LiveTaughtWords(GameContext ctx)
        {
            if (ctx.Flavour == null)
            {
                yield break;
            }

            yield return ClosePanels();
            FeatureFlags.SetFlavour(true);
            var kinds = new[] { GuessKind.ExactMapping, GuessKind.Overgeneralized, GuessKind.Salience };
            var tones = new[] { SpeechTone.Happy, SpeechTone.Sad, SpeechTone.Confident };
            var problems = new Dictionary<string, int>();
            var samples = new List<string>();
            int serial = 9500;

            foreach (int size in new[] { 2, 6, 11, 16 })
            {
                var vocabulary = new List<string>(InventedWords).GetRange(0, size);
                var lexicon = new AlienLexicon(() => vocabulary);
                ctx.Flavour.ResetForShift();
                int asked = 0;
                int valid = 0;
                var seconds = new List<float>();
                int items = 0;

                foreach (InteractableObject item in WorldRegistry.Fetchable())
                {
                    if (items++ >= 2)
                    {
                        break;
                    }

                    GuessEvidence evidence = LiveEvidence(item, kinds[serial % kinds.Length]);
                    evidence.askedWord = "blork";
                    serial++;

                    FlavourPrompt[] prompts =
                    {
                        AlienPrompts.Gloat(serial, evidence),
                        AlienPrompts.Sulk(serial, evidence),
                        AlienPrompts.Explain(serial, evidence)
                    };

                    for (int i = 0; i < prompts.Length; i++)
                    {
                        FlavourPrompt prompt = AlienPrompts.InTaughtWords(prompts[i], lexicon, evidence, tones[i]);
                        System.Func<FlavourLine, string> check = prompt.validate;
                        prompt.validate = l =>
                        {
                            string problem = check(l);
                            if (problem != null)
                            {
                                string reason = problem.Split(':')[0];
                                problems[reason] = problems.TryGetValue(reason, out int n) ? n + 1 : 1;
                            }

                            return problem;
                        };

                        FlavourLine line = null;
                        float started = Time.realtimeSinceStartup;
                        ctx.Flavour.Generate(prompt, 20f, () => "(template)", l => line = l);
                        while (line == null)
                        {
                            yield return null;
                        }

                        asked++;
                        if (line.generated)
                        {
                            valid++;
                            seconds.Add(Time.realtimeSinceStartup - started);
                            if (items == 1)
                            {
                                samples.Add(AlienLexicon.TierName(lexicon.Tier) + " " + prompts[i].label + ": " +
                                            line.text + "  (" + line.subtitle + ")");
                            }
                        }
                    }
                }

                seconds.Sort();
                Line(string.Format("taught words, {0} words ({1}): {2}/{3} valid, median {4:0.00}s",
                    size, AlienLexicon.TierName(lexicon.Tier), valid, asked,
                    seconds.Count > 0 ? seconds[seconds.Count / 2] : 0f));
            }

            foreach (KeyValuePair<string, int> problem in problems)
            {
                Line("  rejected (" + problem.Value + "x): " + problem.Key);
            }

            foreach (string sample in samples)
            {
                Line("  " + sample);
            }
        }

        /// <summary>
        /// Flavour lines wait while a panel is open, as they should in play. A shift can end during
        /// a long measurement and open the debrief, so close whatever is open first.
        /// </summary>
        private IEnumerator ClosePanels()
        {
            var debrief = Object.FindAnyObjectByType<UI.DebriefScreen>();
            if (debrief != null && debrief.IsOpen)
            {
                Line("  (closed the debrief screen before measuring)");
                debrief.Continue();
            }

            var pause = Object.FindAnyObjectByType<UI.PauseMenu>();
            if (pause != null && pause.IsOpen)
            {
                Line("  (closed the pause menu before measuring)");
                pause.Close();
            }

            var vocabulary = Object.FindAnyObjectByType<UI.VocabularyPanel>();
            if (vocabulary != null && vocabulary.IsOpen)
            {
                Line("  (closed the vocabulary panel before measuring)");
                vocabulary.Close();
            }

            foreach (UI.TextPromptPanel prompt in Object.FindObjectsByType<UI.TextPromptPanel>(FindObjectsSortMode.None))
            {
                if (prompt.IsOpen)
                {
                    Line("  (closed a text prompt before measuring)");
                    prompt.CloseImmediate(true);
                }
            }

            yield return new WaitForSecondsRealtime(1f);
            if (InputGate.PanelOpen)
            {
                Line("  (a panel still holds the keyboard; flavour lines will wait)");
            }
        }

        private static GuessEvidence LiveEvidence(InteractableObject item, GuessKind kind)
        {
            var evidence = new GuessEvidence
            {
                askedWord = kind == GuessKind.PhoneticNeighbour ? "blorx" : "blork",
                kind = kind,
                viaWord = "blork",
                item = item.Descriptor,
                itemPhrase = GuessEvidence.Phrase(item.Descriptor),
                axis = GeneralizationAxis.Color,
                axisValue = item.Descriptor != null ? item.Descriptor.color.ToString().ToLowerInvariant() : "blue",
                anchorPhrase = GuessEvidence.Phrase(item.Descriptor),
                matching = kind == GuessKind.Overgeneralized ? 3 : 1,
                confidence = 0.7f
            };

            if (item.Descriptor != null)
            {
                evidence.featureWords.Add(item.Descriptor.color.ToString());
                evidence.featureWords.Add(item.Descriptor.size.ToString());
            }

            return evidence;
        }

        /// <summary>Later live checks (flavour lines, lexicon validity) hook in here.</summary>
        protected virtual IEnumerator RunExtraChecks(GameContext ctx)
        {
            var extras = GetComponents<IDevLiveExtra>();
            for (int i = 0; i < extras.Length; i++)
            {
                yield return extras[i].Run(ctx, Line);
            }
        }

        private IEnumerator BehindLongLine(OllamaService ollama, OllamaInterpreter parser, LlmLane parseLane, System.Action<float> done)
        {
            string longBody = ollama.BuildChatBody(
                "You are a chatty alien shopkeeper.",
                new List<string[]> { new[] { "user", "Write a long diary entry about your day at the market, at least 300 words." } },
                null, 0.7f, 400);

            bool longDone = false;
            ollama.Submit(LlmLane.Flavour, "live: long line", "/api/chat", longBody, 60f, r => longDone = true);
            yield return new WaitForSecondsRealtime(0.8f);

            float seconds = 0f;
            yield return Timed(ollama, parseLane, parser.BuildChatBody(OrderText), s => seconds = s);
            done(seconds);

            float settle = Time.realtimeSinceStartup + 60f;
            while (!longDone && Time.realtimeSinceStartup < settle)
            {
                yield return null;
            }
        }

        private static IEnumerator Timed(OllamaService ollama, LlmLane lane, string body, System.Action<float> done)
        {
            float started = Time.realtimeSinceStartup;
            bool finished = false;
            bool ok = false;
            ollama.Submit(lane, "live: parse", "/api/chat", body, 60f, r =>
            {
                finished = true;
                ok = r.ok;
            });

            while (!finished)
            {
                yield return null;
            }

            done(ok ? Time.realtimeSinceStartup - started : -1f);
        }

        private static string Join(List<float> values)
        {
            var parts = new List<string>();
            for (int i = 0; i < values.Count; i++)
            {
                parts.Add(values[i] < 0f ? "failed" : values[i].ToString("0.00") + "s");
            }

            return string.Join(", ", parts);
        }

        private IEnumerator CheckOrder(OllamaInterpreter parser, string text, string target, string color, int slot)
        {
            ActionProposal heard = null;
            float started = Time.realtimeSinceStartup;
            parser.Interpret(text, proposal => heard = proposal);
            while (heard == null && Time.realtimeSinceStartup - started < 12f) yield return null;
            bool ok = heard != null && heard.IsActionable && heard.targetWord == target &&
                heard.anyTarget == (target == null) && heard.color == color && heard.recipientSlot == slot;
            if (!ok) failedChecks++;
            parser.Cancel();
            Line(string.Format("{0}: \"{1}\" ({2:0.00}s)", ok ? "PASS" : "FAIL", text, Time.realtimeSinceStartup - started));
        }

        private IEnumerator CheckBlueLesson(OllamaService ollama)
        {
            const string phrase = "This crate is blue.";
            var descriptor = new ObjectDescriptor { color = ColorTag.Blue, shape = ShapeTag.Cube };
            string body = Teaching.TeachingPhraseInterpreter.BuildRequestBody(ollama, phrase, descriptor);
            LlmResult reply = null;
            ollama.Submit(LlmLane.Instruction, "live: teach blue", "/api/chat", body, 10f, result => reply = result, 2f);
            while (reply == null) yield return null;
            bool ok = reply.ok && Teaching.TeachingPhraseInterpreter.TryParse(reply.content, phrase, descriptor,
                out string word, out GeneralizationAxis axis, out _) && word == "blue" && axis == GeneralizationAxis.Color;
            if (!ok) failedChecks++;
            Line((ok ? "PASS" : "FAIL") + ": teaching blue as a color (" + reply.seconds.ToString("0.00") + "s)");
        }

        private IEnumerator CheckShiftReview(GameContext ctx)
        {
            FeatureFlags.SetFlavour(true);
            var facts = new DiaryFacts
            {
                shiftNumber = 2, ordersServed = 5, wordsTaught = 4, vocabularySize = 6,
                accuracy = 100f, claimedConfidence = 85f, overconfidenceGap = -15f
            };
            facts.taughtWords.AddRange(new[] { "blue", "small", "large", "red" });
            FlavourLine page = null;
            float started = Time.realtimeSinceStartup;
            ctx.Flavour.Generate(AlienPrompts.DiaryEnding(2, facts, facts.CallbackMoments(2), 3, 3),
                ShiftDiary.EndingWaitSeconds, () => "Local draft", result => page = result);
            while (page == null && Time.realtimeSinceStartup - started < ShiftDiary.EndingWaitSeconds + 1f) yield return null;
            bool ok = page != null && page.generated && page.parts != null && page.parts.Count == 3;
            if (!ok) failedChecks++;
            Line(string.Format("{0}: live diary for a fixed five-order shift ({1:0.00}s; {2})",
                ok ? "PASS" : "FAIL", Time.realtimeSinceStartup - started, ok ? "model-written" : "no accepted model review"));
        }

        private void Line(string text)
        {
            report.AppendLine("  " + text);
        }

        private void Finish()
        {
            Debug.Log("[Live]\n" + report);
            Application.Quit(failedChecks == 0 ? 0 : 1);
        }
    }

    /// <summary>A live check contributed by a feature, run after the latency measurements.</summary>
    public interface IDevLiveExtra
    {
        IEnumerator Run(GameContext ctx, System.Action<string> line);
    }
}
