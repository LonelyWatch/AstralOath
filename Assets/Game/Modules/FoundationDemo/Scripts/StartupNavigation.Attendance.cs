using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using AstralOath.Client.Common;
using UnityEngine;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private SocialPanel attendancePanel;
        private bool openingAttendance;
        [Serializable] private sealed class ClaimAttendanceDay { public string serviceDay; }

        private bool rookieFinished;
        private Task<RookieRewardArt> rookieArt;

        private Task<RookieRewardArt> RookieArt()
        {
            if (rookieArt == null || rookieArt.IsCanceled || rookieArt.IsFaulted)
                rookieArt = assets.LoadAsync<RookieRewardArt>(RookieRewardArt.Address, lifetime);
            return rookieArt;
        }

        private async Task<RookieRewardArt> OptionalRookieArt()
        {
            try { return await RookieArt(); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                Debug.LogWarning("Optional reward icons unavailable: " + error.GetType().Name);
                return null;
            }
        }

        private async Task OpenAttendanceAsync(CancellationToken owner, bool automatic, bool includeMerurin = true)
        {
            if (openingAttendance || attendancePanel?.IsOpen == true) return;
            openingAttendance = true;
            try
            {
                // Record today's login immediately, even while the courier calendar is open.
                var pending = rookieFinished ? null : ReadRookieAsync(owner, automatic);
                if (includeMerurin) await OpenMerurinAsync(owner, automatic);
                if (pending == null) return;
                var result = await pending;
                if (result.State == null) return;
                owner.ThrowIfCancellationRequested();
                var panel = new SocialPanel(parent, 175, owner);
                attendancePanel = panel;
                await panel.OpenAsync(async scope =>
                {
                    var view = await panel.CreateViewAsync<RookieCalendar>(views, assets, scope);
                    var art = await RookieArt();
                    scope.Token.ThrowIfCancellationRequested();
                    new RookieCalendarBinder().Open(view, result.State, art, locale, scope, panel.Close, result.Highlight);
                });
                rookieFinished = result.State.completed;
            }
            catch (OperationCanceledException) when (owner.IsCancellationRequested) { }
            catch (Exception error) when (!owner.IsCancellationRequested)
            {
                Debug.LogWarning("Rookie attendance: " + error.GetType().Name);
                bool full = error is System.IO.IOException && error.Message == "mailbox_full";
                if (full || !automatic)
                    await ShowFeatureNoticeAsync(locale.Resolve("rookie.title"),
                        locale.Resolve(full ? "gm.mail.full" : "attendance.retry"), owner);
            }
            finally { openingAttendance = false; }
        }

        private Task<(RookieState State, int Highlight)> ReadRookieAsync(CancellationToken owner, bool automatic)
        {
            const string path = "/api/attendance/rookie";
            return RookieCalendarSession.OpenAsync(automatic, owner, Read,
                day => ReadFeature<RookieState>(path + "/claim",
                    JsonUtility.ToJson(new ClaimAttendanceDay { serviceDay = day }), owner),
                () => QueueMailRefresh(0));

            async Task<RookieState> Read()
            {
                var state = await ReadFeature<RookieState>(path, null, owner);
                owner.ThrowIfCancellationRequested();
                rookieFinished = state.completed;
                return state;
            }
        }

        private async Task OpenMerurinAsync(CancellationToken owner, bool automatic)
        {
            const string path = "/api/attendance/merurin";
            try
            {
                bool newlyClaimed = false;
                var state=await MerurinAttendanceSession.OpenAsync(automatic,owner,()=>ReadFeature<AttendanceCalendar>(path,null,owner),
                    Claim,()=>{newlyClaimed=true;ReconcileAfterMail();QueueMailRefresh(0);});
                if (state == null) return;
                owner.ThrowIfCancellationRequested();
                var panel = new SocialPanel(parent,175,owner);
                attendancePanel = panel;
                await panel.OpenAsync(async scope =>
                {
                    var view = await panel.CreateViewAsync<MerurinAttendance>(views,assets,scope);
                    var art = await assets.LoadAsync<MerurinAttendanceArt>(MerurinAttendanceArt.Address,scope);
                    scope.Token.ThrowIfCancellationRequested();
                    new MerurinAttendanceBinder().Open(view,state,art,locale,scope,panel.Close,(map,origin,reward)=>
                    {
                        var kind=RewardItemText.Kind(reward.itemId);
                        var footer=string.Format(locale.Resolve("attendance.quantity"),reward.quantity);
                        var height=HoldTooltipBinding.FitDescription(map,reward.description,footer);
                        ItemTooltipBinder.Show(map,origin,string.IsNullOrEmpty(kind)?locale.Resolve("attendance.reward"):kind,
                            reward.name,reward.description,height,footer,preferRight:true);
                    },newlyClaimed);
                });
                // Wait through the closing fade. Disposing the home scope also releases the wait.
                var closed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (panel.Token.Register(() => closed.TrySetResult(true))) await closed.Task;
            }
            catch (OperationCanceledException) when (owner.IsCancellationRequested) { }
            catch (Exception error) when (!owner.IsCancellationRequested)
            {
                Debug.LogWarning("Merurin attendance: "+error.GetType().Name);
                if (!automatic)
                    await ShowFeatureNoticeAsync(locale.Resolve("attendance.title"),locale.Resolve("attendance.retry"),owner);
            }
            Task<AttendanceCalendar> Claim(string day) => ReadFeature<AttendanceCalendar>(path+"/claim",
                JsonUtility.ToJson(new ClaimAttendanceDay { serviceDay=day }),owner);
        }
    }
}
