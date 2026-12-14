using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Stall
{
    /// <summary>
    /// What a customer wants and how they ask for it. The requested word is deliberately the
    /// customer's own vocabulary, which may be a word the player has never taught the alien.
    ///
    /// Must stay in a file of its own name: Unity only resolves the script reference of an asset
    /// when the type lives in a matching file, and assets of an unresolvable type load as null.
    /// </summary>
    [CreateAssetMenu(fileName = "Order", menuName = "AI Grounding Game/Order Definition")]
    public class OrderDefinition : ScriptableObject
    {
        [Tooltip("The word the customer uses. The alien only understands it if the player taught it.")]
        public string requestedWord = "cube";

        public string requiredColor;
        public bool HasColor => !string.IsNullOrEmpty(requiredColor);
        public string RequestLabel => HasColor ? requiredColor + " " + requestedWord : requestedWord;

        public bool CanDescribe(Knowledge.KnowledgeBase knowledge)
        {
            var noun = knowledge?.Find(requestedWord)?.hypothesis;
            if (noun == null) return false;
            if (!HasColor) return true;
            if (!knowledge.KnowsColor(requiredColor)) return false;
            foreach (var item in WorldRegistry.All)
            {
                if (IsSatisfiedBy(item) && Knowledge.ConceptMatcher.Matches(noun, item.ObjectId, item.Descriptor))
                    return true;
            }
            return false;
        }

        public bool MatchesNoun(InteractableObject item)
        {
            return item != null && acceptableObjectIds != null &&
                System.Array.IndexOf(acceptableObjectIds, item.ObjectId) >= 0;
        }

        [Tooltip("Object ids that genuinely satisfy this order.")]
        public string[] acceptableObjectIds = new string[0];

        [Tooltip("Phrasings, where {0} is the requested word.")]
        public string[] phrasings = { "Got any {0}?" };

        public int reward = 20;

        public float patienceSeconds = 80f;

        public string SpokenRequest()
        {
            if (phrasings == null || phrasings.Length == 0)
            {
                return string.Format("Got any {0}?", requestedWord);
            }

            string phrasing = phrasings[Random.Range(0, phrasings.Length)];
            return string.Format(phrasing, requestedWord);
        }

        public bool IsSatisfiedBy(InteractableObject item)
        {
            if (item == null)
            {
                return false;
            }

            return ShiftFeatures.IsFeatureWord(requestedWord)
                ? ShiftFeatures.Matches(requestedWord, item.Descriptor)
                : MatchesNoun(item) && (!HasColor || ShiftFeatures.Matches(requiredColor, item.Descriptor));
        }
    }
}
