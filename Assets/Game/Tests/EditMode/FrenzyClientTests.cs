#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class FrenzyClientTests
    {
        static MethodInfo Reader()
        {
            var type=Assembly.Load("AstralOath.Client.BattleScene").GetType("AstralOath.Client.BattleScene.BattleOnlineSession");
            var reader=type.GetMethod("ReadFrenzy",BindingFlags.NonPublic|BindingFlags.Static);Assert.That(reader,Is.Not.Null,"Network snapshots must hydrate frenzy rather than silently restoring full health.");return reader;
        }
        static JObject Data()=>JObject.Parse("{\"profileId\":\"test.profile\",\"completedTurns\":27,\"stage\":{\"stage\":3,\"completedTurnThreshold\":26,\"attackBonusBp\":1000,\"effectivenessBonusBp\":1000,\"maximumHealthReductionBp\":500,\"healingReductionBp\":1000,\"barrierReductionBp\":1000},\"nextStage\":{\"stage\":4,\"completedTurnThreshold\":34,\"attackBonusBp\":3000,\"effectivenessBonusBp\":3000,\"maximumHealthReductionBp\":1000,\"healingReductionBp\":2000,\"barrierReductionBp\":2000}}");
        static object Value(object owner,string name)=>owner.GetType().GetProperty(name).GetValue(owner);
        [Test] public void ReadingPreservesTheAuthorityStageAndCountdown()
        {
            var value=Reader().Invoke(null,new object[]{Data()});Assert.That(Value(value,"ProfileId"),Is.EqualTo("test.profile"));Assert.That(Value(value,"CompletedTurns"),Is.EqualTo(27));Assert.That(Value(value,"TurnsUntilNextStage"),Is.EqualTo(7));Assert.That(Value(Value(value,"Stage"),"MaximumHealthReductionBp"),Is.EqualTo(500));
        }
        [Test] public void InconsistentRemoteStageIsAProtocolFailure()
        {
            var method=Reader();var row=Data();row["completedTurns"]=25;var error=Assert.Throws<TargetInvocationException>(()=>method.Invoke(null,new object[]{row}));Assert.That(error.InnerException,Is.TypeOf<InvalidDataException>());
        }
    }
}
#endif
