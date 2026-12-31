using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace AlgoVenture.Core
{
    public interface IClassroomRecovery
    {
        BubbleAttempt RestoreBubble(Guid id);
        GameplayAttempt RestoreGameplay(Guid id);
    }

    // Replay only the events for the server's original challenge. Never send the replay as fresh input.
    public static class ClassroomReplay
    {
        public static bool Supports(string lesson) =>
            lesson is "bubble" or "selection" or "insertion" or "quick" or "merge" or "linear" or "binary"
                or "linked-list" or "linked-traversal" or "linked-search" or "linked-insertion" or "linked-deletion" or "linked-reversal" ||
            CollectionExercise.OperationFor(lesson).HasValue || CollectionMixedExercise.Supports(lesson) ||
            GraphLessonData.TryGetLesson(lesson, out _) || MatrixExercise.TryGetAlgorithm(lesson, out _) ||
            TreeLessonRound.TryGetLesson(lesson, out _);

        public static bool Terminal(string kind) => kind is "completed" or "abandoned" or "timed_out";

        internal static void Validate(GameplayAttempt current, GameplayAttempt saved)
        {
            var log = saved.Log;
            var target = current.Log;
            if (current.OwnerUserId != saved.OwnerUserId || current.ClientAttemptId != saved.ClientAttemptId ||
                log?.Source != "classroom" || log.AssignmentId != target.AssignmentId || log.LessonId != target.LessonId ||
                log.Stage != target.Stage || log.Difficulty != target.Difficulty || log.ServerChallengeId != target.ServerChallengeId ||
                log.Events == null || log.Events.Count == 0 || log.Events[0]?.Kind != "started" ||
                !JToken.DeepEquals(target.InputSnapshot, log.InputSnapshot) ||
                log.Events.Where((e, i) => e == null || e.Sequence != i + 1 || Terminal(e.Kind)).Any())
                throw InvalidCheckpoint();
        }

        public static void Replay(BubbleSort model, BubbleAttempt current, BubbleAttempt saved)
        {
            var log = saved.Log;
            if (saved.OwnerUserId != current.OwnerUserId || current.ClientAttemptId != saved.ClientAttemptId ||
                log?.Source != "classroom" || log.AssignmentId != current.Log.AssignmentId || log.LessonId != "bubble" ||
                log.SortOrder != current.Log.SortOrder || log.Input == null || !current.Log.Input.SequenceEqual(log.Input) ||
                log.Events == null || log.Events.Count == 0)
                throw InvalidCheckpoint();
            foreach (var e in log.Events)
            {
                if (e?.Kind is "pause" or "resume") continue;
                if (e?.Kind != "move" || !e.ItemId.HasValue || !e.TargetIndex.HasValue ||
                    model.Move(e.ItemId.Value, e.TargetIndex.Value) == BubbleMoveResult.Ignored)
                    throw InvalidCheckpoint();
            }
        }

        public static void Replay(SelectionSort model, GameplayAttemptEvent e) => model.Place(e.Index.Value, e.Target.Value);
        public static void Replay(InsertionSort model, GameplayAttemptEvent e) => model.Move(e.Index.Value, e.Target);
        public static void Replay(QuickSort model, GameplayAttemptEvent e) =>
            model.Place(e.Index.Value, (QuickLane)(int)e.Details["destination"], out _, out _, out _);

        public static void Replay(MergeSort model, GameplayAttemptEvent e)
        {
            // A group split emits one event per tile. Restore each tile, even if the process stopped mid-split.
            if ((string)e.Details?["gesture"] == "split-group")
                model.Place(e.Index.Value, e.Target.Value, e.Index.Value - model.Groups[e.Target.Value].Start);
            else model.Place(e.Index.Value, (int)e.Details["destination"], (int)e.Details["slot"]);
        }

        public static void Replay(SearchRound round, GameplayAttemptEvent e)
        {
            if (e.Action == "move-left") round.Move(SearchBound.Left, e.Index.Value);
            else if (e.Action == "move-right") round.Move(SearchBound.Right, e.Index.Value);
            else
            {
                if (e.Action == "reveal") round.Cover();
                round.Tap(e.Index.Value);
            }
        }

        public static void Replay(LinkedTraversal model, GameplayAttemptEvent e) => model.Visit(e.Index.Value);

        public static void Replay(LinkedConstruction model, GameplayAttemptEvent e)
        {
            var concept = (LinkedConcept)e.Index.Value;
            if (e.Action == "discover") model.Discover(concept);
            else if (e.Action == "label") model.Place(concept, (LinkedConcept)(int)e.Details["concept"], e.Target.Value);
            else throw InvalidCheckpoint();
        }

        public static void Replay(LinkedInsertion model, GameplayAttemptEvent e)
        {
            if (e.Action == "place") model.Place(e.Index.Value, e.Target.Value);
            else if (e.Action == "connect") model.Connect(e.Index.Value, e.Target == 0 ? null : e.Target);
            else if (e.Action == "discard") model.Discard(e.Index.Value);
            else throw InvalidCheckpoint();
        }

        public static LinkedReversal Replay(LinkedReversal model, GameplayAttemptEvent e)
        {
            var move = e.Action == "pointer" ? new LinkedReversal.Move((LinkedReversal.Pointer)e.Index.Value, e.Target.Value) :
                new LinkedReversal.Move(e.Index.Value, e.Target == 0 ? null : e.Target);
            var attempt = model.Play(move);
            return attempt.Error == null ? attempt.State : model;
        }

        public static void Replay(CollectionLessonRound round, GameplayAttemptEvent e)
        {
            bool queue = round.Mixed?.Queue ?? CollectionExercise.IsQueue(round.Single.Lesson);
            var operation = e.Action switch
            {
                "push" => CollectionOperation.Push,
                "pop" => CollectionOperation.Pop,
                "enqueue" => CollectionOperation.Enqueue,
                "dequeue" => CollectionOperation.Dequeue,
                "peek" => queue ? CollectionOperation.PeekFront : CollectionOperation.Peek,
                _ => throw InvalidCheckpoint()
            };
            // Use the board directly. The authoritative clock may already be at the end of the stage.
            if (round.Single != null) round.Single.TryApply(operation, out _, e.Index);
            else round.Mixed.Apply(operation, e.Index);
        }

        public static void Replay(GraphChallengeRound model, GameplayAttemptEvent e)
        {
            char vertex = (char)('A' + e.Index.Value);
            switch (e.Action)
            {
                case "visit": case "enqueue": model.Visit(vertex, out _); break;
                case "backtrack": model.Backtrack(); break;
                case "settle": model.Settle(vertex); break;
                case "drop-distance": model.PlaceDijkstraDistance(vertex, e.Target.Value); break;
                case "update-distance": case "keep-distance":
                    model.ReviewDijkstraEdge(vertex, e.Action == "update-distance");
                    break;
                case "build":
                    foreach (var a in model.Roads.Board.Vertices)
                        foreach (var b in model.Roads.Board.Vertices)
                            if (a.Id < b.Id && GraphRoadMission.EdgeIndex(a.Id, b.Id) == e.Index)
                            {
                                if ((string)e.Details?["gesture"] == "remove") model.Remove($"{a.Id}{b.Id}");
                                else model.Connect(a.Id, b.Id);
                                return;
                            }
                    throw InvalidCheckpoint();
                default: throw InvalidCheckpoint();
            }
        }

        private static void FinishPreviousStage(LessonRoundSession session, GameplayAttemptEvent e)
        {
            if (!session.Won || e.Details?["activePlayMs"] == null) throw InvalidCheckpoint();
            session.Elapsed = Math.Max(0, (int)e.Details["activePlayMs"] / 1000f - session.ElapsedBeforeStage);
        }

        public static void Replay(MatrixLessonCourse course, GameplayAttemptEvent e)
        {
            if (e.Kind == "stage")
            {
                FinishPreviousStage(course.Session, e);
                if (!course.Advance()) throw InvalidCheckpoint();
                return;
            }
            bool accepted = e.Action switch
            {
                "select" => course.Select(e.Index.Value),
                "place" => course.Place(e.Index.Value, e.Target.Value),
                "backtrack" => course.Backtrack(),
                _ => throw InvalidCheckpoint()
            };
            if (accepted != (e.ClientOutcome == "accepted")) throw InvalidCheckpoint();
        }

        public static void Replay(TreeLessonCourse course, GameplayAttemptEvent e)
        {
            if (e.Kind == "stage")
            {
                FinishPreviousStage(course.Session, e);
                if (course.Final) throw InvalidCheckpoint();
                course.Begin(course.Index + 1, false);
                return;
            }
            if (e.Action == "round") return;
            int index = e.Index.Value;
            string operation = e.Action == "inspect" ? (string)e.Details["operation"] : e.Action;
            var move = operation switch
            {
                "node" or "insert" => new TreeMove(TreeMoveKind.Place, index, e.Target.Value),
                "label" => new TreeMove(TreeMoveKind.Label, index, e.Target.Value),
                "remove" => new TreeMove(TreeMoveKind.Remove, index),
                "replace" => new TreeMove(TreeMoveKind.Replace, e.Target.Value, index),
                "visit" => new TreeMove(TreeMoveKind.Visit, index),
                "expand" => new TreeMove(TreeMoveKind.Expand, index),
                "push" or "enqueue" => new TreeMove(TreeMoveKind.AddChild, index),
                _ => throw InvalidCheckpoint()
            };
            if (course.Play(move) != (e.ClientOutcome == "accepted")) throw InvalidCheckpoint();
        }

        internal static GameServiceException InvalidCheckpoint() =>
            new GameServiceException("Không thể khôi phục lượt chơi đã lưu trên thiết bị.");
    }
}
