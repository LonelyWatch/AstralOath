using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaLayout : MonoBehaviour
    {
        private Rect applied;
        private Vector2Int dimensions;

        private void LateUpdate()
        {
            ApplyWindow(new Vector2Int(Screen.width, Screen.height), Screen.safeArea,
                Application.platform == RuntimePlatform.Android);
        }

        // Android can report the previous display's insets for one frame during a split resize.
        private void ApplyWindow(Vector2Int size, Rect safe, bool android)
        {
            if (size.x <= 0 || size.y <= 0 || (applied == safe && dimensions == size))
                return;
            if (android && dimensions != size)
            {
                var canvas = GetComponentInParent<Canvas>();
                if (canvas && canvas.rootCanvas.TryGetComponent<CanvasScaler>(out var scaler) &&
                    scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize)
                    scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            }
            applied = safe;
            dimensions = size;
            safe = Rect.MinMaxRect(Mathf.Max(0, safe.xMin), Mathf.Max(0, safe.yMin),
                Mathf.Min(size.x, safe.xMax), Mathf.Min(size.y, safe.yMax));
            if (safe.width <= 0 || safe.height <= 0)
                safe = new Rect(Vector2.zero, size);
            var layout = (RectTransform)transform;
            layout.anchorMin = new Vector2(safe.xMin / size.x, safe.yMin / size.y);
            layout.anchorMax = new Vector2(safe.xMax / size.x, safe.yMax / size.y);
            layout.offsetMin = Vector2.zero;
            layout.offsetMax = Vector2.zero;
        }
    }
}