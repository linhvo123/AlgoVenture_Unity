using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class GameplayTrace
    {
        private readonly List<GameplayAction> _actions = new();
        internal string LastAction => _actions.Count == 0 ? null : _actions[_actions.Count - 1].Action;
        public void Add(string action, int index, int? target = null) =>
            _actions.Add(new GameplayAction { Action = action, Index = index, Target = target });
        public void UndoLast(int index)
        {
            int at = _actions.FindLastIndex(action => action.Index == index);
            if (at < 0) throw new InvalidOperationException("There is no accepted action to undo.");
            _actions.RemoveAt(at);
        }
        public GameplayAction[] CopyActions() => _actions.Select(action => new GameplayAction
            { Action = action.Action, Index = action.Index, Target = action.Target }).ToArray();
        public void Restore(GameplayTrace source)
        {
            _actions.Clear();
            _actions.AddRange(source.CopyActions());
        }
    }
}
