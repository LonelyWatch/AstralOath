using System;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace AstralOath.Client.Tests
{
    public sealed class BattleSceneAudioBindingTests
    {
        [Test]
        public void AuthoredSceneBanksExactlyFollowCatalogAddressesAndSourceNames()
        {
            var builder = Type.GetType("AstralOath.Client.BattleScene.Editor.BattleSceneBuilder, AstralOath.Client.BattleScene.Editor", true);
            string logicalScene = (string)builder.GetField("ScenePath", BindingFlags.Public | BindingFlags.Static).GetRawConstantValue();
            var scene = EditorSceneManager.OpenScene(global::AstralOath.Editor.AssetNamePaths.Resolve(logicalScene), OpenSceneMode.Single);
            try
            {
                var hostType = Type.GetType("AstralOath.Client.BattleScene.BattleHudPreview, AstralOath.Client.BattleScene", true);
                var host = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren(hostType, true)).Single();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var catalog = (TextAsset)hostType.GetField("audioCatalog", flags).GetValue(host);
                var banks = (TextAsset[])hostType.GetField("audioBanks", flags).GetValue(host);
                var addresses = JObject.Parse(catalog.text)["sharedBanks"].Values<string>().ToArray();
                var entries = (JArray)JObject.Parse(global::AstralOath.Editor.NameFiles.ReadAllText(global::AstralOath.Editor.CharacterLabAssets.ManifestPath))["entries"];
                var byAddress = entries.ToDictionary(row => (string)row["address"], row => (string)row["path"], StringComparer.Ordinal);
                TestContext.WriteLine("sceneBanks=" + banks.Length + " expectedCatalogBanks=" + addresses.Length);
                Assert.That(banks.Length, Is.EqualTo(addresses.Length), "The authored scene must bind every shared bank, including every selected Japanese bank.");
                Assert.That(banks, Has.All.Not.Null);
                for (int index = 0; index < addresses.Length; index++)
                {
                    string address = addresses[index];
                    string path = AssetDatabase.GetAssetPath(banks[index]);
                    Assert.That(path, Is.EqualTo(byAddress[address]).IgnoreCase, "Bank order/address mismatch at " + index);
                    Assert.That(SourceAssetKey.Of(banks[index]), Is.EqualTo(Path.GetFileName(address)), "Original bank identity mismatch at " + index);
                    TestContext.WriteLine(index + " " + address + " " + SourceAssetKey.Of(banks[index]));
                }
            }
            finally { EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); }
        }
    }
}
