using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class FormationHero
    {
        public string instanceId, templateId, name, elementId, classId;
        public string[] activeSets=Array.Empty<string>(), filterEffects=Array.Empty<string>();
        public int level, stars, awakenings, combatPower;
        public int skillPlus;
        public bool favorite, representative;
        public Sprite portrait, role, element, levelBackground;
    }

    public sealed class FormationSquad
    {
        public int number;
        public string name;
        public string[] heroInstanceIds=new string[4];
    }

    public sealed class FormationSquads
    {
        public int selectedSquad, maximumSquads;
        public FormationSquad[] squads=Array.Empty<FormationSquad>();
    }

    public sealed class FormationRendering
    {
        // Preload may prepare an offscreen preview. Only ShowTeam commits a lineup.
        public Action<string[]> PreloadTeam;
        // 解析后续队伍的待机数据，不创建额外的预览相机。
        public Func<string[],Task> WarmSources;
        public Action CancelPreload;
        public Action<string[]> ShowTeam;
        // The renderer swaps allyTag (including its health child) with the model.
        public bool OwnsSeatVisibility;
        public Action<int,bool> PlayPosition;
        public Action<int> ClearPosition;
    }

    public sealed class FormationFilter
    {
        public Func<IEnumerable<FormationHero>,IEnumerable<FormationHero>> Apply=rows=>rows;
        public Func<bool> Compact=()=>false;
    }

    public sealed class FormationCopy
    {
        public string defaultSquad, duplicateHero, saveRetry, squadFull, renameRules, invalidSquadName, search;
    }

    public sealed class TeamFormationOptions
    {
        public FormationCopy Copy;
        public FormationRendering Rendering;
        public Func<FormationSquad,CancellationToken,Task> SaveSquad;
        public Func<int,CancellationToken,Task> SelectSquad;
        public Func<CancellationToken,Task<FormationSquads>> AddSquad;
        public bool CanRename;
        public Func<FormationHero,CancellationToken,Task> InspectHero;
        public Func<string[],CancellationToken,Task> Start;
        public Func<bool> CanStart;
        public Func<Task> Back;
        public GameButton BackButton;
        public Func<FormationHero,Image,BindingScope,Task> BindPortrait;
        public Func<BindingMap,WindowCoordinator,BindingScope,Action,FormationFilter> BindFilter;
        public Func<GameObject,bool,Task<bool>> FadePanel;
        public Action<RectTransform> PositionPen;
        public Action<Func<Task>> RenameBackChanged;
        public Func<bool> IsRosterVisible;
        public Action RevealRoster;
        // 关卡编队的名册只有加号。已在场的英雄由回调提示，卸下操作留给站位减号。
        public Action AlreadyAssigned;
        public bool ShowHealthBars;
        public Func<string[],Task> ShowEffects;
    }
}
