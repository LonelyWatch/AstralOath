using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed class DungeonWaveHud : IDisposable
    {
        readonly GameObject root,plate;
        readonly bool plateVisible;
        readonly GameText counter;
        readonly Vector2 anchorMin,anchorMax,position,size;
        readonly float fontSize;
        readonly TextAlignmentOptions alignment;
        readonly TMP_FontAsset font;
        readonly Material material;
        readonly Color color;
        // game_hud_minimap.csb: clip_node scale .7 inside a 224 x 130 panel.
        const float MapScale=.7f*1.5f,MapHeight=130f*1.5f,Tile=40f*MapScale;
        // show_pivot and hide_pivot are 130.74 source pixels apart.
        const float StripDrop=130.74f*1.5f;
        static readonly Vector2 CounterPosition=new Vector2(274.5f,-30);
        static readonly Vector2 MapCenter=new Vector2(168,-MapHeight/2),Step=new Vector2(1,1)*(Tile/Mathf.Sqrt(2f));
        readonly RectTransform owner,map,track;
        readonly Image background,battle,boss,dot;
        readonly Image[] tiles=new Image[BattleWaveDefinition.MaximumWaves+1];
        readonly DungeonWaveArt art;
        readonly CanvasGroup stripGroup,waveGroup;
        readonly bool priorIgnore,priorBlocks;
        readonly float priorAlpha;
        int waveIndex,waveCount;
        bool bossWave,travelling,entry;
        float lastProgress=-1;

        internal DungeonWaveHud(BindingMap hud,DungeonWaveArt art)
        {
            var parent=(RectTransform)hud.transform.Find(NodeLabel.Path("Top Bar"));
            if(!parent||!art||!art.topBackdrop||!art.waveSwords||!art.lootIcon)
                throw new InvalidOperationException("Dungeon counters require the top bar, backdrop, wave and loot icons.");
            // Signed pre-minimap scenes contain only the three original counter sprites.
            // Never mix an archive with current project art or silently accept a partial new set.
            bool compact=art.topBackdrop.name=="TopBackdrop" && art.waveSwords.name=="WaveSwords" &&
                !art.skillBanner&&!art.counterRule&&!art.counterFont&&!art.counterInk&&
                !art.mapNow&&!art.mapLight&&!art.mapStart&&!art.mapRoad&&!art.mapEnd&&
                !art.mapAhead&&!art.mapGoal&&!art.mapBattle&&!art.mapBoss&&!art.mapDot;
            if(!compact)
            {
                if(!art.skillBanner||!art.counterRule||!art.counterFont||!art.counterInk)
                    throw new InvalidOperationException("Incomplete dungeon minimap style. Check the banner, rule, number font and material together.");
                if(!art.mapNow||!art.mapLight||!art.mapStart||!art.mapRoad||!art.mapEnd||!art.mapAhead||!art.mapGoal||!art.mapBattle||!art.mapBoss||!art.mapDot)
                    throw new InvalidOperationException("Dungeon travel requires the minimap tiles, markers and light.");
            }
            // Pre-minimap scenes already ship a white epic7num atlas with the HP ratio.
            // Level digits have orange baked into their texture and cannot be tinted white.
            var digits=compact?hud.Require<GameText>("activeHp").font:art.counterFont;
            if(!digits||!digits.HasCharacter('/'))throw new InvalidOperationException("The dungeon counter font must contain '/'.");
            this.art=art;
            counter=hud.Require<GameText>("wave");var rect=counter.rectTransform;
            anchorMin=rect.anchorMin;anchorMax=rect.anchorMax;position=rect.anchoredPosition;size=rect.sizeDelta;
            fontSize=counter.fontSize;alignment=counter.alignment;font=counter.font;material=counter.fontSharedMaterial;color=counter.color;
            plate=parent.Find(NodeLabel.Path("Wave Plate"))?.gameObject;
            if(plate){plateVisible=plate.activeSelf;plate.SetActive(false);}
            // game_hud_minimap.csb keeps just the bottom 224 x 40 strip on screen.
            // Preserve its gradient by revealing that part of the original 224 x 170 image.
            owner=Rect(parent,"DungeonWaveHud",Vector2.zero,new Vector2(336,60));
            owner.pivot=Vector2.up;owner.SetAsFirstSibling();root=owner.gameObject;
            stripGroup=root.AddComponent<CanvasGroup>();stripGroup.blocksRaycasts=false;
            // The shared wave label owns this gate until the HUD itself is destroyed.
            // A replacement binding can start in the same frame as the previous Dispose.
            waveGroup=counter.TryGetComponent<CanvasGroup>(out var gate)
                ?gate:counter.gameObject.AddComponent<CanvasGroup>();
            priorIgnore=waveGroup.ignoreParentGroups;priorBlocks=waveGroup.blocksRaycasts;priorAlpha=waveGroup.alpha;
            waveGroup.blocksRaycasts=false;waveGroup.alpha=1f;waveGroup.ignoreParentGroups=false;
            Image Picture(string name,Sprite sprite,Vector2 at,Vector2 bounds)=>Icon(owner,name,sprite,at,bounds);
            background=Picture("CounterBackdrop",art.topBackdrop,new Vector2(168,67.5f),new Vector2(336,255));
            if(compact)
            {
                background.rectTransform.anchoredPosition=new Vector2(160,-33);
                background.rectTransform.sizeDelta=new Vector2(380,70);
            }
            else
            {
                background.material=art.counterInk;
                background.type=Image.Type.Filled;background.fillMethod=Image.FillMethod.Vertical;
                background.fillOrigin=(int)Image.OriginVertical.Bottom;background.fillAmount=40f/170f;
                background.color=new Color32(0,0,0,215);
                var rule=new Color(0f,0f,0f,QualitySettings.activeColorSpace==ColorSpace.Linear?1f-Mathf.GammaToLinearSpace(.8f):.2f);
                Picture("TopRule",art.counterRule,new Vector2(168,-.75f),new Vector2(336,1.5f)).color=rule;
                Picture("Divider",art.counterRule,new Vector2(168.75f,-30.75f),new Vector2(1.5f,58.5f)).color=rule;
            }
            Picture("WaveSwords",art.waveSwords,new Vector2(226.5f,-30),new Vector2(43.5f,42));
            Picture("LootIcon",art.lootIcon,new Vector2(67.5f,-28.5f),new Vector2(51,52.5f)*.83f);
            var count=Rect(owner,"LootCount",new Vector2(109.815f,CounterPosition.y),new Vector2(60,48)).gameObject.AddComponent<GameText>();
            count.raycastTarget=false;
            // This project awards only the terminal receipt. It has no fabricated intermediate drops.
            count.text="0";
            rect.anchorMin=rect.anchorMax=Vector2.up;rect.anchoredPosition=CounterPosition;rect.sizeDelta=new Vector2(compact?110:92,48);
            foreach(var label in new[]{count,counter})
            {
                label.font=digits;label.fontSharedMaterial=digits.material;label.color=Color.white;
                // The 50-point bitmap's 29-pixel zero is 27 pixels high at 1320p.
                label.fontSize=compact?38f:24f*.85f*1.5f;label.alignment=TextAlignmentOptions.Midline;
            }
            if(compact)return;
            map=Rect(owner,"TravelMap",new Vector2(168,MapHeight/2),new Vector2(336,MapHeight));
            map.gameObject.SetActive(false);map.gameObject.AddComponent<RectMask2D>();
            track=Rect(map,"MapTrack",MapCenter,Vector2.zero);
            var cell=Vector2.one*Tile;
            Image Marker(string name,Sprite sprite,Vector2 bounds)=>Icon(map,name,sprite,MapCenter,bounds,art.counterInk);
            dot=Marker("MapDot",art.mapDot,cell);
            battle=Marker("MapBattle",art.mapBattle,cell*.75f);
            boss=Marker("MapBoss",art.mapBoss,cell*.75f);
            Marker("MapNow",art.mapNow,new Vector2(56,56)*MapScale);
            var light=Marker("MapLight",art.mapLight,new Vector2(103,88)*MapScale).rectTransform;
            // The 103 x 88 source points down. Its white pin is centred 11 px from the top.
            light.pivot=new Vector2(.5f,1f-11f/88f);light.localRotation=Quaternion.Euler(0,0,135);
        }
        static Image Icon(Transform parent,string name,Sprite sprite,Vector2 at,Vector2 bounds,Material ink=null)
        {
            var image=Rect(parent,name,at,bounds).gameObject.AddComponent<Image>();
            image.sprite=sprite;image.raycastTarget=false;
            if(ink)image.material=ink;
            return image;
        }
        internal void SetRoute(int index,int count,bool isBoss)
        {
            if(!map)return;
            if(waveIndex==index && waveCount==count && bossWave==isBoss)return;
            waveIndex=index;waveCount=count;bossWave=isBoss;lastProgress=-1;
            for(int i=0;i<tiles.Length;i++)
            {
                if(i>count){if(tiles[i])tiles[i].gameObject.SetActive(false);continue;}
                var sprite=i==0?art.mapStart:i<index?art.mapRoad:i==count?art.mapGoal:art.mapAhead;
                if(!tiles[i])
                {
                    var tile=Icon(track,"MapTile"+i,sprite,Step*i,Vector2.one*Tile,art.counterInk);
                    tile.rectTransform.localRotation=Quaternion.Euler(0,0,45);
                    tiles[i]=tile;
                }
                else{tiles[i].sprite=sprite;tiles[i].gameObject.SetActive(true);}
            }
            dot.gameObject.SetActive(index>1);
        }
        internal void SetTravel(float progress,bool arrival)
        {
            if(!map)return;
            bool show=progress>=0 && waveIndex>0;
            if(travelling!=show)
            {
                travelling=show;
                map.gameObject.SetActive(show);
                background.fillAmount=show?1f:40f/170f;
                owner.anchoredPosition=show?Vector2.down*StripDrop:Vector2.zero;
                counter.rectTransform.anchoredPosition=owner.anchoredPosition+CounterPosition;
                lastProgress=-1;
            }
            if(entry!=(show&&arrival))
            {
                entry=show&&arrival;
                stripGroup.ignoreParentGroups=waveGroup.ignoreParentGroups=entry;
                lastProgress=-1;
            }
            if(!show || lastProgress==progress)return;
            // Keep the pin fixed. Only the track and its events scroll beneath it.
            var origin=MapCenter-Step*(waveIndex-1+progress);
            track.anchoredPosition=origin;dot.rectTransform.anchoredPosition=origin;
            var target=bossWave?boss:battle;
            target.rectTransform.anchoredPosition=MapCenter+Step*(1f-progress);
            if(lastProgress<0 || (progress>0)!=(lastProgress>0) || (progress>=1)!=(lastProgress>=1))
            {
                bool idle=entry&&progress==0;
                battle.gameObject.SetActive(!idle&&!bossWave);
                boss.gameObject.SetActive(!idle&&bossWave);
                tiles[0].sprite=idle?art.mapGoal:art.mapStart;
                tiles[0].rectTransform.localRotation=Quaternion.Euler(0,0,idle?225:45);
                tiles[waveIndex].sprite=waveIndex==waveCount
                    ?(progress>=1?art.mapEnd:art.mapGoal):(progress>=1?art.mapRoad:art.mapAhead);
            }
            lastProgress=progress;
        }
        static RectTransform Rect(Transform parent,string id,Vector2 position,Vector2 size)
        {
            var rect=new GameObject(id,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);rect.gameObject.layer=parent.gameObject.layer;rect.anchorMin=rect.anchorMax=Vector2.up;
            rect.anchoredPosition=position;rect.sizeDelta=size;return rect;
        }
        public void Dispose()
        {
            if(waveGroup)
            {
                waveGroup.ignoreParentGroups=priorIgnore;waveGroup.blocksRaycasts=priorBlocks;waveGroup.alpha=priorAlpha;
            }
            if(counter)
            {
                var rect=counter.rectTransform;rect.anchorMin=anchorMin;rect.anchorMax=anchorMax;rect.anchoredPosition=position;rect.sizeDelta=size;
                counter.font=font;counter.fontSharedMaterial=material;counter.color=color;counter.fontSize=fontSize;counter.alignment=alignment;
            }
            if(plate)plate.SetActive(plateVisible);
            if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}
        }
    }
}
