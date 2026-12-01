namespace UnityEngine
{
    public class Object { public string name { get; set; } = ""; }
    public class GameObject : Object
    {
        public GameObject(string name, params System.Type[] components) { }
        public static GameObject Find(string path) => new GameObject(path);
    }
    public class Component : Object { }
    public class Transform : Component { public Transform Find(string path) => this; }
    public class Sprite : Object { }
    public class Texture : Object { }
    public class Texture2D : Texture { }
    public class TextAsset : Object { }
    public class AudioClip : Object { }
    public class Shader : Object { public static Shader Find(string key) => new Shader(); }
}
namespace NUnit.Framework
{
    public static class Assert { public static void That(object actual, object constraint) { } }
    public static class Is { public static object EqualTo(object expected) => expected; }
}
namespace AstralOath.Client.Core
{
    public static class NodeLabel
    {
        public static string Format(string value) => value;
        public static string Path(string value) => value;
        public static string Original(string value) => value;
    }
}
namespace AstralOath.Client.Common
{
    public static class SourceAssetKey { public static string Of(UnityEngine.Object value) => value.name; }
}
public class Dto { public string name = ""; public Dto Find(string key) => this; }
public class Map { public T Require<T>(string key) => default; public object FindProperty(string key) => null; }
