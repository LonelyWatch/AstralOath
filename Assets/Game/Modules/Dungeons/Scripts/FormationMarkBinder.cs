using System;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    // 副本与普通竞技场共用副本配队的原生刻印弹板，实际写入由组合层注入。
    public sealed class FormationMarkBinder
    {
        readonly BindingScope scope;
        readonly DungeonUiServices services;
        readonly ILocaleService locale;
        readonly BindingMap panel, question;
        readonly Action<string,int> setPower;
        readonly Action close;
        TaskCompletionSource<bool> answer;
        bool busy;

        // panel 和 questionTemplate 为 BindingMap 刻印弹板及通用确认模板，scope 为 BindingScope 本次弹窗，
        // services 为 DungeonUiServices 读写与头像接口，locale 为 ILocaleService 文案，
        // setPower 为 Action<string,int> 刷新实例战力，close 为 Action 关闭弹板。构造函数无返回值。
        public FormationMarkBinder(BindingMap panel,BindingMap questionTemplate,BindingScope scope,
            DungeonUiServices services,ILocaleService locale,Action<string,int> setPower,Action close)
        {
            this.panel=panel;
            question=questionTemplate;
            this.scope=scope;
            this.services=services;
            this.locale=locale;
            this.setPower=setPower;
            this.close=close;
        }

        // slots 为 string[] 本次打开时的四个实例编号，heroes 为 DungeonHeroDto[] 当前名册。返回 void。
        public void Open(string[] slots,DungeonHeroDto[] heroes)
        {
            panel.gameObject.SetActive(true);
            panel.transform.SetAsLastSibling();
            scope.Add(()=>{if(panel)panel.gameObject.SetActive(false);});
            Raise(panel,1);
            panel.Require<GameText>("title").text=locale.Resolve("dungeon.formationEffects");
            panel.Require<GameText>("description").text=locale.Resolve("dungeon.formationExplanation");
            panel.Require<GameText>("closeHint").text=locale.Resolve("dungeon.tapClose");
            panel.Require<GameButton>("close").BindForWindow(scope,Back);
            for(int i=0;i<4;i++)
            {
                var hero=i<slots.Length&&!string.IsNullOrEmpty(slots[i])?heroes.FirstOrDefault(h=>h.instanceId==slots[i]):null;
                var avatar=panel.Require<BindingMap>("hero"+i);
                var plate=panel.Require<GameObject>("modePanel"+i);
                var caption=panel.Require<GameText>("effect"+i);
                avatar.gameObject.SetActive(hero!=null);
                plate.SetActive(hero!=null);
                caption.text="";
                if(hero==null)continue;
                var face=avatar.Require<Image>("face");
                DungeonUiBits.Sprite(face,hero.face?hero.face:hero.card);
                if(services.BindAvatar!=null)_=LoadFace(hero,face);
                plate.GetComponent<GameButton>().KeepBrightnessWhenDisabled=true;
                var release=panel.Require<Image>("mode"+i);
                var focus=plate.transform.Find("Focus").GetComponent<Image>();
                DungeonUiBits.Sprite(release,hero.imprintFormation);
                caption.enableWordWrapping=false;
                caption.fontSizeMax=27;
                caption.fontSizeMin=16;
                caption.enableAutoSizing=true;
                int slot=i;
                BindMode(release,false);
                BindMode(focus,true);
                Paint(i,hero);

                // image 为 Image 原有图标，self 为 bool 指定下半区域的自身刻印。返回 void，点击区延伸至相邻图标中线。
                void BindMode(Image image,bool self)
                {
                    var button=image.GetComponent<GameButton>();
                    if(!button)button=image.gameObject.AddComponent<GameButton>();
                    button.targetGraphic=image;
                    button.KeepBrightnessWhenDisabled=true;
                    image.raycastTarget=true;
                    var rect=image.rectTransform;
                    var bounds=((RectTransform)plate.transform).rect;
                    float half=rect.rect.height*.5f;
                    float y=rect.anchoredPosition.y;
                    float inset=(rect.rect.width-bounds.width)*.5f;
                    image.raycastPadding=new Vector4(inset,(self?bounds.yMin:0)-y+half,inset,y+half-(self?0:bounds.yMax));
                    // 无参数。返回 bool，只有已开启刻印且模式有变化时允许提交。
                    bool CanSelect()=>hero.imprintRank>0&&services.ApplyImprint!=null&&hero.imprintSelf!=self;
                    button.interactable=CanSelect();
                    button.Bind(scope,_=>Select(slot,hero,self),CanSelect);
                }
            }
        }

        // 无参数，返回 void。取消解锁时只关闭确认框，写请求未结束前不销毁已提交操作的所有者。
        public void Back()
        {
            if(answer!=null)answer.TrySetResult(false);
            else if(!busy)close();
        }

        // map 为 BindingMap 弹板，offset 为 int 相对根画布的层级。返回 void，保持标题栏位于遮罩之下。
        static void Raise(BindingMap map,int offset)
        {
            var parent=map.transform.parent.GetComponentInParent<Canvas>();
            if(!parent)return;
            var canvas=map.GetComponent<Canvas>();
            if(!canvas)canvas=map.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting=true;
            canvas.sortingLayerID=parent.sortingLayerID;
            canvas.sortingOrder=parent.sortingOrder+offset;
            canvas.worldCamera=parent.worldCamera;
            if(!map.GetComponent<GraphicRaycaster>())map.gameObject.AddComponent<GraphicRaycaster>();
        }

        // hero 为 DungeonHeroDto 英雄，face 为 Image 头像。返回 Task，加载随本层结束取消。
        async Task LoadFace(DungeonHeroDto hero,Image face)
        {
            try{await services.BindAvatar(hero,face,scope);}
            catch(OperationCanceledException)when(scope.Token.IsCancellationRequested){}
            catch(Exception error){if(!scope.Token.IsCancellationRequested)Debug.LogException(error);}
        }

        // slot 为 int 阵位，hero 为 DungeonHeroDto 当前生效数据。返回 void，按已确认状态着色。
        void Paint(int slot,DungeonHeroDto hero)
        {
            var release=panel.Require<Image>("mode"+slot);
            var focus=release.transform.parent.Find("Focus").GetComponent<Image>();
            var muted=new Color32(190,190,190,255);
            release.color=hero.formationEffect!=null&&!hero.imprintSelf?Color.white:(Color)muted;
            focus.color=hero.formationEffect!=null&&hero.imprintSelf?Color.white:(Color)muted;
            bool canChange=hero.imprintRank>0&&services.ApplyImprint!=null;
            release.GetComponent<GameButton>().interactable=canChange&&hero.imprintSelf;
            focus.GetComponent<GameButton>().interactable=canChange&&!hero.imprintSelf;
            panel.Require<GameText>("effect"+slot).text=hero.formationEffect??locale.Resolve("dungeon.effectUnavailable");
        }

        // slot 为 int 阵位，hero 为 DungeonHeroDto 英雄，self 为 bool 目标模式。返回 Task，收到权威名册后同步图标和战力。
        async Task Select(int slot,DungeonHeroDto hero,bool self)
        {
            if(busy||hero.imprintRank<=0||hero.imprintSelf==self||services.ApplyImprint==null)return;
            busy=true;
            var hint=panel.Require<GameText>("description");
            hint.text=locale.Resolve("dungeon.formationExplanation");
            try
            {
                if(self&&!hero.imprintUnlocked)
                {
                    if(services.ReadImprintUnlock==null)return;
                    var offer=await services.ReadImprintUnlock(hero,scope.Token);
                    scope.Token.ThrowIfCancellationRequested();
                    if(!string.IsNullOrEmpty(offer.rejection)){hint.text=offer.rejection;return;}
                    if(!hero.imprintUnlocked&&(offer.decorate==null||!await Confirm(offer.decorate)))return;
                }
                scope.Token.ThrowIfCancellationRequested();
                var next=await services.ApplyImprint(hero,self,scope.Token);
                scope.Token.ThrowIfCancellationRequested();
                if(next==null||next.instanceId!=hero.instanceId||next.templateId!=hero.templateId||
                    next.imprintRank<=0||!next.imprintUnlocked||next.imprintSelf!=self)
                    throw new InvalidOperationException("Invalid formation imprint receipt.");
                hero.imprintRank=next.imprintRank;
                hero.imprintUnlocked=next.imprintUnlocked;
                hero.imprintSelf=next.imprintSelf;
                hero.formationEffect=next.formationEffect;
                hero.combatPower=next.combatPower;
                setPower(hero.instanceId,hero.combatPower);
                Paint(slot,hero);
            }
            catch(OperationCanceledException)when(scope.Token.IsCancellationRequested){}
            catch(Exception)
            {
                if(!scope.Token.IsCancellationRequested)hint.text=locale.Resolve("arena.error.request_failed");
            }
            finally{busy=false;}
        }

        // decorate 为 Action<BindingMap,BindingScope>，绘制通用解锁样式并绑定材料长按。
        // 返回 Task<bool>，仅玩家明确确认才允许扣费，取消或窗口释放不消耗碎片。
        async Task<bool> Confirm(Action<BindingMap,BindingScope> decorate)
        {
            using var dialog=new WindowCoordinator(scope.Token);
            var choice=answer=new TaskCompletionSource<bool>();
            using var cancellation=scope.Token.Register(()=>choice.TrySetResult(false));
            try
            {
                await dialog.ShowPageAsync(owner=>
                {
                    var map=UnityEngine.Object.Instantiate(question,panel.transform.parent,false);
                    var root=map.gameObject;
                    owner.Add(()=>DungeonUiBits.Release(root));
                    root.SetActive(true);
                    Raise(map,2);
                    map.Require<GameText>("closeHint").text="";
                    map.Require<BindingMap>("quantity").gameObject.SetActive(false);
                    map.Require<GameText>("cost").gameObject.SetActive(false);
                    var accept=map.Require<GameButton>("confirm");
                    var cancel=map.Require<GameButton>("cancel");
                    accept.gameObject.SetActive(true);
                    cancel.gameObject.SetActive(true);
                    accept.interactable=cancel.interactable=true;
                    decorate(map.Require<BindingMap>("banner"),owner);
                    accept.BindForWindow(owner,()=>choice.TrySetResult(true));
                    cancel.BindForWindow(owner,()=>choice.TrySetResult(false));
                    map.Require<GameButton>("close").BindForWindow(owner,()=>choice.TrySetResult(false));
                    return choice.Task;
                });
                return await choice.Task;
            }
            finally{answer=null;}
        }
    }
}
