using System;
using System.Collections.Generic;
using System.IO;
using AstralOath.Client.Skeletons;
using UnityEngine;

namespace AstralOath.Client.CharacterPresentation
{
    public sealed class CharacterSkeletonArt : ScriptableObject
    {
        public TextAsset skeleton, atlas;
        public string[] pageNames;
        public Texture2D[] pages;
        public bool premultipliedAlpha;
        public float scale = 0.01f;
        public Material materialTemplate;

        public SkeletonPlayerSource CreateSource()
        {
            if (!skeleton || !atlas || pageNames == null || pages == null || pages.Length == 0 || pages.Length != pageNames.Length)
                throw new InvalidDataException("Incomplete character skeleton: " + name);
            var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            for (int i = 0; i < pages.Length; i++)
            {
                if (!pages[i] || string.IsNullOrWhiteSpace(pageNames[i]) || textures.ContainsKey(pageNames[i]))
                    throw new InvalidDataException("Invalid atlas page in " + name + ": " + pageNames[i]);
                textures.Add(pageNames[i], pages[i]);
            }
            return new SkeletonPlayerSource(skeleton.text, atlas.text, textures, premultipliedAlpha, scale, materialTemplate);
        }
    }
}
