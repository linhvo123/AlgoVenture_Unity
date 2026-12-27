namespace AlgoVenture.Core
{
    public readonly struct LessonMoveEvent
    {
        public string Action { get; }
        public int Index { get; }
        public int? Target { get; }
        public string Outcome { get; }

        public object Details { get; }

        public LessonMoveEvent(string action, int index, int? target, string outcome, object details = null)
        {
            Action = action;
            Index = index;
            Target = target;
            Outcome = outcome;
            Details = details;
        }
    }
}
