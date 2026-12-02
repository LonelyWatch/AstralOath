using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AstralOath.Client.Arena
{
    public sealed class BattleRecordApi : IDisposable
    {
        private readonly Uri endpoint;
        private readonly string bearer;
        private readonly HttpClient http;
        private readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        private bool disposed;
        public BattleRecordApi(Uri endpoint,string bearer)
        {
            if(endpoint==null||!endpoint.IsAbsoluteUri||string.IsNullOrWhiteSpace(bearer))throw new ArgumentException("Incomplete battle-record session.");
            this.endpoint=endpoint;this.bearer=bearer;
            http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=!endpoint.IsLoopback});
        }
        public async Task<JObject> ListAsync(bool all,string before,CancellationToken token)=>await Get("/api/battle-records?scope="+(all?"all":"mine")+"&limit=20"+(before==null?"":"&before="+Uri.EscapeDataString(before)),token);
        public Task<JObject> DetailAsync(string id,CancellationToken token)=>Get("/api/battle-records/"+Id(id),token);
        public async Task<string> TapeAsync(string id,CancellationToken token)
        {
            var frames=new JArray();int cursor=-1;long characters=0;
            do
            {
                var page=await Get("/api/battle-records/"+Id(id)+"/replay?after="+cursor+"&limit=50",token);
                if(page["steps"]is not JArray rows)throw new InvalidDataException("record.replay.invalid");
                characters+=page.ToString(Formatting.None).Length;
                if(characters>64*1024*1024)throw new InvalidDataException("record.replay.invalid");
                foreach(var frame in rows)frames.Add(frame.DeepClone());
                if(frames.Count>10001)throw new InvalidDataException("record.replay.invalid");
                if(page["nextCursor"]==null||page["nextCursor"].Type==JTokenType.Null)break;
                int next=(int)page["nextCursor"];
                if(next<=cursor||rows.Count==0)throw new InvalidDataException("record.replay.invalid");
                cursor=next;
            }while(true);
            return frames.ToString(Formatting.None);
        }
        private async Task<JObject> Get(string route,CancellationToken token)
        {
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token,lifetime.Token);deadline.CancelAfter(TimeSpan.FromSeconds(10));
            using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(endpoint,route));
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
            using var response=await http.SendAsync(request,HttpCompletionOption.ResponseContentRead,deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            if(!response.IsSuccessStatusCode)throw new IOException("record.error");
            string body=await response.Content.ReadAsStringAsync();deadline.Token.ThrowIfCancellationRequested();
            if(body.Length>16*1024*1024)throw new InvalidDataException("record.replay.invalid");
            return JObject.Parse(body);
        }
        private static string Id(string id)
        {
            if(string.IsNullOrEmpty(id)||id.Length>20||!ulong.TryParse(id,out var n)||n==0||id.Any(c=>c<'0'||c>'9'))throw new ArgumentException("Invalid record id.");
            return id;
        }
        public void Dispose(){if(disposed)return;disposed=true;lifetime.Cancel();http.Dispose();lifetime.Dispose();}
    }
}
