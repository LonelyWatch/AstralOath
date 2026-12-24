using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonReady : UIBaseView
    {
        public const string Address = "dungeons/ready";
        public override string PrefabPath => Address;
        public DungeonReady() { }
        public DungeonReady(BindingMap map) => BindTo(map.gameObject);
        internal T Get<T>(string key) where T : Object => Bindings.Require<T>(key);
        // 无参，返回 void。校验副本备战、队伍管理与各弹板必需的预制绑定。
        public override void Validate()
        {
            foreach (string key in new[] { "back", "rosterToggle", "bossGuide", "guardian", "support", "blessing" }) Get<GameButton>(key);
            foreach (string key in new[] { "title", "stageName", "status", "toggleLabel", "enemyTitle", "rewardTitle", "category", "mission", "bossGuideLabel", "guardianLabel", "assistUnavailable" }) Get<GameText>(key);
            Get<RectTransform>("layout");Get<BindingMap>("header");Get<GameObject>("infoPanel");
            Get<GameButton>("dismissRoster");Get<GameObject>("teamNotice");
            foreach(string key in new[]{"enemyTemplate","rewardTemplate"})Get<BindingMap>(key);
            new TeamFormation(Get<BindingMap>("formation")).Validate();
            Get<GameButton>("sweep");Get<GameText>("sweepLabel");Get<Image>("sweepIcon");Get<GameObject>("sweepRoot");
            var sweep=Get<BindingMap>("sweepPanel");
            sweep.Require<BindingMap>("banner").Require<Image>("surface");
            foreach(string key in new[]{"close","confirm","cancel"})sweep.Require<GameButton>(key);
            foreach(string key in new[]{"title","summary","cost","closeHint","confirmLabel","cancelLabel"})sweep.Require<GameText>(key);
            new QuantitySelect(sweep.Require<BindingMap>("quantity")).Validate();
            foreach(string key in new[]{"bossPanel","effectPanel"})Get<BindingMap>(key).Require<GameButton>("close");
            Get<GameObject>("bossRoot");Get<GameObject>("effectRoot");
        }
    }
}
