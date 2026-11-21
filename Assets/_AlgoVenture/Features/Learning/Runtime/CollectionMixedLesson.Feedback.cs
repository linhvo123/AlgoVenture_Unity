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
        private Rect _motionOrigin;
        private Vector2 _motionStageSize;
        private float _travel, _pressTime, _waveTime;
        private int _waveReached;
        private bool _addingCard;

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

        private Image FindTrayCard(int id)
        {
            for (int i = 0; i < _board.Tray.Count; i++)
                if (_board.Tray[i] == id) return _trayCards[i];
            return null;
        }

        private void LayoutHighlights()
        {
            bool active = !_demo && !_ended && !Paused;
            var selected = active && _selectedTray is int id ? FindTrayCard(id) : null;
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

        private void StartCardMotion(Rect origin, int id, bool adding)
        {
            int slot = adding ? (_queue ? _board.Cards.Count - 1 : 0) : _board.Tray.Count - 1;
            _destination = adding ? _cards[slot] : _trayCards[slot];
            _destinationNumber = adding ? _numbers[slot] : _trayNumbers[slot];
            _destination.enabled = _destinationNumber.enabled = false;
            _addingCard = adding;
            _motionOrigin = origin;
            _motionStageSize = _ui.Stage.rect.size;
            _travel = 0;
            _movingNumber.text = _board.Values[id].ToString();
            _movingCard.gameObject.SetActive(true);
            LayoutMovingCard();
            Sound(adding ? _addSound : _removeSound);
        }

        private void LayoutMovingCard()
        {
            if (!_destination) return;
            var end = CardBounds(_destination.rectTransform);
            Vector2 stageSize = _ui.Stage.rect.size;
            var start = _motionOrigin.center;
            if (_motionStageSize.x > 0 && _motionStageSize.y > 0)
                start = Vector2.Scale(start, stageSize / _motionStageSize);
            float progress = Mathf.Clamp01(_travel / CardTravel);
            float size = Mathf.Lerp(_motionOrigin.width, end.width, progress);
            float clearance = Mathf.Max(_motionOrigin.width, end.width) / 2;
            Vector2 target = end.center;
            Vector2 firstTurn, secondTurn;
            if (_queue)
            {
                float edge = _addingCard ? _queueBounds.xMax + clearance : _queueBounds.xMin - clearance;
                float x = Mathf.Clamp(edge, clearance, Mathf.Max(clearance, stageSize.x - clearance));
                firstTurn = new Vector2(x, start.y);
                secondTurn = new Vector2(x, target.y);
            }
            else
            {
                float y = _stackBounds.yMin - clearance;
                firstTurn = new Vector2(start.x, y);
                secondTurn = new Vector2(target.x, y);
            }
            float path = Mathf.SmoothStep(0, 1, progress) * 3;
            Vector2 point = path < 1 ? Vector2.Lerp(start, firstTurn, path) :
                path < 2 ? Vector2.Lerp(firstTurn, secondTurn, path - 1) : Vector2.Lerp(secondTurn, target, path - 2);
            Box(_movingCard.rectTransform, point.x - size / 2, point.y - size / 2, size, size);
            _movingNumber.fontSize = Mathf.Min(38, size * .5f);
        }

        private void LandCard(bool playSound = true)
        {
            if (!_destination) return;
            _destination.enabled = _destinationNumber.enabled = true;
            _destination = null;
            _destinationNumber = null;
            _movingCard.gameObject.SetActive(false);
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
            if (liftChanged) LayoutTrayCards();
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
                // Let the final placement settle before the first card turns green.
                return;
            }
            if (_ended && _won && !_result.IsOpen) AnimateCompletion(delta);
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
            for (int i = 0; i < _waveReached; i++)
            {
                float phase = Mathf.Clamp01((_waveTime - i * WaveGap) / WavePulse);
                float pulse = phase < 1 ? Mathf.Sin(phase * Mathf.PI) : 0;
                _cards[i].rectTransform.localScale = Vector3.one * (1 + .075f * pulse);
            }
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
