using System;
using System.Collections.Generic;
using GroundingGame.World;

namespace GroundingGame.Knowledge
{
    public enum TeachOutcome
    {
        NewWord,
        HypothesisNarrowed,
        Reanchored,
        AlreadyKnown
    }

    public class TeachReport
    {
        public TeachOutcome outcome;
        public VocabularyEntry entry;
        public GeneralizationAxis previousAxis;
        public bool axisChanged;
    }

    /// <summary>
    /// The alien's structured in-game memory. This is the single route from a word to the world:
    /// nothing else is allowed to resolve player language against objects, which is what keeps the
    /// grounding honest. Plain C# so the FSM, the UI, the save system and the language layer can
    /// all share one instance.
    /// </summary>
    public class KnowledgeBase
    {
        private readonly Dictionary<string, VocabularyEntry> entries =
            new Dictionary<string, VocabularyEntry>(StringComparer.Ordinal);

        private readonly Random random;

        public event Action<VocabularyEntry> WordTaught;
        public event Action<VocabularyEntry> HypothesisNarrowed;
        public event Action<VocabularyEntry> WordCorrected;
        public event Action<VocabularyEntry, bool> EntryTested;
        public event Action Changed;

        public KnowledgeBase(int seed = 0)
        {
            random = seed == 0 ? new Random() : new Random(seed);
        }

        public int Count { get { return entries.Count; } }

        public IEnumerable<VocabularyEntry> Entries { get { return entries.Values; } }

        public IEnumerable<string> Words { get { return entries.Keys; } }

        public bool Knows(string word)
        {
            return entries.ContainsKey(ConceptMatcher.Normalize(word));
        }

        public VocabularyEntry Find(string word)
        {
            VocabularyEntry entry;
            return entries.TryGetValue(ConceptMatcher.Normalize(word), out entry) ? entry : null;
        }

        /// <summary>
        /// Teach a word by pointing at an object. A brand new word gets a freshly guessed
        /// generalization axis. Teaching an existing word on a different object is a counterexample
        /// and narrows the hypothesis instead of replacing it.
        /// </summary>
        public TeachReport Teach(string word, string objectId, ObjectDescriptor descriptor)
        {
            string key = ConceptMatcher.Normalize(word);
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(objectId) || descriptor == null)
            {
                return null;
            }

            VocabularyEntry existing;
            if (entries.TryGetValue(key, out existing))
            {
                if (existing.hypothesis.anchorObjectId == objectId ||
                    existing.hypothesis.positiveExamples.Contains(objectId))
                {
                    if (existing.hypothesis.negativeExamples.Remove(objectId)) RaiseChanged();
                    return new TeachReport { outcome = TeachOutcome.AlreadyKnown, entry = existing };
                }

                return NarrowWithPositiveExample(existing, objectId, descriptor);
            }

            var hypothesis = new ConceptHypothesis
            {
                word = key,
                anchorObjectId = objectId,
                anchorDescriptor = descriptor.Clone()
            };

            hypothesis.axis = GuessAxis(descriptor);
            hypothesis.axisConfidence = hypothesis.axis == GeneralizationAxis.Exact ? 0.6f : 0.45f;

            var entry = new VocabularyEntry
            {
                hypothesis = hypothesis,
                taughtAtUtcTicks = DateTime.UtcNow.Ticks
            };

            entries[key] = entry;

            if (WordTaught != null)
            {
                WordTaught(entry);
            }

            RaiseChanged();
            return new TeachReport { outcome = TeachOutcome.NewWord, entry = entry };
        }

        public bool KnowsColor(string word)
        {
            var belief = Find(word)?.hypothesis;
            return belief != null && belief.axisLocked && belief.axis == GeneralizationAxis.Color &&
                belief.anchorDescriptor?.DescribeAxis(GeneralizationAxis.Color) == ConceptMatcher.Normalize(word);
        }

        public TeachReport TeachObject(string noun, string objectId, ObjectDescriptor descriptor)
        {
            var report = Teach(noun, objectId, descriptor);
            if (report == null) return null;
            // Keep prior examples, corrections and scores. Different kinds form an explicit set.
            var belief = report.entry.hypothesis;
            bool sameKind = ConceptMatcher.SameKind(belief.anchorDescriptor, descriptor);
            StageBelief(noun, sameKind ? GeneralizationAxis.ObjectKind : GeneralizationAxis.Exact, true);
            return report;
        }

        public TeachReport TeachFeature(string word, string objectId, ObjectDescriptor descriptor, GeneralizationAxis axis)
        {
            TeachReport report = Teach(word, objectId, descriptor);
            if (report == null) return null;
            ConceptHypothesis belief = report.entry.hypothesis;
            if (belief.anchorDescriptor == null || belief.anchorDescriptor.DescribeAxis(axis) != descriptor.DescribeAxis(axis))
            {
                // An earlier shift may have taught this label as the name of a completely different thing.
                belief.anchorObjectId = objectId;
                belief.anchorDescriptor = descriptor.Clone();
                belief.positiveExamples.RemoveAll(id => id == objectId ||
                    DescriptorLookup?.Invoke(id)?.DescribeAxis(axis) != descriptor.DescribeAxis(axis));
            }
            StageBelief(word, axis, true);
            return report;
        }

        /// <summary>
        /// A second positive example. Whichever axes both examples agree on survive; if exactly one
        /// survives the alien locks it in and finally understands what the player meant.
        /// </summary>
        private TeachReport NarrowWithPositiveExample(VocabularyEntry entry, string objectId, ObjectDescriptor descriptor)
        {
            ConceptHypothesis hypothesis = entry.hypothesis;
            GeneralizationAxis previous = hypothesis.axis;

            hypothesis.positiveExamples.Add(objectId);
            hypothesis.negativeExamples.Remove(objectId);

            // A confirmed exact concept is an explicit set of examples, not a feature rule.
            if (!hypothesis.axisLocked || hypothesis.axis != GeneralizationAxis.Exact)
            {
                List<GeneralizationAxis> shared = ConceptMatcher.SharedAxes(hypothesis.anchorDescriptor, descriptor);
                shared.RemoveAll(axis => !IsAxisConsistentWithNegatives(hypothesis, axis));

                if (shared.Count == 1)
                {
                    hypothesis.axis = shared[0];
                    hypothesis.axisLocked = true;
                    hypothesis.axisConfidence = 1f;
                }
                else if (shared.Count > 1)
                {
                    if (!shared.Contains(hypothesis.axis))
                    {
                        hypothesis.axis = shared[0];
                    }

                    hypothesis.axisConfidence = Math.Min(0.9f, hypothesis.axisConfidence + 0.25f);
                }
                else
                {
                    // The two examples share nothing perceivable, so the alien gives up on generalizing
                    // and treats the word as a list of specific things.
                    hypothesis.axis = GeneralizationAxis.Exact;
                    hypothesis.axisLocked = true;
                    hypothesis.axisConfidence = 1f;
                }
            }

            if (HypothesisNarrowed != null)
            {
                HypothesisNarrowed(entry);
            }

            RaiseChanged();

            return new TeachReport
            {
                outcome = TeachOutcome.HypothesisNarrowed,
                entry = entry,
                previousAxis = previous,
                axisChanged = previous != hypothesis.axis
            };
        }

        private bool IsAxisConsistentWithNegatives(ConceptHypothesis hypothesis, GeneralizationAxis axis)
        {
            // An axis stays viable only if no object the player explicitly rejected would match it.
            foreach (string negativeId in hypothesis.negativeExamples)
            {
                ObjectDescriptor negative = DescriptorLookup != null ? DescriptorLookup(negativeId) : null;
                if (negative == null)
                {
                    continue;
                }

                var probe = new ConceptHypothesis
                {
                    word = hypothesis.word,
                    anchorObjectId = hypothesis.anchorObjectId,
                    anchorDescriptor = hypothesis.anchorDescriptor,
                    axis = axis
                };

                if (ConceptMatcher.Matches(probe, negativeId, negative))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Resolves an object id to its attributes. Supplied by the world registry so the knowledge
        /// base can reason about objects it only knows by id (for example from a loaded save).
        /// </summary>
        public Func<string, ObjectDescriptor> DescriptorLookup { get; set; }

        /// <summary>
        /// The player corrects a wrong pick. The object the alien chose becomes a negative example,
        /// the word is re-anchored onto what the player actually meant, and the attempt is scored
        /// as a failure plus a correction.
        /// </summary>
        public TeachReport Correct(string word, string wrongObjectId, string intendedObjectId, ObjectDescriptor intendedDescriptor)
        {
            string key = ConceptMatcher.Normalize(word);
            VocabularyEntry entry;
            if (!entries.TryGetValue(key, out entry))
            {
                TeachReport taught = Teach(word, intendedObjectId, intendedDescriptor);
                entry = taught != null ? taught.entry : null;
                if (entry == null)
                {
                    return null;
                }
            }

            ConceptHypothesis hypothesis = entry.hypothesis;
            GeneralizationAxis previous = hypothesis.axis;

            if (!string.IsNullOrEmpty(wrongObjectId) && wrongObjectId != intendedObjectId)
            {
                if (!hypothesis.negativeExamples.Contains(wrongObjectId))
                {
                    hypothesis.negativeExamples.Add(wrongObjectId);
                }

                hypothesis.positiveExamples.Remove(wrongObjectId);
            }

            if (!string.IsNullOrEmpty(intendedObjectId) && intendedDescriptor != null)
            {
                hypothesis.anchorObjectId = intendedObjectId;
                hypothesis.anchorDescriptor = intendedDescriptor.Clone();
                hypothesis.negativeExamples.Remove(intendedObjectId);

                // Re-pick an axis that is still consistent with everything the player has rejected.
                if (!hypothesis.axisLocked || !IsAxisConsistentWithNegatives(hypothesis, hypothesis.axis))
                {
                    hypothesis.axis = GuessConsistentAxis(hypothesis, intendedDescriptor);
                    hypothesis.axisConfidence = Math.Min(0.85f, hypothesis.axisConfidence + 0.2f);
                }
            }

            entry.corrections++;

            if (WordCorrected != null)
            {
                WordCorrected(entry);
            }

            RaiseChanged();

            return new TeachReport
            {
                outcome = TeachOutcome.Reanchored,
                entry = entry,
                previousAxis = previous,
                axisChanged = previous != hypothesis.axis
            };
        }

        /// <summary>
        /// The player stopped this object, or handed it over and it was wrong. It becomes a
        /// counterexample for the word. The hypothesis stays put until they point at what they meant.
        /// </summary>
        public bool RejectExample(string word, string objectId)
        {
            string key = ConceptMatcher.Normalize(word);
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(objectId))
            {
                return false;
            }

            VocabularyEntry entry;
            if (!entries.TryGetValue(key, out entry) || entry.hypothesis == null)
            {
                return false;
            }

            ConceptHypothesis hypothesis = entry.hypothesis;
            bool changed = false;
            if (!hypothesis.negativeExamples.Contains(objectId))
            {
                hypothesis.negativeExamples.Add(objectId);
                changed = true;
            }

            if (hypothesis.positiveExamples.Remove(objectId))
            {
                changed = true;
            }

            if (changed)
            {
                RaiseChanged();
            }

            return true;
        }

        public void RecordTest(string word, bool correct)
        {
            VocabularyEntry entry = Find(word);
            if (entry == null)
            {
                return;
            }

            entry.timesTested++;
            if (correct)
            {
                entry.timesCorrect++;
            }

            entry.lastTestedUtcTicks = DateTime.UtcNow.Ticks;

            if (EntryTested != null)
            {
                EntryTested(entry, correct);
            }

            RaiseChanged();
        }

        private GeneralizationAxis GuessAxis(ObjectDescriptor descriptor)
        {
            // Weighted toward over-generalizing. A cautious alien that always assumed "this exact
            // object" would never be wrong in an interesting way.
            var candidates = new List<KeyValuePair<GeneralizationAxis, float>>();
            if (descriptor.shape != ShapeTag.None)
            {
                candidates.Add(new KeyValuePair<GeneralizationAxis, float>(GeneralizationAxis.Shape, 0.30f));
            }

            if (descriptor.color != ColorTag.None)
            {
                candidates.Add(new KeyValuePair<GeneralizationAxis, float>(GeneralizationAxis.Color, 0.30f));
            }

            if (descriptor.category != CategoryTag.None)
            {
                candidates.Add(new KeyValuePair<GeneralizationAxis, float>(GeneralizationAxis.Category, 0.20f));
            }

            candidates.Add(new KeyValuePair<GeneralizationAxis, float>(GeneralizationAxis.Exact, 0.10f));

            return WeightedPick(candidates);
        }

        private GeneralizationAxis GuessConsistentAxis(ConceptHypothesis hypothesis, ObjectDescriptor descriptor)
        {
            var candidates = new List<KeyValuePair<GeneralizationAxis, float>>();
            if (descriptor.shape != ShapeTag.None && IsAxisConsistentWithNegatives(hypothesis, GeneralizationAxis.Shape))
            {
                candidates.Add(new KeyValuePair<GeneralizationAxis, float>(GeneralizationAxis.Shape, 0.3f));
            }

            if (descriptor.color != ColorTag.None && IsAxisConsistentWithNegatives(hypothesis, GeneralizationAxis.Color))
            {
                candidates.Add(new KeyValuePair<GeneralizationAxis, float>(GeneralizationAxis.Color, 0.3f));
            }

            if (descriptor.category != CategoryTag.None && IsAxisConsistentWithNegatives(hypothesis, GeneralizationAxis.Category))
            {
                candidates.Add(new KeyValuePair<GeneralizationAxis, float>(GeneralizationAxis.Category, 0.2f));
            }

            if (candidates.Count == 0)
            {
                return GeneralizationAxis.Exact;
            }

            candidates.Add(new KeyValuePair<GeneralizationAxis, float>(GeneralizationAxis.Exact, 0.15f));
            return WeightedPick(candidates);
        }

        private GeneralizationAxis WeightedPick(List<KeyValuePair<GeneralizationAxis, float>> candidates)
        {
            float total = 0f;
            for (int i = 0; i < candidates.Count; i++)
            {
                total += candidates[i].Value;
            }

            double roll = random.NextDouble() * total;
            float running = 0f;
            for (int i = 0; i < candidates.Count; i++)
            {
                running += candidates[i].Value;
                if (roll <= running)
                {
                    return candidates[i].Key;
                }
            }

            return candidates.Count > 0 ? candidates[candidates.Count - 1].Key : GeneralizationAxis.Exact;
        }

        /// <summary>
        /// Pins a belief the current level wants the player to see. Level 1 locks a new word to
        /// the exact object that was pointed at, so the first fetches are not a guessing game.
        /// </summary>
        public void StageBelief(string word, GeneralizationAxis axis, bool lockAxis)
        {
            VocabularyEntry entry = Find(word);
            if (entry == null || entry.hypothesis == null)
            {
                return;
            }

            entry.hypothesis.axis = axis;
            entry.hypothesis.axisLocked = lockAxis;
            entry.hypothesis.axisConfidence = lockAxis ? 0.95f : 0.7f;
            RaiseChanged();
        }

        public bool ForgetExample(string word, string objectId)
        {
            VocabularyEntry entry = Find(word);
            if (entry == null || string.IsNullOrEmpty(objectId))
            {
                return false;
            }

            ConceptHypothesis hypothesis = entry.hypothesis;
            var remaining = new List<string>(hypothesis.positiveExamples);
            if (!string.IsNullOrEmpty(hypothesis.anchorObjectId) && !remaining.Contains(hypothesis.anchorObjectId))
            {
                remaining.Insert(0, hypothesis.anchorObjectId);
            }

            if (!remaining.Remove(objectId))
            {
                return false;
            }

            if (remaining.Count == 0)
            {
                return Forget(word);
            }

            ObjectDescriptor anchor = remaining[0] == hypothesis.anchorObjectId
                ? hypothesis.anchorDescriptor
                : DescriptorLookup?.Invoke(remaining[0]);
            hypothesis.anchorObjectId = remaining[0];
            hypothesis.anchorDescriptor = anchor?.Clone();
            remaining.RemoveAt(0);
            hypothesis.positiveExamples = remaining;

            GeneralizationAxis previous = hypothesis.axis;
            hypothesis.axis = GeneralizationAxis.Exact;
            hypothesis.axisLocked = true;
            hypothesis.axisConfidence = 1f;

            if (anchor != null && remaining.Count > 0)
            {
                var shared = ConceptMatcher.SharedAxes(anchor, anchor);
                foreach (string example in remaining)
                {
                    ObjectDescriptor descriptor = DescriptorLookup?.Invoke(example);
                    if (descriptor == null)
                    {
                        shared.Clear();
                        break;
                    }

                    var axes = ConceptMatcher.SharedAxes(anchor, descriptor);
                    shared.RemoveAll(axis => !axes.Contains(axis));
                }

                shared.RemoveAll(axis => !IsAxisConsistentWithNegatives(hypothesis, axis));
                if (shared.Count > 0)
                {
                    hypothesis.axis = shared.Contains(previous) ? previous : shared[0];
                    hypothesis.axisLocked = shared.Count == 1;
                    hypothesis.axisConfidence = hypothesis.axisLocked ? 1f : 0.6f;
                }
            }

            entry.timesTested = 0;
            entry.timesCorrect = 0;
            RaiseChanged();
            return true;
        }

        public bool Forget(string word)
        {
            if (!entries.Remove(ConceptMatcher.Normalize(word)))
            {
                return false;
            }

            RaiseChanged();
            return true;
        }

        public void Clear()
        {
            entries.Clear();
            RaiseChanged();
        }

        public List<VocabularyEntry> Export()
        {
            return new List<VocabularyEntry>(entries.Values);
        }

        public void Import(List<VocabularyEntry> loaded)
        {
            entries.Clear();
            if (loaded != null)
            {
                foreach (VocabularyEntry entry in loaded)
                {
                    if (entry == null || entry.hypothesis == null)
                    {
                        continue;
                    }

                    string key = ConceptMatcher.Normalize(entry.hypothesis.word);
                    if (string.IsNullOrEmpty(key))
                    {
                        continue;
                    }

                    // Preserve learned names from older saves without reviving size rules.
                    if (entry.hypothesis.axis == GeneralizationAxis.Size)
                    {
                        if (key == "small" || key == "large") continue;
                        entry.hypothesis.axis = GeneralizationAxis.Exact;
                    }
                    entry.hypothesis.word = key;
                    entries[key] = entry;
                }
            }

            RaiseChanged();
        }

        private void RaiseChanged()
        {
            if (Changed != null)
            {
                Changed();
            }
        }
    }
}
