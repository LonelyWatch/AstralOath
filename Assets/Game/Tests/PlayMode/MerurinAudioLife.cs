#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class MerurinAudioLife
    {
        [UnityTest] public IEnumerator NewlyClaimedPlaysOneGreetingAndOneCueAndDisposalReleasesBoth() => Run(true,false,"ja",2);
        [UnityTest] public IEnumerator RevisitingPlaysOnlyGreetingAndParentCancellationEndsItsTail() => Run(false,true,"ja",1);
        [UnityTest] public IEnumerator AnotherVoiceLocaleDoesNotUseTheChineseUiLanguageToSelectJapanese() => Run(true,true,"en",1);

        IEnumerator Run(bool newlyClaimed,bool cancelParent,string voiceLocale,int expected)
        {
            var source=new GameObject("AttendanceAudioFixture").AddComponent<AudioSource>();
            source.playOnAwake=false;source.spatialBlend=0;source.mute=true;
            var listener=Object.FindObjectsOfType<AudioListener>().Length==0?new GameObject("AttendanceListener",typeof(AudioListener)):null;
            var clip=AudioClip.Create("AttendanceTestVoice",48000*3,1,48000,false);
            var claim=AudioClip.Create("AttendanceTestClaim",48000*3,1,48000,false);
            var samples=new float[clip.samples];for(int i=0;i<samples.Length;i++)samples[i]=Mathf.Sin(i*.05f)*.05f;
            clip.SetData(samples,0);claim.SetData(samples,0);
            var art=ScriptableObject.CreateInstance<MerurinAttendanceArt>();
            art.courierVoices=Enumerable.Repeat(clip,4).ToArray();art.claimCues=Enumerable.Repeat(claim,4).ToArray();art.voiceLocale="ja";
            using var parent=new CancellationTokenSource();using var scope=new BindingScope(parent.Token);
            var property=typeof(UiAudioPlayback).GetProperty("AcquireClipLease",BindingFlags.Static|BindingFlags.Public);
            var old=(Func<AudioClip,Action>)property.GetValue(null);
            var acquired=new List<AudioClip>();var released=new List<AudioClip>();
            UiAudioPlayback.AcquireClipLease=value=>{acquired.Add(value);return ()=>released.Add(value);};
            var initial=Object.FindObjectsOfType<UiAudioPlayback>().ToHashSet();
            Task cancelled=null;
            try
            {
                var begin=typeof(MerurinAttendanceBinder).GetMethod("BeginAudio",BindingFlags.Static|BindingFlags.NonPublic);
                Assert.That(begin,Is.Not.Null);
                begin.Invoke(null,new object[]{source,art,scope,newlyClaimed,0,voiceLocale});
                Assert.That(acquired.Count,Is.EqualTo(expected));
                Assert.That(acquired.Count(value=>value==claim),Is.EqualTo(newlyClaimed?1:0),"Reopening must never replay a claim or grant rewards.");
                Assert.That(acquired.Count(value=>value==clip),Is.EqualTo(voiceLocale=="ja"?1:0));
                if(cancelParent)cancelled=Task.Run(()=>parent.Cancel());
                else scope.Dispose();
                if(cancelParent)while(!cancelled.IsCompleted)yield return null;
                yield return new WaitForSecondsRealtime(UiAudioPlayback.FadeSeconds+.15f);
                Assert.That(source.gameObject.activeInHierarchy,Is.True,"Only scope cancellation, not a hidden settings object, caused the fade.");
                Assert.That(released.Count,Is.EqualTo(expected),"Every independent audio clip lease must end after FadeOut.");
                Assert.That(Object.FindObjectsOfType<UiAudioPlayback>().Where(value=>!initial.Contains(value)),Is.Empty,
                    "Opening cancellation cannot leave detached audio behind.");
            }
            finally
            {
                scope.Dispose();UiAudioPlayback.AcquireClipLease=old;
                foreach(var active in Object.FindObjectsOfType<UiAudioPlayback>().Where(value=>!initial.Contains(value)))Object.DestroyImmediate(active.gameObject);
                Object.DestroyImmediate(source.gameObject);if(listener)Object.DestroyImmediate(listener);
                Object.DestroyImmediate(clip);Object.DestroyImmediate(claim);Object.DestroyImmediate(art);
            }
        }
    }
}
#endif
