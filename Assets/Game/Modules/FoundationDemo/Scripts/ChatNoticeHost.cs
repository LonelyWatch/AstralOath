using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.ChannelChat;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed class ChatNoticeHost
    {
        sealed class Entry
        {
            internal BindingMap map;internal BindingScope scope;
        }
        readonly UIViewRegistry views;readonly IAssetService assets;readonly Func<bool> reading;
        readonly BindingScope lifetime;
        readonly List<Entry> entries=new List<Entry>();
        RectTransform portal;
        ChatNotice view;
        ChatNoticeBinder binder;
        Task loading;
        int generation;
        internal ChatNoticeHost(UIViewRegistry views,IAssetService assets,BindingScope lifetime,Func<bool> reading)
        {this.views=views;this.assets=assets;this.lifetime=lifetime;this.reading=reading;views.Register<ChatNotice>();}
        internal void Bind(BindingMap map,BindingScope scope)
        {
            var entry=new Entry{map=map,scope=scope};entries.Add(entry);scope.Add(()=>entries.Remove(entry));
        }
        internal void Receive(ChatMessage message)
        {
            if(message==null||reading())return;
            bool sticker=message.kind=="sticker";
            string body=sticker?ChannelChatLabels.Text("stickerNotice"):message.IsReward?ChannelChatLabels.Text("rewardNotice"):message.text;
            if(string.IsNullOrEmpty(body))return;
            _=Show(message.player?.displayName,body,sticker?message.stickerId:null,++generation);
        }
        internal void Clear(){generation++;binder?.Hide();}
        async Task Show(string sender,string body,string stickerId,int mine)
        {
            if(lifetime.Token.IsCancellationRequested)return;
            try
            {
                if(loading==null)loading=Create();
                await loading;
                if(mine==generation&&!reading()&&!lifetime.Token.IsCancellationRequested)
                {Place();await binder.ShowAsync(sender,body,stickerId);}
                async Task Create()
                {
                    var opening=new BindingScope(lifetime.Token);
                    var detach=lifetime.Add(opening.Dispose);
                    try
                    {
                    // Login owns this passive overlay. It remains visible while the home
                    // canvas is suspended for an additive battle or covered by a modal.
                    var root=new GameObject("ChatNoticeLayer",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
                    UnityEngine.Object.DontDestroyOnLoad(root);
                    portal=(RectTransform)root.transform;
                    var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=250;
                    canvas.additionalShaderChannels=AdditionalCanvasShaderChannels.TexCoord1;
                    var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
                    opening.Add(()=>{if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}});
                    view=await views.CreateAsync<ChatNotice>(assets,portal,opening);
                    binder=new ChatNoticeBinder(view,opening);
                    view.Show();
                    }
                    catch{detach();opening.Dispose();portal=null;throw;}
                }
            }
            catch(OperationCanceledException){if(loading?.IsCanceled==true)loading=null;}
            catch(Exception error)
            {Debug.LogWarning("Chat notice: "+error.GetType().Name);if(loading?.IsFaulted==true||loading?.IsCanceled==true)loading=null;}
        }
        void Place()
        {
            Canvas.ForceUpdateCanvases();
            var rect=(RectTransform)view.Root.transform;
            var entry=entries.LastOrDefault(value=>!value.scope.Token.IsCancellationRequested&&value.map&&value.map.gameObject.activeInHierarchy);
            if(entry==null)
            {
                rect.anchorMin=rect.anchorMax=Vector2.one;rect.pivot=new Vector2(.5f,1);
                rect.anchoredPosition=new Vector2(-135,-80);return;
            }
            var button=entry.map.Require<GameButton>("button");
            var icon=button.targetGraphic?button.targetGraphic.rectTransform:(RectTransform)button.transform;
            var canvas=icon.GetComponentInParent<Canvas>();
            var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            // The normal ChatEntry art has 15 transparent pixels beneath the visible icon in its 66px source rect.
            float iconBottom=icon.rect.yMin+icon.rect.height*15f/66f;
            Vector2 screen=RectTransformUtility.WorldToScreenPoint(camera,icon.TransformPoint(new Vector3(icon.rect.center.x,iconBottom,0)));
            if(RectTransformUtility.ScreenPointToLocalPointInRectangle(portal,screen,null,out var point))
            {
                rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.pivot=new Vector2(.5f,1);
                rect.anchoredPosition=point+new Vector2(0,-10.5f);
            }
        }
    }
}
