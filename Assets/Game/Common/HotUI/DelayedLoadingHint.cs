using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.Common
{
    // Delays only the hint. The operation starts immediately and owns final UI state.
    public static class DelayedLoadingHint
    {
        public const int DelayMilliseconds=350;

        public static async Task RunAsync(Func<Task> operation,Action show,CancellationToken lifetime)
        {
            if(operation==null)throw new ArgumentNullException(nameof(operation));
            await RunAsync(async()=>{await operation();return true;},show,lifetime);
        }

        public static async Task<T> RunAsync<T>(Func<Task<T>> operation,Action show,CancellationToken lifetime)
        {
            if(operation==null)throw new ArgumentNullException(nameof(operation));
            if(show==null)throw new ArgumentNullException(nameof(show));
            lifetime.ThrowIfCancellationRequested();
            var pending=operation()??throw new InvalidOperationException("A loading operation must return a Task.");
            using var timer=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            Exception hintFailure=null;
            try
            {
                if(!pending.IsCompleted)
                {
                    var elapsed=Task.Delay(DelayMilliseconds,timer.Token);
                    if(await Task.WhenAny(pending,elapsed)==elapsed&&!pending.IsCompleted&&!lifetime.IsCancellationRequested)
                    {
                        try{show();}
                        catch(Exception error){hintFailure=error;}
                    }
                }
                try
                {
                    // Always observe the business task, even if the UI callback failed.
                    var result=await pending;
                    lifetime.ThrowIfCancellationRequested();
                    if(hintFailure!=null)ExceptionDispatchInfo.Capture(hintFailure).Throw();
                    return result;
                }
                catch(Exception error)when(hintFailure!=null&&!ReferenceEquals(error,hintFailure))
                {
                    throw new AggregateException("The loading hint and operation both failed.",hintFailure,error);
                }
            }
            finally{timer.Cancel();}
        }
    }
}
