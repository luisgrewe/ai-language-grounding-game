using System;

namespace GroundingGame.Companion
{
    /// <summary>
    /// A light-weight state contract in the spirit of the reusable FSM described by Graham in
    /// Game AI Pro 3, which the Sprint 1 report cites as the model for the companion's control.
    /// </summary>
    public interface ICompanionState
    {
        string Name { get; }

        void Enter(CompanionBrain brain);

        void Tick(CompanionBrain brain);

        void Exit(CompanionBrain brain);
    }

    public class CompanionFsm
    {
        private readonly CompanionBrain brain;

        public ICompanionState Current { get; private set; }

        public event Action<string> StateChanged;

        public CompanionFsm(CompanionBrain brain)
        {
            this.brain = brain;
        }

        public string CurrentName
        {
            get { return Current != null ? Current.Name : "None"; }
        }

        public void Change(ICompanionState next)
        {
            if (next == null)
            {
                return;
            }

            if (Current != null)
            {
                Current.Exit(brain);
            }

            Current = next;
            Current.Enter(brain);

            if (StateChanged != null)
            {
                StateChanged(Current.Name);
            }
        }

        public void Tick()
        {
            if (Current != null)
            {
                Current.Tick(brain);
            }
        }

        public bool IsIn<T>() where T : ICompanionState
        {
            return Current is T;
        }
    }
}
