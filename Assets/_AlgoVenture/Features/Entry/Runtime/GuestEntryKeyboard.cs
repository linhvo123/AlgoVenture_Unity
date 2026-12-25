using AlgoVenture.UI;
using UnityEngine;

namespace AlgoVenture.Features.Entry
{
    [RequireComponent(typeof(ReferenceStage))]
    public sealed class GuestEntryKeyboard : MonoBehaviour
    {
        private const float DismissSettleSeconds = .25f;
        private ReferenceStage _stage;
        private float _observedInset, _appliedInset, _insetChangedAt;

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _decorView, _visibleFrame;
        private int _androidApi, _imeType;
#endif

        private void Awake() => _stage = GetComponent<ReferenceStage>();

        private void OnEnable()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var version = new AndroidJavaClass("android.os.Build$VERSION");
            _androidApi = version.GetStatic<int>("SDK_INT");
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var window = activity.Call<AndroidJavaObject>("getWindow");
            _decorView = window.Call<AndroidJavaObject>("getDecorView");
            if (_androidApi >= 30)
            {
                using var insetType = new AndroidJavaClass("android.view.WindowInsets$Type");
                _imeType = insetType.CallStatic<int>("ime");
            }
            else _visibleFrame = new AndroidJavaObject("android.graphics.Rect");
#endif
        }

        private void OnDisable()
        {
            _observedInset = _appliedInset = _insetChangedAt = 0;
            _stage.SetBottomInset(0);
#if UNITY_ANDROID && !UNITY_EDITOR
            _visibleFrame?.Dispose();
            _decorView?.Dispose();
#endif
        }

        private void LateUpdate()
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            Rect safe = Screen.safeArea;
            float keyboardTop = KeyboardTop();
            ObserveInset(safe.height > 0 ? (keyboardTop - safe.yMin) / safe.height : 0, Time.unscaledTime);
#endif
        }

        private void ObserveInset(float inset, float now)
        {
            inset = Mathf.Clamp01(inset);
            if (!Mathf.Approximately(_observedInset, inset))
            {
                _observedInset = inset;
                _insetChangedAt = now;
            }

            // Thao tác chạm có thể đóng bàn phím ngay lúc nhấn xuống. Giữ nút dưới con trỏ cho đến khi thả.
            if (Mathf.Approximately(_appliedInset, inset) ||
                inset < _appliedInset && now - _insetChangedAt < DismissSettleSeconds) return;
            _appliedInset = inset;
            _stage.SetBottomInset(inset);
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private float KeyboardTop()
        {
            // Trên Android, Unity trả về TouchScreenKeyboard.area rỗng.
            int windowHeight = _decorView.Call<int>("getHeight");
            if (_androidApi >= 30)
            {
                using var insets = _decorView.Call<AndroidJavaObject>("getRootWindowInsets");
                if (insets == null || !insets.Call<bool>("isVisible", _imeType)) return 0;
                using var ime = insets.Call<AndroidJavaObject>("getInsets", _imeType);
                // Trừ đi phần chiều cao Unity đã mất khi cửa sổ đổi kích thước.
                return ime.Get<int>("bottom") - Mathf.Max(0, windowHeight - Screen.height);
            }

            if (!TouchScreenKeyboard.visible) return 0;
            _decorView.Call("getWindowVisibleDisplayFrame", _visibleFrame);
            // Giữ tham chiếu đến mảng Java để còn đọc được kết quả Android ghi vào mảng sau lời gọi JNI.
            var location = AndroidJNI.NewIntArray(2);
            try
            {
                var getLocation = AndroidJNI.GetMethodID(_decorView.GetRawClass(), "getLocationOnScreen", "([I)V");
                AndroidJNI.CallVoidMethod(_decorView.GetRawObject(), getLocation, new[] { new jvalue { l = location } });
                int windowTop = AndroidJNI.GetIntArrayElement(location, 1);
                return Screen.height - (_visibleFrame.Get<int>("bottom") - windowTop);
            }
            finally { AndroidJNI.DeleteLocalRef(location); }
        }
#elif UNITY_IOS && !UNITY_EDITOR
        private static float KeyboardTop() => TouchScreenKeyboard.visible ? TouchScreenKeyboard.area.height : 0;
#endif
    }
}
