using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace AstralOath.Client.Common
{
    public static class BitmapDigitLayout
    {
        public static void Configure(GameText label, TMP_FontAsset font)
        {
            label.font = font;
            label.fontSharedMaterial = font.material;
            label.fontSize = font.faceInfo.pointSize;
            label.fontStyle = FontStyles.Normal;
            label.enableAutoSizing = label.enableWordWrapping = label.richText = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.color = Color.white;
        }

        public static void Place(TMP_TextInfo text, IReadOnlyList<Rect> quads)
        {
            for (int index = 0; index < text.characterCount && index < quads.Count; index++)
            {
                var character = text.characterInfo[index];
                if (!character.isVisible) continue;
                var vertices = text.meshInfo[character.materialReferenceIndex].vertices;
                int start = character.vertexIndex;
                Rect rect = quads[index];
                vertices[start] = new Vector3(rect.xMin, rect.yMin);
                vertices[start + 1] = new Vector3(rect.xMin, rect.yMax);
                vertices[start + 2] = new Vector3(rect.xMax, rect.yMax);
                vertices[start + 3] = new Vector3(rect.xMax, rect.yMin);
            }
        }
    }
}
