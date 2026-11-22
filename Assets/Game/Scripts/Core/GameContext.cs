using GroundingGame.Careful;
using GroundingGame.Companion;
using GroundingGame.Flavour;
using GroundingGame.Knowledge;
using GroundingGame.Language;
using GroundingGame.Persistence;
using GroundingGame.Player;
using GroundingGame.Stall;
using GroundingGame.Teaching;
using GroundingGame.Voice;
using GroundingGame.World;

namespace GroundingGame.Core
{
    /// <summary>
    /// Everything the UI and controllers need, assembled once by the bootstrap. Passing one context
    /// around beats threading a dozen constructor arguments through every panel.
    /// </summary>
    public class GameContext
    {
        public KnowledgeBase Knowledge;
        public SessionMetrics Metrics;
        public PlayerProfile Profile;
        public SaveSystem Save;

        public CompanionBrain Companion;
        public StallController Stall;
        public ConsequenceDriver Consequences;

        public TeachController Teach;
        public InstructionController Instruct;
        public VerdictController Verdict;

        public SelectionController Selection;
        public PlayerCarry Carry;
        public PlayerController PlayerRig;

        public IInstructionInterpreter Interpreter;

        /// <summary>The shared connection to the local model, or null when nothing uses it.</summary>
        public OllamaService Ollama;

        /// <summary>Model-written lines for the alien; inactive whenever the flavour switch is off.</summary>
        public FlavourService Flavour;

        /// <summary>The alien's end-of-shift diary; writes nothing while the flavour switch is off.</summary>
        public ShiftDiary Diary;

        /// <summary>Careful-order proposals and examples.</summary>
        public CareController Care;

        /// <summary>Local whisper.cpp client for voice orders; may be offline.</summary>
        public WhisperClient Whisper;

        /// <summary>The F3 overlay; null until the interface is wired.</summary>
        public UI.BrainView Brain;

        /// <summary>Two-choice modal for clarifications and care proposals.</summary>
        public UI.ChoiceCard Choices;

        /// <summary>Shows why a bluff was wrong.</summary>
        public UI.ContradictionCard Contradictions;
    }
}
