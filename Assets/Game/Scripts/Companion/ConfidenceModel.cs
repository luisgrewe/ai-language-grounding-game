using GroundingGame.Knowledge;
using UnityEngine;

namespace GroundingGame.Companion
{
    /// <summary>
    /// The alien's swagger. Self-reported confidence rises with how many words it knows, not with
    /// how often it is right, so a well-stocked vocabulary makes it bolder rather than better. The
    /// gap between what it claims and what it achieves is the game's actual scoreboard, and the
    /// clearest thing a player can take away about how these systems behave.
    /// </summary>
    public class ConfidenceModel
    {
        private readonly KnowledgeBase knowledge;
        private readonly SessionMetrics metrics;

        /// <summary>Vocabulary size at which the alien considers itself fully qualified.</summary>
        private const float ExpertAtWords = 12f;

        public ConfidenceModel(KnowledgeBase knowledge, SessionMetrics metrics)
        {
            this.knowledge = knowledge;
            this.metrics = metrics;
        }

        /// <summary>0..1 swagger derived purely from vocabulary size.</summary>
        public float Swagger
        {
            get { return Mathf.Clamp01(knowledge.Count / ExpertAtWords); }
        }

        /// <summary>What the alien claims, as a percentage.</summary>
        public float SelfReported(float baseConfidence)
        {
            float inflated = Mathf.Lerp(baseConfidence, 1f, Swagger * 0.7f);
            return Mathf.Clamp01(inflated) * 100f;
        }

        /// <summary>Its current claim with no specific guess in hand.</summary>
        public float SelfReportedOverall
        {
            get { return SelfReported(0.6f); }
        }

        /// <summary>What it actually achieves, as a percentage.</summary>
        public float Measured
        {
            get { return metrics.Accuracy; }
        }

        /// <summary>Positive means it believes in itself more than the evidence supports.</summary>
        public float OverconfidenceGap
        {
            get { return SelfReportedOverall - Measured; }
        }

        public string GapLabel
        {
            get
            {
                if (metrics.instructionsIssued == 0)
                {
                    return "not yet evaluated";
                }

                float gap = OverconfidenceGap;
                string suffix;
                if (gap > 40f)
                {
                    suffix = "wildly overconfident";
                }
                else if (gap > 15f)
                {
                    suffix = "overconfident";
                }
                else if (gap < -15f)
                {
                    suffix = "better than it thinks";
                }
                else
                {
                    suffix = "about right";
                }

                return string.Format("{0:+0;-0}  ({1})", gap, suffix);
            }
        }
    }
}
