using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Skeletons;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // Source portrait skeleton evaluated directly beside UGUI. There is no enlarged face icon,
    // texture copy, private camera or render target. Source textures remain owned by the scene.
    internal sealed class DungeonMonsterPortrait : IDisposable
    {
        readonly RectTransform root,hud;
        readonly BattleMonsterAssets art;
        readonly Dictionary<string,ISkeletonPlayer> players=new Dictionary<string,ISkeletonPlayer>(StringComparer.Ordinal);
        readonly Canvas details,owner;
        readonly bool addedDetails;
        readonly bool oldOverride;
        readonly int oldOrder;
        ISkeletonPlayer current;
        bool visible;
        float entering;
        internal DungeonMonsterPortrait(BindingMap map,BattleMonsterAssets art)
        {
            if(!art)throw new ArgumentNullException(nameof(art));this.art=art;hud=(RectTransform)map.transform;
            root=new GameObject("DungeonNpcPortrait",typeof(RectTransform)).GetComponent<RectTransform>();root.SetParent(hud,false);
            root.anchorMin=root.anchorMax=root.pivot=Vector2.zero;root.anchoredPosition=new Vector2(30,30);root.sizeDelta=new Vector2(335,330);
            owner=map.GetComponentInParent<Canvas>();
            var group=map.Require<UnityEngine.UI.Image>("activePortrait").transform.parent;
            details=group.GetComponent<Canvas>();addedDetails=!details;
            if(!details)details=group.gameObject.AddComponent<Canvas>();
            oldOverride=details.overrideSorting;oldOrder=details.sortingOrder;
            details.overrideSorting=true;details.sortingLayerID=owner.sortingLayerID;details.sortingOrder=owner.sortingOrder+2;
        }
        internal bool Show(string id)
        {
            var entry=art.entries.SingleOrDefault(value=>value.id==id);
            if(entry==null){current?.Root.SetActive(false);current=null;return false;}
            if(!players.TryGetValue(id,out var player))
            {
                var source=entry.portrait??throw new InvalidOperationException("A registered monster has no original portrait: "+id);
                var pages=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
                for(int i=0;i<source.pageNames.Length;i++)pages.Add(source.pageNames[i],source.pages[i]);
                player=new SkeletonPlayerFactory().Create(new SkeletonPlayerSource(source.document.text,source.atlas.text,pages,source.premultipliedAlpha,source.scale,source.materialTemplate),root);
                if(!string.IsNullOrEmpty(entry.skin)&&player.Skins.Contains(entry.skin))player.SetSkin(entry.skin);
                player.Play("idle",true);player.Tick(0);
                var bounds=player.Root.GetComponent<MeshFilter>().sharedMesh.bounds;
                if(bounds.size.x<=0||bounds.size.y<=0){player.Dispose();throw new InvalidOperationException("The source monster portrait has no geometry: "+id);}
                float scale=Mathf.Min(root.rect.width/bounds.size.x,root.rect.height/bounds.size.y);
                player.Root.transform.localScale=Vector3.one*scale;
                player.Root.transform.localPosition=new Vector3(-bounds.min.x*scale,-bounds.min.y*scale,-.2f);
                var renderer=player.Root.GetComponent<MeshRenderer>();renderer.sortingLayerID=owner.sortingLayerID;renderer.sortingOrder=owner.sortingOrder+1;
                players.Add(id,player);player.Root.SetActive(false);
            }
            if(current!=player){current?.Root.SetActive(false);current=player;entering=0;}
            current.Root.SetActive(visible);return true;
        }
        internal void SetVisible(bool value){visible=value;if(current!=null)current.Root.SetActive(value);}
        internal void Tick(float delta)
        {
            if(current==null||!visible)return;
            current.Tick(Mathf.Max(0,delta));entering=Mathf.Min(.17f,entering+delta);
            root.anchoredPosition=new Vector2(30-60*(1-Mathf.SmoothStep(0,1,entering/.17f)),30);
            float fit=Mathf.Min(hud.rect.width/1920f,hud.rect.height/1080f);root.localScale=Vector3.one*fit;
        }
        public void Dispose()
        {
            foreach(var player in players.Values){player.Root.SetActive(false);player.Dispose();}players.Clear();
            if(details){if(addedDetails)UnityEngine.Object.Destroy(details);else{details.overrideSorting=oldOverride;details.sortingOrder=oldOrder;}}
            if(root){root.gameObject.SetActive(false);UnityEngine.Object.Destroy(root.gameObject);}
        }
    }
}
