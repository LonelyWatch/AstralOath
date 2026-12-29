using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        AudioClip memoryRise;
        BindingScope memoryAudio;
        async Task PrepareMemoryAudioAsync(BindingScope window)
        {
            if(LevelVoiceAssets==null || memoryAudio!=null)return;
            var scope=memoryAudio=new BindingScope(window.Token);
            window.Add(() => { memoryRise=null;memoryAudio=null;scope.Dispose(); });
            try
            {
                var clip=await LevelVoiceAssets.LoadAsync<AudioClip>(UiAudioPlayback.ClipAddress("UiAscensionLight"),scope);
                if(!scope.Token.IsCancellationRequested && scope==memoryAudio)memoryRise=clip;
            }
            catch(OperationCanceledException) when(scope.Token.IsCancellationRequested){}
            catch(Exception error){Debug.LogWarning("Imprint sound unavailable: "+error.GetType().Name);}
        }

        void PlayMemoryRise()
        {
            if(memoryRise)growthSounds.Play(G<AudioSource>("growthAudio"),memoryRise);
        }

        HeroGrowthCommand pendingMemory;
        string pendingMemoryId;

        // 先列出本次报价允许消耗的英雄，再按名册顺序显示同组受保护的实例。旧索引仅匹配同模板。
        HeroInventoryItem[] MemorySources()
        {
            var allowed = new HashSet<string>(growthState.imprintSources ?? Array.Empty<string>(), StringComparer.Ordinal);
            var available = new List<HeroInventoryItem>();
            var protectedCopies = new List<HeroInventoryItem>();
            bool showProtected = growthState.imprintRank < MemoryLimit();
            string family = artwork[selected.templateId].imprintFamily;
            foreach (var hero in snapshot?.heroes ?? Array.Empty<HeroInventoryItem>())
            {
                if (hero.instanceId == selected.instanceId) continue;
                if (allowed.Contains(hero.instanceId)) available.Add(hero);
                else if (showProtected && (hero.templateId == selected.templateId ||
                         !string.IsNullOrEmpty(family) && artwork.TryGetValue(hero.templateId, out var art) &&
                         art.imprintFamily == family))
                    protectedCopies.Add(hero);
            }
            available.AddRange(protectedCopies);
            return available.ToArray();
        }

        HeroGrowthItem[] MemoryMaterials() =>
            (growthState.items ?? Array.Empty<HeroGrowthItem>()).Where(x=>x.action=="imprint").ToArray();
        int MemoryHeroGold()=>growthState.imprintSourceGold;
        HomeHeroArt.Imprint MemoryTable => artwork[selected.templateId].imprint;
        bool HasMemoryQuote => selected != null && growthState != null &&
            growthState.instanceId == selected.instanceId && growthState.heroId == selected.templateId;
        bool MemorySelf => HasMemoryQuote ? growthState.imprintSelf : selected.imprintSelf;

        // hero（HeroInventoryItem）为名册实例，state（HeroGrowthState）为同一实例的服务端养成回执。
        // 返回 bool，是否有刻印变化需要同步战斗力及装备页。相同模板的另一份英雄不能共用刻印。
        static bool SyncImprint(HeroInventoryItem hero, HeroGrowthState state)
        {
            if (hero == null || state == null || hero.instanceId != state.instanceId || hero.templateId != state.heroId)
                return false;
            if (hero.imprintRank == state.imprintRank && hero.imprintUnlocked == state.imprintUnlocked &&
                hero.imprintSelf == state.imprintSelf) return false;
            hero.imprintRank = state.imprintRank;
            hero.imprintSelf = state.imprintSelf;
            hero.imprintUnlocked = state.imprintUnlocked;
            return true;
        }
        MatchCollection MemoryRows => Regex.Matches((MemorySelf ? MemoryTable?.focus : MemoryTable?.release) ?? "",
            @"(SSS|SS|S|A|B|C|D)\s+(\+[^\s]+)");
        int MemoryLimit()=>MemoryRows.Count;
        string MemoryGrade(int rank)
        {
            var rows=MemoryRows;
            return rank>0 && rank<=rows.Count ? rows[rank-1].Groups[1].Value : "";
        }

        string MemoryBonus(int rank)
        {
            var rows=MemoryRows;
            string stat=MemorySelf ? MemoryTable?.selfStat : MemoryTable?.stat;
            bool percent=rows.Count>0 ? rows[0].Groups[2].Value.EndsWith("%",StringComparison.Ordinal) : stat?.Contains("%")==true;
            return (stat??"").Replace(" %","")+" "+(rank>0 && rank<=rows.Count ? rows[rank-1].Groups[2].Value :
                percent ? "+0%" : "+0");
        }

        Sprite MemoryMark(int rank) => MemorySelf && rank>0 ? G<Image>("focusMark").sprite :
            artwork[selected.templateId].imprintFormation;

        Color MemoryColor(int rank) => MemoryGrade(rank) switch
        {
            "" => new Color32(140,143,149,255), "D"=>new Color32(235,237,241,255),
            "C"=>new Color32(122,223,109,255), "B"=>new Color32(68,166,250,255),
            "A"=>new Color32(202,103,252,255), _=>new Color32(245,70,48,255)
        };

        Task<bool> SubmitMemoryAsync(string[] sourceIds, HeroGrowthItem material, int quantity) =>
            WriteMemoryAsync(new HeroGrowthCommand
            {
                action="imprint", sourceInstanceIds=sourceIds, itemId=material?.itemId,
                quantity=material==null ? 0 : quantity,
                expectedCost=material==null ? sourceIds.Length*MemoryHeroGold() : quantity*material.gold
            });

        Task<bool> ChangeImprintAsync(bool unlock,bool self) =>
            WriteMemoryAsync(new HeroGrowthCommand { action=unlock?"imprintUnlock":"imprintSwitch",imprintSelf=self });

        // command（HeroGrowthCommand）为刻印、解锁或切换命令。返回 Task<bool>，本窗口收到匹配的有效回执时为 true。
        // 仅重试同一份尚未确认的报价，回执生效后才移除材料实例。动画不参与发奖或扣除。
        async Task<bool> WriteMemoryAsync(HeroGrowthCommand command)
        {
            if(sending || !HasMemoryQuote || growthApi==null)return false;
            var id=selected.instanceId;
            var lifetime=screen;
            var token=lifetime.Token;
            command.expectedHeroId=selected.templateId;
            command.expectedImprintRank=growthState.imprintRank;
            if(pendingMemory!=null && pendingMemoryId==id && pendingMemory.action==command.action &&
               pendingMemory.expectedImprintRank==command.expectedImprintRank && pendingMemory.imprintSelf==command.imprintSelf &&
               pendingMemory.itemId==command.itemId && pendingMemory.quantity==command.quantity &&
               pendingMemory.expectedCost==command.expectedCost &&
               (pendingMemory.sourceInstanceIds??Array.Empty<string>()).SequenceEqual(command.sourceInstanceIds??Array.Empty<string>()))
                command=pendingMemory;
            else command.requestId=Guid.NewGuid().ToString("N");
            // 与转职共用英雄名册写入保护，阻止投递刷新把提交前的旧名册覆盖回来。
            if(!formGate.Wait(0))return false;
            ++growthRead;
            ++formRevision;
            pendingMemory=command;
            pendingMemoryId=id;
            sending=true;
            try
            {
                var updated=await growthApi.ApplyGrowthAsync(id,command,token);
                token.ThrowIfCancellationRequested();
                if(screen!=lifetime || selected?.instanceId!=id || updated?.instanceId!=id || updated.heroId!=selected.templateId)
                    return false;
                pendingMemory=null;
                growthState=updated;
                SyncImprint(selected,updated);
                if(command.sourceInstanceIds?.Length>0 && snapshot?.heroes!=null)
                {
                    snapshot.heroes=snapshot.heroes.Where(hero=>!command.sourceInstanceIds.Contains(hero.instanceId)).ToArray();
                    snapshot.used=snapshot.heroes.Length;
                }
                growthBagState=new HeroGrowthBagState { items=updated.items, gold=updated.gold };
                SetGrowthTopBar(section??"hero",updated);
                Refresh(false);
                return true;
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){return false;}
            catch(Exception error)
            {
                if(error is HeroGrowthRejectedException)pendingMemory=null;
                if(screen==lifetime && !token.IsCancellationRequested)actionToast.Show(L("applyError"),lifetime);
                return false;
            }
            finally
            {
                if(screen==lifetime)sending=false;
                formGate.Release();
            }
        }
    }
}
