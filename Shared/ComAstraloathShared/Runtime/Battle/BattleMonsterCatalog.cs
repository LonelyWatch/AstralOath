using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AstralOath.Shared.Battle
{
    // Independent monster rules. A monster never becomes an inventory HeroRow.
    public sealed class BattleMonsterCatalog
    {
        [Serializable] public sealed class Data
        {
            public int schemaVersion;
            public DefinitionRow[] definitions;
            public BattleCatalogData.SkillRow[] skills;
            public BattleCatalogData.EffectRow[] effects;
            public SummonRow[] summons;
            public StatProfileRow[] statProfiles;
        }
        [Serializable] public sealed class DefinitionRow
        {
            public string id, nameKey, formId, presentationId, element;
            public string[] skillIds, hiddenSkillIds, immuneStatusIds;
            internal DefinitionRow Copy() => new DefinitionRow { id=id,nameKey=nameKey,formId=formId,presentationId=presentationId,
                element=element,skillIds=skillIds?.ToArray(),hiddenSkillIds=hiddenSkillIds?.ToArray(),immuneStatusIds=immuneStatusIds?.ToArray() };
        }
        [Serializable] public sealed class SummonRow
        {
            public string id, definitionId, rank, statProfileId;
            public int levelOffset;
            internal SummonRow Copy() => (SummonRow)MemberwiseClone();
        }
        [Serializable] public sealed class StatProfileRow
        {
            public string id,levelPolicy;
            public StatAnchorRow[] anchors;
            internal StatProfileRow Copy() => new StatProfileRow { id=id,levelPolicy=levelPolicy,anchors=anchors?.Select(a=>a?.Copy()).ToArray() };
        }
        [Serializable] public sealed class StatAnchorRow
        {
            public int level,attack,maxHealth,defense,speed,critChanceBp,critDamageBp,effectivenessBp,effectResistanceBp;
            internal StatAnchorRow Copy() => (StatAnchorRow)MemberwiseClone();
            internal BattleStats Stats() => new BattleStats(attack,maxHealth,defense,speed,critChanceBp,critDamageBp,effectivenessBp,effectResistanceBp);
        }
        public sealed class Summon
        {
            internal Summon(MonsterDefinition definition,int level,MonsterRank rank,BattleStats stats)
            { Definition=definition;Level=level;Rank=rank;Stats=stats; }
            public MonsterDefinition Definition { get; }
            public int Level { get; }
            public MonsterRank Rank { get; }
            public BattleStats Stats { get; }
        }
        private readonly Data data;
        private readonly Dictionary<string,DefinitionRow> definitions;
        private readonly Dictionary<string,SummonRow> summons;
        private readonly Dictionary<string,StatProfileRow> profiles;
        internal IReadOnlyList<BattleCatalogData.SkillRow> Skills => data.skills;
        internal IReadOnlyList<BattleCatalogData.EffectRow> Effects => data.effects;

        public BattleMonsterCatalog(Data source)
        {
            if(source==null || source.schemaVersion!=1 || source.definitions==null || source.definitions.Length<1 || source.definitions.Length>128 ||
                source.skills==null || source.skills.Length>1024 || source.effects==null || source.effects.Length>8192 ||
                source.definitions.Any(x=>x==null) || source.skills.Any(x=>x==null) || source.effects.Any(x=>x==null) ||
                (source.summons?.Any(x=>x==null)??false) || (source.statProfiles?.Any(x=>x==null)??false) ||
                (source.statProfiles?.Length??0)>32) throw Invalid();
            data=new Data { schemaVersion=1,definitions=source.definitions.Select(x=>x.Copy()).ToArray(),
                skills=source.skills.Select(x=>x.Copy()).ToArray(),effects=source.effects.Select(x=>x.Copy()).ToArray(),
                summons=(source.summons??Array.Empty<SummonRow>()).Select(x=>x.Copy()).ToArray(),
                statProfiles=(source.statProfiles??Array.Empty<StatProfileRow>()).Select(x=>x.Copy()).ToArray() };
            if(data.skills.Any(s=>!Key(s.id)||!Key(s.heroId)||s.slot<1||s.slot>9||s.cooldownTurns<0||s.cooldownTurns>100) ||
                data.skills.Select(s=>s.id).Distinct(StringComparer.Ordinal).Count()!=data.skills.Length ||
                data.definitions.Select(d=>d.id).Distinct(StringComparer.Ordinal).Count()!=data.definitions.Length ||
                data.summons.Select(d=>d.id).Distinct(StringComparer.Ordinal).Count()!=data.summons.Length)throw Invalid();
            var skills=new HashSet<string>(data.skills.Select(s=>s.id),StringComparer.Ordinal);
            if(data.effects.Any(e=>!skills.Contains(e.skillId)))throw Invalid();
            definitions=new Dictionary<string,DefinitionRow>(StringComparer.Ordinal);
            foreach(var row in data.definitions)
            {
                row.hiddenSkillIds=row.hiddenSkillIds??Array.Empty<string>();row.immuneStatusIds=row.immuneStatusIds??Array.Empty<string>();
                if(!Key(row.id)||!Key(row.nameKey)||!Key(row.formId)||!Key(row.presentationId)||
                    !Enum.TryParse<BattleElement>(row.element,true,out var element)||!Enum.IsDefined(typeof(BattleElement),element) ||
                    row.skillIds==null||row.skillIds.Length<1||row.skillIds.Length>9||row.hiddenSkillIds.Length>9 ||
                    row.skillIds.Concat(row.hiddenSkillIds).Any(s=>!skills.Contains(s)) ||
                    row.skillIds.Concat(row.hiddenSkillIds).Distinct(StringComparer.Ordinal).Count()!=row.skillIds.Length+row.hiddenSkillIds.Length ||
                    row.immuneStatusIds.Any(s=>s!="205"&&s!="243"&&s!="1406"))throw Invalid();
                definitions.Add(row.id,row);
            }
            profiles=new Dictionary<string,StatProfileRow>(StringComparer.Ordinal);
            foreach(var profile in data.statProfiles)
            {
                if(!Key(profile.id)||profile.levelPolicy!="clamp"||profile.anchors==null||profile.anchors.Length<1||profile.anchors.Length>32||profiles.ContainsKey(profile.id))throw Invalid();
                int previous=0;
                foreach(var anchor in profile.anchors)
                {
                    if(anchor==null||anchor.level<=previous||anchor.level>10000||anchor.speed<1)throw Invalid();
                    _=anchor.Stats();previous=anchor.level;
                }
                profiles.Add(profile.id,profile);
            }
            summons=new Dictionary<string,SummonRow>(StringComparer.Ordinal);
            foreach(var row in data.summons)
            {
                if(!Key(row.id)||!definitions.ContainsKey(row.definitionId)||!Enum.TryParse<MonsterRank>(row.rank,true,out var rank)||
                    !Enum.IsDefined(typeof(MonsterRank),rank)||
                    row.levelOffset<-100||row.levelOffset>100||!profiles.ContainsKey(row.statProfileId??""))throw Invalid();
                summons.Add(row.id,row);_ = CreateSummon(row.id,1);_ = CreateSummon(row.id,10000);
            }
            foreach(var skill in data.skills)
            {
                if(skill.target!="one_enemy"&&skill.target!="all_enemies"&&skill.target!="passive")throw Invalid();
                if(skill.target!="passive"&&(!skill.attackRateBp.HasValue||!skill.powerBp.HasValue||skill.attackRateBp<0||
                    skill.attackRateBp>1000000||skill.powerBp<=0||skill.powerBp>1000000))throw Invalid();
                var program=data.effects.Where(e=>e.skillId==skill.id).OrderBy(e=>e.order).ToArray();
                if(program.Length<1||!program.Select(e=>e.order).SequenceEqual(Enumerable.Range(1,program.Length)))throw Invalid();
                foreach(var effect in program)ValidateProgramEffect(effect);
            }
        }
        public Data Export() => new Data { schemaVersion=1,definitions=data.definitions.Select(x=>x.Copy()).ToArray(),
            skills=data.skills.Select(x=>x.Copy()).ToArray(),effects=data.effects.Select(x=>x.Copy()).ToArray(),summons=data.summons.Select(x=>x.Copy()).ToArray(),
            statProfiles=data.statProfiles.Select(x=>x.Copy()).ToArray() };
        public MonsterDefinition GetDefinition(string id)
        {
            if(id==null||!definitions.TryGetValue(id,out var row))throw new ArgumentException("Unknown original monster.",nameof(id));
            return new MonsterDefinition(row.id,row.nameKey,(BattleElement)Enum.Parse(typeof(BattleElement),row.element,true),
                new BattleUnitForm(row.formId,row.presentationId,row.skillIds,row.hiddenSkillIds));
        }
        public bool Matches(BattleUnit unit)
        {
            if(unit==null||!(unit.Definition is MonsterDefinition)||!definitions.TryGetValue(unit.Definition.Id,out var row))return false;
            var expected=GetDefinition(row.id);
            return unit.Definition.NameKey==expected.NameKey && unit.Definition.Element==expected.Element && unit.Form.Id==expected.InitialForm.Id &&
                unit.Form.PresentationId==expected.InitialForm.PresentationId && unit.Form.SkillIds.SequenceEqual(expected.InitialForm.SkillIds) &&
                unit.Form.HiddenSkillIds.SequenceEqual(expected.InitialForm.HiddenSkillIds);
        }
        public Summon CreateSummon(string id,int actorLevel)
        {
            if(!summons.TryGetValue(id??"",out var row))throw new ArgumentException("Unknown frozen summon template.",nameof(id));
            var anchors=profiles[row.statProfileId].anchors;
            int level=(int)Math.Clamp((long)actorLevel+row.levelOffset,anchors[0].level,anchors[anchors.Length-1].level);
            var lower=anchors.Last(a=>a.level<=level);var upper=anchors.First(a=>a.level>=level);
            int Blend(int left,int right)=>lower.level==upper.level?left:checked((int)(left+((long)right-left)*(level-lower.level)/(upper.level-lower.level)));
            var stats=new BattleStats(Blend(lower.attack,upper.attack),Blend(lower.maxHealth,upper.maxHealth),
                Blend(lower.defense,upper.defense),Blend(lower.speed,upper.speed),Blend(lower.critChanceBp,upper.critChanceBp),
                Blend(lower.critDamageBp,upper.critDamageBp),Blend(lower.effectivenessBp,upper.effectivenessBp),Blend(lower.effectResistanceBp,upper.effectResistanceBp));
            if(stats.Speed<1)throw Invalid();
            return new Summon(GetDefinition(row.definitionId),level,(MonsterRank)Enum.Parse(typeof(MonsterRank),row.rank,true),stats);
        }
        public IReadOnlyList<string> ImmuneSourceStatuses(string id) => definitions.TryGetValue(id??"",out var row)
            ? Array.AsReadOnly(row.immuneStatusIds.ToArray()) : Array.AsReadOnly(Array.Empty<string>());
        internal bool IsImmune(BattleUnitSnapshot unit,BattleStatusKind status) => unit!=null && status==BattleStatusKind.Stun &&
            definitions.TryGetValue(unit.DefinitionId,out var row) && row.immuneStatusIds.Contains("205");
        private void ValidateProgramEffect(BattleCatalogData.EffectRow effect)
        {
            if(effect.chanceBp<0||effect.chanceBp>10000||effect.chanceBonusBp!=0||
                !(string.IsNullOrEmpty(effect.condition)||effect.condition=="none")||
                (effect.recipient!="self"&&effect.recipient!="targets"))throw Invalid();
            bool activePhase=effect.phase=="impact"||effect.phase=="after_hit"||effect.phase=="after_attack";
            switch(effect.operation)
            {
                case "damage":
                    if(effect.phase!="impact"||effect.recipient!="targets"||effect.status!="none"||effect.chanceBp!=10000||effect.turns!=0||effect.value!=0)throw Invalid();break;
                case "apply_status":case "apply_status_unresistable":
                    if(!activePhase||effect.turns<1||effect.turns>60||effect.value<0||effect.value>10000||
                        (effect.status!="AttackDown"&&effect.status!="DefenseDown"&&effect.status!="SpeedDown"&&effect.status!="Stun"&&effect.status!="HitChanceDown"))throw Invalid();break;
                case "reduce_readiness":
                    if(!activePhase||effect.status!="none"||effect.turns!=0||effect.value<0||effect.value>10000)throw Invalid();break;
                case "remove_status":
                    if(effect.phase!="after_attack"||effect.recipient!="self"||effect.status!="SpeedMomentum"||effect.chanceBp!=10000||effect.turns!=0||effect.value!=0)throw Invalid();break;
                case "stack_attack_momentum":
                    if(effect.phase!="turn_start"||effect.recipient!="self"||effect.status!="AttackMomentum"||effect.chanceBp!=10000||
                        effect.turns<1||effect.turns>100||effect.value<0||effect.value>10000)throw Invalid();break;
                case "monster_summon":
                    if(effect.phase!="after_attack"||effect.recipient!="self"||effect.chanceBp!=10000||effect.turns!=0||
                        effect.value<0||effect.value>1||!summons.ContainsKey(effect.status??""))throw Invalid();break;
                default:throw Invalid();
            }
        }
        private static bool Key(string s) => s!=null&&s.Length<=128&&Regex.IsMatch(s,@"\A[A-Za-z0-9_.-]+\z");
        private static ArgumentException Invalid() => new ArgumentException("Invalid independent monster catalog.");
    }
}
