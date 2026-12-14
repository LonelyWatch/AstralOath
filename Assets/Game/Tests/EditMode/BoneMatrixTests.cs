using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Skeletons;
using AstralOath.Client.Tests;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Tests
{
    public sealed class BoneMatrixTests
    {
        [TestCase("2.1.25",false,1f)][TestCase("2.1.25",true,1f)]
        [TestCase("3.8.99",false,1f)][TestCase("3.8.99",true,1f)]
        [TestCase("2.1.25",false,.01f)][TestCase("2.1.25",true,.01f)]
        [TestCase("3.8.99",false,.01f)][TestCase("3.8.99",true,.01f)]
        public void OfficialBoneMatrixMatchesTheActuallyRenderedRegion(string version,bool flip,float scale)
        {
            var host=new GameObject("BoneMatrixHost");var texture=new Texture2D(16,16);
            try
            {
                var json=JObject.Parse(SkeletonPlayerTests.Json(version));
                json["bones"]=JArray.Parse("[{'name':'root','x':3,'y':4,'rotation':31,'scaleX':2,'scaleY':0.5},{'name':'pin','parent':'root','x':4,'y':-1,'rotation':67,'scaleX':0.8,'scaleY':1.3}]");
                json["slots"][0]["bone"]="pin";
                using var player=new SkeletonPlayerFactory().Create(new SkeletonPlayerSource(json.ToString(),SkeletonPlayerTests.Atlas,
                    new Dictionary<string,Texture2D>{{"page.png",texture}},scale:scale),host.transform);
                player.Play("move",false);player.Tick(.25f);player.SetFlip(flip,false);
                var capability=player as ISkeletonBoneMatrix;Assert.That(capability,Is.Not.Null);
                var before=player.Root.GetComponent<MeshFilter>().sharedMesh.vertices;float time=player.Time;
                Assert.That(capability.TryGetBoneSkeletonMatrix("pin",out var matrix),Is.True);
                Assert.That(player.TryGetBoneSkeletonPosition("pin",out var position),Is.True);
                Assert.That(Vector2.Distance(position,new Vector2(matrix.m03,matrix.m13)),Is.LessThan(.0001f));
                var corners=new[]{new Vector3(-scale,-scale),new Vector3(scale,-scale),new Vector3(scale,scale),new Vector3(-scale,scale)};
                foreach(var point in corners)
                    Assert.That(before.Min(actual=>Vector2.Distance(actual,matrix.MultiplyPoint3x4(point))),Is.LessThan(.0002f),"Query must use the same complete inherited matrix as native mesh geometry.");
                Assert.That(capability.TryGetBoneSkeletonMatrix("missing",out _),Is.False);
                capability.TryGetBoneSkeletonMatrix("pin",out _);
                Assert.That(player.Time,Is.EqualTo(time));
                Assert.That(player.Root.GetComponent<MeshFilter>().sharedMesh.vertices,Is.EqualTo(before),"Reading must not advance animation or IK.");
            }
            finally{Object.DestroyImmediate(host);Object.DestroyImmediate(texture);}
        }

        static Matrix4x4 Frame(int kind)
        {
            var m=Matrix4x4.identity;m.m03=.7f;m.m13=-.2f;
            switch(kind){case 0:break;case 1:m.m00=-1;break;case 2:m.m00=3;m.m11=.125f;break;
                case 3:m.m00=1;m.m01=2;m.m10=.3f;m.m11=1;break;
                case 4:m.m00=1;m.m01=2;m.m10=2;m.m11=4;break;
                case 5:m.m00=m.m01=m.m10=m.m11=0;break;
                case 6:m.m00=0;m.m11=2;break;
                case 7:m.m00=-1;m.m11=-2;m.m01=.25f;break;}
            return m;
        }
        [TestCase(0)][TestCase(1)][TestCase(2)][TestCase(3)][TestCase(4)][TestCase(5)][TestCase(6)][TestCase(7)]
        public void BindingKeepsFullAffineGeometryAndRestoresBorrowedChild(int kind)
        {
            var owner=new GameObject("MatrixOwner");var origin=new GameObject("OriginalParent");var child=new GameObject("MatrixChild");
            try
            {
                owner.transform.position=new Vector3(5,-2,3);owner.transform.localRotation=Quaternion.Euler(0,0,37);owner.transform.localScale=new Vector3(-1.3f,.7f,1);
                child.transform.SetParent(origin.transform,false);child.transform.localPosition=new Vector3(7,5,2);child.transform.localRotation=Quaternion.Euler(0,0,9);child.transform.localScale=new Vector3(2,3,4);
                var original=child.transform.localPosition;var rotation=child.transform.localRotation;var initialScale=child.transform.localScale;float depth=child.transform.position.z;
                var player=new MatrixPlayer(owner){Matrix=Frame(kind)};
                var offset=new Vector3(.2f,-.3f);var twist=Quaternion.Euler(0,0,12);var size=new Vector3(1.7f,.9f,1);
                using var binding=new SkeletonBoneBind(player,"pin",child.transform,offset,twist,size);
                void Compare()
                {
                    var expected=owner.transform.localToWorldMatrix*player.Matrix*Matrix4x4.TRS(offset,twist,size);
                    foreach(var point in new[]{Vector3.zero,Vector3.right,Vector3.up,new Vector3(-.3f,.7f)})
                        Assert.That(Vector2.Distance(child.transform.TransformPoint(point),expected.MultiplyPoint3x4(point)),Is.LessThan(.0005f));
                    Assert.That(child.transform.position.z,Is.EqualTo(depth).Within(.0001f));
                }
                Compare();
                player.Matrix=Frame(5);Assert.That(binding.Update(),Is.True);Compare();
                player.Matrix=Frame(3);Assert.That(binding.Update(),Is.True);Compare();
                binding.Dispose();binding.Dispose();
                Assert.That(child.transform.parent,Is.SameAs(origin.transform));Assert.That(child.transform.localPosition,Is.EqualTo(original));
                Assert.That(child.transform.localRotation,Is.EqualTo(rotation));Assert.That(child.transform.localScale,Is.EqualTo(initialScale));
                Assert.That(owner.transform.childCount,Is.Zero);Assert.That(child&&owner,Is.True,"Neither borrowed object is owned by the binding.");
            }
            finally{Object.DestroyImmediate(child);Object.DestroyImmediate(origin);Object.DestroyImmediate(owner);}
        }
        [Test] public void MissingAndInvalidBoneMatricesDoNotReparentOrLeakWrappers()
        {
            var owner=new GameObject("InvalidOwner");var child=new GameObject("InvalidChild");
            try
            {
                var player=new MatrixPlayer(owner){Matrix=Frame(0)};
                Assert.Throws<ArgumentException>(()=>new SkeletonBoneBind(player,"missing",child.transform,Vector3.zero,Quaternion.identity,Vector3.one));
                player.Matrix.m00=float.NaN;
                Assert.Throws<InvalidOperationException>(()=>new SkeletonBoneBind(player,"pin",child.transform,Vector3.zero,Quaternion.identity,Vector3.one));
                Assert.That(child.transform.parent,Is.Null);Assert.That(owner.transform.childCount,Is.Zero);
            }
            finally{Object.DestroyImmediate(child);Object.DestroyImmediate(owner);}
        }
        [TestCase("BattleScene.BattleSkillPresentation", "BattleScene", "?inherit_scale=1")]
        [TestCase("CharacterLab.CharacterEffectStage", "CharacterLab", "?inherit_scale=1")]
        [TestCase("BattleScene.BattleSkillPresentation", "BattleScene", "?inherit_scale=1?inherit_rotate=1")]
        [TestCase("CharacterLab.CharacterEffectStage", "CharacterLab", "?inherit_scale=1?inherit_rotate=1")]
        public void CfxBoneOptionsKeepInheritedScaleAndRejectUnknownModes(string type, string module, string options)
        {
            var owner = new GameObject("MatrixOwner");
            var child = new GameObject("MatrixChild");
            try
            {
                var group = Type.GetType($"AstralOath.Client.{type}+CfxLinkGroup, AstralOath.Client.{module}", true);
                var source = new JObject { ["source"] = "bg" };
                var part = new JObject();
                var errors = new List<string>();
                var player = new MatrixPlayer(owner) { Matrix = Frame(2) };
                using var links = (IDisposable)Activator.CreateInstance(group, new[] { source, part }, new Action<string>(errors.Add));
                group.GetMethod("Register").Invoke(links, new object[] { "bg", player, null });
                object Attach(string value)
                {
                    part["attach"] = value;
                    return group.GetMethod("Bind").Invoke(links, new object[] { part, child.transform,
                        Vector3.zero, Quaternion.identity, Vector3.one, new Action(() => { }) });
                }
                foreach (string unsupported in new[] { "bg/pin?inherit_scale=0", "bg/pin?unknown=1",
                    "bg/pin?inherit_scale=1?inherit_rotate=0", "bg/pin?inherit_scale=1?unknown=1",
                    "bg/pin?inherit_scale=1?inherit_rotate=1?unknown=1", "bg/missing?inherit_scale=1" })
                {
                    Assert.That(Attach(unsupported), Is.Null, unsupported);
                    Assert.That(errors, Has.Count.EqualTo(1));
                    Assert.That(child.transform.parent, Is.Null);
                    errors.Clear();
                }
                using var binding = (SkeletonBoneBind)Attach("bg/pin" + options);
                Assert.That(binding, Is.Not.Null, string.Join(", ", errors));
                Assert.That(errors, Is.Empty);
                foreach (var point in new[] { Vector3.zero, Vector3.right, Vector3.up })
                    Assert.That(Vector2.Distance(child.transform.TransformPoint(point), player.Matrix.MultiplyPoint3x4(point)), Is.LessThan(.0005f));
                Assert.That((string)part["attach"], Is.EqualTo("bg/pin" + options));
            }
            finally { Object.DestroyImmediate(child); Object.DestroyImmediate(owner); }
        }

        sealed class MatrixPlayer:ISkeletonPlayer,ISkeletonBoneMatrix
        {
            public Matrix4x4 Matrix;public GameObject Root{get;}public MatrixPlayer(GameObject root){Root=root;}
            public bool TryGetBoneSkeletonMatrix(string bone,out Matrix4x4 matrix){matrix=Matrix;return bone=="pin";}
            public string Version=>"matrix fixture";public IReadOnlyList<SkeletonAnimationInfo> Animations=>Array.Empty<SkeletonAnimationInfo>();public IReadOnlyList<string> Skins=>Array.Empty<string>();
            public string CurrentAnimation=>null;public float Time=>0;public float Duration=>0;public bool IsPaused=>false;
            public event Action<SkeletonPlaybackEvent> Event{add{}remove{}}
            public void Play(string a,bool l,float m=0){}public void SetSkin(string s){}public void Pause(bool p){}public void Stop(){}public void Tick(float d){}public void Seek(float t){}public void SetFlip(bool x,bool y){}
            public bool TryGetBonePose(string b,out SkeletonBonePose p){p=default;return false;}public bool TryGetBoneSkeletonPosition(string b,out Vector2 p){p=default;return false;}public void Dispose(){}
        }
    }
}
