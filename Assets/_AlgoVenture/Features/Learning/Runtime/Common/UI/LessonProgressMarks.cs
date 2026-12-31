using AlgoVenture.Core;
using AlgoVenture.UI;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    internal sealed class LessonProgressMarks : MonoBehaviour
    {
        private static readonly Color32 Cleared = new(67, 201, 123, 255);
        private static readonly Color32 ClearedBorder = new(36, 108, 81, 255);
        private static readonly Color32 Pending = new(204, 201, 215, 255);
        private static readonly Color32 PendingBorder = new(99, 92, 121, 255);
        private ProgressService _progress;
        private string _lessonId;
        private bool _mapProgress;
        private LessonLaunch _assigned;
        private int _position;
        private bool _assignmentPassed;
        private bool _demo = true;
        private int _localCleared;
        private Image[] _fills;
        private RectTransform _pointer;

        internal Image[] Marks { get; private set; }
        internal float CenteredX(float width, int index) => width / 2 - 22 + (index - (Marks.Length - 1) / 2f) * 52;

        internal static LessonProgressMarks Create(Transform parent, ApplicationServices services, string lessonId, int count = 3)
        {
            var view = parent.gameObject.AddComponent<LessonProgressMarks>();
            view._progress = services.Progress;
            view._lessonId = lessonId;
            view._mapProgress = services.PendingLesson?.IsMapLesson != false;
            var launch = services.PendingLesson;
            if (launch?.LessonId == lessonId && launch.AssignedStages?.Length > 0)
            {
                view._assigned = launch;
                count = launch.AssignedStages.Length;
                view._position = Mathf.Max(0, System.Array.IndexOf(launch.AssignedStages, launch.AssignmentStage));
            }
            view.Marks = new Image[count];
            view._fills = new Image[count];
            for (int i = 0; i < count; i++)
            {
                int stage = view._assigned?.AssignedStages[i] ?? i + 1;
                var mark = ProfileUi.Outline(parent, $"Challenge progress {stage}", Pending, PendingBorder, 1.5f, radius: 6);
                view.Marks[i] = mark;
                view._fills[i] = mark.transform.Find("Fill").GetComponent<Image>();
                mark.gameObject.SetActive(false);
            }

            var pointer = ProfileUi.Rect(view.Marks[0].transform, "Current challenge stage").gameObject.AddComponent<Image>();
            pointer.sprite = Resources.Load<Sprite>("Search/pointer");
            pointer.color = Color.black;
            pointer.raycastTarget = false;
            view._pointer = pointer.rectTransform;
            view._pointer.anchorMin = view._pointer.anchorMax = new Vector2(.5f, 1f);
            view._pointer.pivot = new Vector2(.5f, 0f);
            view._pointer.anchoredPosition = new Vector2(0, 1);
            view._pointer.sizeDelta = new Vector2(10, 7);
            view._progress.Changed += view.Refresh;
            return view;
        }

        internal void Render(bool demo, int active, int localCleared = 0)
        {
            if (_assigned != null)
            {
                demo |= _assigned.ManualInput;
                active = _position;
            }
            if (!demo && _pointer.parent != Marks[active].transform) _pointer.SetParent(Marks[active].transform, false);
            if (_demo == demo && _localCleared == localCleared) return;
            _demo = demo;
            _localCleared = localCleared;
            foreach (var mark in Marks) mark.gameObject.SetActive(!demo);
            Refresh();
        }

        internal void MarkConfirmed()
        {
            if (_assigned == null || _assignmentPassed) return;
            _assignmentPassed = true;
            Refresh();
        }

        private void Refresh()
        {
            if (_demo) return;
            for (int i = 0; i < Marks.Length; i++)
            {
                bool cleared = _assigned != null
                    ? _assignmentPassed && i == _position || System.Array.IndexOf(_assigned.PassedStages, _assigned.AssignedStages[i]) >= 0
                    : i < _localCleared || _mapProgress && _progress.IsDifficultyCleared(_lessonId, i);
                Marks[i].color = cleared ? ClearedBorder : PendingBorder;
                _fills[i].color = cleared ? Cleared : Pending;
            }
        }

        private void OnDestroy()
        {
            if (_progress != null) _progress.Changed -= Refresh;
        }
    }
}
