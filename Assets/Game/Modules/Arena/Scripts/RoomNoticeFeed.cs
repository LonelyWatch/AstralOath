using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.Arena
{
    // One notification subscription per current membership, independent of room/draft view scopes.
    public sealed class RoomNoticeFeed:IDisposable
    {
        readonly Func<long,bool,CancellationToken,Task<ArenaMessage[]>> read;
        readonly Action<ArenaMessage> received;
        readonly Func<string> ownId;
        readonly CancellationTokenSource lifetime;
        Task observing;
        bool disposed;
        public RoomNoticeFeed(Func<long,bool,CancellationToken,Task<ArenaMessage[]>> read,Action<ArenaMessage> received,Func<string> ownId,CancellationToken owner)
        {this.read=read??throw new ArgumentNullException(nameof(read));this.received=received??throw new ArgumentNullException(nameof(received));this.ownId=ownId;lifetime=CancellationTokenSource.CreateLinkedTokenSource(owner);}
        public Task ObserveAsync()=>observing??(observing=Observe());
        async Task Observe()
        {
            var token=lifetime.Token;long cursor=0;bool baseline=true;int retry=0;
            while(!token.IsCancellationRequested)
            {
                try
                {
                    var page=await read(cursor,!baseline,token);token.ThrowIfCancellationRequested();
                    if(page==null)throw new InvalidOperationException("Missing room message page.");
                    foreach(var message in page.OrderBy(value=>value.id))
                    {
                        if(message.id<=cursor)continue;cursor=message.id;
                        if(!baseline&&message.player!=null&&message.player.id!=ownId?.Invoke()&&(message.kind=="text"||message.kind=="sticker"))received(message);
                    }
                    if(baseline&&page.Length<100)baseline=false;
                    retry=0;
                }
                catch(OperationCanceledException)when(token.IsCancellationRequested){return;}
                catch(ArenaRequestException error)when(error.Code=="room_not_found"||error.Code=="room_not_joined"||error.Code=="unauthorized"){return;}
                catch(Exception)
                {
                    try{await Task.Delay(Math.Min(8000,1000*(1<<Math.Min(retry++,3))),token);}catch(OperationCanceledException)when(token.IsCancellationRequested){return;}
                }
            }
        }
        public void Dispose(){if(disposed)return;disposed=true;lifetime.Cancel();lifetime.Dispose();}
    }
}
