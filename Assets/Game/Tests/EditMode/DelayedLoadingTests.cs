using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.Tests
{
    // The same pure C# contract also runs without a Unity process.
    internal static class LoadingContract
    {
        private static Task<int> Run(Func<Task<int>> operation,Action show,CancellationToken token=default)
        {
            var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("AstralOath.Client.Common.DelayedLoadingHint"))
                .FirstOrDefault(value=>value!=null);
            if(type==null)throw new InvalidOperationException("Shared delayed-loading API is not implemented.");
            var method=type.GetMethods(BindingFlags.Public|BindingFlags.Static).Single(m=>m.Name=="RunAsync"&&m.IsGenericMethodDefinition);
            try{return (Task<int>)method.MakeGenericMethod(typeof(int)).Invoke(null,new object[]{operation,show,token});}
            catch(TargetInvocationException error)when(error.InnerException!=null){ExceptionDispatchInfo.Capture(error.InnerException).Throw();throw;}
        }
        private static void Check(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        private static TaskCompletionSource<int> Gate()=>new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        public static async Task FastCompletionNeverShows()
        {
            int shown=0;int result=await Run(()=>Task.FromResult(7),()=>shown++);
            await Task.Delay(400);Check(result==7&&shown==0,"A fast operation flashed its loading hint.");
        }
        public static async Task SlowOperationShowsOnceAfter350ms()
        {
            int shown=0;long first=-1;var gate=Gate();var clock=Stopwatch.StartNew();
            var pending=Run(()=>gate.Task,()=>{shown++;first=clock.ElapsedMilliseconds;});
            await Task.Delay(450);Check(shown==1&&first>=350,"A slow operation did not respect the 350ms boundary.");
            gate.SetResult(8);Check(await pending==8,"The business result changed.");
            await Task.Delay(400);Check(shown==1,"A hint was shown more than once.");
        }
        public static async Task CancellationPreventsAClosedViewWrite()
        {
            using var owner=new CancellationTokenSource();int shown=0;
            var pending=Run(async()=>{await Task.Delay(10000,owner.Token);return 1;},()=>shown++,owner.Token);
            owner.Cancel();bool canceled=false;try{await pending;}catch(OperationCanceledException){canceled=true;}
            await Task.Delay(400);Check(canceled&&shown==0,"Cancellation wrote to the closed view.");
        }
        public static async Task BusinessFailureRemainsTheOriginalFailure()
        {
            var failure=new InvalidOperationException("business failure");int shown=0;Exception observed=null;
            try{await Run(()=>Task.FromException<int>(failure),()=>shown++);}catch(Exception error){observed=error;}
            Check(ReferenceEquals(observed,failure)&&shown==0,"The operation exception was lost or a fast failure flashed.");
        }
        public static async Task HintFailureStillObservesTheRunningOperation()
        {
            var failure=new InvalidOperationException("hint failure");var gate=Gate();int shown=0;
            var pending=Run(()=>gate.Task,()=>{shown++;throw failure;});
            await Task.Delay(450);Check(shown==1&&!pending.IsCompleted,"The running business task was abandoned after a hint failure.");
            gate.SetResult(9);Exception observed=null;try{await pending;}catch(Exception error){observed=error;}
            Check(ReferenceEquals(observed,failure),"The loading callback failure was swallowed.");
        }
        public static async Task BothFailuresRemainObservable()
        {
            var hint=new InvalidOperationException("hint failure");var business=new InvalidOperationException("business failure");
            var gate=Gate();var pending=Run(()=>gate.Task,()=>throw hint);
            await Task.Delay(450);gate.SetException(business);AggregateException observed=null;
            try{await pending;}catch(AggregateException error){observed=error;}
            Check(observed!=null&&observed.InnerExceptions.Contains(hint)&&observed.InnerExceptions.Contains(business),"One of the two failures was discarded.");
        }
        public static async Task SupersededOperationCannotShowTheNewViewHint()
        {
            using var old=new CancellationTokenSource();int oldShown=0,newShown=0;
            var previous=Run(async()=>{await Task.Delay(10000,old.Token);return 1;},()=>oldShown++,old.Token);
            old.Cancel();try{await previous;}catch(OperationCanceledException){}
            var gate=Gate();var current=Run(()=>gate.Task,()=>newShown++);
            await Task.Delay(450);gate.SetResult(2);Check(await current==2&&oldShown==0&&newShown==1,"A superseded loading timer wrote to the new operation.");
        }
        public static async Task LateUncancelableResultCannotEscapeItsLifetime()
        {
            using var owner=new CancellationTokenSource();var gate=Gate();int shown=0;
            var pending=Run(()=>gate.Task,()=>shown++,owner.Token);owner.Cancel();
            await Task.Delay(400);gate.SetResult(3);bool canceled=false;
            try{await pending;}catch(OperationCanceledException){canceled=true;}
            Check(canceled&&shown==0,"A late result escaped a canceled operation lifetime.");
        }
    }

#if UNITY_EDITOR
    public sealed class DelayedLoadingTests
    {
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator FastCompletionNeverShows()=>Await(LoadingContract.FastCompletionNeverShows());
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator SlowOperationShowsOnceAfter350ms()=>Await(LoadingContract.SlowOperationShowsOnceAfter350ms());
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator CancellationPreventsAClosedViewWrite()=>Await(LoadingContract.CancellationPreventsAClosedViewWrite());
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator BusinessFailureRemainsTheOriginalFailure()=>Await(LoadingContract.BusinessFailureRemainsTheOriginalFailure());
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator HintFailureStillObservesTheRunningOperation()=>Await(LoadingContract.HintFailureStillObservesTheRunningOperation());
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator BothFailuresRemainObservable()=>Await(LoadingContract.BothFailuresRemainObservable());
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator SupersededOperationCannotShowTheNewViewHint()=>Await(LoadingContract.SupersededOperationCannotShowTheNewViewHint());
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator LateUncancelableResultCannotEscapeItsLifetime()=>Await(LoadingContract.LateUncancelableResultCannotEscapeItsLifetime());

        private static System.Collections.IEnumerator Await(Task task)
        {
            while(!task.IsCompleted)yield return null;
            task.GetAwaiter().GetResult();
        }
    }
#endif
}
