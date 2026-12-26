// Unity 2.03.15 combines Core/Studio on Windows. Android ships two ARM64 release libraries.
namespace FMOD
{
    public partial class VERSION
    {
#if UNITY_2021_3_OR_NEWER
#if UNITY_EDITOR
        public const string dll = "fmodstudioL";
#elif UNITY_ANDROID
        public const string dll = "fmod";
#else
        public const string dll = "fmodstudio" + suffix;
#endif
#endif
    }
}
namespace FMOD.Studio
{
    public partial class STUDIO_VERSION
    {
#if UNITY_2021_3_OR_NEWER && UNITY_ANDROID && !UNITY_EDITOR
        public const string dll = "fmodstudio";
#elif UNITY_2021_3_OR_NEWER
        public const string dll = FMOD.VERSION.dll;
#endif
    }
}
