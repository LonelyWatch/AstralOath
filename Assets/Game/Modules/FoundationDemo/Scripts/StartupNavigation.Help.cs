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

        // shortcut 为目录快捷键，owner 为入口令牌，返回普通页面的帮助打开任务。
        Task ShowHelpAsync(string shortcut,CancellationToken owner) => OpenHelpPanel(shortcut,owner,null);

        // battleRoot 为可选战斗根，shortcut 为指南项，owner 控制窗口生命周期。战斗调用等待弹板彻底关闭。
        async Task OpenHelpPanel(string shortcut,CancellationToken owner,Transform battleRoot)
        {
            if(openingHelp || helpPanel?.IsOpen==true)return;
            openingHelp=true;
            try
            {
                var panel=new SocialPanel(battleRoot?battleRoot:parent,battleRoot?31160:220,owner,fadePortal:false);
                var closed=battleRoot?new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously):null;
                if(battleRoot)panel.Parent.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups=true;
                helpPanel=panel;
                await panel.OpenAsync(async scope=>
                {
                    if(closed!=null)scope.Add(()=>closed.TrySetResult(true));
                    var view=await panel.CreateViewAsync<HelpPanel>(views,assets,scope);
                    var data=await assets.LoadAsync<TextAsset>(HelpCatalog.Address,scope);
                    scope.Token.ThrowIfCancellationRequested();
                    new HelpPanelBinder(view,HelpCatalog.Parse(data.text),assets,scope,panel.Close,shortcut);
                });
                if(closed!=null)await closed.Task;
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
