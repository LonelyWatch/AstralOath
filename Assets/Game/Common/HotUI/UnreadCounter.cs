using System.Globalization;
using UnityEngine;

namespace AstralOath.Client.Common
{
    public static class UnreadCounter
    {
        // The small header variant has circular ends. Only its middle expands.
        public static void Set(GameObject root, RectTransform plate, GameText label, int count)
        {
            string digits = count > 0 ? count.ToString(CultureInfo.InvariantCulture) : string.Empty;
            float width = digits.Length < 2 ? 31f : 38f + (digits.Length - 2) * 10f;
            float height = plate.sizeDelta.y;
            plate.sizeDelta = new Vector2(width * (height / 30f), height);
            label.text = digits;
            root.SetActive(count > 0);
        }
    }
}
