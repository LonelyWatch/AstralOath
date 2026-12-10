using System;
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
        readonly DungeonMenu view;
        readonly ILocaleService locale;
        readonly DungeonUiServices services;
        readonly Func<DungeonStageDto, CancellationToken, Task> ready;
        readonly Func<Task> back;
        string category, type;
        int selectedDifficulty;
        BindingScope owner, rows;
        DungeonPageDto page;
        bool entering;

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

        public async Task OpenAsync(BindingScope scope)
        {
            owner = scope; entering = false; page = null; view.Show();
            scope.Add(() => { rows?.Dispose(); rows = null; if (owner == scope) { owner = null; if (view.Root) view.Hide(); } });
            DungeonUiBits.Fit(view, view.Get<RectTransform>("layout"), scope);
            services.BindHeader?.Invoke(view.Get<BindingMap>("header"), scope);
            view.Get<GameButton>("back").BindBack(scope, Back);
            view.Get<GameText>("title").text = locale.Resolve("dungeon.title");
            for (int i = 0; i < 2; i++)
            {
                int index = i;
                view.Get<GameButton>("subtype" + i).Bind(scope, _ =>
                { type = DungeonSelection.Types(category)[index]; PaintStages(); return Task.CompletedTask; }, () => !entering);
            }
            Categories(scope);
            DungeonUiBits.Visible(view.Get<GameObject>("stagePanel"), category != null);
            DungeonUiBits.Visible(view.Get<GameObject>("categoryPanel"), category == null);
            for (int i = 0; i < 2; i++) DungeonUiBits.Visible(view.Get<GameButton>("subtype" + i).gameObject, false);
            var next = await DungeonUiBits.Request(scope, view.Get<GameText>("status"), locale, services.ReadPage);
            scope.Token.ThrowIfCancellationRequested();
            if (owner != scope || next == null) return;
            page = next; view.Get<GameText>("status").text = "";
            if (category != null) PaintStages();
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
                row.Require<GameButton>("button").Bind(scope, _ =>
                { category = id; type = DungeonSelection.Types(id)[0]; selectedDifficulty = 0; PaintStages(); return Task.CompletedTask; }, () => !entering);
            }
        }

        void PaintStages()
        {
            if (owner == null) return;
            rows?.Dispose(); rows = new BindingScope(owner.Token);
            DungeonUiBits.Visible(view.Get<GameObject>("categoryPanel"), false);
            DungeonUiBits.Visible(view.Get<GameObject>("stagePanel"), true);
            view.Get<GameText>("title").text = locale.Resolve("dungeon.category." + category);
            DungeonUiBits.Sprite(view.Get<Image>("categoryArt"), services.Art ? services.Art.Category(category) : null);
            string[] types = DungeonSelection.Types(category);
            for (int i = 0; i < 2; i++)
            {
                DungeonUiBits.Visible(view.Get<GameButton>("subtype" + i).gameObject, i < types.Length);
                if (i < types.Length) view.Get<GameText>("subtypeLabel" + i).text = locale.Resolve("dungeon.type." + types[i]);
            }
            if (page == null) return;
            foreach (var stage in page.stages.Where(s => s.typeId == type).OrderBy(s => s.difficulty))
            {
                var row = DungeonUiBits.Clone(view.Get<BindingMap>("stageTemplate"), rows, "Difficulty" + stage.difficulty);
                bool canEnter = DungeonSelection.CanEnter(stage, page.rank);
                row.Require<GameText>("title").text = stage.displayName;
                row.Require<GameText>("cost").text = string.Format(locale.Resolve("dungeon.energy"), stage.energyCost);
                row.Require<GameText>("gate").text = canEnter ? "" : locale.Resolve(
                    !stage.equipmentAvailable && (stage.typeId == "equipment" || stage.typeId == "accessory") ? "dungeon.equipmentPending" :
                    page.rank < stage.unlockRank || !stage.unlocked ? "dungeon.rankGate" : "dungeon.unavailable");
                if (page.rank < stage.unlockRank || !stage.unlocked) row.Require<GameText>("gate").text = string.Format(locale.Resolve("dungeon.rankGate"), stage.unlockRank);
                row.Require<GameObject>("locked").SetActive(!canEnter);
                row.Require<GameObject>("selected").SetActive(stage.difficulty == selectedDifficulty);
                var button = row.Require<GameButton>("button");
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
        }

        Task Back()
        {
            if (category == null) return back();
            category = type = null; rows?.Dispose(); rows = null;
            DungeonUiBits.Visible(view.Get<GameObject>("stagePanel"), false); DungeonUiBits.Visible(view.Get<GameObject>("categoryPanel"), true);
            view.Get<GameText>("title").text = locale.Resolve("dungeon.title");
            for (int i = 0; i < 2; i++) DungeonUiBits.Visible(view.Get<GameButton>("subtype" + i).gameObject, false);
            return Task.CompletedTask;
        }
    }
}
