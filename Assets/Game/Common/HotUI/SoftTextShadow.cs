using System.Collections.Generic;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Common
{
    // 每个页面按原字体材质复用同一份轻阴影，不修改项目字体，也不新增文字节点或射线目标。
    public sealed class SoftTextShadow
    {
        readonly Dictionary<Material, Material> copies = new();
        readonly Dictionary<GameText, Material> originals = new();

        // scope 为文字所属页面的生命周期。构造无返回值，页面关闭时还原文字并释放临时材质。
        public SoftTextShadow(BindingScope scope)
        {
            scope.Add(() =>
            {
                foreach (var item in originals)
                    if (item.Key && item.Key.fontSharedMaterial == copies[item.Value])
                        item.Key.fontSharedMaterial = item.Value;
                foreach (var material in copies.Values)
                {
                    if (Application.isPlaying) Object.Destroy(material);
                    else Object.DestroyImmediate(material);
                }
                originals.Clear();
                copies.Clear();
            });
        }

        // label 为需要增强明暗对比的文字。返回 void，保留原字号、颜色和字面，跳过位图字体。
        public void Bind(GameText label)
        {
            if (!label || originals.ContainsKey(label)) return;
            var original = label.fontSharedMaterial;
            if (!original || !original.HasProperty("_UnderlayColor")) return;
            if (!copies.TryGetValue(original, out var ink))
            {
                ink = new Material(original) { name = "SoftTextShadow", hideFlags = HideFlags.DontSave };
                ink.EnableKeyword("UNDERLAY_ON");
                ink.SetColor("_UnderlayColor", new Color(0, 0, 0, .56f));
                ink.SetFloat("_UnderlayOffsetX", .1f);
                ink.SetFloat("_UnderlayOffsetY", -.46f);
                ink.SetFloat("_UnderlayDilate", .07f);
                ink.SetFloat("_UnderlaySoftness", .14f);
                copies.Add(original, ink);
            }
            originals.Add(label, original);
            label.fontSharedMaterial = ink;
        }
    }
}
