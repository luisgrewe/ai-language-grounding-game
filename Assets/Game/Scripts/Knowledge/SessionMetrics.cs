using System;
using System.Collections.Generic;

namespace GroundingGame.Knowledge
{
    /// <summary>
    /// The measures the Sprint 1 report asks for: misinterpretation rate, corrections per attempt
    /// and median instruction-response latency. In this game they double as the score screen.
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

        public List<float> responseLatencies = new List<float>();

        public float ErrorRate
        {
            get { return instructionsIssued == 0 ? 0f : 100f * misinterpretations / instructionsIssued; }
        }

        public float Accuracy
        {
            get { return instructionsIssued == 0 ? 0f : 100f * (instructionsIssued - misinterpretations) / instructionsIssued; }
        }

        public float CorrectionsPerAttempt
        {
            get { return instructionsIssued == 0 ? 0f : (float)corrections / instructionsIssued; }
        }

        public float MedianLatency
        {
            get
            {
                if (responseLatencies == null || responseLatencies.Count == 0)
                {
                    return 0f;
                }

                var sorted = new List<float>(responseLatencies);
                sorted.Sort();
                int middle = sorted.Count / 2;
                return sorted.Count % 2 == 1
                    ? sorted[middle]
                    : 0.5f * (sorted[middle - 1] + sorted[middle]);
            }
        }

        public void RecordLatency(float seconds)
        {
            if (responseLatencies == null)
            {
                responseLatencies = new List<float>();
            }

            responseLatencies.Add(seconds);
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

            if (other.responseLatencies != null)
            {
                if (responseLatencies == null)
                {
                    responseLatencies = new List<float>();
                }

                responseLatencies.AddRange(other.responseLatencies);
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
                responseLatencies = responseLatencies != null ? new List<float>(responseLatencies) : new List<float>()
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
            if (responseLatencies != null)
            {
                responseLatencies.Clear();
            }
        }
    }
}
