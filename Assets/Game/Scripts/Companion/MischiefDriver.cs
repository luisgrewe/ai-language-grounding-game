using System.Collections.Generic;
using GroundingGame.Knowledge;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Companion
{
    public class Antic
    {
        public bool hasDestination;
        public Vector3 destination;
        public InteractableObject subject;
        public string line;
        public float duration = 4f;
    }

    /// <summary>
    /// Idle behaviour. An assistant you are meant to grow attached to cannot stand perfectly still
    /// between orders, so it wanders off to poke the stock, gets captured by shiny things, and
    /// plays with the sounds of words it has heard.
    /// </summary>
    public class MischiefDriver : MonoBehaviour
    {
        [SerializeField] private float wanderRadius = 6f;

        private string lastHeardWord;

        public void NoteWord(string word)
        {
            lastHeardWord = word;
        }

        public Antic NextAntic(CompanionBrain brain)
        {
            int roll = Random.Range(0, 100);

            if (roll < 30)
            {
                return PokeSomething(brain);
            }

            if (roll < 55)
            {
                return ChaseShiny(brain);
            }

            if (roll < 72 && !string.IsNullOrEmpty(lastHeardWord))
            {
                return MimicWord();
            }

            if (roll < 88)
            {
                return Wander(brain);
            }

            return new Antic
            {
                hasDestination = false,
                line = BarkLibrary.Pick(BarkLibrary.Idle),
                duration = Random.Range(2.5f, 5f)
            };
        }

        private Antic PokeSomething(CompanionBrain brain)
        {
            InteractableObject subject = PickNearbyUnnamed(brain);
            if (subject == null)
            {
                return Wander(brain);
            }

            return new Antic
            {
                hasDestination = true,
                destination = subject.ApproachPosition,
                subject = subject,
                line = BarkLibrary.Pick(BarkLibrary.Poking),
                duration = Random.Range(3f, 5f)
            };
        }

        private Antic ChaseShiny(CompanionBrain brain)
        {
            InteractableObject shiniest = null;
            float best = -1f;

            IReadOnlyList<InteractableObject> all = WorldRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                InteractableObject candidate = all[i];
                if (candidate == null || candidate.Descriptor == null)
                {
                    continue;
                }

                if (Vector3.Distance(candidate.transform.position, transform.position) > wanderRadius * 1.6f)
                {
                    continue;
                }

                if (candidate.Descriptor.salience > best)
                {
                    best = candidate.Descriptor.salience;
                    shiniest = candidate;
                }
            }

            if (shiniest == null)
            {
                return Wander(brain);
            }

            return new Antic
            {
                hasDestination = true,
                destination = shiniest.ApproachPosition,
                subject = shiniest,
                line = BarkLibrary.Pick(BarkLibrary.Shiny),
                duration = Random.Range(3f, 5f)
            };
        }

        private Antic MimicWord()
        {
            string displayWord = char.ToUpperInvariant(lastHeardWord[0]) + lastHeardWord.Substring(1);
            string stretchedWord = StretchVowel(displayWord);
            return new Antic
            {
                hasDestination = false,
                line = string.Format("{0}, {1}. That\'s fun to say.", displayWord, stretchedWord),
                duration = Random.Range(2.5f, 4f)
            };
        }

        private Antic Wander(CompanionBrain brain)
        {
            Vector2 offset = Random.insideUnitCircle * wanderRadius;
            Vector3 destination = transform.position + new Vector3(offset.x, 0f, offset.y);

            return new Antic
            {
                hasDestination = true,
                destination = destination,
                line = Random.value < 0.4f ? BarkLibrary.Pick(BarkLibrary.Idle) : null,
                duration = Random.Range(3f, 6f)
            };
        }

        /// <summary>Objects the alien has no word for are the most interesting ones to prod.</summary>
        private InteractableObject PickNearbyUnnamed(CompanionBrain brain)
        {
            var candidates = new List<InteractableObject>();
            IReadOnlyList<InteractableObject> all = WorldRegistry.All;

            for (int i = 0; i < all.Count; i++)
            {
                InteractableObject candidate = all[i];
                if (candidate == null)
                {
                    continue;
                }

                if (Vector3.Distance(candidate.transform.position, transform.position) > wanderRadius * 1.5f)
                {
                    continue;
                }

                if (brain.Knowledge != null && HasWordFor(brain.Knowledge, candidate))
                {
                    continue;
                }

                candidates.Add(candidate);
            }

            if (candidates.Count == 0)
            {
                return null;
            }

            return candidates[Random.Range(0, candidates.Count)];
        }

        private static bool HasWordFor(KnowledgeBase knowledge, InteractableObject candidate)
        {
            foreach (VocabularyEntry entry in knowledge.Entries)
            {
                if (ConceptMatcher.Matches(entry.hypothesis, candidate.ObjectId, candidate.Descriptor))
                {
                    return true;
                }
            }

            return false;
        }

        private static string StretchVowel(string word)
        {
            const string vowels = "aeiou";
            bool heardConsonant = false;

            for (int i = 0; i < word.Length; i++)
            {
                char letter = char.ToLowerInvariant(word[i]);
                if (vowels.IndexOf(letter) >= 0)
                {
                    if (heardConsonant)
                    {
                        return word.Insert(i + 1, new string(word[i], 2));
                    }
                }
                else if (letter >= 'a' && letter <= 'z')
                {
                    heardConsonant = true;
                }
            }

            return word;
        }
    }
}
