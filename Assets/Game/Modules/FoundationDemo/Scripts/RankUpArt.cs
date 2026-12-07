using UnityEngine;

namespace AstralOath.Client.FoundationDemo
{
    public sealed class RankUpArt : ScriptableObject
    {
        public const string Address = "profile/rank-up-art";
        public Texture2D backdrop, shade, emblemPage, digitPage, particlePage;
        public TextAsset emblemRig, emblemAtlas, digitRig, digitAtlas, particles;
        public Shader backdropShader;
        public AudioClip cue;
    }
}
