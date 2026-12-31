using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonMenuBinder
    {
        public Func<Func<Task>, CancellationToken, Task> CategoryTransition { private get; set; }
        readonly DungeonMenu view;
        readonly ILocaleService locale;
        readonly DungeonUiServices services;
        readonly Func<DungeonStageDto, CancellationToken, Task> ready;
        readonly Func<Task> back;
        string category, type;
        int selectedDifficulty = -1; // 0 是独立入门关，未选中使用 -1。
        BindingScope owner, rows;
        DungeonPageDto page;
        bool entering;
        readonly Dictionary<string,BindingMap> typeCards=new Dictionary<string,BindingMap>(StringComparer.Ordinal);

        public DungeonMenuBinder(DungeonMenu view, ILocaleService locale, DungeonUiServices services,
            Func<DungeonStageDto, CancellationToken, Task> ready, Func<Task> back)
        { this.view = view; this.locale = locale; this.services = services; this.ready = ready; this.back = back; }

        public Task OpenAsync(BindingScope scope, DungeonStageDto selected)
        {
            if (selected != null)
            {
                category = DungeonSelection.Categories.First(id => DungeonSelection.Types(id).Contains(selected.typeId));
                type = selected.typeId;
                selectedDifficulty = selected.difficulty;
            }
            return OpenAsync(scope);
        }

        // scope 为 BindingScope 页面生命周期。返回 Task，目录回包后按服务端提供的副本类型更新入口。
        public async Task OpenAsync(BindingScope scope)
        {
            owner = scope; entering = false; page = null; view.Show();
            scope.Add(() =>
            {
                rows?.Dispose(); rows = null;
                if(owner==scope)
                {
                    owner=null;category=type=null;selectedDifficulty=-1;
                    if(view.Root){DungeonUiBits.Sprite(view.Get<Image>("categoryArt"),null);view.Hide();}
                }
            });
            DungeonUiBits.Fit(view, view.Get<RectTransform>("layout"), scope);
            services.BindHeader?.Invoke(view.Get<BindingMap>("header"), scope);
            view.Get<GameButton>("back").BindBack(scope, Back);
            view.Get<GameText>("title").text = locale.Resolve("dungeon.title");
            view.Get<GameText>("generalTab").text = locale.Resolve("dungeon.tab.general");
            view.Get<GameText>("seasonTab").text = locale.Resolve("dungeon.tab.season");
            view.Get<GameText>("eventTab").text = locale.Resolve("dungeon.tab.event");
            Categories(scope);
            TypeCards(scope);
            PaintBackdrop();
            DungeonUiBits.Visible(view.Get<GameObject>("stagePanel"), category != null);
            DungeonUiBits.Visible(view.Get<GameObject>("categoryPanel"), category == null);
            RevealSelectedType();
            var content = view.Get<ScrollRect>("typeScroll").content;
            var initialOffset = content.anchoredPosition;
            var initialType = type;
            var next = await DungeonUiBits.Request(scope, view.Get<GameText>("status"), locale, services.ReadPage);
            scope.Token.ThrowIfCancellationRequested();
            if (owner != scope || next == null) return;
            page = next; view.Get<GameText>("status").text = "";
            // 旧目录没有神器强化石。收到目录后再开放新卡，不能让玩家进入没有关卡的列表。
            bool supported = page.stages.Any(s => s.typeId == "artifact_stone");
            var artifact = typeCards["artifact_stone"].gameObject;
            // 插入新卡会推低金币等后置条目。仅在目录加载期间没有切换或滚动时恢复初始焦点。
            bool reveal = artifact.activeSelf != supported && type == initialType && content.anchoredPosition == initialOffset;
            artifact.SetActive(supported);
            if (!supported && type == "artifact_stone")
            {
                type = DungeonSelection.Types("stone")[0];
                selectedDifficulty = -1;
            }
            if (category != null) PaintStages();
            if (reveal) RevealSelectedType();
        }

        // scope 为 BindingScope 页面生命周期。返回 void，保留绑定顺序和原有的类型卡模板。
        void TypeCards(BindingScope scope)
        {
            typeCards.Clear();view.Get<GameText>("typeTitle").text=locale.Resolve("dungeon.availableTypes");
            foreach(var group in DungeonSelection.Categories)
            foreach(var itemType in DungeonSelection.Types(group))
            {
                string selectedType=itemType,selectedGroup=group;
                var row=DungeonUiBits.Clone(view.Get<BindingMap>("typeTemplate"),scope,"Type"+typeCards.Count);
                typeCards.Add(selectedType,row);row.Require<GameText>("title").text=locale.Resolve("dungeon.type."+selectedType);
                if (selectedType == "artifact_stone" && type != selectedType) row.gameObject.SetActive(false);
                DungeonUiBits.Sprite(row.Require<Image>("art"),services.Art?services.Art.TypeCard(selectedType):null);
                row.Require<GameButton>("button").Bind(scope,_=>
                {
                    if(type==selectedType)return Task.CompletedTask;
                    category=selectedGroup;type=selectedType;selectedDifficulty=-1;PaintStages();return Task.CompletedTask;
                },()=>!entering);
            }
        }

        // 无参数，返回 void。让选中项完整入画，进入强化石分类时尽量同时展示该分类的全部入口。
        void RevealSelectedType()
        {
            if (type == null || !typeCards.TryGetValue(type, out var selected)) return;
            var list = view.Get<ScrollRect>("typeScroll");
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
            var corners = new Vector3[4];
            selected.Require<Image>("art").rectTransform.GetWorldCorners(corners);
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            foreach (var corner in corners)
            {
                float y = list.viewport.InverseTransformPoint(corner).y;
                bottom = Mathf.Min(bottom, y); top = Mathf.Max(top, y);
            }
            var bounds = list.viewport.rect;
            if (category == "stone" && type == "equipment_stone")
            {
                // 从目录点入时必须能看见第三张。较矮的视口优先保证当前选中项完整可见。
                foreach (var id in DungeonSelection.Types(category))
                {
                    var card = typeCards[id];
                    if (!card.gameObject.activeSelf || card == selected) continue;
                    card.Require<Image>("art").rectTransform.GetWorldCorners(corners);
                    float next = list.viewport.InverseTransformPoint(corners[0]).y;
                    if (top - next <= bounds.height) bottom = Mathf.Min(bottom, next);
                }
            }
            float correction = bottom < bounds.yMin ? bounds.yMin - bottom :
                top > bounds.yMax ? bounds.yMax - top : 0;
            if (Mathf.Approximately(correction, 0)) return;
            list.StopMovement();
            var local = list.content.parent.InverseTransformVector(list.viewport.TransformVector(new Vector3(0, correction, 0)));
            var offset = list.content.anchoredPosition;
            list.content.anchoredPosition = new Vector2(offset.x, Mathf.Clamp(offset.y + local.y, 0,
                Mathf.Max(0, list.content.rect.height - bounds.height)));
        }

        void Categories(BindingScope scope)
        {
            foreach (string id in DungeonSelection.Categories)
            {
                var row = DungeonUiBits.Clone(view.Get<BindingMap>("categoryTemplate"), scope, "Category" + Array.IndexOf(DungeonSelection.Categories, id));
                row.Require<GameText>("title").text = locale.Resolve("dungeon.category." + id);
                DungeonUiBits.Sprite(row.Require<Image>("art"), services.Art ? services.Art.Category(id) : null);
                DungeonUiBits.Sprite(row.Require<Image>("icon"), services.Art ? services.Art.CategoryIcon(id) : null);
                row.Require<GameObject>("selected").SetActive(false);
                row.Require<GameButton>("button").Bind(scope, _ => SwitchCategory(id), () => !entering);
            }
        }

        /// <summary>无参数，返回 void。固定最近挑战，入门与正式关按难度完整保留。切换分类重置列表，返回时保留选中关卡。</summary>
        void PaintStages()
        {
            if (owner == null) return;
            rows?.Dispose(); rows = new BindingScope(owner.Token);
            DungeonUiBits.Visible(view.Get<GameObject>("categoryPanel"), false);
            DungeonUiBits.Visible(view.Get<GameObject>("stagePanel"), true);
            view.Get<GameText>("title").text = locale.Resolve("dungeon.title");
            view.Get<GameText>("categoryName").text=locale.Resolve("dungeon.category."+category);
            view.Get<GameText>("categoryDescription").text=locale.Resolve("dungeon.category."+category+".description");
            PaintBackdrop();
            foreach(var entry in typeCards)entry.Value.Require<GameObject>("selected").SetActive(entry.Key==type);
            if (page == null) return;
            var scroll = view.Get<ScrollRect>("stageScroll");
            if (selectedDifficulty < 0)
            {
                scroll.StopMovement();
                scroll.content.anchoredPosition = Vector2.zero;
            }
            var stages = page.stages.Where(s => s.typeId == type).OrderBy(s => s.difficulty).ToArray();
            var recent = stages.FirstOrDefault(s => s.recent);
            if (recent != null) PinRecent(scroll, recent);
            foreach (var stage in stages)
                BindStage(DungeonUiBits.Clone(view.Get<BindingMap>("stageTemplate"), rows, "Difficulty" + stage.difficulty), stage);
        }

        // ScrollRect scroll 为难度列表，DungeonStageDto stage 是当前副本最近实际挑战的关卡。
        // 无返回值。固定卡和滚动区共用原背景，切换分类或离开时恢复原始布局。
        void PinRecent(ScrollRect scroll, DungeonStageDto stage)
        {
            var frame = (RectTransform)scroll.transform;
            var originalSize = frame.sizeDelta;
            var originalPosition = frame.anchoredPosition;
            var row = DungeonUiBits.Clone(view.Get<BindingMap>("stageTemplate"), rows, "RecentStage");
            var card = (RectTransform)row.transform;
            card.SetParent(frame.parent, false);
            card.anchorMin = frame.anchorMin;
            card.anchorMax = frame.anchorMax;
            var layout = scroll.content.GetComponent<VerticalLayoutGroup>();
            card.anchoredPosition = originalPosition + new Vector2(
                frame.rect.xMin + layout.padding.left - card.rect.xMin, frame.rect.yMax - card.rect.yMax);
            // 同一行的两栏沿用相同的顶端锚点和基线。标题独立于卡片的按压动画。
            var heading = UnityEngine.Object.Instantiate(view.Get<GameText>("typeTitle"), frame.parent, false);
            var titleRoot = heading.gameObject;
            rows.Add(() => DungeonUiBits.Release(titleRoot));
            heading.name = "RecentTitle";
            heading.raycastTarget = false;
            heading.text = locale.Resolve("dungeon.recentChallenge");
            heading.rectTransform.anchoredPosition = new Vector2(card.anchoredPosition.x, heading.rectTransform.anchoredPosition.y);

            float reserve = card.rect.height + layout.spacing;
            frame.sizeDelta = originalSize - Vector2.up * reserve;
            frame.anchoredPosition = originalPosition - Vector2.up * (.5f * reserve);
            rows.Add(() =>
            {
                if (!frame) return;
                frame.sizeDelta = originalSize;
                frame.anchoredPosition = originalPosition;
            });
            BindStage(row, stage);
        }

        // BindingMap row 为普通或固定关卡卡片，DungeonStageDto stage 是当前目录中的关卡。
        // 无返回值。共用解锁、完成、消耗、选中及进入备战逻辑，不在点选时写入挑战历史。
        void BindStage(BindingMap row, DungeonStageDto stage)
        {
            bool canEnter = DungeonSelection.CanEnter(stage, page.rank);
            row.Require<GameText>("title").text = stage.displayName;
            row.Require<GameText>("cost").text = string.Format(locale.Resolve("dungeon.energy"), stage.energyCost);
            var gate = row.Require<GameText>("gate");
            var check = row.Require<Image>("completed");
            var locked = (RectTransform)row.Require<GameObject>("locked").transform;
            bool completed = canEnter && stage.cleared;
            check.gameObject.SetActive(completed);
            locked.gameObject.SetActive(!canEnter);
            if (canEnter)
                gate.text = locale.Resolve(completed ? "dungeon.completed" : "dungeon.available");
            else if (page.rank < stage.unlockRank || !stage.unlocked)
                gate.text = string.Format(locale.Resolve("dungeon.rankGate"), stage.unlockRank);
            else
                gate.text = locale.Resolve(!stage.equipmentAvailable && (stage.typeId == "equipment" || stage.typeId == "accessory")
                    ? "dungeon.equipmentPending" : "dungeon.unavailable");
            if (completed)
            {
                gate.color = check.color;
                gate.rectTransform.anchoredPosition = Vector2.up * (check.rectTransform.anchoredPosition.y + 1.35f);
            }
            if (!canEnter || completed)
            {
                var marker = completed ? check.rectTransform : locked;
                var label = gate.rectTransform;
                float inset = marker.localPosition.x + marker.rect.xMax + (completed ? 5.7f : 8f) - (label.localPosition.x + label.rect.xMin);
                label.offsetMin += Vector2.right * Mathf.Max(0, inset);
            }
            row.Require<GameObject>("selected").SetActive(stage.difficulty == selectedDifficulty);
            var button = row.Require<GameButton>("button");
            button.KeepBrightnessWhenDisabled = true;
            button.interactable = canEnter; button.BlockedFeedback = true;
            button.Bind(rows, async token =>
            {
                if (entering || !DungeonSelection.CanEnter(stage, page.rank)) return;
                selectedDifficulty = stage.difficulty;
                entering = true;
                try { await ready(stage, token); }
                finally { entering = false; }
            }, () => canEnter && !entering);
        }

        Task Back() => entering ? Task.CompletedTask : category == null ? back() : SwitchCategory(null);

        // Only the directory boundary changes page. Data refreshes, restored selections
        // and switching the right-hand type card all stay on the current stage page.
        async Task SwitchCategory(string id)
        {
            if (entering || owner == null) return;
            var scope = owner;
            entering = true;
            try
            {
                if (CategoryTransition == null) await Swap();
                else await CategoryTransition(Swap, scope.Token);
            }
            finally { if (owner == scope) entering = false; }

            Task Swap()
            {
                scope.Token.ThrowIfCancellationRequested();
                category = id;
                selectedDifficulty = -1;
                if (id != null)
                {
                    type = DungeonSelection.Types(id)[0];
                    PaintStages();
                    RevealSelectedType();
                }
                else
                {
                    type = null;
                    rows?.Dispose();
                    rows = null;
                    PaintBackdrop();
                    DungeonUiBits.Visible(view.Get<GameObject>("stagePanel"), false);
                    DungeonUiBits.Visible(view.Get<GameObject>("categoryPanel"), true);
                    view.Get<GameText>("title").text = locale.Resolve("dungeon.title");
                }
                return Task.CompletedTask;
            }
        }
        void PaintBackdrop()
        {
            var image=view.Get<Image>("categoryArt");
            var sprite=category!=null&&type!=null&&services.Art?services.Art.StageBackdrop(type):null;
            DungeonUiBits.Sprite(image,sprite);
            view.Get<Image>("stageTopShade").enabled=sprite;
            if(sprite)image.GetComponent<AspectRatioFitter>().aspectRatio=sprite.rect.width/sprite.rect.height;
        }
    }
}
