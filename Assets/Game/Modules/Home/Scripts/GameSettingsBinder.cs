using System;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class GameSettingsBinder
    {
        private readonly GameSettings view;
        private readonly ILocaleService locale;
        private readonly DesktopDisplayMode display;
        private readonly string playerName;

        public GameSettingsBinder(GameSettings view, ILocaleService locale, DesktopDisplayMode display, string playerName)
        {
            this.view = view;
            this.locale = locale;
            this.display = display;
            this.playerName = playerName;
        }

        public void Open(BindingScope scope, UIPanelBase.Panels panels, Action close, bool openAccount = false)
        {
            view.OpenScoped(panels, scope);
            scope.Add(PlayerPrefs.Save);
            view.At<GameButton>("back").BindBack(scope, () => { close(); return Task.CompletedTask; });
            foreach (string id in GameSettings.Sections)
                view.At<GameButton>(id + ".tab").Bind(scope, _ => { Select(id); return Task.CompletedTask; });

            foreach (string id in GameSettings.Channels)
                BindVolume(scope, id, (AudioBus)Enum.Parse(typeof(AudioBus), id, true));

            void RefreshScreen() => PaintChoice("fullscreen", display && display.FullScreen);
            bool available = display && display.Available;
            if (available)
            {
                display.Changed += RefreshScreen;
                scope.Add(() => display.Changed -= RefreshScreen);
            }
            foreach (bool value in new[] { true, false })
            {
                string suffix = value ? ".on" : ".off";
                view.At<GameButton>("click" + suffix).BindForWindow(scope, () =>
                {
                    ClientPreferences.ClickEffects = value;
                    PaintChoice("click", value);
                });
                var screen = view.At<GameButton>("fullscreen" + suffix);
                screen.interactable = available;
                if (available) screen.BindForWindow(scope, () =>
                {
                    if (display.FullScreen != value) display.Toggle();
                });
            }
            view.At<RectTransform>("resolution").gameObject.SetActive(available);
            foreach (int fps in new[] { ClientPreferences.DefaultFrameRate, ClientPreferences.HighFrameRate })
                view.At<GameButton>("fps." + fps).BindForWindow(scope, () =>
                {
                    ClientPreferences.SetFrameRate(fps);
                    RefreshFrameRate();
                });
            RefreshFrameRate();
            RefreshScreen();
            PaintChoice("click", ClientPreferences.ClickEffects);
            view.At<GameText>("name.value").text = playerName;
            view.At<GameText>("version.value").text = Application.version;
            view.At<GameText>("interface.value").text = Language(locale.TextLocale);
            view.At<GameText>("dubbing.value").text = Language(locale.VoiceLocale);
            Select(openAccount ? "account" : "volume");
        }

        private string Language(string code) =>
            code.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? locale.Resolve("settings.zh") :
            code.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? locale.Resolve("settings.ja") : code;

        private void Select(string tab)
        {
            foreach (var id in GameSettings.Sections)
            {
                bool active = id == tab;
                view.At<RectTransform>(id + ".page").gameObject.SetActive(active);
                view.At<Image>(id + ".selected").enabled = active;
                view.At<Image>(id + ".icon").color = new Color(1, 1, 1, active ? 1 : .25f);
            }
        }

        // 无参数和返回值。显示本机选中的帧率目标，即使设备当前在省电模式下仍保留选择。
        private void RefreshFrameRate() =>
            PaintChoice("fps", ClientPreferences.FrameRate == ClientPreferences.DefaultFrameRate, ".60", ".120");

        // 参数 id 为选项组，value 表示左项是否选中，left 和 right 为绑定后缀。无返回值。
        private void PaintChoice(string id, bool value, string left = ".on", string right = ".off")
        {
            foreach (var suffix in new[] { left, right })
            {
                bool active = (suffix == left) == value;
                view.At<Image>(id + suffix + ".selected").enabled = active;
                view.At<GameText>(id + suffix + ".text").color = active
                    ? new Color32(30, 33, 38, 255) : new Color32(180, 183, 188, 255);
            }
        }

        private void BindVolume(BindingScope scope, string key, AudioBus bus)
        {
            var slider = view.At<Slider>(key);
            var text = view.At<GameText>(key + ".percent");
            var silent = view.At<Image>(key + ".silent");
            var sound = view.At<Image>(key + ".sound");
            void Refresh()
            {
                text.text = ClientPreferences.Volume(bus) + "%";
                silent.enabled = ClientPreferences.Muted(bus) || slider.value == 0;
                sound.enabled = !silent.enabled;
            }
            void Changed(float value)
            {
                ClientPreferences.SetVolume(bus, Mathf.RoundToInt(value));
                ClientPreferences.SetMuted(bus, false);
                Refresh();
            }
            slider.SetValueWithoutNotify(ClientPreferences.Volume(bus));
            Refresh();
            slider.onValueChanged.AddListener(Changed);
            scope.Add(() => slider.onValueChanged.RemoveListener(Changed));
            view.At<GameButton>(key + ".mute").BindForWindow(scope, () =>
            {
                if (slider.value == 0) slider.value = bus == AudioBus.Music ? 80 : 100;
                else ClientPreferences.SetMuted(bus, !ClientPreferences.Muted(bus));
                Refresh();
            });
        }
    }
}
