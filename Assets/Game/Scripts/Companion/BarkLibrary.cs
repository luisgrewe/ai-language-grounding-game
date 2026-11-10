using UnityEngine;

namespace GroundingGame.Companion
{
    /// <summary>
    /// The alien's voice. Kept in one place so it stays recognisably the same character whether it
    /// is gloating, sulking or explaining a piece of reasoning that makes no sense.
    /// </summary>
    public static class BarkLibrary
    {
        public static string Pick(string[] lines)
        {
            if (lines == null || lines.Length == 0)
            {
                return string.Empty;
            }

            return lines[Random.Range(0, lines.Length)];
        }

        public static readonly string[] Greeting =
        {
            "I am awake! Teach me a word!",
            "Hello. I know nothing. This is fine.",
            "Ready to work. What is everything called?"
        };

        public static readonly string[] Taught =
        {
            "\"{0}\". Got it. Filed away forever.",
            "\"{0}\"! A beautiful word. Mine now.",
            "I will never forget \"{0}\". Probably."
        };

        public static readonly string[] Narrowed =
        {
            "Oh! So \"{0}\" was not about that. Updated.",
            "Two of them are \"{0}\". I see it now.",
            "Fine. \"{0}\" is broader than I assumed."
        };

        public static readonly string[] FirstSuccess =
        {
            "You pointed. I fetched. That is the whole trick.",
            "A word, a point, a delivery. I am learning.",
            "I used the word you taught. Look."
        };

        public static readonly string[] Learned =
        {
            "Not every lookalike. I know this one now.",
            "Sharper. I will not grab the wrong twin.",
            "You pointed again. The word got smaller. Good."
        };

        public static readonly string[] Gloat =
        {
            "Correct! I am an excellent assistant.",
            "That was me. I did that.",
            "Flawless. Give me a harder one.",
            "I understood a word! Did you see?"
        };

        public static readonly string[] Sulk =
        {
            "...I was confident about that one.",
            "You did say that word. I heard you say it.",
            "Hmph. Your words are badly designed.",
            "I will allow this correction. This once."
        };

        public static readonly string[] Idle =
        {
            "...",
            "Is this a word? This thing here?",
            "I am thinking very hard.",
            "Everything has a name except everything."
        };

        public static readonly string[] Poking =
        {
            "What are you?",
            "Hm. Squishy.",
            "This one has no name yet."
        };

        public static readonly string[] Shiny =
        {
            "Ooh.",
            "That one is shiny. Is it mine?",
            "I like this object the most."
        };

        public static readonly string[] NothingTaught =
        {
            "I do not know any words yet! Point at something!",
            "You have taught me nothing. I will improvise.",
            "No words in here. Just vibes."
        };

        public static readonly string[] Delivering =
        {
            "Delivery! Coming through!",
            "Here it is. You are welcome.",
            "One order of whatever this is."
        };
    }
}
