#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace AstralOath.Tests
{
    // The real Lab particle owner has a runtime-only Destroy lifecycle.
    // Run in PlayMode rather than suppressing errors from an EditMode Dispose.
    public sealed class SourceLayerParticleOwnershipTests
    {
        [TestCase("Battle")][TestCase("Lab")]
        public void ActualParticleOwnerRecognizesOnlyItsEmitterMaterials(string kind)
        {
            var root=new GameObject("Particle ownership test");var texture=new Texture2D(4,4);
            var doc=new JObject{["emitters"]=new JArray(new JObject{
                ["name"]="ownership",["scale"]=1,["textureFileName"]="probe",["maxParticles"]=1,["emitterType"]=0,
                ["burningType"]=kind=="Battle"?1:0,["repeat"]=1,["duration"]=1,["emissionRate"]=20,
                ["blendFuncSource"]=1,["blendFuncDestination"]=771,["particleLifespan"]=1,
                ["startParticleSize"]=20,["finishParticleSize"]=20})};
            var asset=new TextAsset(doc.ToString());var foreign=new Material(Resources.Load<Shader>("CharacterLabUnlit"));IDisposable particle=null;
            try
            {
                var textures=new Dictionary<string,Texture2D>{{"probe",texture}};
                Type type=Type.GetType(kind=="Battle"?"AstralOath.Client.BattleScene.BattleHudParticles, AstralOath.Client.BattleScene":
                    "AstralOath.Client.CharacterLab.CharacterParticlePreview, AstralOath.Client.CharacterLab",true);
                particle=(IDisposable)(kind=="Battle"?Activator.CreateInstance(type,asset,textures,root.transform,Vector2.zero,1f,100,true,false):
                    Activator.CreateInstance(type,doc,new JObject{["lifeTime"]=1000},Vector3.zero,textures,root.transform,(Action<string>)(message=>Assert.Fail(message)),true));
                var owned=root.GetComponentsInChildren<Renderer>(true).SelectMany(r=>r.sharedMaterials).Distinct().ToArray();
                var query=type.GetMethod("OwnsMaterial",BindingFlags.NonPublic|BindingFlags.Instance);Assert.That(query,Is.Not.Null);
                Assert.That(owned,Is.Not.Empty);Assert.That(owned.All(m=>(bool)query.Invoke(particle,new object[]{m})),Is.True);
                Assert.That((bool)query.Invoke(particle,new object[]{foreign}),Is.False);
                particle.Dispose();
                Assert.That(owned.Any(m=>(bool)query.Invoke(particle,new object[]{m})),Is.False);
            }
            finally{particle?.Dispose();Object.DestroyImmediate(root);Object.DestroyImmediate(texture);Object.DestroyImmediate(asset);Object.DestroyImmediate(foreign);}
        }
    }
}
#endif
