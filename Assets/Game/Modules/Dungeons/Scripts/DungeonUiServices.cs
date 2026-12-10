using System;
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
        public Func<int, string[], CancellationToken, Task<DungeonSquadsDto>> SaveSquad;
        public Func<int, CancellationToken, Task<DungeonSquadsDto>> SelectSquad;
        public Func<DungeonStageDto, string[], CancellationToken, Task> Start;
        public Func<DungeonStageDto, BindingScope, Task<DungeonEnemyDto[]>> ReadEnemies;
        public Func<DungeonHeroDto, RawImage, BindingScope, Task> ShowModel, ShowMvp;
        public Action<BindingMap, BindingScope> BindHeader;
        public Func<RectTransform, BindingScope, Action<string>, Action<Func<DungeonHeroDto, bool>>, Task> MountRosterTools;
        public Func<string, Sprite> RewardIcon, RewardFrame;
        public Func<DungeonItemDto, RectTransform, BindingScope, Task> InspectItem;
        public Func<DungeonRewardDto, BindingScope, Task> ShowStatistics;
        public DungeonUiArt Art;
    }
}
