using System;
using System.Linq;
using System.Reflection;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class HiddenSkillUiTests
    {
        [TestCase("c3012")]
        [TestCase("c3015")]
        public void GeneratedHomeHeroDetailsExposeOnlyThreePublicSkills(string heroId)
        {
            var art = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            Assert.That(art, Is.Not.Null, "The real generated hero-art asset must be loaded.");
            var heroes = (Array)art.GetType().GetField("heroes", BindingFlags.Instance | BindingFlags.Public).GetValue(art);
            object hero = heroes.Cast<object>().Single(row => (string)row.GetType().GetField("id").GetValue(row) == heroId);
            var skills = (Array)hero.GetType().GetField("skills", BindingFlags.Instance | BindingFlags.Public).GetValue(hero);
            Assert.That(skills.Length, Is.EqualTo(3), "Internal follow-ups cannot enter the generated public hero skill projection.");
        }
    }
}
