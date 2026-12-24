using System;
using System.Collections.Generic;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Common
{
    // Display-only result data. A service-authorized caller owns every amount,
    // inventory mutation, localization key and decision to open this notice.
    public sealed class RewardNoticeBinder
    {
        public sealed class Item
        {
            public Sprite Icon, Frame;
            public bool HasMaterialFrame;
            public string ItemId, Quantity, Caption;
            public string Kind, Name, Description, Footer;
            public Action<BindingScope,RectTransform> BindInspection;
        }
        public sealed class Presentation
        {
            public string Title, Message, CloseLabel, AvatarTop, AvatarCaption, Usage;
            public Sprite Avatar, Role;
            public int Level, Stars, Awakenings;
            public Item[] Items=Array.Empty<Item>();
            public BindingMap ItemTooltip;
            public string ItemCaption, Progress, ProgressCaption;
            public Color ProgressColor=new Color32(136,200,0,255);
            public AudioClip Sound;
            public float SoundVolume=1;
            public bool CompactRow, MailedPackage;
            public Action<BindingScope,BindingMap> PlayIntro;
        }

        readonly RewardNotice view;
        BindingScope opening;
        int generation;

        public RewardNoticeBinder(RewardNotice view) => this.view=view??throw new ArgumentNullException(nameof(view));

        public void Open(BindingScope scope,Presentation data,Action close)
        {
            if(scope==null)throw new ArgumentNullException(nameof(scope));
            if(data==null)throw new ArgumentNullException(nameof(data));
            if(close==null)throw new ArgumentNullException(nameof(close));
            scope.Token.ThrowIfCancellationRequested();
            opening?.Dispose();
            var owner=new BindingScope(scope.Token);opening=owner;
            owner.Add(scope.Add(owner.Dispose));int mine=++generation;
            var map=view.Map;
            Set("title",data.Title);Set("message",data.Message);Set("closeLabel",data.CloseLabel);
            Set("avatarTop",data.AvatarTop);Set("avatarCaption",data.AvatarCaption);Set("usage",data.Usage);
            Set("itemCaption",data.ItemCaption);Set("progress",data.Progress);Set("progressCaption",data.ProgressCaption);
            map.Require<GameText>("progress").color=data.ProgressColor;
            bool hasAvatar=data.Avatar;
            map.Require<GameObject>("avatarGroup").SetActive(hasAvatar);
            map.Require<GameObject>("avatarTag").SetActive(hasAvatar&&!string.IsNullOrEmpty(data.AvatarCaption));
            if(hasAvatar)
            {
                var avatar=map.Require<BindingMap>("avatar");
                Icon(avatar.Require<Image>("face"),data.Avatar);
                var role=avatar.Require<Image>("role");role.sprite=data.Role;role.enabled=data.Role;
                var level=avatar.Require<BindingMap>("level");
                HeroLevelBadgeBinder.Show(level,data.Level);
                level.gameObject.SetActive(data.Level>0);
                HeroAvatarBinder.ShowStars(avatar,data.Stars,data.Awakenings);
            }
            var items=data.Items??Array.Empty<Item>();
            if(Array.Exists(items,item=>item==null))throw new ArgumentException("Reward display items must not contain null rows.",nameof(data));
            bool single=items.Length==1&&(hasAvatar||!string.IsNullOrEmpty(data.Progress)||!string.IsNullOrEmpty(data.ItemCaption));
            var template=map.Require<BindingMap>("itemTemplate");
            map.Require<GameObject>("singleItem").SetActive(single);
            map.Require<GameObject>("gridRoot").SetActive(!single&&items.Length>0);
            if(single)
            {
                var item=items[0];
                var frame=map.Require<Image>("itemBackground");
                var icon=map.Require<Image>("itemIcon");
                frame.sprite=item.Frame?item.Frame:ItemFrames.Resolve(map,item.ItemId,item.Icon);
                Icon(icon,item.Icon);
                ShowItem(item,frame,icon,owner);
                Set("quantity",items[0].Quantity);
            }
            const int columns=3;
            bool multiRow=items.Length>columns;
            bool compact=data.CompactRow && !hasAvatar && !single && items.Length>0
                && (!multiRow || (!data.MailedPackage && !Array.Exists(items,item=>!string.IsNullOrEmpty(item.Caption))));
            if(compact)view.CompactItems(owner,data.MailedPackage,multiRow);
            var rows=new List<GameObject>();
            if(!single&&items.Length>0)
            {
                var grid=map.Require<RectTransform>("grid");
                grid.GetComponent<GridLayoutGroup>().constraintCount=Mathf.Min(columns,items.Length);
                foreach(var item in items)
                {
                    var row=Object.Instantiate(template.gameObject,grid,false);row.name=template.name;row.SetActive(true);rows.Add(row);
                    var binding=row.GetComponent<BindingMap>();
                    RewardItemBinder.Show(binding,map,item.ItemId,item.Icon,item.Quantity,item.Caption,item.Frame);
                    var icon=binding.Require<Image>("icon");
                    var frame=binding.Require<Image>("frame");
                    ShowItem(item,frame,icon,null);
                    var quantity=binding.Require<GameText>("quantity");
                    if(compact)RewardNotice.FitAmount(quantity);
                    if(!string.IsNullOrEmpty(item.Quantity))
                    {
                        // Counts extend below the icon. Keep the entire number out of the viewport's dismiss button.
                        var target=icon.enabled?icon:frame;
                        if(target.raycastTarget&&target.enabled)
                        {
                            var text=quantity.rectTransform;
                            var bottom=target.rectTransform.InverseTransformPoint(text.TransformPoint(text.rect.min)).y;
                            var padding=target.raycastPadding;
                            padding.y=Mathf.Min(padding.y,bottom-target.rectTransform.rect.yMin);
                            target.raycastPadding=padding;
                        }
                    }
                }
            }
            owner.Add(()=>{foreach(var row in rows)if(row){row.SetActive(false);Object.Destroy(row);}});
            var sounds=ScopedUiAudio.For(owner);
            var panels=new UIPanelBase.Panels(owner.Token);
            view.OpenScoped(panels,owner);
            data.PlayIntro?.Invoke(owner,map);
            if(data.Sound)sounds.Play(map.Require<AudioSource>("audio"),data.Sound,data.SoundVolume);
            var dismiss=map.Require<GameButton>("dismiss");
            dismiss.FeedbackSound=GameUiFeedback.Sound.Back;
            var gridDismiss=map.Require<GameButton>("gridDismiss");
            gridDismiss.FeedbackSound=GameUiFeedback.Sound.Back;gridDismiss.KeepBrightnessOnPress=true;
            bool consumed=false;
            dismiss.BindBack(owner,()=>Dismiss(owner.Token));
            gridDismiss.BindBack(owner,()=>Dismiss(owner.Token));

            async System.Threading.Tasks.Task Dismiss(System.Threading.CancellationToken token)
            {
                if(consumed)return;consumed=true;
                await view.SetVisibleAsync(false);
                if(mine!=generation||owner.Token.IsCancellationRequested)return;
                owner.Dispose();close();
            }

            void ShowItem(Item item,Image frame,Image icon,BindingScope reuse)
            {
                if(item.BindInspection!=null || (data.ItemTooltip&&!string.IsNullOrEmpty(item.Name)))
                {
                    var target=icon.enabled||item.BindInspection!=null?icon:frame;
                    bool original=target.raycastTarget;
                    target.raycastTarget=true;
                    owner.Add(()=>{if(target)target.raycastTarget=original;});
                    if(item.BindInspection!=null)item.BindInspection(owner,icon.rectTransform);
                    else HoldTooltipBinding.BindItem(owner,target.gameObject,target.rectTransform,data.ItemTooltip,
                        item.Icon,item.Kind,item.Name,item.Description,item.Footer,frame.sprite);
                }
                if(!item.Frame||item.HasMaterialFrame)
                    RewardNotice.FitMaterialFrame(frame.rectTransform,icon.rectTransform,reuse);
            }

            void Set(string key,string value)
            {
                var label=map.Require<GameText>(key);label.richText=false;label.text=value??"";
                label.gameObject.SetActive(!string.IsNullOrEmpty(value));
            }
        }

        static void Icon(Image image,Sprite sprite){image.sprite=sprite;image.enabled=sprite;}
    }
}
