using System;

namespace GroundingGame.Language
{
    public enum GameActionType
    {
        None = 0,
        Fetch = 1
    }

    public enum InterpretFailure
    {
        None = 0,
        Empty,
        NoRecognisedAction,
        NoTargetWord,
        BackendUnavailable,
        UnparseableReply,
        TimedOut
    }

    /// <summary>Whether an order was built in the selector or typed and read by the local model.</summary>
    public enum InputSource
    {
        Structured = 0,
        Typed = 1
    }

    /// <summary>
    /// A structured action the game can validate before anything happens in the world. Whether it
    /// came from the template parser or a local language model, it is checked against the supported
    /// action set and the alien's memory before the FSM is allowed to act on it.
    /// </summary>
    public class ActionProposal
    {
        public GameActionType actionType = GameActionType.None;
        public string targetWord;
        public bool anyTarget;
        public string color;
        public int recipientSlot;
        public string recipientAssumption;
        public float confidence;
        public string rawText;
        public InterpretFailure failureReason = InterpretFailure.None;
        public InputSource source = InputSource.Structured;
        public float interpretSeconds;
        public bool editedAfterParse;

        public bool IsActionable
        {
            get { return actionType == GameActionType.Fetch && (anyTarget || !string.IsNullOrEmpty(targetWord)); }
        }

        public static ActionProposal Failed(string raw, InterpretFailure reason)
        {
            return new ActionProposal { rawText = raw, failureReason = reason };
        }
    }

    public interface IInstructionInterpreter
    {
        string Name { get; }

        /// <summary>False while a backend is still loading or unreachable.</summary>
        bool IsReady { get; }

        /// <summary>
        /// Callback-based so a local model can take as long as it needs without blocking a frame.
        /// </summary>
        void Interpret(string text, Action<ActionProposal> onComplete);

        /// <summary>Abort any in-flight interpret so the UI is never left waiting.</summary>
        void Cancel();
    }
}
