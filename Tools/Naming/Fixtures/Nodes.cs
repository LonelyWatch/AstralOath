using UnityEngine;
using GO = UnityEngine.GameObject;
using NUnit.Framework;
using AstralOath.Client.Core;
using AstralOath.Client.Common;

public class Cases : Component
{
    public void Exercise(GO a, Component b, Transform t, Sprite sprite, Texture2D texture, TextAsset text, AudioClip clip, Dto dto, Map map, string expected)
    {
        var first = new GO("Hero icon", typeof(Component));
        GameObject second = new("Hero frame");
        a.name = "Hero label";
        b.name = expected + " label";
        name = "Implicit node";
        bool same = a.name == "Hero icon";
        bool reverse = "Other label" != b.name;
        bool both = a.name == b.name;
        bool missing = a.name == null;
        bool named = a.name == nameof(Cases);
        var child = t.Find("Parent node/Child icon");
        var global = GO.Find(expected);
        bool prefix = a.name.StartsWith("Hero icon ");
        bool contains = b.name.Contains("old text");
        bool suffix = b.name.EndsWith("Icon");
        var part = a.name.Substring(4);
        Assert.That(a.name, Is.EqualTo(expected));
        Assert.That(clip.name, Is.EqualTo("UiConfirm"));
        string[] sources = { sprite.name, texture.name, text.name, clip.name };
        dto.name = "Protocol key";
        bool dtoCompare = dto.name == "Protocol key";
        var dtoLookup = dto.Find("Protocol path");
        var shader = Shader.Find("UI/Default");
        var binding = map.Require<Transform>("class icon");
        map.FindProperty("m_Sprite");
        a.name = nameof(Cases);
        var already = new GO(NodeLabel.Format("Already done"));
        t.Find(NodeLabel.Path("Already/Done"));
        bool old = NodeLabel.Original(a.name).Contains("old prefix");
        var identity = SourceAssetKey.Of(sprite);
        sprite.name = "Asset write stays";
        texture.name += " suffix";
        var createdTexture = new Texture2D { name = "Asset initializer stays" };
        a.name = sprite.name + " level";
        var nested = GO.Find(new GO("Nested child").name);
        var namedArgument = new GO(components: new[] { typeof(Component) }, name: "Named child");
    }

    public void Ambiguous(UnityEngine.Object opaque, dynamic loose, GO maybe)
    {
        var unknown = opaque.name;
        var dynamicName = loose.name;
        var conditional = maybe?.name;
    }
}
