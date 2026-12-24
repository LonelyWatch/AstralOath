using System;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    [Serializable]
    public sealed class AttendanceReward
    {
        public int day, quantity, rarity;
        public string itemId, name, icon, description;
    }

    [Serializable]
    public sealed class AttendanceCalendar
    {
        public int cycle, claimedDays, consecutiveDays;
        public string serviceDay;
        public bool canClaim;
        public AttendanceReward[] rewards;
    }

    public sealed class MerurinAttendance : UIPanelBase
    {
        public const string Address = "home/merurin-attendance";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;
        private GameObject calendarLayoutRoot;
        private Vector2 calendarLayoutSize;
        // 在窗口尺寸变动时重排签到格并同步领取光效。无参数。返回 void，保留原有字号与 16:9 布局比例。
        internal void FitCalendarLayout()
        {
            if(!Root)return;
            var paper=(RectTransform)Bindings.Require<BindingMap>("day1").transform.parent;
            var composition=(RectTransform)paper.parent;var size=composition.rect.size;
            if(size.x<=0||size.y<=0||(calendarLayoutRoot==Root&&calendarLayoutSize==size))return;
            void Region(RectTransform r,float left,float top,float width,float height)
            {
                var owner=((RectTransform)r.parent).rect.size;float right=left+width,bottom=1-top-height,upper=1-top;
                var span=new Vector2(right-left,upper-bottom);r.anchorMin=r.anchorMax=Vector2.one*.5f;
                r.sizeDelta=Vector2.Scale(owner,span);r.anchoredPosition=Vector2.Scale(owner,new Vector2(left,bottom)+Vector2.Scale(span,r.pivot)-Vector2.one*.5f);
            }
            RectTransform Child(Transform p,string name)=>(RectTransform)p.Find(global::AstralOath.Client.Core.NodeLabel.Path(name));
            Region(Bindings.Require<RawImage>("portrait").rectTransform,.385f,-.082f,.904f,1.61f);
            Region(Child(composition,"Courier lower shade"),.523f,.578f,.737f,.719f);
            Region(paper,21f/1280f,18f/720f,860f/1280f,691f/720f);
            Region(Child(paper,"Title"),.07f,.027f,.86f,.101f);
            Region(Child(paper,"Daily rule"),.08f,.122f,.84f,.038f);
            for(int i=0;i<28;i++)Region((RectTransform)Bindings.Require<BindingMap>("day"+(i+1)).transform,.053f+(i%7)*112f/860f,.198f+(i/7)*130f/691f,.106f,.172f);
            Region(Child(composition,"Summary separator"),.737f,.805f,.207f,.014f);
            Region(Bindings.Require<GameText>("streak").rectTransform,.70f,.748f,.28f,.061f);
            Region(Bindings.Require<GameText>("collected").rectTransform,.70f,.805f,.28f,.061f);
            Region((RectTransform)Bindings.Require<GameButton>("confirm").transform,939f/1280f,633f/720f,271f/1280f,71f/720f);
            var light=Bindings.Require<MerurinClaimEffect>("claimEffect");
            if(light.enabled)light.SetVerticesDirty();
            calendarLayoutRoot=Root;calendarLayoutSize=size;
        }
        public override void Validate()
        {
            Bindings.Require<RawImage>("portrait");
            Bindings.Require<GameButton>("confirm");
            Bindings.Require<BindingMap>("itemTooltip");
            for (int i = 1; i <= 28; i++) Bindings.Require<BindingMap>("day" + i);
        }
    }
}
