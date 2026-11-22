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
            while (ollama != null && !ollama.IsReady && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            if (ollama == null || parser == null || !ollama.IsReady)
            {
                Line("Ollama is not ready; nothing measured.");
                Finish();
                yield break;
            }

            Line(string.Format("model {0}, warm-up {1:0.0}s", ollama.Model, ollama.WarmUpSeconds));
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

        private void Line(string text)
        {
            report.AppendLine("  " + text);
        }

        private void Finish()
        {
            Debug.Log("[Live]\n" + report);
            Application.Quit(0);
        }
    }

    /// <summary>A live check contributed by a feature, run after the latency measurements.</summary>
    public interface IDevLiveExtra
    {
        IEnumerator Run(GameContext ctx, System.Action<string> line);
    }
}
