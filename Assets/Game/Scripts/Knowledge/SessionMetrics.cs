using System;
using System.Collections.Generic;
using GroundingGame.Language;

namespace GroundingGame.Knowledge
{
    /// <summary>
    /// The measures the Sprint 1 report asks for: misinterpretation rate, corrections per attempt
    /// and median instruction-response latency. In this game they double as the score screen.
    /// Orders built in the selector and typed orders are also counted apart, for comparing the two
    /// input methods.
    /// </summary>
    [Serializable]
    public class SessionMetrics
    {
        public int instructionsIssued;
        public int misinterpretations;
        public int corrections;
        public int wordsTaught;
        public int ordersServed;
        public int ordersFailed;
        public int objectsBroken;

        /// <summary>Times the alien asked which meaning was meant instead of guessing.</summary>
        public int clarificationsAsked;

        public List<float> responseLatencies = new List<float>();

        public int structuredInstructions;
        public int typedInstructions;
        public int typedEditedBeforeSending;
        public int structuredHits;
        public int structuredMisses;
        public int typedHits;
        public int typedMisses;

        public int typedRequests;
        public int typedFallbacks;
        public int typedTimeouts;
        public List<float> interpretLatencies = new List<float>();

        public int JudgedAttempts => structuredHits + structuredMisses + typedHits + typedMisses;

        public float ErrorRate
        {
            get { return JudgedAttempts == 0 ? 0f : 100f * (typedMisses + structuredMisses) / JudgedAttempts; }
        }

        public float Accuracy
        {
            get { return JudgedAttempts == 0 ? 0f : 100f * (typedHits + structuredHits) / JudgedAttempts; }
        }

        public float CorrectionsPerAttempt
        {
            get { return instructionsIssued == 0 ? 0f : (float)corrections / instructionsIssued; }
        }

        public float MedianLatency
        {
            get { return Median(responseLatencies); }
        }

        public float MedianInterpretLatency
        {
            get { return Median(interpretLatencies); }
        }

        private static float Median(List<float> values)
        {
            if (values == null || values.Count == 0)
            {
                return 0f;
            }

            var sorted = new List<float>(values);
            sorted.Sort();
            int middle = sorted.Count / 2;
            return sorted.Count % 2 == 1
                ? sorted[middle]
                : 0.5f * (sorted[middle - 1] + sorted[middle]);
        }

        public void RecordLatency(float seconds)
        {
            if (responseLatencies == null)
            {
                responseLatencies = new List<float>();
            }

            responseLatencies.Add(seconds);
        }

        public void RecordInstruction(InputSource source, bool editedAfterParse)
        {
            if (source == InputSource.Typed)
            {
                typedInstructions++;
                if (editedAfterParse)
                {
                    typedEditedBeforeSending++;
                }
            }
            else
            {
                structuredInstructions++;
            }
        }

        public void RecordOutcome(InputSource source, bool correct)
        {
            if (!correct) misinterpretations++;
            bool typed = source == InputSource.Typed;
            if (correct)
            {
                if (typed)
                {
                    typedHits++;
                }
                else
                {
                    structuredHits++;
                }
            }
            else if (typed)
            {
                typedMisses++;
            }
            else
            {
                structuredMisses++;
            }
        }

        public void RecordInterpretation(InterpretFailure failure, float seconds)
        {
            typedRequests++;
            if (failure == InterpretFailure.TimedOut)
            {
                typedTimeouts++;
            }
            else if (failure == InterpretFailure.BackendUnavailable || failure == InterpretFailure.UnparseableReply)
            {
                typedFallbacks++;
            }

            if (seconds > 0f)
            {
                if (interpretLatencies == null)
                {
                    interpretLatencies = new List<float>();
                }

                interpretLatencies.Add(seconds);
            }
        }

        public void Add(SessionMetrics other)
        {
            if (other == null)
            {
                return;
            }

            instructionsIssued += other.instructionsIssued;
            misinterpretations += other.misinterpretations;
            corrections += other.corrections;
            wordsTaught += other.wordsTaught;
            ordersServed += other.ordersServed;
            ordersFailed += other.ordersFailed;
            objectsBroken += other.objectsBroken;
            clarificationsAsked += other.clarificationsAsked;

            structuredInstructions += other.structuredInstructions;
            typedInstructions += other.typedInstructions;
            typedEditedBeforeSending += other.typedEditedBeforeSending;
            structuredHits += other.structuredHits;
            structuredMisses += other.structuredMisses;
            typedHits += other.typedHits;
            typedMisses += other.typedMisses;
            typedRequests += other.typedRequests;
            typedFallbacks += other.typedFallbacks;
            typedTimeouts += other.typedTimeouts;

            if (other.responseLatencies != null)
            {
                if (responseLatencies == null)
                {
                    responseLatencies = new List<float>();
                }

                responseLatencies.AddRange(other.responseLatencies);
            }

            if (other.interpretLatencies != null)
            {
                if (interpretLatencies == null)
                {
                    interpretLatencies = new List<float>();
                }

                interpretLatencies.AddRange(other.interpretLatencies);
            }
        }

        public SessionMetrics Clone()
        {
            return new SessionMetrics
            {
                instructionsIssued = instructionsIssued,
                misinterpretations = misinterpretations,
                corrections = corrections,
                wordsTaught = wordsTaught,
                ordersServed = ordersServed,
                ordersFailed = ordersFailed,
                objectsBroken = objectsBroken,
                clarificationsAsked = clarificationsAsked,
                responseLatencies = responseLatencies != null ? new List<float>(responseLatencies) : new List<float>(),
                structuredInstructions = structuredInstructions,
                typedInstructions = typedInstructions,
                typedEditedBeforeSending = typedEditedBeforeSending,
                structuredHits = structuredHits,
                structuredMisses = structuredMisses,
                typedHits = typedHits,
                typedMisses = typedMisses,
                typedRequests = typedRequests,
                typedFallbacks = typedFallbacks,
                typedTimeouts = typedTimeouts,
                interpretLatencies = interpretLatencies != null ? new List<float>(interpretLatencies) : new List<float>()
            };
        }

        public void Reset()
        {
            instructionsIssued = 0;
            misinterpretations = 0;
            corrections = 0;
            wordsTaught = 0;
            ordersServed = 0;
            ordersFailed = 0;
            objectsBroken = 0;
            clarificationsAsked = 0;
            structuredInstructions = 0;
            typedInstructions = 0;
            typedEditedBeforeSending = 0;
            structuredHits = 0;
            structuredMisses = 0;
            typedHits = 0;
            typedMisses = 0;
            typedRequests = 0;
            typedFallbacks = 0;
            typedTimeouts = 0;
            if (responseLatencies != null)
            {
                responseLatencies.Clear();
            }

            if (interpretLatencies != null)
            {
                interpretLatencies.Clear();
            }
        }
    }
}
