using GroundingGame.World;

namespace GroundingGame.Companion
{
    public enum SpeechKind
    {
        Remark,
        Reasoning,
        Instruction,
        Question,
        Bluff
    }

    /// <summary>Where the plain-English meaning of a line has to land for the player to keep playing.</summary>
    public enum SpeechRoute
    {
        /// <summary>The bubble, with the English as the translator subtitle.</summary>
        Bubble,

        /// <summary>The HUD in English; the alien itself only makes a noise or a short line.</summary>
        Hud
    }

    /// <summary>The facts a line is about, which is all the alien's own words may draw on.</summary>
    public class SpeechFacts
    {
        public string word;
        public InteractableObject item;
        public ObjectDescriptor descriptor;
        public GuessEvidence evidence;
    }

    /// <summary>
    /// What the alien means to say. The plain English is fixed by the game; how it comes out, in
    /// English or in the few words it was taught, is decided when it is expressed.
    /// </summary>
    public class SpeechIntent
    {
        public SpeechKind kind;
        public SpeechFacts facts;
        public string plain;
        public SpeechTone tone;
        public SpeechRoute route;

        /// <summary>A bubble label in place of the tone's, such as "bluffing?".</summary>
        public string label;

        public static SpeechIntent Remark(string plain, SpeechTone tone = SpeechTone.Neutral)
        {
            return new SpeechIntent { kind = SpeechKind.Remark, plain = plain, tone = tone, route = SpeechRoute.Bubble };
        }

        public static SpeechIntent Instruction(string plain, SpeechTone tone = SpeechTone.Neutral)
        {
            return new SpeechIntent { kind = SpeechKind.Instruction, plain = plain, tone = tone, route = SpeechRoute.Hud };
        }
    }

    /// <summary>
    /// The dim English line under the alien's own words. New players always get it; from shift 3
    /// it is the player's choice in the pause menu.
    /// </summary>
    public static class EarthTranslator
    {
        public const int ForcedThroughShift = 2;

        public static bool PlayerWantsIt = true;

        public static bool Forced(int shift)
        {
            return shift <= ForcedThroughShift;
        }

        public static bool ShownIn(int shift)
        {
            return Forced(shift) || PlayerWantsIt;
        }
    }
}
