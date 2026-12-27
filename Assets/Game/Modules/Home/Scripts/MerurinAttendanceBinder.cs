using System;
using System.Globalization;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class MerurinAttendanceBinder
    {
        public void Open(MerurinAttendance view, AttendanceCalendar data, MerurinAttendanceArt art,
            ILocaleService locale, BindingScope scope, Action close, Action<BindingMap,RectTransform,AttendanceReward> showItem,
            bool newlyClaimed = false)
        {
            if (data?.rewards?.Length != 28 || data.rewards.Any(r=>r==null) ||
                !data.rewards.Select(r=>r.day).OrderBy(i=>i).SequenceEqual(Enumerable.Range(1,28)))
                throw new InvalidDataException("Incomplete attendance calendar.");
            var map=view.Map;
            var panels=new UIPanelBase.Panels(scope.Token);
            var icons=art.icons.ToDictionary(icon=>SourceAssetKey.Of(icon),StringComparer.Ordinal);
            var tooltip=map.Require<BindingMap>("itemTooltip");
            var effect=map.Require<MerurinClaimEffect>("claimEffect");
            RectTransform claimedItem = null;
            scope.Add(effect.Stop);
            var portrait=new HeroRosterPortrait(map.Require<RawImage>("portrait"),1024,true,positionOffset:800,framing:.98f);
            scope.Add(portrait.Dispose);
            if(!portrait.ShowSource(art.courier?.CreateSource())) throw new InvalidDataException("Missing attendance courier.");
            Canvas.willRenderCanvases+=view.FitCalendarLayout;
            scope.Add(()=>Canvas.willRenderCanvases-=view.FitCalendarLayout);
            Canvas.willRenderCanvases+=portrait.Tick;
            scope.Add(()=>Canvas.willRenderCanvases-=portrait.Tick);
            map.Require<GameText>("streak").text=string.Format(locale.Resolve("attendance.streak"),data.consecutiveDays);
            map.Require<GameText>("collected").text=string.Format(locale.Resolve("attendance.collected"),data.claimedDays,data.rewards.Length);
            foreach(var reward in data.rewards)
            {
                var cell=map.Require<BindingMap>("day"+reward.day);
                var image=reward.icon!=null && icons.TryGetValue(reward.icon,out var found)?found:art.fallbackIcon;
                var bg=art.itemBackgrounds[Mathf.Clamp(reward.rarity,1,art.itemBackgrounds.Length)-1];
                cell.Require<Image>("background").sprite=bg;
                cell.Require<Image>("rewardIcon").sprite=image;
                cell.Require<GameText>("day").text=string.Format(locale.Resolve("attendance.day"),reward.day);
                cell.Require<GameText>("quantity").text=reward.quantity==1?"":reward.quantity.ToString("N0",CultureInfo.InvariantCulture);
                cell.Require<GameObject>("stamp").SetActive(reward.day<=data.claimedDays);
                var inspect=cell.Require<GameButton>("inspect");
                if (reward.day == data.claimedDays) claimedItem = (RectTransform)inspect.transform;
                HoldTooltipBinding.Bind(inspect.gameObject,scope,()=>
                {
                    _ = panels.SetVisibleAsync(tooltip.gameObject, true);
                    tooltip.Require<Image>("tooltipIcon").sprite=image;
                    tooltip.Require<Image>("tooltipItemBackground").sprite=bg;
                    showItem(tooltip,(RectTransform)inspect.transform,reward);
                },()=>panels.SetVisibleAsync(tooltip.gameObject,false));
            }
            Listen(map.Require<GameButton>("confirm"),()=>close());
            view.Show();
            view.FitCalendarLayout();
            BeginAudio(map.Require<AudioSource>("audio"),art,scope,newlyClaimed,new System.Random().Next(),locale.VoiceLocale);
            if (newlyClaimed && claimedItem)
                effect.Play(claimedItem,map.Require<BindingMap>("day"+data.claimedDays).Require<GameObject>("stamp"));

            void Listen(GameButton button,UnityAction action)
            {
                button.onClick.AddListener(action);
                scope.Add(()=>button.onClick.RemoveListener(action));
            }
        }

        // settings（AudioSource）与 art（MerurinAttendanceArt）提供音频，scope（BindingScope）管理生命周期。
        // newlyClaimed（bool）决定是否播领取音效，variantIndex（int）选择片段，voiceLocale（string）筛选语音。返回领取音效组 OneShots。
        internal static UiAudioPlayback.OneShots BeginAudio(AudioSource settings, MerurinAttendanceArt art,
            BindingScope scope, bool newlyClaimed, int variantIndex, string voiceLocale = "ja")
        {
            scope.Token.ThrowIfCancellationRequested();
            if (!settings || art == null || art.courierVoices == null || art.courierVoices.Length != 4 ||
                art.claimCues == null || art.claimCues.Length != 4 ||
                art.courierVoices.Any(clip => !clip) || art.claimCues.Any(clip => !clip))
                throw new InvalidDataException("The original attendance sound catalog is incomplete.");
            var playing = ScopedUiAudio.For(scope);
            int index = (variantIndex & int.MaxValue) % 4;
            if (string.Equals(voiceLocale,art.voiceLocale,StringComparison.OrdinalIgnoreCase))
                ScopedUiAudio.For(scope, AudioBus.Voice).Play(settings,art.courierVoices[index],art.voiceVolume);
            if (newlyClaimed) playing.Play(settings,art.claimCues[index],art.claimVolume);
            return playing;
        }

    }
}
