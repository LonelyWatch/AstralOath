#if UNITY_EDITOR
using File = global::AstralOath.Editor.NameFiles;
#else
using File = global::System.IO.File;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        private IEnumerator PopulateCaptureWallet(BindingMap page,Uri endpoint,Func<CancellationToken,Task<string>> bearer,BindingScope scope)
        {
            // Direct binder fixtures do not install StartupNavigation. Read the same real
            // wallet endpoint to populate their header, without inventing capture balances.
            using var api=new AstralOath.Client.Mail.MailApi(endpoint,bearer);
            var request=api.SummaryAsync(scope.Token);
            yield return Wait(()=>request.IsCompleted,"Capture wallet did not load.");
            var summary=request.GetAwaiter().GetResult();
            foreach(var header in page.GetComponentsInChildren<BindingMap>(true).Where(m=>AccountHeader.TryGetPage(m,out _)))
            {
                AccountHeader.Amount(header,"flags",summary.balances.flags,summary.balances.flagCap);
                AccountHeader.Amount(header,"conquest",summary.balances.conquestPoints);
                AccountHeader.Amount(header,"gold",summary.balances.gold);
                AccountHeader.Amount(header,"crystals",summary.balances.crystals);
                AccountHeader.Amount(header,"energy",summary.energy.balance,summary.energy.naturalCap);
            }
        }

        private IEnumerator CaptureTrainingEntry(BindingMap growth)
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR");
            if(string.IsNullOrWhiteSpace(folder))yield break;
            var live=growth.Require<RawImage>("live");
            yield return Wait(()=>live.texture && live.isActiveAndEnabled,"Training portrait did not become visible.");
            var frames=new System.Collections.Generic.Dictionary<string,Texture2D>();
            var measures=new System.Collections.Generic.List<string>();
            double started=Time.realtimeSinceStartupAsDouble;
            try
            {
                foreach(int ms in new[]{0,60,120,180,250,360,460})
                {
                    while(Time.realtimeSinceStartupAsDouble-started<ms/1000.0)yield return null;
                    var camera=Resources.FindObjectsOfTypeAll<Camera>().Single(c=>c.targetTexture==live.texture);
                    int actualMs=Mathf.RoundToInt((float)(Time.realtimeSinceStartupAsDouble-started)*1000);
                    measures.Add(actualMs+","+camera.orthographicSize.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                    yield return Capture("entry-zoom-"+ms,2464,1200,frames);
                }
                foreach(var frame in frames)File.WriteAllBytes(frame.Key,frame.Value.EncodeToPNG());
                File.WriteAllLines(Path.Combine(folder,"entry-zoom.csv"),new[]{"elapsedMs,orthographicSize"}.Concat(measures));
            }
            finally {foreach(var frame in frames)UnityEngine.Object.Destroy(frame.Value);}
        }

        [UnityTest]
        public IEnumerator BothPotionPickersFrameTheSameHeroesAsTheOriginalVideo()
        {
            var path=Environment.GetEnvironmentVariable("ASTRAL_POTION_REFERENCE_FIXTURE");
            if(!File.Exists(path))Assert.Ignore("Requires the isolated source-hero fixture.");
            var fixture=JsonUtility.FromJson<PotionFixture>(File.ReadAllText(path));
            Assert.That(Uri.TryCreate(fixture.url,UriKind.Absolute,out var endpoint) && endpoint.IsLoopback);
            using var scope=new BindingScope(CancellationToken.None);
            Task<string> Bearer(CancellationToken _)=>Task.FromResult(fixture.token);
            using var api=new HeroInventoryApi(endpoint,Bearer,scope.Token);
            var snapshot=api.FetchAsync(scope.Token);
            var inventory=api.FetchGrowthBagAsync(scope.Token);
            yield return Wait(()=>snapshot.IsCompleted && inventory.IsCompleted,"Reference inventory did not load.");
            var pageTask=OpenArtifactWindow(false,scope,api,null,null);
            yield return Wait(()=>pageTask.IsCompleted,"Reference bag did not open.");
            var page=pageTask.GetAwaiter().GetResult();
            yield return PopulateCaptureWallet(page,endpoint,Bearer,scope);
            var bag=page.Require<BindingMap>("bagGrowth");
            var picker=page.Require<BindingMap>("bagPotionPicker");
            ClickVisibleCenter(page,"tabTools");
            BindingMap[] Rows(BindingMap map)=>map.Require<GridLayoutGroup>("grid").transform
                .GetComponentsInChildren<BindingMap>().Where(m=>m.transform.parent==map.Require<GridLayoutGroup>("grid").transform).ToArray();
            yield return Wait(()=>Rows(bag).Length>0,"Reference tools did not appear.");
            foreach(var sample in new[]{("ascend","c1002"),("awaken","c1024")})
            {
                var potion=inventory.GetAwaiter().GetResult().items.Single(i=>i.action==sample.Item1);
                var hero=snapshot.GetAwaiter().GetResult().heroes.Single(h=>h.templateId==sample.Item2);
                ClickVisibleCenter(Rows(bag).Single(r=>r.name==global::AstralOath.Client.Core.NodeLabel.Format(potion.itemId)),"select");
                ClickVisibleCenter(bag,"use");
                yield return Wait(()=>picker.gameObject.activeInHierarchy && Rows(picker).Any(r=>r.name==global::AstralOath.Client.Core.NodeLabel.Format(hero.instanceId)),"Reference candidate is missing.");
                yield return new WaitForSecondsRealtime(.23f);
                ClickVisibleCenter(Rows(picker).Single(r=>r.name==global::AstralOath.Client.Core.NodeLabel.Format(hero.instanceId)),"choose");
                yield return Wait(()=>picker.Require<RawImage>("live").texture,"Reference live portrait is missing.");
                var ranks=api.FetchGrowthAsync(hero.instanceId,scope.Token);
                yield return Wait(()=>ranks.IsCompleted,"Reference hero skill ranks did not load.");
                var expected=ranks.GetAwaiter().GetResult().skills.Select(x=>x.rank).ToArray();
                Assert.That(expected,Is.EqualTo(sample.Item1=="awaken"?new[]{4,2,3}:new[]{0,0,0}));
                var badges=Enumerable.Range(0,3).Select(i=>picker.Require<BindingMap>("skillButton"+i).Require<BindingMap>("enhancement")).ToArray();
                bool Shows(int[] values) => badges.Select((badge,i)=>badge.gameObject.activeSelf==(values[i]>0) &&
                    (values[i]==0 || badge.Require<GameText>("label").text=="+"+values[i])).All(matches=>matches);
                yield return Wait(()=>Shows(expected),"Shared skill corners do not show this hero's own ranks.");
                if(sample.Item1=="awaken")
                {
                    var second=Rows(picker).First(row=>row.name!=global::AstralOath.Client.Core.NodeLabel.Format(hero.instanceId));
                    string secondId=InstanceIdForRow(second.name,snapshot.GetAwaiter().GetResult().heroes.Select(item=>item.instanceId));
                    var secondState=api.FetchGrowthAsync(secondId,scope.Token);
                    yield return Wait(()=>secondState.IsCompleted,"Could not read the second candidate.");
                    var zero=secondState.GetAwaiter().GetResult().skills.Select(skill=>skill.rank).ToArray();
                    Assert.That(zero,Is.EqualTo(new[]{0,0,0}));
                    ClickVisibleCenter(second,"choose");
                    Assert.That(Shows(zero),"The previous hero's nonzero corners must clear immediately.");
                    ClickVisibleCenter(Rows(picker).Single(row=>row.name==global::AstralOath.Client.Core.NodeLabel.Format(hero.instanceId)),"choose");
                    yield return Wait(()=>Shows(expected),"A superseded selection changed the current skill ranks.");
                }
                yield return new WaitForSecondsRealtime(.32f);
                Assert.That(picker.Require<GameText>("name").text,Is.EqualTo(sample.Item2=="c1002"?"赛西莉亚":"伊赛丽亚"));
                yield return Capture("potion-source-"+sample.Item1,2464,1200);
                ClickVisibleCenter(picker,"cancel");
                yield return Wait(()=>!picker.gameObject.activeSelf,"Reference picker did not finish fading out.");
            }
        }
    }
}
#endif
