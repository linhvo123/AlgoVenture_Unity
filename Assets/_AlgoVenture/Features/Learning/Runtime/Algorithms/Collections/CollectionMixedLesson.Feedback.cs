using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionMixedLesson
    {
        private const float CardTravel = .44f, WaveGap = .13f, WavePulse = .38f;
        private readonly float[] _trayLift = new float[CardSlots];
        private AudioSource _audio;
        private AudioClip _addSound, _removeSound, _landSound, _peekSound, _wrongSound, _waveSound, _finishSound;
        private Image _hoverCorners, _selectionCorners, _movingCard, _destination;
        private TextMeshProUGUI _movingNumber, _destinationNumber;
        private Button _hovered;
        private RectTransform _pressedAction;
        private int _vacatedTraySlot = -1;
        private float _departureLift;
        private float _travel, _pressTime, _waveTime;
        private int _waveReached;
        private bool _addingCard;
        private float TravelProgress => Mathf.Clamp01(_travel / CardTravel);
        private float ContainerShift => _destination
            ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, .75f, TravelProgress)) : 1;

        private void BuildChallengeFeedback(Transform stage)
        {
            var corners = Resources.Load<Sprite>("Selection/focus-corners");
            _hoverCorners = FocusCorners(stage, corners, 11);
            _selectionCorners = FocusCorners(stage, corners, 11);
            _movingCard = _ui.Art(stage, "Moving collection card", "tile-active");
            _movingNumber = _ui.Text(_movingCard.transform, "Value", "", 24, true);
            Stretch(_movingNumber.rectTransform);

            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _addSound = Resources.Load<AudioClip>(_queue ? "Queue/sfx-queue-in" : "Bubble/sfx-bubble-swap");
            _removeSound = _queue ? Resources.Load<AudioClip>("Queue/sfx-queue-out") : _addSound;
            _landSound = Resources.Load<AudioClip>(_queue ? "Queue/sfx-queue-land" : "Quick/sfx-drop");
            _peekSound = Resources.Load<AudioClip>(_queue ? "Queue/sfx-queue-peek" : "Bubble/sfx-correct");
            _wrongSound = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _waveSound = Resources.Load<AudioClip>("Bubble/sfx-bubble-wave");
            _finishSound = Resources.Load<AudioClip>("Bubble/sfx-finish");
        }

        private void ResetChallengeFeedback()
        {
            LandCard(playSound: false);
            _audio.Stop();
            _movingCard.gameObject.SetActive(false);
            if (_pressedAction) _pressedAction.localScale = Vector3.one;
            _pressedAction = null;
            _hovered = null;
            PlaceHighlight(_hoverCorners, null, 0);
            PlaceHighlight(_selectionCorners, null, 0);
            System.Array.Clear(_trayLift, 0, _trayLift.Length);
            foreach (var card in _cards) card.rectTransform.localScale = Vector3.one;
            _waveTime = 0;
            _waveReached = 0;
        }

        private void BindHover(Button button)
        {
            var trigger = button.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => _hovered = button);
            trigger.triggers.Add(enter);
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => { if (_hovered == button) _hovered = null; });
            trigger.triggers.Add(exit);
        }

        private int FindTraySlot(int id)
        {
            for (int i = 0; i < _board.Tray.Count; i++)
                if (_board.Tray[i] == id) return i;
            return -1;
        }

        private void LayoutHighlights()
        {
            bool active = !_demo && !_ended && !Paused;
            int slot = active && _selectedTray is int id ? FindTraySlot(id) : -1;
            var selected = slot >= 0 ? _trayCards[slot] : null;
            Transform selection = selected && selected.isActiveAndEnabled ? selected.transform : null;
            var hovered = active && _hovered && _hovered.isActiveAndEnabled && _hovered.targetGraphic.isActiveAndEnabled
                ? _hovered.transform : null;
            PlaceHighlight(_selectionCorners, selection, 2);
            PlaceHighlight(_hoverCorners, hovered != selection ? hovered : null, 2);
        }

        private void PulseAction(int index)
        {
            if (_pressedAction) _pressedAction.localScale = Vector3.one;
            _pressedAction = RectOf(_actions[index]);
            _pressTime = 0;
        }

        private static Rect CardBounds(RectTransform rect) =>
            new(rect.anchoredPosition.x, -rect.anchoredPosition.y, rect.rect.width, rect.rect.height);

        private void StartCardMotion(bool adding, float departureLift)
        {
            int slot = adding ? (_queue ? _board.Cards.Count - 1 : 0) : _board.Tray.Count - 1;
            _destination = adding ? _cards[slot] : _trayCards[slot];
            _destinationNumber = adding ? _numbers[slot] : _trayNumbers[slot];
            _destination.enabled = _destinationNumber.enabled = false;
            _addingCard = adding;
            _departureLift = departureLift;
            _travel = 0;
            _movingNumber.text = _destinationNumber.text;
            _movingCard.gameObject.SetActive(true);
            LayoutMovingCard();
            Sound(adding ? _addSound : _removeSound);
        }

        private void LayoutMovingCard()
        {
            if (!_destination) return;
            LayoutCards();
            int traySlot = _addingCard ? _vacatedTraySlot : _board.Tray.Count - 1;
            Vector2 tray = TrayCardCenter(traySlot, _board.Tray.Count + (_addingCard ? 1 : 0));
            float trayRowY = tray.y;
            if (_addingCard) tray.y -= Mathf.Min(_departureLift, _cardTile * .16f);
            else tray = CardBounds(_destination.rectTransform).center;
            Vector2 tube = _addingCard ? CardBounds(_destination.rectTransform).center : _queue
                ? QueueFrontCenter(_board.Cards.Count + 1) : StackTopCenter(_board.Cards.Count + 1);
            float fromTray = _addingCard ? TravelProgress : 1 - TravelProgress;
            Vector2 point = _queue ? QueueTravel(tray, tube, fromTray) : StackTravel(tray, trayRowY, tube, fromTray);
            BoxCard(_movingCard, _movingNumber, point);
        }

        private Vector2 QueueTravel(Vector2 tray, Vector2 tube, float progress)
        {
            float clearance = _cardTile / 2 + QueueClearance;
            float mouth = _addingCard ? _queueBounds.xMax + clearance : _queueBounds.xMin - clearance;
            float leg = progress * 4;
            var aboveTray = new Vector2(tray.x, _queuePassageY);
            var belowMouth = new Vector2(mouth, _queuePassageY);
            var besideTube = new Vector2(mouth, tube.y);
            return leg < 1 ? CollectionLessonView.Ease(tray, aboveTray, leg) :
                leg < 2 ? CollectionLessonView.Ease(aboveTray, belowMouth, leg - 1) :
                leg < 3 ? CollectionLessonView.Ease(belowMouth, besideTube, leg - 2) : CollectionLessonView.Ease(besideTube, tube, leg - 3);
        }

        private Vector2 StackTravel(Vector2 tray, float trayRowY, Vector2 tube, float progress)
        {
            float aboveRow = trayRowY - CardHeight - MaxTrayLift - StackClearance;
            float aboveTube = _stackBounds.yMin - CardHeight / 2 - StackClearance;
            float leg = progress * 5;
            var aboveTray = new Vector2(tray.x, aboveRow);
            var besideTray = new Vector2(_stackPassageX, aboveRow);
            var topOfPassage = new Vector2(_stackPassageX, aboveTube);
            var mouth = new Vector2(tube.x, aboveTube);
            return leg < 1 ? CollectionLessonView.Ease(tray, aboveTray, leg) :
                leg < 2 ? CollectionLessonView.Ease(aboveTray, besideTray, leg - 1) :
                leg < 3 ? CollectionLessonView.Ease(besideTray, topOfPassage, leg - 2) :
                leg < 4 ? CollectionLessonView.Ease(topOfPassage, mouth, leg - 3) : CollectionLessonView.Ease(mouth, tube, leg - 4);
        }

        private void LandCard(bool playSound = true)
        {
            if (!_destination) return;
            _destination.enabled = _destinationNumber.enabled = true;
            _destination = null;
            _destinationNumber = null;
            _movingCard.gameObject.SetActive(false);
            _vacatedTraySlot = -1;
            LayoutCards();
            if (playSound) Sound(_landSound);
        }

        private void AnimateChallengeFeedback(float delta)
        {
            bool liftChanged = false;
            for (int i = 0; i < _trayLift.Length; i++)
            {
                float lift = Mathf.MoveTowards(_trayLift[i], i == _selectedTray ? 1 : 0, delta * 9);
                liftChanged |= lift != _trayLift[i];
                _trayLift[i] = lift;
            }
            if (liftChanged && !_destination) LayoutTrayCards();
            if (_pressedAction)
            {
                _pressTime = Mathf.Min(1, _pressTime + delta / .22f);
                _pressedAction.localScale = Vector3.one * (1 - .065f * Mathf.Sin(_pressTime * Mathf.PI));
                if (_pressTime >= 1)
                {
                    _pressedAction.localScale = Vector3.one;
                    _pressedAction = null;
                }
            }
            if (_destination)
            {
                _travel += delta;
                if (_travel < CardTravel)
                {
                    LayoutMovingCard();
                    return;
                }
                LandCard();
                // Chờ thao tác đặt cuối cùng ổn định rồi mới đổi thẻ đầu tiên sang màu xanh.
                return;
            }
            if (!_demo && _ended && _won && !_result.IsOpen) AnimateCompletion(delta);
        }

        private void AnimateCompletion(float delta)
        {
            if (_waveReached == 0)
            {
                ClearFeedback();
                _goal.text = "Dãy thẻ đã đúng thứ tự.";
            }
            int count = _board.Cards.Count;
            float duration = (count - 1) * WaveGap + WavePulse + .18f;
            _waveTime = Mathf.Min(_waveTime + delta, duration);
            int reached = Mathf.Min(count, Mathf.FloorToInt(_waveTime / WaveGap) + 1);
            for (int i = _waveReached; i < reached; i++)
                _cards[i].sprite = _ui.Sprite("tile-correct");
            if (reached > _waveReached) Sound(_waveSound);
            _waveReached = reached;
            if (_waveTime >= duration)
            {
                Sound(_finishSound);
                ShowResult();
            }
        }

        private void Sound(AudioClip clip)
        {
            if (clip && _services.Progress.SoundEnabled) _audio.PlayOneShot(clip);
        }
    }
}
