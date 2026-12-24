using System;
using System.Collections.Generic;

namespace VanguardArena.Core.StateMachine
{
    public interface IState
    {
        void OnEnter();
        void OnTick(float deltaTime);
        void OnExit();
    }

    /// <summary>
    /// Lightweight finite state machine with enum/value-type keys and zero per-tick allocations.
    /// </summary>
    public sealed class FiniteStateMachine<TStateId> where TStateId : struct, Enum
    {
        private readonly Dictionary<TStateId, IState> _states = new Dictionary<TStateId, IState>(8);
        private IState _activeState;

        public TStateId CurrentStateId { get; private set; }
        public bool HasActiveState => _activeState != null;

        public event Action<TStateId, TStateId> StateChanged;

        public void RegisterState(TStateId id, IState state)
        {
            _states[id] = state ?? throw new ArgumentNullException(nameof(state));
        }

        public void SetInitialState(TStateId id)
        {
            if (!_states.TryGetValue(id, out IState state))
            {
                throw new KeyNotFoundException($"State '{id}' is not registered.");
            }

            _activeState?.OnExit();
            CurrentStateId = id;
            _activeState = state;
            _activeState.OnEnter();
        }

        public bool TransitionTo(TStateId nextId)
        {
            if (_activeState != null && EqualityComparer<TStateId>.Default.Equals(CurrentStateId, nextId))
            {
                return false;
            }

            if (!_states.TryGetValue(nextId, out IState nextState))
            {
                throw new KeyNotFoundException($"State '{nextId}' is not registered.");
            }

            TStateId previousId = CurrentStateId;
            _activeState?.OnExit();
            CurrentStateId = nextId;
            _activeState = nextState;
            _activeState.OnEnter();
            StateChanged?.Invoke(previousId, nextId);
            return true;
        }

        public void Tick(float deltaTime)
        {
            _activeState?.OnTick(deltaTime);
        }
    }
}
