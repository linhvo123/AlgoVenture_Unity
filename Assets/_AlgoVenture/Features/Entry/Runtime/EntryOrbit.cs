using UnityEngine;

namespace AlgoVenture.Features.Entry
{
    public sealed class EntryOrbit : MonoBehaviour
    {
        [SerializeField] private RectTransform stage;
        [SerializeField] private RectTransform fox;
        [SerializeField] private UnityEngine.UI.Image ring;
        [SerializeField] private Sprite portraitRing;
        [SerializeField] private RectTransform bubble;
        [SerializeField] private RectTransform tree;
        [SerializeField] private RectTransform graph;

        private const float OrbitSeconds = 24f;
        private Sprite _landscapeRing;
        private bool _portrait;

        private void Awake() => _landscapeRing = ring.sprite;

        private void LateUpdate()
        {
            bool portrait = stage.rect.width < stage.rect.height;
            if (portrait != _portrait)
            {
                _portrait = portrait;
                ring.sprite = portrait ? portraitRing : _landscapeRing;
                ring.rectTransform.anchoredPosition = new Vector2(35, portrait ? -65 : -20);
                ring.rectTransform.sizeDelta = new Vector2(450, portrait ? 230 : 290);
            }

            float phase = Mathf.Repeat(Time.unscaledTime / OrbitSeconds, 1);
            Position(bubble, phase);
            Position(tree, Mathf.Repeat(phase + 1f / 3, 1));
            Position(graph, Mathf.Repeat(phase + 2f / 3, 1));
        }

        private void Position(RectTransform planet, float phase)
        {
            float angle = phase * 2 * Mathf.PI;
            float x = 260 + 225 * Mathf.Cos(angle);
            float y = _portrait ? 180 + 115 * Mathf.Sin(angle) : 165 + 145 * Mathf.Sin(angle);
            // Ảnh hành tinh có pivot ở góc trên trái, nhưng quỹ đạo được tính theo tâm ảnh.
            planet.anchoredPosition = new Vector2(x - planet.rect.width * .5f, -y + planet.rect.height * .5f);

            int foxIndex = fox.GetSiblingIndex();
            bool inFront = phase < .5f;
            if (inFront != (planet.GetSiblingIndex() > foxIndex))
                planet.SetSiblingIndex(foxIndex);
        }
    }
}
