using System;
using System.Globalization;
using AstralOath.Client.Common;
using UnityEngine;

namespace AstralOath.Client.Home
{
    public enum AccountHeaderPage { Home, Bag, ArtifactBag, Hero, Growth, Skill, Tower, TowerFormation, WorldArena }

    public sealed class AccountHeader : UIBaseView
    {
        public const string InstancePrefix = "Header";
        public override string PrefabPath => "home/account-header";
        public static readonly string[] WalletKeys = { "flags", "conquest", "powder", "mola", "energy", "gold", "crystals" };
        public static readonly string[] ActionKeys = { "notifications", "bag", "mail", "chat", "more" };

        public static bool TryGetPage(BindingMap instance, out AccountHeaderPage page)
        {
            page = default;
            return instance.name.StartsWith(InstancePrefix, StringComparison.Ordinal) &&
                Enum.TryParse(instance.name.Substring(InstancePrefix.Length), out page);
        }

        public static void ShowPage(BindingMap map, AccountHeaderPage page) => ShowPage(map, page, true);

        public static void ShowPage(BindingMap map, AccountHeaderPage page, bool actionsAvailable)
        {
            var help = map.Require<GameButton>("help");
            help.gameObject.SetActive(page != AccountHeaderPage.Home);
            var helpRect = (RectTransform)help.transform;
            float helpX = page == AccountHeaderPage.WorldArena ? 404f :
                page == AccountHeaderPage.Bag || page == AccountHeaderPage.ArtifactBag ? 295f : 330f;
            helpRect.anchoredPosition = new Vector2(helpX, helpRect.anchoredPosition.y);
            foreach (var key in WalletKeys)
            {
                bool show = key switch
                {
                    "flags" => page == AccountHeaderPage.Home || page == AccountHeaderPage.Tower || page == AccountHeaderPage.TowerFormation,
                    "conquest" => page == AccountHeaderPage.Tower || page == AccountHeaderPage.TowerFormation,
                    "powder" => page == AccountHeaderPage.ArtifactBag,
                    "mola" => page == AccountHeaderPage.Skill,
                    "energy" => page == AccountHeaderPage.Home || page == AccountHeaderPage.Hero || page == AccountHeaderPage.Growth,
                    "gold" => page != AccountHeaderPage.Home,
                    _ => true
                };
                map.Require<GameObject>(key + "Token").SetActive(show);
            }
            foreach (var key in ActionKeys)
            {
                bool bag = page == AccountHeaderPage.Bag || page == AccountHeaderPage.ArtifactBag;
                bool restricted = bag || page == AccountHeaderPage.Growth || page == AccountHeaderPage.Skill;
                bool bright = actionsAvailable && (!restricted || key == "chat" || key == "more" || bag && key == "bag");
                var group = map.Require<CanvasGroup>(key + "Group");
                // The recorded disabled glyph is about 91/255 over the blue header.
                // A CanvasGroup attenuates linear light in this project.
                group.alpha = bright ? 1f : .10f;
                group.interactable = bright && !(bag && key == "bag");
                group.blocksRaycasts = group.interactable;
            }
        }

        public static void FitHelp(BindingMap map,GameText title)
        {
            if(!map)return;
            var help=(RectTransform)map.Require<GameButton>("help").transform;
            var rect=title.rectTransform;
            title.enableWordWrapping=false;
            title.fontSizeMax=37f;
            title.fontSizeMin=22f;
            title.enableAutoSizing=true;
            var width=title.GetPreferredValues(title.text,Mathf.Infinity,Mathf.Infinity).x;
            float end=rect.anchoredPosition.x+Mathf.Min(rect.rect.width,width)*rect.localScale.x;
            help.anchoredPosition=new Vector2(Mathf.Max(295f,end+125f),help.anchoredPosition.y);
        }

        public static void Amount(BindingMap map, string key, long? value, long? capacity = null)
        {
            var label = map.Require<GameText>(key + "Value");
            label.richText = true;
            string number = value?.ToString("N0", CultureInfo.InvariantCulture) ?? "—";
            label.text = capacity.HasValue ? number + "<color=#9B9FA4>/" + capacity.Value.ToString("N0", CultureInfo.InvariantCulture) + "</color>" : number;
        }

        public override void Validate()
        {
            foreach (var key in WalletKeys)
            {
                Bindings.Require<GameObject>(key + "Token");
                Bindings.Require<GameText>(key + "Value");
            }
            foreach (var key in ActionKeys) Bindings.Require<CanvasGroup>(key + "Group");
        }
    }
}
