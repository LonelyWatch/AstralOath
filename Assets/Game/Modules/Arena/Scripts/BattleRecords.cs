using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    public sealed class BattleRecords : UIBaseView
    {
        public const string Address="arena/battle-records";
        public override string PrefabPath=>Address;
        internal BindingMap Map=>Bindings;
        public override void Validate()
        {
            foreach(var key in new[]{"back","mine","all","previous","next","detailClose","detailReplay"})Bindings.Require<GameButton>(key);
            Bindings.Require<ScrollRect>("list");Bindings.Require<GameObject>("row");Bindings.Require<GameObject>("detail");
            foreach(var key in new[]{"title","status","page","detailTitle","detailAlly","detailEnemy","detailStatus","detailReplayLabel","mineLabel","allLabel","previousLabel","nextLabel"})Bindings.Require<GameText>(key);
            var lineup = Bindings.Require<BindingMap>("lineup");
            lineup.Require<GameButton>("stats");
            for (int i=0; i<5; i++)
                foreach (string side in new[] { "blue", "red" })
                {
                    var card = lineup.Require<BindingMap>(side+i);
                    foreach (var key in new[] { "plate", "portrait", "mark", "filled" })
                        card.Require<Image>(key);
                }
            Bindings.Require<GameObject>("mineSelected");Bindings.Require<GameObject>("allSelected");
        }
        public static BattleRecords ForInstance(GameObject instance){var view=new BattleRecords();view.BindTo(instance);return view;}
    }
}
