using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace AstralOath.Client.Tests
{
    public sealed class AuthorFrameTests
    {
        [Test]
        public void ConsecutiveFramesPreservePreviewSceneOwnership()
        {
            var scene=EditorSceneManager.NewPreviewScene();
            var root=new GameObject("AuthorRoot",typeof(RectTransform));
            SceneManager.MoveGameObjectToScene(root,scene);
            var rect=(RectTransform)root.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.sizeDelta=Vector2.zero;
            var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("AstralOath.Editor.EnhanceLayoutAuthor")).First(t=>t!=null);
            var method=type.GetMethod("WithFrame",BindingFlags.Static|BindingFlags.NonPublic);
            try
            {
                for(int n=0;n<2;n++)
                {
                    method.Invoke(null,new object[]{rect,(Action)(()=>Assert.That(rect.rect.height,Is.EqualTo(1080).Within(.001f)))});
                    Assert.That(root.scene.IsValid(),Is.True,"Temporary author frames must not transfer the caller into a destroyed hidden scene.");
                    Assert.That(root.scene,Is.EqualTo(scene));Assert.That(rect.parent,Is.Null);
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(root);EditorSceneManager.ClosePreviewScene(scene);}
        }
    }
}
