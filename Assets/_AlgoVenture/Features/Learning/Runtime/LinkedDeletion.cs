using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.Core.LinkedInsertion;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedInsertionLesson
    {
        private const float DiscardDuration = .24f;
        private Button _bin;
        private Image _binArt;
        private TextMeshProUGUI _deletionObjective;
        private int? _pressedLinkSource;
        private int _pressedLinkPointer;
        private int? _discardValue;
        private Vector2 _discardStart;
        private float _discardTime;

        private bool CompactDeletionDemo => IsDeletion && _demo && !_portrait && _height <= 550;
        private float BinSize => _portrait ? 72 : CompactDeletionDemo ? 64 : 96;
        private Vector2 BinHitSize => Vector2.one * BinSize + (_portrait ? new Vector2(64, 46) : new Vector2(72, 52));
        private float BinBottom => _height - (_demo ? (_portrait ? 168 : CompactDeletionDemo ? 147 : 205) : _portrait ? 24 : 66);
        private float DeletionBoardTop => _demo ? (_portrait ? 140 : CompactDeletionDemo ? 119 : 136) : _portrait ? 172 : 167;
        private Vector2 BinCenter => new Vector2(_width / 2, BinBottom - BinSize / 2);
        private Vector2 BinPoint => (BinCenter - _boardOrigin) / _boardScale;
        private bool DiscardAnimating => _discardValue.HasValue;
        private bool HiddenForDeletionDrag(int value) => IsDeletion && _demo && Frame.Motion == Gesture.DragNode && Frame.Value == value;
        private bool DraggingDeletionNode(int value) => IsDeletion && _dragging && _pick == Pick.Node && _selection == value;

        private int? DeletionPreviewSource => _demo
            ? (Frame.Motion is Gesture.GripLink or Gesture.Detach or Gesture.DragLink ? Frame.Source : null)
            : _dragging && _pick == Pick.Node ? _round.DeletionPredecessor(_selection)
            : _dragging && _pick == Pick.Link ? _selection
            : _pressedLinkSource ?? (_pick == Pick.Link ? _selection : null);

        private int? PreviewBypassTarget(int source) => IsDeletion && DeletionPreviewSource == source
            ? Shown.DeletionBypassTarget(source) : null;

        // Keep the bypass socket separate from the skipped node's next until that node is removed.
        private int? DeletionHeadSocket => DisplayHead != Shown.Slots[0] ? DisplayHead : PreviewBypassTarget(HeadSource);

        private void BuildDeletion()
        {
            PreviewDeletionLink(_head, HeadSource);
            _deletionObjective = Text(_ui.Stage, "Đề bài xóa nút", "", 15);
            _deletionObjective.fontWeight = FontWeight.SemiBold;
            _bin = Hit(_ui.Stage, "Ô chứa nút đã xóa", () =>
            {
                if (_pick == Pick.Node) Discard(_selection, _drawn[_selection]);
            });
            _bin.transform.SetSiblingIndex(_board.GetSiblingIndex());
            _binArt = Picture(_bin.transform, "Thùng rác", Resources.Load<Sprite>("LinkedDeletion/trash"));
        }

        private void ResetDeletion()
        {
            _discardValue = null;
            _discardTime = 0;
            var targets = _round.RemovalTargets;
            string list = targets.Count == 1 ? targets[0].ToString()
                : $"{string.Join(", ", targets.Take(targets.Count - 1))} và {targets[targets.Count - 1]}";
            _deletionObjective.text = targets.Count == 1 ? $"Xóa nút {list}." : $"Xóa nút {list} theo thứ tự tùy ý.";
        }

        private void LayoutDeletion()
        {
            _deletionObjective.gameObject.SetActive(!_demo);
            _deletionObjective.fontSize = _portrait ? 13 : 15;
            float top = _portrait ? 124 : 138;
            Box(_deletionObjective.rectTransform, 12, top, _width - 24, 28);

            Vector2 center = BinCenter;
            float size = BinSize;
            Vector2 hit = BinHitSize;
            Box(RectOf(_bin), center.x - hit.x / 2, center.y - hit.y / 2, hit.x, hit.y);
            Center(_binArt.rectTransform, 0, 0, size, size);
            _bin.interactable = CanEdit;
        }

        private bool OverBin(Vector2 point)
        {
            Vector2 half = BinHitSize / (2 * _boardScale);
            return InBox(point - BinPoint, half.x, half.y);
        }

        private void PreviewDeletionLink(Button socket, int source)
        {
            var drag = socket.GetComponent<LinkedInsertionDrag>();
            drag.Press = data =>
            {
                if (!CanEdit || _dragging || _pressedLinkSource.HasValue || data.button != PointerEventData.InputButton.Left) return;
                _pressedLinkSource = source;
                _pressedLinkPointer = data.pointerId;
                RenderBoard(0);
            };
            drag.Release = data =>
            {
                if (_pressedLinkSource != source || data.pointerId != _pressedLinkPointer) return;
                _pressedLinkSource = null;
                RenderBoard(0);
            };
        }

        private void TapHeadSocket()
        {
            if (IsDeletion && _pick == Pick.Link && HeadSocketTarget.HasValue && HeadSocketTarget != _round.Head)
                Connect(_selection, HeadSocketTarget);
            else TapTarget(HeadSocketTarget, HeadSource);
        }

        private void TapBypassSocket(int source)
        {
            var target = BypassSocketTarget(source);
            if (IsDeletion && _pick == Pick.Link && target.HasValue && target != _round.Destination(source))
                Connect(_selection, target);
            else TapTarget(target, source);
        }

        private void DropIntoBin()
        {
            if (OverBin(_dragPoint))
                Discard(_selection, _dragPoint);
            else
            {
                ClearInput();
                Reject();
            }
        }

        private void Discard(int value, Vector2 start)
        {
            if (!CanEdit) return;
            ClearInput();
            var edit = _round.Discard(value);
            _telemetry.Action("discard", value, null, edit.Changed, new { reason = edit.Error });
            if (edit.Error != null)
            {
                Reject();
                return;
            }
            if (edit.Changed)
            {
                _challenge.Actions.Add(new GameplayAction { Action = "discard", Index = value });
                _discardValue = value;
                _discardStart = _boardOrigin + start * _boardScale;
                _discardTime = 0;
                Sound(_placeSound);
            }
            Render();
        }

        private void AdvanceDiscard(float dt)
        {
            if (!DiscardAnimating) return;
            _discardTime += dt;
            if (_discardTime < DiscardDuration) return;
            _discardValue = null;
            _boardMoving = true;
        }
    }
}
