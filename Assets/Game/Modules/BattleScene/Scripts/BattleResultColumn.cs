using System.Globalization;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    public sealed class BattleResultColumn : UIBaseView
    {
        public override string PrefabPath => "battle/result-column";
        internal void Bind(GameObject root) => BindTo(root);

        internal void SetHero(BattleUnitSnapshot unit, Sprite face, bool mvp, BattleOnlineTransitionAssets assets, BattleOnlineTransitionAssets.Copy copy)
        {
            Bindings.Require<Image>("face").sprite = face;
            bool ally = unit.Slot.Side == BattleSide.Ally;
            Bindings.Require<Image>("frame").color = ally ? Color.white : Color.red;
            Bindings.Require<GameText>("percent").color = ally ? Color.white : Color.red;
            Bindings.Require<GameObject>("mvp").SetActive(mvp);
            Bindings.Require<GameText>("mvpLabel").text = copy.resultMvp;
            int kills = unit.Contribution.Kills;
            var badge = Bindings.Require<Image>("kill");
            badge.gameObject.SetActive(kills > 0 && kills <= assets.resultKills.Length);
            if (badge.gameObject.activeSelf) badge.sprite = assets.resultKills[kills - 1];
            var overflow = Bindings.Require<GameText>("killOverflow");
            overflow.gameObject.SetActive(kills > assets.resultKills.Length);
            if (overflow.gameObject.activeSelf) overflow.text = string.Format(CultureInfo.InvariantCulture, copy.resultKillCount, kills);
            Bindings.Require<GameObject>("turn").SetActive(unit.Contribution.FirstTurn > 0);
            Bindings.Require<GameText>("turnLabel").text = unit.Contribution.FirstTurn.ToString(CultureInfo.InvariantCulture);
        }

        internal void SetValues(long[] values, int firstIcon, Sprite[] icons, long maximum, int share)
        {
            var percent = Bindings.Require<GameText>("percent");
            percent.text = share + "%";
            var hour = (RectTransform)Bindings.Require<GameObject>("turn").transform;
            float left = percent.GetPreferredValues(percent.text).x * .5f + hour.rect.width * .5f + 3f;
            hour.anchoredPosition = new Vector2(-Mathf.Max(51f, left), hour.anchoredPosition.y);
            for (int i = 0; i < 3; ++i)
            {
                var track = Bindings.Require<RectTransform>("track" + i);
                track.gameObject.SetActive(i < values.Length);
                if (!track.gameObject.activeSelf) continue;
                track.anchoredPosition = new Vector2((i - (values.Length - 1) * .5f) * 36f, 162f);
                long value = values[i];
                float height = maximum > 0 ? 400f * ((float)value / maximum) : 0;
                var bar = Bindings.Require<RectTransform>("bar" + i);
                bar.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, height);
                var icon = Bindings.Require<Image>("icon" + i);
                icon.sprite = icons[firstIcon + i];
                icon.rectTransform.anchoredPosition = new Vector2(height + 14f, 0);
                var color = i == 0 ? new Color32(36, 154, 226, 255) : i == 1 ? new Color32(137, 198, 41, 255) : new Color32(255, 177, 55, 255);
                icon.color = value == 0 ? new Color(1, 1, 1, .09f) : Color.white;
                bar.GetComponent<Image>().color = color;
                var number = Bindings.Require<GameText>("amount" + i);
                number.text = value > 0 ? value.ToString("N0", CultureInfo.InvariantCulture) : "";
                number.color = color;
                number.rectTransform.anchoredPosition = new Vector2(height + 32f, 0);
            }
        }
    }
}
