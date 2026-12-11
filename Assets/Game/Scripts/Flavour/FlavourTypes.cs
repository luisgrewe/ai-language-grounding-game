using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundingGame.Flavour
{
    /// <summary>
    /// Non-mechanical scene facts for a reaction line: shift, customer, streak, recent words,
    /// and the canned English the game would have said. Never used to change beliefs or actions.
    /// </summary>
    public class FlavourBeat
    {
        public int shiftNumber = 1;
        public string customer;
        public string customerMood;
        public int streak;
        public List<string> recentWords;
        public List<string> recentLines;
        public string plainGist;
    }

    /// <summary>One request for a line of flavour: what to ask, and how to judge the answer.</summary>
    public class FlavourPrompt
    {
        public const string LineSchema =
            "{\"type\":\"object\",\"properties\":{\"line\":{\"type\":\"string\"}},\"required\":[\"line\"]}";

        /// <summary>Requests with the same key share one answer until it is used.</summary>
        public string key;

        /// <summary>Short name for traces and stats, e.g. "gloat".</summary>
        public string label;

        public string system;
        public string user;

        /// <summary>The moment in a few plain words, for prompts that restate it in another form.</summary>
        public string situation;

        /// <summary>Recent spoken lines supplied to help the model avoid repeating itself.</summary>
        public List<string> recentLines;

        /// <summary>Few-shot pairs of user message and model reply, sent before <see cref="user"/>.</summary>
        public List<string[]> examples;

        /// <summary>
        /// Sent on the upkeep lane instead of the flavour lane, so an open panel does not hold it back.
        /// For text the player is waiting to read, such as a question on screen.
        /// </summary>
        public bool background;

        /// <summary>JSON schema for the reply; <see cref="LineSchema"/> when null.</summary>
        public string schema;

        public float temperature = 0.9f;
        public int numPredict = 60;
        public float timeoutSeconds = 8f;

        /// <summary>Longest the request may wait behind others before it is no longer worth sending.</summary>
        public float maxQueueSeconds = 8f;

        public int maxChars = 120;

        /// <summary>Turns the model's JSON into a candidate line; reads the "line" field when null.</summary>
        public Func<string, FlavourLine> extract;

        /// <summary>Returns why a candidate is unusable, or null. Re-run when the line is taken.</summary>
        public Func<FlavourLine, string> validate;

        /// <summary>The raw text is shown as is (already safe by construction, e.g. from a word list).</summary>
        public bool skipSanitize;

        /// <summary>A taught-words line; its check counts towards the lexicon validity rate.</summary>
        public bool lexiconLine;
    }

    public class FlavourLine
    {
        public string text;

        /// <summary>Plain-English gloss shown under a line the alien says in its own broken words.</summary>
        public string subtitle;

        /// <summary>True when the model wrote it; false for a canned line.</summary>
        public bool generated;

        /// <summary>The alien's words, for a line in taught words only; null otherwise.</summary>
        public List<string> tokens;

        /// <summary>Further strings of a reply with several, such as diary entries; cleaned and screened like the text.</summary>
        public List<string> parts;

        public static FlavourLine Canned(string text)
        {
            return new FlavourLine { text = text };
        }
    }

    public enum FlavourTicketState
    {
        Pending,
        Ready,
        Failed,
        Taken
    }

    /// <summary>A requested line that may not have arrived yet.</summary>
    public class FlavourTicket
    {
        public FlavourPrompt prompt;
        public FlavourTicketState state;
        public FlavourLine line;
        public string failure;
        public object token;
        public float requestedAt;
    }

    public class FlavourReply
    {
        public bool ok;
        public bool timedOut;
        public bool preempted;
        public bool expired;
        public string content;
        public string error;
        public float seconds;
    }

    /// <summary>Where flavour lines come from. The game uses Ollama; the smoke test uses a stub.</summary>
    public interface IFlavourBackend
    {
        bool Available { get; }

        object Send(FlavourPrompt prompt, Action<FlavourReply> done);

        void Cancel(object token);

        /// <summary>Records what Unity did with an answer, for the brain view.</summary>
        void Verdict(object token, string verdict, string finalText);
    }

    /// <summary>
    /// How the flavour layer behaved during a shift. Kept apart from <c>SessionMetrics</c> so model
    /// output never mixes with the delivery numbers the evaluation is based on.
    /// </summary>
    [Serializable]
    public class FlavourStats
    {
        public int requested;
        public int generated;
        public int shown;
        public int fallbacks;
        public int offline;
        public int late;
        public int timedOut;
        public int failed;
        public int preempted;
        public int cancelled;
        public int rejectedUnsafe;
        public int rejectedInvalid;
        public int rejectedRepeat;
        public int rejectedEmpty;
        public int breakerTrips;
        public int lexiconChecked;
        public int lexiconValid;
        public List<float> latencies = new List<float>();

        public float MedianLatency
        {
            get
            {
                if (latencies == null || latencies.Count == 0)
                {
                    return 0f;
                }

                var sorted = new List<float>(latencies);
                sorted.Sort();
                int mid = sorted.Count / 2;
                return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) * 0.5f;
            }
        }

        public int Rejected
        {
            get { return rejectedUnsafe + rejectedInvalid + rejectedRepeat + rejectedEmpty; }
        }

        public void Reset()
        {
            requested = generated = shown = fallbacks = offline = late = timedOut = failed = 0;
            preempted = cancelled = rejectedUnsafe = rejectedInvalid = rejectedRepeat = rejectedEmpty = 0;
            breakerTrips = lexiconChecked = lexiconValid = 0;
            latencies = new List<float>();
        }

        public FlavourStats Clone()
        {
            var copy = (FlavourStats)MemberwiseClone();
            copy.latencies = latencies != null ? new List<float>(latencies) : new List<float>();
            return copy;
        }

        public string Describe()
        {
            return string.Format(
                "asked {0} · written {1} · shown {2} · canned {3}\n" +
                "rejected {4} (unsafe {5}, invalid {6}, repeat {7}, empty {8}) · late {9} · cut off {10} · timed out {11}\n" +
                "median {12:0.00}s{13}",
                requested, generated, shown, fallbacks,
                Rejected, rejectedUnsafe, rejectedInvalid, rejectedRepeat, rejectedEmpty, late, preempted, timedOut,
                MedianLatency,
                lexiconChecked > 0 ? string.Format(" · taught-word lines valid {0}/{1}", lexiconValid, lexiconChecked) : string.Empty);
        }
    }

    [Serializable]
    internal class LineReply
    {
        public string line;

        public static string Read(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            try
            {
                LineReply reply = JsonUtility.FromJson<LineReply>(json);
                return reply != null ? reply.line : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}
