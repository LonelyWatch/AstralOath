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

        private async Task OpenAttendanceAsync(CancellationToken owner, bool automatic)
        {
            if (openingAttendance || attendancePanel?.IsOpen == true) return;
            openingAttendance = true;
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
                    var view = await views.CreateAsync<MerurinAttendance>(assets,panel.Parent,scope);
                    var art = await assets.LoadAsync<MerurinAttendanceArt>(MerurinAttendanceArt.Address,scope);
                    scope.Token.ThrowIfCancellationRequested();
                    new MerurinAttendanceBinder().Open(view,state,art,locale,scope,panel.Close,(map,origin,reward)=>
                        ItemTooltipBinder.Show(map,origin,locale.Resolve("attendance.reward"),reward.name,reward.description,
                            375,string.Format(locale.Resolve("attendance.quantity"),reward.quantity),preferRight:true),newlyClaimed);
                });
            }
            catch (OperationCanceledException) when (owner.IsCancellationRequested) { }
            catch (Exception error) when (!owner.IsCancellationRequested)
            {
                Debug.LogWarning("Merurin attendance: "+error.GetType().Name);
                if (!automatic)
                    await ShowFeatureNoticeAsync(locale.Resolve("attendance.title"),locale.Resolve("attendance.retry"),owner);
            }
            finally { openingAttendance = false; }

            Task<AttendanceCalendar> Claim(string day) => ReadFeature<AttendanceCalendar>(path+"/claim",
                JsonUtility.ToJson(new ClaimAttendanceDay { serviceDay=day }),owner);
        }
    }
}
