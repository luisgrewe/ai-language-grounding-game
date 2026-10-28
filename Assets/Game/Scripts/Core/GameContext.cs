using GroundingGame.Companion;
using GroundingGame.Knowledge;
using GroundingGame.Language;
using GroundingGame.Persistence;
using GroundingGame.Player;
using GroundingGame.Stall;
using GroundingGame.Teaching;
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
    }
}
