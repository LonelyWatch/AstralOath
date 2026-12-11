using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SkeletonTemplTests
    {
        [Test] public void BorrowedTemplateAddsAnOverloadWithoutReplacingTheExistingSourceConstructor()
        {
            var old=typeof(SkeletonPlayerSource).GetConstructor(Signature(false));Assert.That(old,Is.Not.Null,"The shipped five-parameter source constructor must remain intact.");
            var added=typeof(SkeletonPlayerSource).GetConstructor(Signature(true));Assert.That(added,Is.Not.Null,"A source must be able to borrow an original material template.");
            var property=typeof(SkeletonPlayerSource).GetProperty("TemplateMaterial");Assert.That(property,Is.Not.Null);Assert.That(property.CanRead,Is.True);Assert.That(property.CanWrite,Is.False);
            var source=(SkeletonPlayerSource)old.Invoke(new object[]{SkeletonPlayerTests.Json("2.1.25"),SkeletonPlayerTests.Atlas,new Dictionary<string,Texture2D>(),false,1f});
            Assert.That(property.GetValue(source),Is.Null,"The unchanged default path has no template.");
        }
        [TestCase("2.1.25",false)][TestCase("2.1.25",true)]
        [TestCase("3.8.99",false)][TestCase("3.8.99",true)]
        public void PlayerClonesEachPageBlendAndDisposesOnlyItsOwnMaterials(string version,bool pma)
        {
            var parent=new GameObject("TemplateFixture");var pageA=new Texture2D(16,16);var pageB=new Texture2D(16,16);var borrowedTexture=new Texture2D(8,8);
            Material template=null;ISkeletonPlayer first=null,second=null;
            try
            {
                var shader=Resources.Load<Shader>("AstralOathSkeleton");Assert.That(shader,Is.Not.Null);
                template=new Material(shader){name="BorrowedTemplate",mainTexture=borrowedTexture,renderQueue=2993};
                template.SetFloat("_PresentationBrightness",.37f);template.SetInt("_SrcBlend",(int)BlendMode.Zero);template.SetInt("_DstBlend",(int)BlendMode.Zero);
                var ctor=typeof(SkeletonPlayerSource).GetConstructor(Signature(true));Assert.That(ctor,Is.Not.Null,"Current source API cannot yet carry the borrowed template.");
                var source=(SkeletonPlayerSource)ctor.Invoke(new object[]{Fixture(version),SkeletonPlayerTests.Atlas+"\n"+SkeletonPlayerTests.Atlas.Replace("page.png","pageB.png").Replace("\nquad\n","\nquadB\n"),
                    new Dictionary<string,Texture2D>{{"page.png",pageA},{"pageB.png",pageB}},pma,1f,template});
                Assert.That(typeof(SkeletonPlayerSource).GetProperty("TemplateMaterial").GetValue(source),Is.SameAs(template));
                var factory=new SkeletonPlayerFactory();first=factory.Create(source,parent.transform);second=factory.Create(source,parent.transform);
                var a=first.Root.GetComponent<MeshRenderer>().sharedMaterials;var b=second.Root.GetComponent<MeshRenderer>().sharedMaterials;
                Assert.That(a.Length,Is.EqualTo(5),"Source A/B/.../A draw segments remain in order.");Assert.That(a.Distinct().Count(),Is.EqualTo(4),"One owned clone per page/blend, with normal A reused at the final segment.");
                Assert.That(a[0],Is.SameAs(a[4]));Assert.That(b[0],Is.SameAs(b[4]));
                for(int i=0;i<4;i++)
                {
                    Assert.That(a[i],Is.Not.SameAs(template));Assert.That(a[i],Is.Not.SameAs(b[i]),"Players never share mutable clones.");
                    Assert.That(a[i].shader,Is.SameAs(template.shader));Assert.That(a[i].renderQueue,Is.EqualTo(2993));Assert.That(a[i].GetFloat("_PresentationBrightness"),Is.EqualTo(.37f));
                    Assert.That(a[i].mainTexture,Is.SameAs(i<2?pageA:pageB),"The clone uses its actual atlas, not template.mainTexture.");
                    Assert.That(a[i].GetFloat("_PremultipliedAlpha"),Is.EqualTo(pma?1:0));
                    Assert.That(a[i].GetFloat("_PmaSrgb"),Is.EqualTo(pma&&((Texture2D)a[i].mainTexture).isDataSRGB&&QualitySettings.activeColorSpace==ColorSpace.Linear?1:0));
                    Assert.That(a[i].GetInt("_SrcBlend"),Is.EqualTo((int)(i==2?BlendMode.DstColor:BlendMode.One)));
                    Assert.That(a[i].GetInt("_DstBlend"),Is.EqualTo((int)(i==1?BlendMode.One:i==3?BlendMode.OneMinusSrcColor:BlendMode.OneMinusSrcAlpha)));
                    Assert.That(((ISkeletonMaterialOwner)first).OwnsMaterial(a[i]),Is.True);Assert.That(((ISkeletonMaterialOwner)second).OwnsMaterial(a[i]),Is.False);
                }
                Assert.That(((ISkeletonMaterialOwner)first).OwnsMaterial(template),Is.False);
                a[0].SetFloat("_PresentationBrightness",.81f);Assert.That(b[0].GetFloat("_PresentationBrightness"),Is.EqualTo(.37f));
                first.Dispose();first.Dispose();
                Assert.That(a.All(value=>!value),Is.True,"Disposal destroys owned clones exactly once.");
                Assert.That(b.All(value=>value),Is.True,"Another player remains usable.");second.Play("idle",true);second.Tick(.1f);
                Assert.That(template&&pageA&&pageB&&borrowedTexture,Is.True,"The caller still owns its original template and textures.");
                Assert.That(template.mainTexture,Is.SameAs(borrowedTexture));Assert.That(template.GetFloat("_PresentationBrightness"),Is.EqualTo(.37f));
                Assert.That(template.GetInt("_SrcBlend"),Is.EqualTo((int)BlendMode.Zero));Assert.That(template.GetInt("_DstBlend"),Is.EqualTo((int)BlendMode.Zero));
            }
            finally{first?.Dispose();second?.Dispose();Object.DestroyImmediate(parent);if(template)Object.DestroyImmediate(template);Object.DestroyImmediate(pageA);Object.DestroyImmediate(pageB);Object.DestroyImmediate(borrowedTexture);}
        }
        static Type[] Signature(bool template)
        {var types=new[]{typeof(string),typeof(string),typeof(IReadOnlyDictionary<string,Texture2D>),typeof(bool),typeof(float)};return template?types.Concat(new[]{typeof(Material)}).ToArray():types;}
        static string Fixture(string version)
        {
            var json=JObject.Parse(SkeletonPlayerTests.Json(version));var slots=new JArray();var attachments=new JObject();
            string[] blends={"normal","additive","multiply","screen","normal"};
            for(int i=0;i<5;i++)
            {
                string name="slot"+i,path=i==2||i==3?"quadB":"quad";
                slots.Add(new JObject{{"name",name},{"bone","root"},{"attachment",path},{"blend",blends[i]}});
                attachments[name]=new JObject{[path]=new JObject{{"type","region"},{"width",2},{"height",2}}};
            }
            json["slots"]=slots;json["skins"]=version.StartsWith("2.",StringComparison.Ordinal)?(JToken)new JObject{["default"]=attachments}:new JArray(new JObject{{"name","default"},{"attachments",attachments}});
            json["animations"]=new JObject{["idle"]=new JObject{["bones"]=new JObject{["root"]=new JObject{["translate"]=new JArray(new JObject{{"time",0}},new JObject{{"time",1},{"x",1}})}}}};
            return json.ToString();
        }
    }
}
