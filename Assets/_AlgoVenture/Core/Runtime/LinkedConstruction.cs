using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum LinkedConcept { Node, Data, Next, Head, Tail, Null }

    public sealed class LinkedConstruction
    {
        private readonly int[] _placements = { -1, -1, -1, -1, -1, -1 };
        private readonly HashSet<LinkedConcept> _discovered = new();
        private readonly List<GameplayAction> _actions = new();
        public int Stage { get; }
        public IReadOnlyList<int> Values { get; }
        public bool Explore => Stage == 1;
        public int Found => Explore ? _discovered.Count : Placed;
        public int Mistakes { get; private set; }
        public bool Finished => Found == (Explore ? 6 : 5);
        private int Placed { get; set; }

        public LinkedConstruction(int stage, IReadOnlyList<int> values = null)
        {
            Stage = stage;
            Values = Array.AsReadOnly(values?.ToArray() ?? (stage switch
            {
                1 => new[] { 8, 3, 6, 1 },
                2 => new[] { 5, 9, 2, 7, 4 },
                3 => new[] { 5, 9, 2, 7, 4, 8 },
                _ => throw new ArgumentOutOfRangeException(nameof(stage))
            }));
        }

        public int Placement(LinkedConcept tag) => _placements[(int)tag];

        public bool Discover(LinkedConcept concept)
        {
            if (!Explore || Finished || concept is < LinkedConcept.Node or > LinkedConcept.Null || !_discovered.Add(concept))
                return false;
            _actions.Add(new GameplayAction { Action = "discover", Index = (int)concept });
            return true;
        }

        public GameplayAction[] CopyActions() => _actions.Select(action => new GameplayAction
        {
            Action = action.Action, Index = action.Index, Target = action.Target
        }).ToArray();

        public bool Place(LinkedConcept tag, LinkedConcept target, int index)
        {
            if (Explore || Finished || tag is < LinkedConcept.Data or > LinkedConcept.Null || Placement(tag) >= 0) return false;
            int targetCount = target is LinkedConcept.Data or LinkedConcept.Next ? Values.Count : 1;
            if (tag != target || index < 0 || index >= targetCount)
            {
                Mistakes++;
                return false;
            }
            _placements[(int)tag] = index;
            _actions.Add(new GameplayAction { Action = "label", Index = (int)tag, Target = index });
            Placed++;
            return true;
        }
    }
}
