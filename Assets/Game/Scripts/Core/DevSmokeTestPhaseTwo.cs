using System.Collections;
using System.Collections.Generic;
using GroundingGame.Flavour;
using GroundingGame.Persistence;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Core
{
    /// <summary>
    /// Phase 2 checks. Everything before them runs with every phase 2 switch off, which is the
    /// condition that must behave exactly like the phase 1 build; these then switch features on
    /// one at a time against a scripted stand-in for the model.
    /// </summary>
    public partial class DevSmokeTest
    {
        private int flavourSentAtBaseline;

        private void BeginBaseline(GameContext ctx)
        {
            FeatureFlags.Apply(new FlagSet());
            flavourSentAtBaseline = ctx.Ollama != null ? ctx.Ollama.FlavourRequestsSent : 0;
            if (ctx.Flavour != null)
            {
                ctx.Flavour.ResetForShift();
            }
        }

        private void CheckBaselineUntouched(GameContext ctx)
        {
            int sent = ctx.Ollama != null ? ctx.Ollama.FlavourRequestsSent - flavourSentAtBaseline : 0;
            Check("with every switch off, no flavour request reaches the model", sent == 0);
            Check("with every switch off, no flavour line is even asked for",
                ctx.Flavour == null || ctx.Flavour.Stats.requested == 0);
            Check("with every switch off, no model-written line is shown",
                ctx.Flavour == null || ctx.Flavour.Stats.shown == 0);

            ShiftRecord last = ctx.Profile.shiftHistory.Count > 0
                ? ctx.Profile.shiftHistory[ctx.Profile.shiftHistory.Count - 1]
                : null;
            Check("the shift record stores the switches in force",
                last != null && last.flags != null && !last.flags.flavour && !last.flags.askWhenUnsure);
        }

        private IEnumerator CheckPhaseTwo(GameContext ctx)
        {
            if (!Check("flavour service is wired", ctx.Flavour != null))
            {
                yield break;
            }

            IFlavourBackend real = ctx.Flavour.Backend;
            var stub = new StubFlavourBackend(this);
            ctx.Flavour.SetBackend(stub);

            yield return CheckFlavourSkeleton(ctx, stub);
            yield return CheckBrainView(ctx);
            yield return CheckFetchFlavour(ctx, stub);
            yield return CheckTaughtWordsSpeech(ctx, stub);
            yield return CheckStepsSixToTen(ctx, stub);

            ctx.Flavour.SetBackend(real);
            FeatureFlags.Apply(new FlagSet());
        }

        private IEnumerator CheckFlavourSkeleton(GameContext ctx, StubFlavourBackend stub)
        {
            FlavourService flavour = ctx.Flavour;

            FlavourLine line = null;
            flavour.Generate(TestPrompt("off"), 1f, () => "canned", l => line = l);
            Check("flavour off: the canned line is delivered at once",
                line != null && !line.generated && line.text == "canned" && stub.Sent == 0);

            FeatureFlags.SetFlavour(true);
            flavour.ResetForShift();

            stub.Script(0.2f, "{\"line\":\"<tool_call> Glorp! I am clearly a genius.\"}");
            yield return Deliver(flavour, TestPrompt("ok"), 2f, l => line = l);
            Check("flavour on: the model's line is delivered", line != null && line.generated);
            Check("model tokens and markup are cleaned off",
                line != null && line.text == "Glorp! I am clearly a genius.");

            stub.Script(0.1f, "{\"line\":\"Glorp! I am clearly a genius.\"}");
            yield return Deliver(flavour, TestPrompt("repeat"), 2f, l => line = l);
            Check("a line the alien just said is not repeated", line != null && !line.generated && flavour.Stats.rejectedRepeat == 1);

            stub.Script(0.1f, "{\"line\":\"You are a total sh1t shopkeeper.\"}");
            yield return Deliver(flavour, TestPrompt("unsafe"), 2f, l => line = l);
            Check("an unsafe line is replaced by the canned one",
                line != null && !line.generated && line.text == "canned" && flavour.Stats.rejectedUnsafe == 1);

            stub.Script(5f, "{\"line\":\"Too slow to matter.\"}");
            int cancelsBefore = stub.Cancels;
            yield return Deliver(flavour, TestPrompt("late"), 0.3f, l => line = l);
            Check("a late line falls back on time and the request is dropped",
                line != null && !line.generated && flavour.Stats.late == 1 && stub.Cancels == cancelsBefore + 1);

            var invalid = TestPrompt("invalid");
            invalid.validate = l => l.text.Contains("blork") ? null : "does not use the word";
            stub.Script(0.1f, "{\"line\":\"Something else entirely.\"}");
            yield return Deliver(flavour, invalid, 2f, l => line = l);
            Check("a line that fails its own check falls back", line != null && !line.generated && flavour.Stats.rejectedInvalid == 1);

            for (int i = 0; i < FlavourService.FailuresBeforeBreak; i++)
            {
                stub.ScriptFailure(0.05f);
                yield return Deliver(flavour, TestPrompt("fail" + i), 2f, l => line = l);
            }

            Check("repeated failures switch flavour off for the shift", flavour.Broken && !flavour.Active);
            flavour.Generate(TestPrompt("broken"), 1f, () => "canned", l => line = l);
            Check("while switched off, canned lines arrive at once", line != null && !line.generated);

            flavour.ResetForShift();
            Check("the next shift tries the model again", flavour.Active && !flavour.Broken);

            stub.Script(5f, "{\"line\":\"Never arrives.\"}");
            FlavourTicket pending = flavour.Request(TestPrompt("switch"));
            int cancelsBeforeSwitch = stub.Cancels;
            FeatureFlags.SetFlavour(false);
            Check("switching flavour off drops lines being written",
                pending != null && pending.state == FlavourTicketState.Failed && stub.Cancels == cancelsBeforeSwitch + 1);

            FeatureFlags.SetFlavour(true);
            Check("a shift with a switch flipped is marked as mixed", FeatureFlags.Version > 0);

            Check("taught words are screened before a model may say them",
                TextSafety.IsAcceptableTeachWord("blork") && TextSafety.IsAcceptableTeachWord("glow cube") &&
                !TextSafety.IsAcceptableTeachWord("f.u.c.k") && !TextSafety.IsAcceptableTeachWord("<b>x</b>"));
        }

        private IEnumerator CheckBrainView(GameContext ctx)
        {
            if (!Check("brain view exists", ctx.Brain != null))
            {
                yield break;
            }

            bool capturedBefore = InputGate.UiCaptured;
            yield return PressKey(UnityEngine.InputSystem.Key.F3);
            Check("F3 opens the brain view", ctx.Brain.IsOpen);
            Check("the brain view leaves the keyboard to the player", InputGate.UiCaptured == capturedBefore);
            yield return Shoot("brain-view");

            yield return PressKey(UnityEngine.InputSystem.Key.F3);
            Check("F3 closes it again", !ctx.Brain.IsOpen);
        }

        private IEnumerator CheckFetchFlavour(GameContext ctx, StubFlavourBackend stub)
        {
            var spoken = new List<string>();
            System.Action<string, Companion.SpeechTone> listen = (line, tone) => spoken.Add(line);
            ctx.Companion.Spoke += listen;

            FeatureFlags.Apply(new FlagSet());
            ctx.Companion.SayGloat();
            ctx.Companion.SaySulk();
            Check("flavour off: gloat and sulk come from BarkLibrary",
                spoken.Count == 2 && System.Array.IndexOf(Companion.BarkLibrary.Gloat, spoken[0]) >= 0 &&
                System.Array.IndexOf(Companion.BarkLibrary.Sulk, spoken[1]) >= 0);

            FeatureFlags.SetFlavour(true);
            ctx.Flavour.ResetForShift();
            stub.Labels.Clear();
            stub.ByLabel["gloat"] = "{\"line\":\"Nailed it. Obviously.\"}";
            stub.ByLabel["sulk"] = "{\"line\":\"I was nearly right, which counts.\"}";
            stub.ByLabel["explain"] = "{\"line\":\"You showed me " + TestWord + ", so this one is " + TestWord + ".\"}";

            if (!ctx.Knowledge.Knows(TestWord))
            {
                ctx.Knowledge.Teach(TestWord, AnchorId, WorldRegistry.DescriptorFor(AnchorId));
            }

            spoken.Clear();
            Time.timeScale = 3f;
            Companion.GuessResult guess = ctx.Companion.BeginFetch(TestWord);
            Check("the evidence behind a guess is recorded",
                guess != null && ctx.Companion.LastEvidence != null && ctx.Companion.LastEvidence.askedWord == TestWord);

            float deadline = Time.realtimeSinceStartup + 15f;
            while (!spoken.Exists(l => l.Contains("so this one is")) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            Check("reaching the item asks for both reactions and an explanation",
                stub.Labels.Contains("gloat") && stub.Labels.Contains("sulk") && stub.Labels.Contains("explain"));
            Check("the model's explanation is said while the player reviews",
                spoken.Exists(l => l.Contains("so this one is " + TestWord)));

            yield return new WaitForSecondsRealtime(0.3f);
            ctx.Companion.ReturnToFollow();
            ctx.Companion.SayGloat();
            Check("the gloat written during the review is used", spoken.Count > 0 && spoken[spoken.Count - 1] == "Nailed it. Obviously.");

            ctx.Companion.SaySulk();
            Check("a reaction is never reused for a later verdict",
                System.Array.IndexOf(Companion.BarkLibrary.Sulk, spoken[spoken.Count - 1]) >= 0);

            stub.ByLabel.Clear();
            ctx.Companion.Spoke -= listen;
        }

        private IEnumerator CheckTaughtWordsSpeech(GameContext ctx, StubFlavourBackend stub)
        {
            Companion.CompanionBrain alien = ctx.Companion;
            if (!Check("the alien has a lexicon", alien.Lexicon != null))
            {
                yield break;
            }

            var plain = new List<string>();
            var own = new List<string[]>();
            var hints = new List<string>();
            System.Action<string, Companion.SpeechTone> onPlain = (line, tone) => plain.Add(line);
            System.Action<string, string, Companion.SpeechTone> onOwn = (line, gloss, tone) => own.Add(new[] { line, gloss });
            System.Action<string> onHint = hints.Add;
            alien.Spoke += onPlain;
            alien.SpokeWithGist += onOwn;
            alien.Hinted += onHint;

            FeatureFlags.Apply(new FlagSet { flavour = true, taughtWordsSpeech = false });
            alien.SayInstruction("Point at the item you meant and press E.");
            Check("taught-words speech off: instructions are said as before",
                plain.Count == 1 && own.Count == 0 && hints.Count == 0);

            FeatureFlags.Apply(new FlagSet { flavour = true, taughtWordsSpeech = true });
            ctx.Flavour.ResetForShift();
            Companion.EarthTranslator.PlayerWantsIt = true;
            plain.Clear();

            UI.SpeechBubble bubble = Object.FindAnyObjectByType<UI.SpeechBubble>();
            if (bubble != null)
            {
                bubble.Clear();
            }

            string english = "\"" + TestWord + "\"! I will remember that forever.";
            alien.Say(english, Companion.SpeechTone.Happy);
            string[] said = own.Count > 0 ? own[0] : null;
            string bare = said != null ? System.Text.RegularExpressions.Regex.Replace(said[0], "<[^>]+>", string.Empty) : null;
            List<string> tokens = bare != null ? SplitRendered(bare) : null;

            Check("a canned line is said in taught words, with the English underneath",
                said != null && plain.Count == 0 && said[1] == english);
            Check("that line only uses words the alien may say",
                tokens != null && alien.Lexicon.Validate(tokens, TestWord) == null);
            Check("taught words are highlighted in it", said != null && said[0].Contains("<color="));

            yield return null;
            Check("the speech bubble shows the subtitle", bubble != null && bubble.ShowingGloss == english);
            yield return Shoot("taught-words");

            own.Clear();
            alien.SayInstruction("Point at the item you meant and press E.");
            Check("an instruction goes to the HUD in plain English",
                hints.Contains("Point at the item you meant and press E.") && own.Count == 1 && own[0][1] == null);

            stub.ByLabel["explain (taught words)"] =
                "{\"words\":[\"" + TestWord + "\",\"!\",\"this\",\"" + TestWord + "\",\"!\"]}";
            stub.ByLabel["gloat (taught words)"] = "{\"words\":[\"banana\",\"!\"]}";
            stub.ByLabel["sulk (taught words)"] = "{\"words\":[\"no\",\"...\",\"" + TestWord + "\"]}";
            stub.ByLabel["idle (taught words)"] = "{\"words\":[\"hrrm\",\"...\",\"" + TestWord + "\",\"?\"]}";
            ctx.Flavour.ResetForShift();

            stub.DelayByLabel["idle (taught words)"] = 5f;
            int generatedBefore = ctx.Flavour.Stats.generated;
            int shownBefore = ctx.Flavour.Stats.shown;
            own.Clear();
            if (bubble != null)
            {
                bubble.Clear();
            }

            alien.SayIdle("Hmm.");
            Check("the bubble shows a thinking cue while a spoken model reply is pending",
                own.Count == 0 && bubble != null && bubble.Showing == "…");
            yield return new WaitForSecondsRealtime(5.2f);
            Check("the delayed model idle reply replaces the thinking cue",
                ctx.Flavour.Stats.generated == generatedBefore + 1 &&
                ctx.Flavour.Stats.shown == shownBefore + 1 &&
                own.Count == 1 && own[0][1] != null && bubble != null && bubble.ShowingGloss == own[0][1]);
            stub.DelayByLabel.Remove("idle (taught words)");

            own.Clear();
            stub.Labels.Clear();
            alien.ReturnToFollow();
            yield return null;
            InteractableObject stock = WorldRegistry.Find(AnchorId);
            if (stock != null)
            {
                alien.transform.position = stock.ApproachPosition;
            }

            Time.timeScale = 3f;
            alien.BeginFetch(TestWord);
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!stub.Labels.Contains("explain (taught words)") && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            // Give the stub reply time to become a spoken line (0.1s + Generate wait).
            deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (alien.LastEvidence != null &&
                    own.Exists(l => l[1] == alien.LastEvidence.Template() ||
                                    (!string.IsNullOrEmpty(l[0]) &&
                                     Strip(l[0]).IndexOf(TestWord, System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                                     !string.IsNullOrEmpty(l[1]))))
                {
                    break;
                }

                yield return null;
            }

            Time.timeScale = 1f;
            Check("the model is asked for taught-words lines", stub.Labels.Contains("explain (taught words)"));
            Check("a valid taught-words explanation is said, subtitled with the game's own English",
                alien.LastEvidence != null && own.Exists(l =>
                    !string.IsNullOrEmpty(l[1]) &&
                    (l[1] == alien.LastEvidence.Template() ||
                     Strip(l[0]).IndexOf(TestWord, System.StringComparison.OrdinalIgnoreCase) >= 0)));

            yield return new WaitForSecondsRealtime(0.3f);
            alien.ReturnToFollow();
            own.Clear();
            alien.SayGloat();
            Check("a line with a word it was never taught falls back to a template",
                own.Count == 1 && !own[0][0].ToLowerInvariant().Contains("banana") &&
                System.Array.IndexOf(Companion.BarkLibrary.Gloat, own[0][1]) >= 0);
            Check("taught-words checks are counted for the validity rate",
                ctx.Flavour.Stats.lexiconChecked >= 2 && ctx.Flavour.Stats.lexiconValid >= 1 &&
                ctx.Flavour.Stats.lexiconValid < ctx.Flavour.Stats.lexiconChecked);

            stub.ByLabel.Clear();
            alien.Spoke -= onPlain;
            alien.SpokeWithGist -= onOwn;
            alien.Hinted -= onHint;
        }

        private static string Strip(string rich)
        {
            return rich != null ? System.Text.RegularExpressions.Regex.Replace(rich, "<[^>]+>", string.Empty) : null;
        }

        /// <summary>A rendered line back into tokens: words and the punctuation marks between them.</summary>
        private static List<string> SplitRendered(string rendered)
        {
            var tokens = new List<string>();
            foreach (System.Text.RegularExpressions.Match match in
                     System.Text.RegularExpressions.Regex.Matches(rendered.ToLowerInvariant().Replace("…", "..."), @"\.\.\.|[!?.,]|[a-z'-]+"))
            {
                string token = match.Value.Trim();
                if (token.Length > 0)
                {
                    tokens.Add(token);
                }
            }

            return tokens;
        }

        private static FlavourPrompt TestPrompt(string key)
        {
            return new FlavourPrompt { key = "smoke:" + key, label = "smoke " + key, system = "test", user = "test" };
        }

        private static IEnumerator Deliver(FlavourService flavour, FlavourPrompt prompt, float wait, System.Action<FlavourLine> done)
        {
            FlavourLine delivered = null;
            flavour.Generate(prompt, wait, () => "canned", l => delivered = l);

            float deadline = Time.realtimeSinceStartup + wait + 2f;
            while (delivered == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            done(delivered);
        }

        /// <summary>Plays the model: each request gets the next scripted reply after a delay.</summary>
        private class StubFlavourBackend : IFlavourBackend
        {
            private class Scripted
            {
                public float delay;
                public bool ok;
                public string content;
            }

            private readonly MonoBehaviour host;
            private readonly Queue<Scripted> script = new Queue<Scripted>();
            private readonly HashSet<object> cancelled = new HashSet<object>();

            public StubFlavourBackend(MonoBehaviour runner)
            {
                host = runner;
            }

            public bool Available { get { return true; } }

            public int Sent { get; private set; }

            public int Cancels { get; private set; }

            public readonly List<string> Prompts = new List<string>();

            public void Script(float delay, string content)
            {
                script.Enqueue(new Scripted { delay = delay, ok = true, content = content });
            }

            public void ScriptFailure(float delay)
            {
                script.Enqueue(new Scripted { delay = delay, ok = false });
            }

            /// <summary>Standing replies by prompt label, used before the scripted queue.</summary>
            public readonly Dictionary<string, string> ByLabel = new Dictionary<string, string>();

            public readonly Dictionary<string, float> DelayByLabel = new Dictionary<string, float>();

            public readonly List<string> Labels = new List<string>();

            public object Send(FlavourPrompt prompt, System.Action<FlavourReply> done)
            {
                Sent++;
                Prompts.Add(prompt.user);
                Labels.Add(prompt.label);
                var token = new object();
                string standing;
                Scripted next = ByLabel.TryGetValue(prompt.label, out standing)
                    ? new Scripted
                    {
                        delay = DelayByLabel.TryGetValue(prompt.label, out float delay) ? delay : 0.1f,
                        ok = true,
                        content = standing
                    }
                    : script.Count > 0 ? script.Dequeue() : new Scripted { delay = 0.05f, ok = false };
                host.StartCoroutine(Reply(token, next, done));
                return token;
            }

            private IEnumerator Reply(object token, Scripted next, System.Action<FlavourReply> done)
            {
                yield return new WaitForSecondsRealtime(next.delay);
                if (!cancelled.Contains(token))
                {
                    done(new FlavourReply { ok = next.ok, content = next.content, error = next.ok ? null : "scripted failure", seconds = next.delay });
                }
            }

            public void Cancel(object token)
            {
                if (token != null && cancelled.Add(token))
                {
                    Cancels++;
                }
            }

            public void Verdict(object token, string verdict, string finalText)
            {
            }
        }
    }
}
