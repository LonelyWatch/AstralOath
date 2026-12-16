using UnityEngine;

namespace AstralOath.Client.Common
{
    public enum AudioBus { Master, Music, Battle, UI, Voice }

    // Local device settings. No game account identifiers or server state.
    public static class ClientPreferences
    {
        private const string Prefix = "AstralOath.settings.";
        private const string ClickKey = Prefix + "click";
        private static readonly string[] VolumeKeys = { Prefix+"master", Prefix+"music", Prefix+"battle", Prefix+"ui", Prefix+"voice" };
        private static readonly string[] MuteKeys = { Prefix+"master.mute", Prefix+"music.mute", Prefix+"battle.mute", Prefix+"ui.mute", Prefix+"voice.mute" };
        internal static int Revision { get; private set; }
        public static bool ClickEffects
        {
            get => PlayerPrefs.GetInt(ClickKey, 1) != 0;
            set => PlayerPrefs.SetInt(ClickKey, value ? 1 : 0);
        }

        public static int Volume(AudioBus bus) =>
            Mathf.Clamp(PlayerPrefs.GetInt(VolumeKeys[(int)bus], bus == AudioBus.Music ? 80 : 100), 0, 100);

        public static bool Muted(AudioBus bus) => PlayerPrefs.GetInt(MuteKeys[(int)bus], 0) != 0;

        public static void SetVolume(AudioBus bus, int percent)
        {
            PlayerPrefs.SetInt(VolumeKeys[(int)bus], Mathf.Clamp(percent, 0, 100));
            Revision++;
        }

        public static void SetMuted(AudioBus bus, bool muted)
        {
            PlayerPrefs.SetInt(MuteKeys[(int)bus], muted ? 1 : 0);
            Revision++;
        }

        public static float Gain(AudioBus bus)
        {
            if (Muted(AudioBus.Master) || Muted(bus)) return 0;
            float master = Volume(AudioBus.Master) * .01f;
            return bus == AudioBus.Master ? master : master * (Volume(bus) * .01f);
        }
    }
}
