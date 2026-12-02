using System;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class MerurinAudioTests
    {
        static FieldInfo Clips(string name)
        {
            var field=typeof(MerurinAttendanceArt).GetField(name);
            Assert.That(field,Is.Not.Null,"The original attendance sounds must be configurable art data.");
            Assert.That(field.FieldType,Is.EqualTo(typeof(AudioClip[])));
            return field;
        }

        static MerurinAttendanceArt Art()
        {
            var paths=AssetDatabase.FindAssets("t:MerurinAttendanceArt").Select(AssetDatabase.GUIDToAssetPath).ToArray();
            Assert.That(paths.Length,Is.EqualTo(1));
            return AssetDatabase.LoadAssetAtPath<MerurinAttendanceArt>(paths[0]);
        }

        [Test]
        public void SourceCalendarVariantsAndFourJapaneseCourierVoicesAreConfiguredOnTheSharedArt()
        {
            var art=Art();
            foreach(var key in new[]{"claimCues","courierVoices"})
            {
                var values=(AudioClip[])Clips(key).GetValue(art);
                Assert.That(values,Has.Length.EqualTo(4),key+" must retain the four validated original cues.");
                Assert.That(values.All(value=>value),Is.True);
                Assert.That(values.Distinct().Count(),Is.EqualTo(4));
            }
        }

        [Test]
        public void ImportedClaimAndJapaneseVoiceSamplesContainActualAudioRatherThanTheSilentEventProbe()
        {
            var art=Art();
            foreach(var key in new[]{"claimCues","courierVoices"})
                foreach(var clip in (AudioClip[])Clips(key).GetValue(art))
                {
                    Assert.That(clip,Is.Not.Null);
                    Assert.That(clip.length,Is.GreaterThan(.1f));
                    clip.LoadAudioData();
                    var samples=new float[clip.samples*clip.channels];
                    Assert.That(clip.GetData(samples,0),Is.True,"The source waveform must be inspectable in this test.");
                    Assert.That(samples.Max(value=>Mathf.Abs(value)),Is.GreaterThan(.02f),clip.name+" is silent or not the verified source.");
                }
        }

        [Test]
        public void AttendanceAudioUsesTheSharedOneShotPlayerAndAnExplicitOpeningScope()
        {
            var method=typeof(MerurinAttendanceBinder).GetMethod("BeginAudio",BindingFlags.NonPublic|BindingFlags.Static);
            Assert.That(method,Is.Not.Null,"Opening a calendar must own its sound playback; animations cannot award or start unscoped voices.");
            Assert.That(method.ReturnType,Is.EqualTo(typeof(UiAudioPlayback.OneShots)));
            Assert.That(method.GetParameters().Select(value=>value.ParameterType),Is.EqualTo(new[]{
                typeof(AudioSource),typeof(MerurinAttendanceArt),typeof(BindingScope),typeof(bool),typeof(int),typeof(string)}));
        }
    }
}
