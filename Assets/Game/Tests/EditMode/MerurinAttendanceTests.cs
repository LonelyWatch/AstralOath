using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class MerurinAttendanceTests
    {
        [Test]
        public void BoardHasTwentyEightInstancesOfOneRewardCellAndTheMailTooltip()
        {
            const string folder = "Assets/Game/Modules/Home/Res/Prefab/";
            var board = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "MerurinAttendance.prefab");
            Assert.That(board, Is.Not.Null);
            var binding = board.GetComponent<BindingMap>();
            foreach (var day in Enumerable.Range(1, 28))
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(binding.Require<BindingMap>("day"+day).gameObject)),
                    Is.EqualTo(folder + "MerurinAttendanceDay.prefab"));
            Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(binding.Require<BindingMap>("itemTooltip").gameObject)),
                Is.EqualTo("Assets/Game/Common/Res/Prefab/ItemTooltip.prefab"));
            var art = AssetDatabase.LoadAssetAtPath<MerurinAttendanceArt>("Assets/Game/Modules/Home/Res/Attendance/MerurinAttendanceArt.asset");
            Assert.That(art.icons.Length, Is.EqualTo(11));
            Assert.That(art.icons.All(sprite => sprite), Is.True);
            Assert.That(art.fallbackIcon, Is.Not.Null);
            var amount = binding.Require<BindingMap>("day1").Require<GameText>("quantity");
            Assert.That(amount.fontSharedMaterial.GetFloat("_OutlineWidth"), Is.GreaterThan(.1f));
            Assert.That(amount.fontSharedMaterial.GetFloat("_FaceDilate"),Is.InRange(.2f,.26f));
            Assert.That(binding.Require<MerurinClaimEffect>("claimEffect").material.GetFloat("_HaloTrim"),Is.InRange(.25f,.65f));
            Assert.That(amount.fontSharedMaterial.GetColor("_OutlineColor").grayscale, Is.LessThan(.1f));
            Assert.That(binding.Require<BindingMap>("itemTooltip").GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            Assert.That(binding.Require<MerurinClaimEffect>("claimEffect").enabled, Is.False);
        }

        [Test]
        public void LostClaimReplyReadsCommittedDayBeforeTryingAnotherGrant()
        {
            var state = new AttendanceCalendar { serviceDay="2026-11-29",canClaim=true };
            int reads=0, grants=0, refreshed=0;
            var shown=MerurinAttendanceSession.OpenAsync(true,CancellationToken.None,
                ()=>{reads++;return Task.FromResult(state);}, day=>
                {
                    Assert.That(day, Is.EqualTo(state.serviceDay));
                    grants++; state.claimedDays++; state.canClaim=false;
                    throw new IOException("Lost committed response");
                },()=>++refreshed).GetAwaiter().GetResult();
            Assert.That(shown.claimedDays,Is.EqualTo(1));
            Assert.That(reads,Is.EqualTo(2));
            Assert.That(grants,Is.EqualTo(1));
            Assert.That(refreshed,Is.EqualTo(1));
        }
    }
}
