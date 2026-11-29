using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.Home
{
    public static class MerurinAttendanceSession
    {
        public static async Task<AttendanceCalendar> OpenAsync(bool automatic, CancellationToken token, Func<Task<AttendanceCalendar>> read,
            Func<string,Task<AttendanceCalendar>> claim, Action received)
        {
            var state = await read();
            if (!state.canClaim) return automatic ? null : state;
            try { state = await claim(state.serviceDay); }
            catch (IOException) when (!token.IsCancellationRequested)
            {
                // A response can be lost after commit or the service day can change while the panel opens.
                state = await read();
                if (state.canClaim) state = await claim(state.serviceDay);
            }
            received();
            return state;
        }
    }
}
