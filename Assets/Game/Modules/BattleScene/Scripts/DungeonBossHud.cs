using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    // hpbar_boss.csb coordinates are authored in 1280x720. The container owns the fit;
    // each fixed child has a centre anchor and an explicit source size/position.
    internal sealed class DungeonBossHud : IDisposable
    {
        readonly RectTransform parent,root;
        readonly Image fill,damage,face,element,role;
        readonly BattleStatusIcons statuses;
        readonly DungeonWaveArt waveArt;
        readonly Image[] chargeBase=new Image[3],chargeEnd=new Image[3];
        readonly Image[][] chargeFills={new Image[4],new Image[4],new Image[4]};
        readonly int[] displayedSkillSlots=new int[3];
        readonly GameText name,level;
        readonly Image[] icons=new Image[3];
        readonly GameLongPress[] holds=new GameLongPress[3];
        readonly BattleMonsterAssets monsters;
        readonly Func<string,string> label;
        BattleUnitSnapshot unit;
        BattleMonsterArt cachedArt;
        string cachedForm;
        BattleMonsterSkill[] ordered=Array.Empty<BattleMonsterSkill>();

        internal DungeonBossHud(BindingMap hud,DungeonWaveArt art,BattleMonsterAssets monsters,
            IReadOnlyDictionary<string,Sprite> sprites,BattleStatusArt statusArt,Func<string,string> label,
            Action<BattleStatusSnapshot,Image> inspectStatus,Action<BattleUnitSnapshot,int,Image> inspect)
        {
            parent=(RectTransform)hud.transform;this.monsters=monsters;this.label=label;waveArt=art;
            root=Rect(parent,"DungeonBossHud",Vector2.zero,new Vector2(1280,720));
            Image Image(string id,Sprite sprite,Vector2 position,Vector2 size)
            {var image=Rect(root,id,position,size).gameObject.AddComponent<Image>();image.sprite=sprite;image.raycastTarget=false;return image;}
            // counterRule already references the same solid _white.png from the source layout.
            var background=Image("BossHealthBackground",art.counterRule,new Vector2(-66,313),new Vector2(557,22));
            // Use the dungeon's shared SourceOverlay for the authored sRGB black coverage.
            background.material=art.counterInk;
            background.color=new Color32(0,0,0,127);
            damage=Image("BossHealthTrail",art.healthTrail,new Vector2(-72,314),new Vector2(540,16));
            // The recording keeps a warm edge on game_hud_bar_hp_red, unlike the flat CSB tint.
            damage.color=new Color32(255,144,0,255);
            damage.type=UnityEngine.UI.Image.Type.Filled;damage.fillMethod=UnityEngine.UI.Image.FillMethod.Horizontal;
            fill=Image("BossHealthFill",art.healthFill,new Vector2(-72,314),new Vector2(540,16));
            fill.type=UnityEngine.UI.Image.Type.Filled;fill.fillMethod=UnityEngine.UI.Image.FillMethod.Horizontal;
            Image("BossHealthBorder",art.bossHealthBase,new Vector2(-65,313),new Vector2(570,35)).type=UnityEngine.UI.Image.Type.Sliced;
            var marks=Rect(root,"BossHealthMarks",new Vector2(-72,314),new Vector2(540,16)).gameObject.AddComponent<BattleHealthSegments>();
            marks.SourceSprite=art.healthSplit;marks.material=art.counterInk;marks.UseBossSections();marks.raycastTarget=false;
            face=Image("BossFace",null,new Vector2(254.1f,307.9f),new Vector2(100.8f,100.8f));
            Image("BossFaceRing",sprites.GetValueOrDefault("_hero_s_frame_ally"),new Vector2(255,307),new Vector2(113.4f,113.4f));
            // Cocos child positions are measured from n_boss's 126px lower-left.
            // Convert that parent domain before applying n_face's .9 scale.
            Image("BossDecoration",art.bossHealthFrame,new Vector2(259.5f,295.3f),new Vector2(135.6f,116.8f));
            name=Text("BossName",hud.Require<GameText>("wave"),new Vector2(-248.075f,343),new Vector2(161.85f,35),20);
            name.alignment=TextAlignmentOptions.Left;
            Image("BossLevelTag",art.levelTag,new Vector2(145.05f,341.5f),new Vector2(30.1f,21));
            // The prefix ends at 160.1 and the portrait ring starts at 198.3.
            // Three level glyphs occupy 37.1 units. Keep the first digit beside Lv.
            level=Text("BossLevel",hud.Require<GameText>("wave"),new Vector2(179.5f,341.5f),new Vector2(38,21),21);
            level.alignment=TextAlignmentOptions.MidlineLeft;
            if(art.levelFont){level.font=art.levelFont;level.fontSharedMaterial=art.levelFont.material;level.color=Color.white;}
            element=Image("BossElement",null,new Vector2(76,343),new Vector2(34,34));
            role=Image("BossRole",null,new Vector2(110,342),new Vector2(29.9f,29.9f));
            var statusFrame=Rect(root,"BossStatuses",new Vector2(-331.1f,249.3f),new Vector2(95.5556f,0));statusFrame.pivot=Vector2.zero;
            statuses=new BattleStatusIcons(statusFrame,statusArt,12,inspectStatus,maximumColumns:12);
            for(int i=0;i<3;i++)
            {
                int slot=i;
                // n_skills is laid out from the right. Only its skill sprites inherit .7,
                // the separate n_cool children keep their 60x15 source size.
                float skillX=58+i*54;
                icons[i]=Image("BossSkill"+(i+1),null,new Vector2(skillX,281),new Vector2(56.7f,58.8f));
                icons[i].raycastTarget=true;holds[i]=icons[i].gameObject.AddComponent<GameLongPress>();
                holds[i].Held=()=>{if(unit!=null)inspect(unit,displayedSkillSlots[slot],icons[slot]);};
                var chargePosition=new Vector2(skillX+2,260);
                var chargeSize=new Vector2(60,15);
                chargeBase[i]=Image("BossChargeBase"+(i+1),null,chargePosition,chargeSize);
                for(int part=0;part<4;part++)chargeFills[i][part]=Image("ChargeFill"+(i+1)+(part+1),null,chargePosition,chargeSize);
                chargeEnd[i]=Image("BossChargeEnd"+(i+1),art.chargeEnd,chargePosition,chargeSize);
            }
            root.gameObject.SetActive(false);
            GameText Text(string id,GameText template,Vector2 position,Vector2 size,float fontSize)
            {
                var text=Rect(root,id,position,size).gameObject.AddComponent<GameText>();
                text.font=template.font;text.fontSharedMaterial=template.fontSharedMaterial;text.fontSize=fontSize;
                text.raycastTarget=false;text.enableWordWrapping=false;return text;
            }
        }
        static RectTransform Rect(Transform parent,string id,Vector2 position,Vector2 size)
        {
            var rect=new GameObject(id,typeof(RectTransform)).GetComponent<RectTransform>();rect.SetParent(parent,false);
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.anchoredPosition=position;rect.sizeDelta=size;return rect;
        }
        /// <summary>显示首领血条和技能，首次绑定首领或形态时立即初始化冷却条。</summary>
        /// <param name="boss">当前表现队列中的首领快照，空值表示当前无首领。</param>
        /// <param name="sprites">属性和职业等公共图标表。</param>
        /// <param name="health">当前表现生命值。</param>
        /// <param name="maximum">当前表现生命上限。</param>
        /// <param name="presentedStatuses">已播到的首领状态。</param>
        /// <param name="visible">当前演出是否允许显示首领面板。</param>
        /// <param name="lossEnd">失血残条的末端比例。</param>
        /// <param name="updateSkills">是否允许刷新已绑定技能的冷却，行动演出中保留已显示的进度。</param>
        /// <returns>void，无返回值，更新首领面板。</returns>
        internal void Show(BattleUnitSnapshot boss,IReadOnlyDictionary<string,Sprite> sprites,long health,int maximum,
            IReadOnlyList<BattleStatusSnapshot> presentedStatuses,bool visible,float lossEnd,bool updateSkills)
        {
            if(unit?.InstanceId!=boss?.InstanceId)cachedArt=null;
            unit=boss;root.gameObject.SetActive(visible && boss!=null);if(!root.gameObject.activeSelf)return;
            root.localScale=Vector3.one*Mathf.Min(parent.rect.width/1280f,parent.rect.height/720f);
            var art=monsters.entries.Single(row=>row.id==boss.DefinitionId);
            name.text=label(boss.NameKey);level.text=boss.Level.ToString(System.Globalization.CultureInfo.InvariantCulture);face.sprite=art.face;
            int elementIndex=(int)boss.Element;
            element.sprite=waveArt.bossElements!=null && (uint)elementIndex<(uint)waveArt.bossElements.Length
                ?waveArt.bossElements[elementIndex]:sprites.GetValueOrDefault("cm_icon_prom"+boss.Element.ToString().ToLowerInvariant());
            role.sprite=sprites.GetValueOrDefault("cm_icon_role_"+(art.role=="soul_weaver"?"manauser":art.role=="thief"?"assassin":art.role));role.enabled=role.sprite;
            fill.fillAmount=maximum>0?Mathf.Clamp01(health/(float)maximum):0;
            damage.fillAmount=Mathf.Max(fill.fillAmount,lossEnd);
            statuses.Reconcile(presentedStatuses);
            if(cachedArt!=art||cachedForm!=boss.Form.Id)
            {
                // 首领可能进场即施法，首次必须清掉空贴图并显示入场冷却，之后才能冻结进度。
                updateSkills=true;
                cachedArt=art;cachedForm=boss.Form.Id;
                ordered=art.skills.Where(skill=>boss.Form.SkillIds.Contains(skill.id)).OrderBy(skill=>!skill.passive).ThenBy(skill=>skill.slot).ToArray();
                for(int i=0;i<3;i++)displayedSkillSlots[i]=i<ordered.Length?boss.Form.SkillIds.ToList().IndexOf(ordered[i].id):0;
            }
            for(int i=0;i<3;i++)
            {
                var skill=i<ordered.Length?ordered[i]:null;
                icons[i].sprite=skill?.icon;icons[i].gameObject.SetActive(skill?.icon);
                if(!updateSkills)continue;
                int remaining=skill==null?0:boss.GetCooldown(skill.id);
                var row=skill==null||skill.cooldownTurns<2?null:waveArt.skillCharges.FirstOrDefault(value=>value.turns==skill.cooldownTurns);
                bool show=skill?.icon && row?.background;
                chargeBase[i].sprite=row?.background;chargeBase[i].gameObject.SetActive(show);
                int completed=row==null?0:Mathf.Clamp(row.turns-remaining,0,row.turns);
                for(int part=0;part<4;part++)
                {
                    chargeFills[i][part].sprite=row!=null&&part<row.fills.Length?row.fills[part]:null;
                    chargeFills[i][part].gameObject.SetActive(show&&part<completed&&chargeFills[i][part].sprite);
                }
                chargeEnd[i].gameObject.SetActive(show&&remaining==0&&chargeEnd[i].sprite);
            }
        }
        public void Dispose()
        {
            statuses.Dispose();foreach(var hold in holds)if(hold)hold.Held=null;
            if(root){root.gameObject.SetActive(false);UnityEngine.Object.Destroy(root.gameObject);}
        }
    }
}
