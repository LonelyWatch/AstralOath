#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class RewardNoticeLife
    {
        sealed class Assets:IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope) where T:Object =>
                Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Common/Res/Prefab/RewardNotice.prefab"));
        }

        [UnityTest]
        public IEnumerator CompactRewardShowsOneRowAndRestoresNormalBackdrop()
        {
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            using var lifetime=new BindingScope(default);
            render.Camera.backgroundColor=Color.white;
            var registry=new UIViewRegistry();registry.Register<RewardNotice>();
            var task=registry.CreateAsync<RewardNotice>(new Assets(),render.Root.transform,lifetime);
            while(!task.IsCompleted)yield return null;
            var view=task.GetAwaiter().GetResult();
            var map=view.Root.GetComponent<BindingMap>();
            var binder=new RewardNoticeBinder(view);
            var icons=new[]{"Modules/Home/Res/Textures/Inventory/Growth/MaElemental1","Modules/Home/Res/Textures/Inventory/Growth/TokenHero1","Common/Res/Textures/ItemIcon/TokenGold"};
            var data=new RewardNoticeBinder.Presentation
            {
                Title="获得奖励",Message="通过时间图书馆传送英雄，并获得下列奖励。",CloseLabel="点击关闭",
                Items=icons.Select((id,i)=>new RewardNoticeBinder.Item{Icon=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/"+id+".png"),Quantity=new[]{"4","1","800"}[i]}).ToArray()
            };
            foreach(bool compact in new[]{true,false})
            {
                using var opening=new BindingScope(lifetime.Token);
                data.CompactRow=compact;
                binder.Open(opening,data,()=>{});
                yield return new WaitForSecondsRealtime(.32f);
                render.Layer();Canvas.ForceUpdateCanvases();
                int level=OpacityTests.WhiteAtCorner(render);
                var height=map.Require<Image>("banner").rectTransform.rect.height;
                Debug.Log($"Reward {compact} corner {level} height {height}");
                OpacityTests.CaptureOverReference(render,compact?"TransferReward":"OtherReward");
                Assert.That(level,Is.EqualTo(compact?29:128).Within(5));
                Assert.That(height,Is.EqualTo(compact?696:870).Within(5));
                var grid=map.Require<RectTransform>("grid");
                Assert.That(grid.childCount,Is.EqualTo(3));
                var viewport=(RectTransform)map.Require<GameObject>("gridRoot").transform;
                Assert.That(viewport.anchoredPosition.y,Is.EqualTo(compact?-27:0).Within(1));
                if(compact)
                {
                    float step=grid.GetChild(1).localPosition.x-grid.GetChild(0).localPosition.x;
                    Assert.That(step*2348f/1920f,Is.EqualTo(196).Within(2));
                }
            }
        }

        [UnityTest]
        public IEnumerator SharedAvatarBadgeAndSixActualDisplayRowsSurviveOpenCloseAndReopen()
        {
            var canvas=new GameObject("NoticeLifeCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            var texture=new Texture2D(16,16);var sprite=Sprite.Create(texture,new Rect(0,0,16,16),Vector2.one*.5f);
            var clip=AudioClip.Create("NoticeLifeSound",48000*3,1,48000,false);
            var initial=Object.FindObjectsOfType<UiAudioPlayback>().ToHashSet();
            var property=typeof(UiAudioPlayback).GetProperty("AcquireClipLease",BindingFlags.Public|BindingFlags.Static);
            var prior=(Func<AudioClip,Action>)property.GetValue(null);
            int acquired=0,released=0,closed=0;
            UiAudioPlayback.AcquireClipLease=value=>
            {
                if(value!=clip)return prior?.Invoke(value);
                acquired++;return ()=>released++;
            };
            using var lifetime=new BindingScope(CancellationToken.None);
            BindingScope opening=null;
            try
            {
                var registry=new UIViewRegistry();registry.Register<RewardNotice>();
                var task=registry.CreateAsync<RewardNotice>(new Assets(),canvas.transform,lifetime);
                while(!task.IsCompleted)yield return null;
                var view=task.GetAwaiter().GetResult();var map=view.Root.GetComponent<BindingMap>();
                map.Require<AudioSource>("audio").mute=true;
                var binder=new RewardNoticeBinder(view);
                var data=new RewardNoticeBinder.Presentation{Title="Fixture",Avatar=sprite,Level=12,Stars=3,
                    Items=Enumerable.Range(0,6).Select(i=>new RewardNoticeBinder.Item{Icon=sprite,Quantity=(i+1).ToString()}).ToArray(),Sound=clip};
                opening=new BindingScope(lifetime.Token);binder.Open(opening,data,()=>closed++);
                yield return new WaitForSecondsRealtime(.25f);Canvas.ForceUpdateCanvases();
                Assert.That(view.Root.activeInHierarchy,Is.True);
                var avatar=map.Require<BindingMap>("avatar");
                Assert.That(avatar.Require<Image>("face").enabled,Is.True,"A sprite assigned to the source's initially empty avatar must become visible.");
                Assert.That(avatar.Require<BindingMap>("level").Require<GameText>("value").text,Is.EqualTo("12"));
                var grid=map.Require<RectTransform>("grid");
                Assert.That(grid.GetComponent<GridLayoutGroup>().constraintCount,Is.EqualTo(3));
                Assert.That(grid.Cast<Transform>().Count(row=>row.gameObject.activeSelf),Is.EqualTo(6));
                Assert.That(grid.Cast<RectTransform>().Select(row=>Mathf.RoundToInt(row.anchoredPosition.y)).Distinct().Count(),Is.EqualTo(2));
                Assert.That(acquired,Is.EqualTo(1));
                map.Require<GameButton>("dismiss").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(closed,Is.EqualTo(1));Assert.That(view.Root.activeSelf,Is.False);
                Assert.That(grid.childCount,Is.Zero);Assert.That(released,Is.EqualTo(1));
                opening.Dispose();opening=new BindingScope(lifetime.Token);
                data.Items=data.Items.Take(3).ToArray();binder.Open(opening,data,()=>closed++);
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(grid.childCount,Is.EqualTo(3),"Reopening must not retain the six previous rows.");
                lifetime.Dispose();
                yield return new WaitForSecondsRealtime(UiAudioPlayback.FadeSeconds+.15f);
                Assert.That(released,Is.EqualTo(2),"Parent cancellation ends the sound even before opening.Dispose.");
                Assert.That(closed,Is.EqualTo(1),"Cancellation does not invoke the normal close callback or any grant.");
                Assert.That(Object.FindObjectsOfType<UiAudioPlayback>().Where(value=>!initial.Contains(value)),Is.Empty);
            }
            finally
            {
                opening?.Dispose();lifetime.Dispose();UiAudioPlayback.AcquireClipLease=prior;
                foreach(var active in Object.FindObjectsOfType<UiAudioPlayback>().Where(value=>!initial.Contains(value)))Object.DestroyImmediate(active.gameObject);
                Object.DestroyImmediate(canvas);Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);Object.DestroyImmediate(clip);
            }
        }
    }
}
#endif
