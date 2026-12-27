using UnityEngine;

namespace AstralOath.Client.Common
{
    public enum AudioBus { Master, Music, Battle, UI, Voice }

    // Local device settings. No game account identifiers or server state.
    public static class ClientPreferences
    {
        private const string Prefix = "AstralOath.settings.";
        private const string ClickKey = Prefix + "click";
        private const string FrameRateKey = Prefix + "frameRate";
        public const int DefaultFrameRate = 60;
        public const int HighFrameRate = 120;
        private static readonly string[] VolumeKeys = { Prefix+"master", Prefix+"music", Prefix+"battle", Prefix+"ui", Prefix+"voice" };
        private static readonly string[] MuteKeys = { Prefix+"master.mute", Prefix+"music.mute", Prefix+"battle.mute", Prefix+"ui.mute", Prefix+"voice.mute" };
        public static int Revision { get; private set; }

#if UNITY_EDITOR
        // 无参数和返回值。批处理测试仅静音当前编辑器进程，不改设备偏好或玩家的音量设置。
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void SilenceBatchListener()
        {
            if (Application.isBatchMode) AudioListener.volume = 0f;
        }
#endif

        // 设备目标帧率，旧版或无效配置统一回退至 60。
        public static int FrameRate => PlayerPrefs.GetInt(FrameRateKey, DefaultFrameRate) == HighFrameRate
            ? HighFrameRate : DefaultFrameRate;

        // 参数 target 为 60 或 120。无返回值，切换时立即应用并保存，切后台也可恢复。
        public static void SetFrameRate(int target)
        {
            if (target != DefaultFrameRate && target != HighFrameRate)
                throw new System.ArgumentOutOfRangeException(nameof(target));
            PlayerPrefs.SetInt(FrameRateKey, target);
            ApplyFrameRate();
            PlayerPrefs.Save();
        }

        // 无参数和返回值。桌面端关闭覆盖帧率上限的垂直同步，移动端由系统按可用刷新率调度。
        public static void ApplyFrameRate()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = FrameRate;
        }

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
