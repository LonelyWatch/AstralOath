using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using System;
using System.IO;
using System.Linq;
using AstralOath.Client.Summon;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class SummonPresentationBuilder
    {
        public const string DirectoryPath = "Assets/Game/Modules/Summon/Res/Presentation/";
        public const string AssetPath = DirectoryPath + "SummonPresentation.asset";

        [Serializable] private sealed class Graph { public Group[] groups; public Skeleton[] skeletons; public Particle[] particles; public Sound[] audio; }
        [Serializable] private sealed class Group { public string id; public Part[] parts; }
        [Serializable] private sealed class Part
        {
            public string source, animation, format;
            public float x, y, delay, rotate, speed, scale;
            public bool loop;
        }
        [Serializable] private sealed class Skeleton { public string id, document, atlas; public Page[] pages; }
        [Serializable] private sealed class Particle { public string id, document; public Page[] pages; }
        [Serializable] private sealed class Page { public string name, asset; }
        [Serializable] private sealed class Sound { public string id, asset; }

        // A voice-only import must not reserialize existing geometry or change another cue.
        public static void AppendAcquisitionVoice()
        {
            AssetDatabase.ImportAsset(DirectoryPath + "Presentation.json", ImportAssetOptions.ForceSynchronousImport);
            var graph = JsonUtility.FromJson<Graph>(Read<TextAsset>("Presentation.json").text);
            var last = graph.audio.Last();
            if (!last.id.StartsWith("Voice_c", StringComparison.Ordinal) ||
                graph.audio.Count(row => row.id == last.id) != 1)
                throw new InvalidDataException("Expected a single new acquisition voice.");
            AssetDatabase.ImportAsset(DirectoryPath + last.asset, ImportAssetOptions.ForceSynchronousImport);
            var asset = Read<SummonPresentation>("SummonPresentation.asset");
            using var serialized = new SerializedObject(asset);
            var cues = serialized.FindProperty("cues");
            if (cues.arraySize != graph.audio.Length && cues.arraySize != graph.audio.Length - 1)
                throw new InvalidDataException("Expected one added cue or an identical rerun.");
            for (int index = 0; index < cues.arraySize; index++)
            {
                var cue = cues.GetArrayElementAtIndex(index);
                if (cue.FindPropertyRelative("id").stringValue != graph.audio[index].id ||
                    cue.FindPropertyRelative("clip").objectReferenceValue != Read<AudioClip>(graph.audio[index].asset))
                    throw new InvalidDataException("Previous cue changed: " + graph.audio[index].id);
            }
            if (cues.arraySize == graph.audio.Length) return;
            cues.arraySize++;
            var added = cues.GetArrayElementAtIndex(cues.arraySize - 1);
            added.FindPropertyRelative("id").stringValue = last.id;
            added.FindPropertyRelative("clip").objectReferenceValue = Read<AudioClip>(last.asset);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        // 复用工程中的光斑、星芒和加色材质，支持单独刷新结果卡引用。无参数，返回 void，保存召唤演出资源。
        public static void BindResultLights()
        {
            var asset = Read<SummonPresentation>("SummonPresentation.asset");
            asset.resultOrb = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/Game/Modules/CharacterPresentation/Res/Characters/C1062/Textures/Particle/Orb02.png");
            asset.resultStar = Read<Texture2D>("SummonZodiacStar1.png");
            asset.resultAdditive = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/SourceAdditive.mat");
            if (!asset.resultOrb || !asset.resultAdditive)
                throw new FileNotFoundException("Missing summon result light assets.");
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        // 从召唤资源清单生成全部演出阶段，并绑定结果卡光效。无参数，返回 void，保存演出资源。
        [MenuItem("Tools/召唤/生成原版召唤演出")]
        public static void Generate()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Graph graph = JsonUtility.FromJson<Graph>(Read<TextAsset>("presentation.json").text);
            var skeletons = graph.skeletons.ToDictionary(item => item.id, StringComparer.Ordinal);
            var particles = graph.particles.ToDictionary(item => item.id, StringComparer.Ordinal);
            var phases = graph.groups.Select(group => new SummonPresentation.Phase
            {
                id = group.id,
                parts = group.parts.Select(part =>
                {
                    if (part.format == "particle")
                    {
                        Particle particle = particles[part.source];
                        return new SummonPresentation.Layer
                        {
                            particle = Read<TextAsset>(particle.document),
                            pageNames = particle.pages.Select(page => SourceAssetKey.Resolve(page.name)).ToArray(),
                            pages = particle.pages.Select(page => Read<Texture2D>(page.asset)).ToArray(),
                            x = part.x, y = part.y, delay = part.delay, rotate = part.rotate, speed = part.speed,
                            scale = part.scale, loop = part.loop
                        };
                    }
                    Skeleton skeleton = skeletons[part.source];
                    return new SummonPresentation.Layer
                    {
                        animation = part.animation, skeleton = Read<TextAsset>(skeleton.document),
                        atlas = Read<TextAsset>(skeleton.atlas),
                        pageNames = skeleton.pages.Select(page => SourceAssetKey.Resolve(page.name)).ToArray(),
                        pages = skeleton.pages.Select(page => Read<Texture2D>(page.asset)).ToArray(),
                        x = part.x, y = part.y, delay = part.delay, rotate = part.rotate, speed = part.speed,
                        scale = part.scale, loop = part.loop
                    };
                }).ToArray()
            }).ToArray();
            var cues = graph.audio.Select(entry => new SummonPresentation.Cue
            {
                id = entry.id, clip = Read<AudioClip>(entry.asset)
            }).ToArray();
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/Game/Modules/Arena/Resources/AstralOathArenaDraftPortrait.shader");
            if (!shader) throw new FileNotFoundException("The original skeleton composite shader is missing.");
            var asset = AssetDatabase.LoadAssetAtPath<SummonPresentation>(AssetPath);
            if (!asset)
            {
                asset = ScriptableObject.CreateInstance<SummonPresentation>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }
            asset.Configure(phases, cues, shader);
            BindResultLights();
            AssetDatabase.SaveAssets();
        }

        private static T Read<T>(string name) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(DirectoryPath + name);
            if (!asset) throw new FileNotFoundException("Missing original summon asset", DirectoryPath + name);
            return asset;
        }
    }
}
