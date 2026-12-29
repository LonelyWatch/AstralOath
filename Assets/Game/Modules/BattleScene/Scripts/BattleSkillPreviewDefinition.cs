using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    // The stage template holds shared props only. Each active cast owns a transient definition.
    public sealed class BattleSkillPreviewDefinition : ScriptableObject
    {
        public const string StageAddress = "summon/stage";
        public const string StagePath = "Assets/Game/Modules/Summon/Res/Presentation/SummonStage.asset";
        public TextAsset BattleCatalog;
        public Sprite Arena, Garden;
        public Rect GardenFrame;
        [NonSerialized] internal Sprite Backdrop;
        [NonSerialized] internal string SceneKey, Target;
        [Serializable, Preserve] private sealed class GraphHeader { public string id; }
        [Serializable, Preserve] private sealed class SkillTable { public Skill[] skills; }
        [Serializable, Preserve] private sealed class Skill { public string id, heroId, target, presentationId; }
        [NonSerialized] private SkillTable table;

        public BattleSkillPreviewDefinition ForSkill(BattleRosterAssets roster, string hero, string skill, string background)
        {
            table ??= JsonUtility.FromJson<SkillTable>(BattleCatalog.text);
            var row = table.skills.SingleOrDefault(x => x.id == skill && x.heroId == hero);
            if (row == null || row.target == "passive" || string.IsNullOrEmpty(row.presentationId))
                throw new InvalidDataException("Unplayable summon skill: " + skill);
            var pack = roster.GetHero(hero);
            var graph = roster.Graphs.SingleOrDefault(x => JsonUtility.FromJson<GraphHeader>(x.text)?.id == row.presentationId);
            if (!graph) throw new InvalidDataException("Missing battle graph: " + row.presentationId);
            var backdrop = background switch
            {
                "garden" => Garden,
                "arena" => Arena,
                "forest" => null,
                _ => throw new InvalidDataException("Unknown summon stage: " + background)
            };
            if (background == "forest" ? !Background : !backdrop)
                throw new InvalidDataException("Missing summon stage background: " + background);
            var cast = CreateInstance<BattleSkillPreviewDefinition>();
            cast.HeroId = hero;
            cast.GraphId = row.presentationId;
            cast.Graph = graph;
            cast.Target = row.target;
            cast.SkillAssets = roster.SkillAssets;
            cast.CasterModel = pack.model;
            cast.CasterSkin = string.IsNullOrEmpty(pack.skin) ? "default" : pack.skin;
            cast.TargetModel = TargetModel;
            cast.TargetSkin = TargetSkin;
            cast.Shadow = Shadow;
            cast.Background = Background;
            cast.SceneKey = background;
            cast.Backdrop = backdrop;
            cast.GardenFrame = GardenFrame;
            cast.TimelineOverrides = TimelineOverrides;
            cast.AudioCatalog = AudioCatalog;
            cast.AudioBanks = AudioBanks;
            return cast;
        }

        public string HeroId, GraphId, CasterSkin = "default", TargetSkin = "ice";
        public BattleSkillPresentationAsset CasterModel, TargetModel;
        public TextAsset Graph, TimelineOverrides;
        public BattleSkillPresentationAsset[] SkillAssets;
        public GameObject Background;
        public Sprite Shadow;
        public TextAsset AudioCatalog;
        public TextAsset[] AudioBanks;

        public sealed class PreviewAudio : IDisposable
        {
            internal BattleVoice Voice;
            internal BattleVoice Take() { var result = Voice; Voice = null; return result; }
            public Action PlayAcquisition(string heroId) => Voice?.PlayAcquisition(heroId);

            // heroId 为 string 英雄编号，返回 void。选人沿用其回合准备事件，由 FMOD 选择本次台词。
            public void PlayTurnReady(string heroId) => Voice?.PlayTurnReady(heroId);
            public void Tick() => Voice?.Tick();
            public void Dispose() => Take()?.Dispose();
        }

        // heroId 是本手锁定的英雄，token 随选人界面取消。返回 Task<PreviewAudio>，供没有战斗预载场景的页面使用。
        public Task<PreviewAudio> PreparePickAudioAsync(string heroId, CancellationToken token) =>
            PreparePickAudioAsync(AudioCatalog, AudioBanks, heroId, token);

        // catalog 和 banks 是关卡或预览的语音资源，heroId 为角色编号，token 控制加载。返回本手独占的预览音频。
        internal static async Task<PreviewAudio> PreparePickAudioAsync(TextAsset catalog, TextAsset[] banks, string heroId, CancellationToken token)
        {
            if (!catalog || string.IsNullOrEmpty(heroId)) return null;
            var voice = await BattleVoice.PreparePreviewAsync(catalog, banks, new[] { heroId }, token, voiceOnly: true);
            return new PreviewAudio { Voice = voice };
        }

        public async Task<PreviewAudio> PrepareAudioAsync(IEnumerable<string> heroes, CancellationToken token)
        {
            if (!AudioCatalog) return null;
            return new PreviewAudio { Voice = await BattleVoice.PreparePreviewAsync(AudioCatalog, AudioBanks, heroes, token) };
        }

        public BattleSkillPreviewSession PrepareBanner(RawImage output, bool keepDimStage, PreviewAudio prepared = null) =>
            new(this, output, deferAudio: true, keepDimStage: keepDimStage, prepared: prepared);

        public BattleSkillPreviewSession BeginBanner(RawImage output, bool keepDimStage, Task<PreviewAudio> loadingAudio, CancellationToken token) =>
            new(this, output, deferAudio: true, keepDimStage: keepDimStage, preparationToken: token, loadingAudio: loadingAudio);

        public BattleSkillPreviewSession Create(RawImage output) => new(this, output);
        public BattleSkillPreviewSession Create(RawImage output, bool captureAudioDiagnostics) => new(this, output, captureAudioDiagnostics);
    }
}
