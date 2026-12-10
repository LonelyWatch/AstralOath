using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Home
{
    public static class HomeNavDisplay
    {
        public static void Enable(GameButton button)
        {
            // Existing distributed prefabs retain the authored unavailable badge until regenerated.
            var badge=button.transform.Find(NodeLabel.Format("Unavailable source lock"));
            if(badge)badge.gameObject.SetActive(false);
            foreach(var label in button.GetComponentsInChildren<GameText>(true))
                label.color=label.name==NodeLabel.Format("Label decoration")?new Color32(255,255,255,25):Color.white;
        }
    }
}
