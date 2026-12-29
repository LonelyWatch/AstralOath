using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonUiServices
    {
        public Func<CancellationToken, Task<DungeonPageDto>> ReadPage;
        public Func<BindingScope, Task<DungeonHeroDto[]>> ReadHeroes;
        public Func<CancellationToken, Task<DungeonSquadsDto>> ReadSquads;
        public Func<DungeonSquadDto,CancellationToken,Task<DungeonSquadsDto>> SaveSquad;
        public Func<CancellationToken,Task<DungeonSquadsDto>> AddSquad;
        public Func<int, CancellationToken, Task<DungeonSquadsDto>> SelectSquad;
        public Func<DungeonStageDto, string[], CancellationToken, Task> Start;
        public Func<DungeonStageDto, DungeonSweepRequest, CancellationToken, Task<DungeonSweepResult>> Sweep;
        // Shared only by pages in a single account/realm navigation lifetime.
        public Dictionary<string, DungeonSweepRequest> PendingSweeps = new Dictionary<string, DungeonSweepRequest>(StringComparer.Ordinal);
        public Func<DungeonStageDto, BindingScope, Task<DungeonEnemyDto[]>> ReadEnemies;
        public Func<DungeonHeroDto, RawImage, BindingScope, Task> ShowModel, ShowMvp;
        public Func<DungeonHeroDto,Image,BindingScope,Task> BindAvatar;
        public Func<DungeonHeroDto,CancellationToken,Task<(string rejection,Action<BindingMap,BindingScope> decorate)>> ReadImprintUnlock;
        public Func<DungeonHeroDto,bool,CancellationToken,Task<DungeonHeroDto>> ApplyImprint;
        public Action<BindingMap, BindingScope> BindHeader;
        public Action<BindingMap, long, int> ShowEnergy;
        public Action<BindingScope, Action<long, int>> BindEnergyChanges;
        public Func<RectTransform, BindingScope, Action<string>, Action<Func<DungeonHeroDto, bool>>, Task> MountRosterTools;
        public Func<string, Sprite> RewardIcon, RewardFrame;
        public Func<DungeonItemDto, RectTransform, BindingScope, Task> InspectItem;
        public Func<DungeonRewardDto, BindingScope, Task> ShowStatistics;
        public Func<BindingMap,FormationHero[],BindingScope,Task<FormationRendering>> CreateFormationRendering;
        public Func<BindingMap,WindowCoordinator,BindingScope,Action,FormationFilter> BindFormationFilter;
        public Func<FormationHero,Image,BindingScope,Task> BindFormationPortrait;
        public Func<DungeonHeroDto,CancellationToken,Task> InspectHero;
        public Func<DungeonEnemyDto,BindingScope,Task> InspectEnemy;
        public Func<BindingScope,Task> OpenInventory;
        public Func<DungeonItemDto,bool> CanSellReward;
        public Func<DungeonItemDto[],BindingScope,Task<bool>> SellRewards;
        public Action<string> Notify;
        public DungeonUiArt Art;
    }
}
