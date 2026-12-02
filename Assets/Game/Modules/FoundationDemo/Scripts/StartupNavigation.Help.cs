using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using UnityEngine;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        SocialPanel helpPanel;
        bool openingHelp;
        Func<string> helpShortcut;

        async Task ShowHelpAsync(string shortcut,CancellationToken owner)
        {
            if(openingHelp || helpPanel?.IsOpen==true)return;
            openingHelp=true;
            try
            {
                var panel=new SocialPanel(parent,220,owner,fadePortal:false);
                helpPanel=panel;
                await panel.OpenAsync(async scope=>
                {
                    var view=await panel.CreateViewAsync<HelpPanel>(views,assets,scope);
                    var data=await assets.LoadAsync<TextAsset>(HelpCatalog.Address,scope);
                    scope.Token.ThrowIfCancellationRequested();
                    new HelpPanelBinder(view,HelpCatalog.Parse(data.text),assets,scope,panel.Close,shortcut);
                });
            }
            finally{openingHelp=false;}
        }

        static string HeaderHelp(AccountHeaderPage page)=>page switch
        {
            AccountHeaderPage.WorldArena=>"inforta_1",
            AccountHeaderPage.Tower=>"infoaren_1",
            AccountHeaderPage.TowerFormation=>"infounit1_6",
            AccountHeaderPage.Bag=>"infoinve1_1",
            AccountHeaderPage.ArtifactBag=>"infoinve1_4",
            AccountHeaderPage.Skill=>"growth_4",
            AccountHeaderPage.Growth=>"growth_1",
            _=>"infounit1_2"
        };
    }
}
