using UnityEngine;

namespace AlgoVenture.UI
{
    // Giữ bố cục do người thiết kế dựng sẵn. Chuyển giữa các đối tượng gốc mà không dựng lại cây giao diện mỗi khung hình.
    public sealed class ResponsiveLayout : MonoBehaviour
    {
        [SerializeField] private GameObject landscape;
        [SerializeField] private GameObject portrait;
        [SerializeField] private float portraitAspectThreshold = 0.85f;
        private int _width, _height;
        private void OnEnable() { _width = 0; Refresh(); }
        private void Update() => Refresh();
        private void Refresh()
        {
            if (_width == Screen.width && _height == Screen.height) return;
            _width = Screen.width; _height = Screen.height;
            bool usePortrait = Screen.height > 0 && (float)Screen.width / Screen.height < portraitAspectThreshold;
            if (landscape) landscape.SetActive(!usePortrait);
            if (portrait) portrait.SetActive(usePortrait);
        }
    }
}
