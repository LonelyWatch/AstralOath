using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using AstralOath.Client.Common;
using UnityEngine;

namespace AstralOath.Client.Bootstrap
{
    public sealed class JsonConfigService : IConfigService
    {
        private readonly IAssetService assets;

        public JsonConfigService(IAssetService assets) => this.assets = assets;

        public async Task<T> ReadAsync<T>(string address, BindingScope scope) where T : class
        {
            using var read = new BindingScope(scope.Token);
            var asset = await assets.LoadAsync<TextAsset>(address, read);
            string json = asset.text.Trim();
            if (json.StartsWith("[", StringComparison.Ordinal))
                json = "{\"rows\":" + json + "}";
            return JsonUtility.FromJson<T>(json) ??
                throw new InvalidDataException($"Invalid configuration {address}.");
        }
    }

    public sealed class VoiceService : IAudioService
    {
        private readonly AudioSource output;
        private readonly IAssetService assets;
        private readonly ILocaleService locale;
        private BindingScope current;

        public VoiceService(AudioSource output, IAssetService assets, ILocaleService locale)
        {
            this.output = output;
            this.assets = assets;
            this.locale = locale;
        }

        // address（string）为语音地址，scope（BindingScope）管理取消，返回在播放完成或取消清理后结束的 Task。
        public async Task PlayVoiceAsync(string address, BindingScope scope)
        {
            current?.Dispose();
            var voice = new BindingScope(scope.Token);
            current = voice;
            var unregister = scope.Add(voice.Dispose);
            try
            {
                var clip = await assets.LoadAsync<AudioClip>(locale.VoiceLocale + "/" + address, voice);
                voice.Token.ThrowIfCancellationRequested();
                float initial = output.volume;
                int revision = ClientPreferences.Revision;
                output.clip = clip;
                output.volume = initial * ClientPreferences.Gain(AudioBus.Voice);
                output.Play();
                voice.Add(() =>
                {
                    if (output)
                    {
                        output.Stop();
                        output.clip = null;
                        output.volume = initial;
                    }
                });

                double deadline = Time.realtimeSinceStartupAsDouble + clip.length + 2;
                while (output && output.isPlaying && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    voice.Token.ThrowIfCancellationRequested();
                    if (revision != ClientPreferences.Revision)
                    {
                        revision = ClientPreferences.Revision;
                        output.volume = initial * ClientPreferences.Gain(AudioBus.Voice);
                    }
                    await Task.Yield();
                }
            }
            finally
            {
                if (current == voice)
                    current = null;
                unregister();
                voice.Dispose();
            }
        }
    }
}