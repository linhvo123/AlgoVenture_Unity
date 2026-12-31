using System;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using UnityEngine;
using static AlgoVenture.Features.WorldMap.ClassroomView;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class ClassroomScreen
    {
        private DepartedClass[] _departed = Array.Empty<DepartedClass>();
        private string _expandedClass;
        private bool _historyUnavailable;

        // A former recipient can reach a deadline without an attempt or a new classroom revision.
        private float NextHistoryRefresh => IsPreview || Account is not IClassroomHistory
            ? float.PositiveInfinity : Time.unscaledTime + (_historyUnavailable ? 10f : 30f);

        private async Task RefreshDepartedAsync(LearnerClassroom[] classes)
        {
            if (IsPreview || Account is not IClassroomHistory history) return;
            try
            {
                var rows = await history.LoadClassHistoryAsync(destroyCancellationToken);
                if (!this) return;
                _departed = (rows ?? Array.Empty<DepartedClass>())
                    .Where(row => row != null && (row.Removed || row.Results?.Length > 0) && !classes.Any(active => active.Id == row.ClassId)).ToArray();
                _historyUnavailable = false;
            }
            catch (GameServiceException)
            {
                // Keep the current classes accessible even if the historical report cannot be loaded.
                _departed = Array.Empty<DepartedClass>();
                _historyUnavailable = true;
            }
        }

        private void DrawDeparted()
        {
            if (IsPreview || !_historyUnavailable && _departed.Length == 0) return;
            bool en = GameLanguage.IsEnglish;
            _view.Label(Content, en ? "Previous classes" : "Lịch sử lớp đã rời", _view.Narrow ? 25 : 29,
                true, Dark, localize: false);
            if (_historyUnavailable)
                _view.Label(Content, en ? "History is unavailable. Refresh to try again." :
                    "Chưa tải được lịch sử. Hãy làm mới để thử lại.", 19, false, Muted, localize: false);
            foreach (var room in _departed)
            {
                bool expanded = _expandedClass == room.ClassId;
                var card = _view.Record(Content, "Class history", ClassroomSymbol.History, Tint, Purple, room.Title,
                    () =>
                    {
                        _expandedClass = expanded ? null : room.ClassId;
                        Render(_view.ScrollPosition);
                    }, interactable: !_busy);
                string status = room.Removed ? en ? "Removed from class" : "Đã bị loại khỏi lớp"
                    : en ? "Left class" : "Đã rời lớp";
                if (Due(room.LeftAt) is DateTimeOffset left)
                    status += " · " + FormatDate(VietnamTime.FromInstant(left)) + " (UTC+7)";
                _view.Label(card, status, 18, true, room.Removed ? Berry : Muted, localize: false);
                if (!string.IsNullOrWhiteSpace(room.Reason))
                    _view.Label(card, room.Reason, 18, false, Muted, localize: false);
                if (!expanded) continue;
                var results = room.Results ?? Array.Empty<HistoricalResult>();
                var originals = results.Where(row => row?.IsMakeup == true).Select(row => row.ParentId).ToHashSet();
                foreach (var result in results)
                {
                    if (result == null) continue;
                    var copy = _view.Panel(card, "Historical grade", 13, 4, Tint);
                    _view.Label(copy, result.Title, 21, true, Dark, localize: false);
                    bool original = originals.Contains(result.Id);
                    if (result.IsMakeup)
                    {
                        string source = string.IsNullOrWhiteSpace(result.ParentTitle)
                            ? results.FirstOrDefault(row => row?.Id == result.ParentId)?.Title : result.ParentTitle;
                        string label = string.IsNullOrWhiteSpace(source) ? (en ? "Makeup" : "Đợt bù")
                            : (en ? "Makeup for " : "Đợt bù cho ") + source;
                        _view.Label(copy, label, 18, true, Purple, localize: false);
                    }
                    else if (original)
                        _view.Label(copy, en ? "Original assignment" : "Bài gốc", 18, true, Purple, localize: false);
                    if (result.IsCanceled)
                        _view.Label(copy, en ? "Canceled" : "Đã hủy", 18, true, Berry, localize: false);
                    string line = GameLanguage.Text(result.Completed ? "Đã hoàn thành" : "Chưa hoàn thành");
                    if (result.Score is double score)
                    {
                        string label = result.IsMakeup ? (en ? "Makeup score " : "Điểm đợt bù ")
                            : original && !result.IsCanceled && !room.Removed ? (en ? "Official score " : "Điểm chính thức ") : "";
                        line += " · " + label + ClassroomAssignment.FormatScore(score);
                    }
                    _view.Label(copy, line, 19, true, room.Removed || result.IsCanceled ? Berry : Forest, localize: false);
                    if (result.PassedStages is int passed && result.TotalStages is int total && total > 0)
                        _view.Label(copy, en ? $"Stages passed · {passed}/{total}" : $"Đã qua {passed}/{total} chặng",
                            18, false, Muted, localize: false);
                    // Canceled work carries the instructor's text, not a submission code.
                    string reason = result.IsCanceled && !room.Removed ? result.Reason : ClassroomQuizView.Reason(result.Reason);
                    if (!string.IsNullOrWhiteSpace(reason))
                        _view.Label(copy, reason, 17, false, Muted, localize: false);
                    if (!room.Removed && !result.IsCanceled && result.QuizOutcome != result.Reason &&
                        result.QuizOutcome is "BLANK_PAPER" or "NO_CORRECT_ANSWER")
                        _view.Label(copy, ClassroomQuizView.Reason(result.QuizOutcome), 17, false, Muted, localize: false);
                    if (Due(result.SubmittedAt) is DateTimeOffset submitted)
                        _view.IconText(copy, $"Đã nộp: {FormatDate(VietnamTime.FromInstant(submitted))} (UTC+7)",
                            ClassroomSymbol.Clock, Muted, 17);
                }
            }
        }
    }
}
