using System;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.WorldMap.ClassroomView;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class ClassroomScreen
    {
        private DateTimeOffset? _expires, _attemptStartedAt;
        private ClassroomQuizAttempt _saving, _refreshingResult;
        private long _savedRevision;
        private float _nextDraftWrite, _nextReceiptCheck;
        private bool _saveFailed, _localWriteFailed;
        private DateTimeOffset? _lastConfirmed;
        private TMP_Text _timer, _syncNote;
        private ClassroomAssignment _review;
        private string _pendingOriginalId;
        private bool _quizOverviewPending;

        // The server already caps the session clock at the learner's effective deadline.
        private DateTimeOffset? Cutoff => _expires ?? Due(_assignment.DueAt);

        private void ObserveExpiry(DateTimeOffset? next)
        {
            // A delayed draft acknowledgement must not undo an extension received by polling.
            if (next.HasValue && (!_expires.HasValue || next > _expires)) _expires = next;
        }

        private void StartSessionClock(ClassroomQuizSession session)
        {
            _savedRevision = session?.Revision ?? _attempt.Revision;
            _lastConfirmed = Due(session?.SavedAt);
            _saveFailed = _localWriteFailed = false;
            _expires = Due(session?.ExpiresAt);
            _attemptStartedAt = Due(session?.StartedAt);
            _nextDraftWrite = _nextReceiptCheck = 0;
        }

        private void KeepDraft()
        {
            if (!IsPreview && Account is IClassroomQuizDrafts local)
                _localWriteFailed = !local.KeepQuizDraft(_attempt, _savedRevision);
        }

        private void RefreshSessionLabels()
        {
            if (_timer && Cutoff is DateTimeOffset cutoff)
            {
                var remaining = cutoff - AccountRefreshPolicy.NowFor(Account);
                long seconds = Math.Max(0, (long)Math.Ceiling(remaining.TotalSeconds));
                _timer.text = (GameLanguage.IsEnglish ? "Time remaining " : "Thời gian còn lại ") +
                    $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
            }
            if (_syncNote)
            {
                string message = _saveFailed ? "Chưa lưu được thay đổi. Đang thử lại…"
                    : _savedRevision < _attempt.Revision ? "Đang lưu câu trả lời…" : "Đã lưu trên máy chủ";
                _syncNote.text = _localWriteFailed && _savedRevision < _attempt.Revision
                    ? GameLanguage.IsEnglish ? "Not saved on this device" : "Chưa lưu được trên thiết bị"
                    : GameLanguage.Text(message);
                if (_lastConfirmed.HasValue)
                    _syncNote.text += " · " + VietnamTime.FromInstant(_lastConfirmed.Value).ToString("HH:mm:ss") + " (UTC+7)";
                _syncNote.color = _saveFailed || _localWriteFailed ? Berry : Muted;
            }
        }

        private void DrawSessionLabels()
        {
            _timer = _syncNote = null;
            if (IsPreview || _submitted != null || _classroom.IsLocked || _checkingLock) return;
            if (Cutoff.HasValue)
                _timer = _view.Label(Content, "", 20, true, Purple, localize: false);
            if (Account is IClassroomQuizSessions && _attempt.Submission == null && !QuizUnavailable)
                _syncNote = _view.Label(Content, "", 17, false, Muted, localize: false);
            RefreshSessionLabels();
        }

        private void SessionTick()
        {
            if (IsPreview || _submitted != null || _attempt == null || _services.MaintenanceActive ||
                _classroom.IsLocked || _checkingLock) return;
            RefreshSessionLabels();
            if (_busy || _quizBlocked || _assignment.IsCanceled || Account is not IClassroomQuizSessions sessions) return;
            if (QuizExpired || _assignment.Completed == true && _assignment.CanPlay == false)
            {
                if (Time.unscaledTime >= _nextReceiptCheck && _refreshingResult != _attempt)
                    _ = RecoverReceiptAsync(_attempt);
                return;
            }
            if (_attempt.Submission == null && !QuizUnavailable && _savedRevision < _attempt.Revision &&
                _saving != _attempt && Time.unscaledTime >= _nextDraftWrite)
                _ = SaveLatestDraftAsync(sessions, _attempt);
        }

        private bool StillOpen(ClassroomQuizAttempt attempt) =>
            this && _screen == Screen.Attempt && _attempt == attempt && _submitted == null;

        private bool ClassLockChanged(GameServiceException error)
        {
            if (error.Code != "CLASSROOM_LOCKED") return false;
            // Keep the local draft while the class is paused. Only resume from a fresh server clock.
            _checkingLock = true;
            _nextAvailabilityRefresh = 0;
            _confirmation = Confirmation.None;
            ClearNotice();
            if (!_busy) Render();
            return true;
        }

        private async Task SaveLatestDraftAsync(IClassroomQuizSessions sessions, ClassroomQuizAttempt attempt)
        {
            _saving = attempt;
            var snapshot = attempt.Snapshot();
            try
            {
                var saved = await sessions.SaveClassroomQuizDraftAsync(attempt.Assignment.Id, snapshot, destroyCancellationToken);
                if (!StillOpen(attempt) || attempt.Submission != null) return;
                if (saved.Submission != null) { ShowReceipt(saved.Submission); return; }
                if (saved.ClientAttemptId != attempt.ClientAttemptId || saved.Revision != snapshot.Revision)
                {
                    // A newer revision from another window must not be overwritten by a stale local snapshot.
                    _quizBlocked = true;
                    _notice = "Bản nháp đã thay đổi. Hãy mở lại bài để tải bản mới nhất.";
                    _confirmation = Confirmation.None;
                    Render();
                    return;
                }
                ObserveExpiry(Due(saved.ExpiresAt));
                _savedRevision = saved.Revision;
                _lastConfirmed = Due(saved.SavedAt) ?? Due(saved.ServerTime);
                (Account as IClassroomQuizDrafts)?.AcknowledgeQuizDraft(attempt.ClientAttemptId, saved.Revision);
                _saveFailed = false;
                if (_savedRevision == attempt.Revision) _localWriteFailed = false;
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error)
            {
                if (!StillOpen(attempt) || attempt.Submission != null) return;
                if (ClassLockChanged(error)) return;
                if (error.StatusCode is 400 or 403 or 404 or 409)
                {
                    _quizBlocked = true;
                    _notice = error.Message;
                    _confirmation = Confirmation.None;
                    Render();
                    _ = RecoverReceiptAsync(attempt);
                }
                else
                {
                    _saveFailed = true;
                    _nextDraftWrite = Time.unscaledTime + 3;
                }
            }
            finally { if (_saving == attempt) _saving = null; }
        }

        private async Task RecoverReceiptAsync(ClassroomQuizAttempt attempt)
        {
            _refreshingResult = attempt;
            _nextReceiptCheck = Time.unscaledTime + 3;
            try
            {
                var results = await Account.LoadClassroomQuizAttemptsAsync(attempt.Assignment.Id, destroyCancellationToken);
                if (!StillOpen(attempt)) return;
                // A restored older receipt can reappear while a replacement is in progress.
                var latest = results.FirstOrDefault(row => _history?.Any(old => old.Id == row.Id) != true
                    && (!_attemptStartedAt.HasValue || Due(row.SubmittedAt) >= _attemptStartedAt));
                if (latest != null) ShowReceipt(latest);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException) { /* Receipt retrieval is read-only. Retry without resubmitting late responses. */ }
            finally { if (_refreshingResult == attempt) _refreshingResult = null; }
        }

        private void ShowReceipt(ClassroomQuizResult result)
        {
            _confirmation = Confirmation.None;
            if (_attempt != null)
                (Account as IClassroomQuizDrafts)?.AcknowledgeQuizDraft(_attempt.ClientAttemptId, long.MaxValue);
            _receiptRevision++;
            _submitted = result;
            _assignment.CanPlay = false;
            _assignment.Completed = true;
            _assignment.SubmitOnLeave = false;
            _assignment.QuizStarted = false;
            _assignment.QuizAttemptId = null;
            _assignment.QuizExpiresAt = null;
            if (_assignment.IsMakeup) _pendingOriginalId = _assignment.ParentId;
            bool canceled = _assignment.IsCanceled || result.Reason == "CANCELED";
            if (canceled || (!PendingQuizResult(_assignment) &&
                (!_assignment.Score.HasValue || result.Points >= _assignment.Score.Value)))
            {
                _assignment.Score = canceled ? 0 : result.Points;
                _assignment.Reason = result.Reason;
                _assignment.QuizOutcome = null; // The list refresh supplies the official outcome.
            }
            _history = new[] { result }.Concat((_history ?? Array.Empty<ClassroomQuizResult>())
                .Where(row => row.Id != result.Id)).ToArray();
            _nextAvailabilityRefresh = 0;
            ClearNotice();
            if (!_busy) Render();
        }

        private static bool PendingQuizResult(ClassroomAssignment item) => item.Kind == "quiz" && !item.IsCanceled &&
            (item.Reason is "VERIFYING" or "MAKEUP_PENDING" || item.IncidentStatus is "VERIFYING" or "CONFIRMED");

        private double? OfficialParentScore(ClassroomAssignment child, ClassroomAssignment original)
        {
            // A receipt only confirms this attempt. The server resolves conflicts and credits the original.
            if (original == null || original.IsCanceled || child.IsCanceled || _pendingOriginalId == original.Id ||
                PendingQuizResult(original) || PendingQuizResult(child)) return null;
            return original.Score;
        }

        private double? CountedQuizScore()
        {
            if (IsPreview || _assignment.IsCanceled || _submitted.Reason == "CANCELED" || PendingQuizResult(_assignment))
                return null;
            if (_assignment.IsMakeup)
                return OfficialParentScore(_assignment, _assignments?.FirstOrDefault(item => item.Id == _assignment.ParentId));
            if (!_assignment.Score.HasValue) return null;
            double best = _assignment.Score.Value;
            return _history?.Length > 1 || best > _submitted.Points ? best : (double?)null;
        }

        private bool ReplacedQuizAttempt(ClassroomAssignment updated)
        {
            if (IsPreview || _attempt == null || _classroom.IsLocked) return false;
            // A new right may already have been started elsewhere by the time this poll completes.
            return updated.QuizAttemptId is Guid active
                ? active != _attempt.ClientAttemptId
                : !updated.QuizStarted && updated.CanPlay == true;
        }

        private async Task ReadQuizHistoryAsync(Func<bool> stillCurrent = null)
        {
            var expected = _assignment;
            bool Current() => this && _assignment == expected && _screen == Screen.Quiz &&
                (stillCurrent == null || stillCurrent());
            _review = null;
            ClassroomQuizResult[] history = null;
            try { history = await Account.LoadClassroomQuizAttemptsAsync(expected.Id, destroyCancellationToken); }
            catch (GameServiceException) { /* The assignment can still confirm a score or a replacement right. */ }
            if (!Current()) return;

            // Reading attempts can settle an expired quiz. Re-read the assignment and its original
            // together after that request, also when an automatic poll straddles a cancellation.
            bool canceled = history?.Any(row => row.Reason == "CANCELED") == true;
            if (_quizOverviewPending || canceled && !expected.IsCanceled ||
                history?.Length > 0 && expected.Completed == false && expected.CanPlay == true)
            {
                _quizOverviewPending = true;
                _history = null;
                var latest = await Account.LoadClassroomAssignmentsAsync(_classroom.Id, destroyCancellationToken);
                if (!Current()) return;
                SetAssignments(latest, _classroom.Id);
                var updated = _assignments.FirstOrDefault(item => item.Id == expected.Id && item.Kind == "quiz");
                if (updated == null)
                {
                    _notice = "Bài trắc nghiệm không còn trong lớp này.";
                    Switch(Screen.Classroom, keepNotice: true);
                    return;
                }
                _assignment = expected = updated;
                if (canceled && !updated.IsCanceled)
                {
                    // Do not offer a start or show an old grade while the reads still disagree.
                    _quizOverviewPending = true;
                    return;
                }
            }
            _history = history;
            if (!expected.AnswersPublished || expected.IsCanceled) _reviewedReceipt = null;
            if (history == null || !expected.AnswersPublished || expected.IsCanceled) return;
            var detail = await Account.LoadClassroomQuizAsync(_classroom.Id, expected.Id, destroyCancellationToken);
            if (!Current()) return;
            if (detail.IsCanceled)
            {
                // A cancellation can also arrive while loading a previously published answer key.
                expected.Status = detail.Status;
                expected.Reason = detail.Reason;
                expected.Score = 0;
                expected.CanPlay = expected.AnswersPublished = false;
                _reviewedReceipt = null;
                return;
            }
            if (detail.AnswersPublished && expected.AnswersPublished &&
                !expected.IsCanceled && (Account as IAccountRevisions)?.InForeground != false)
                _review = detail;
        }
    }
}
