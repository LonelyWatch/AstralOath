#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class EnhanceLastTests
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab";
        const string Guid = "13c818b709820cb40b851e0c3ff4887d";
        static readonly string[] Ids = {
            "2139637044976334424", "718520610315997743", "9104310966700193252", "6370937944370745035", "2388336219899633799", "8292324911011427510", "2957784414295888421", "2309132538713877125", "6562305349837774904", "165434760112089384", "2862061723329824967", "3225608858967773525", "1043336270685662683", "6274581377397168109", "7024782442627974393", "8802399423717708117", "40101625266021586", "8164618240823650295", "8334250297777287024", "1206750901419678384", "5115916994179720441", "7832259888194136857", "477522406023069201", "9074844048829087899", "8571710911777708476", "5659262165894428500", "1521254763687175116", "809953941430768265", "8213120492105644506", "4960244725969162988", "8917256887970016054", "276414556576753492", "7519264264790842662", "1296562491282711786", "6843276020176456175", "3928887903211368432", "7151642472362263898", "6700591267199786550", "7956310050070079033", "2468649879905570268", "4587779346283274129", "2530834678720898593", "3116258708698466943", "2309181940753960739", "5720964389099387963", "1511214919005952574", "4431017876185079346"
        };
        static readonly string[] Left = { "5659262165894428500", "6700591267199786550", "6562305349837774904" };
        static readonly string[] Right = { "7956310050070079033", "809953941430768265", "2957784414295888421", "6843276020176456175", "2309132538713877125", "5720964389099387963" };
        const string Shade = "3116258708698466943";
        [Test]
        public void RemainingPageRolesUseCanonicalNativeOwnership()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Page); Assert.That(root, Is.Not.Null);
            Assert.That(Ids.Distinct().Count(), Is.EqualTo(47));
            var rects = new Dictionary<string, RectTransform>();
            foreach (var rect in root.GetComponentsInChildren<RectTransform>(true))
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect, out string guid, out long id) && guid == Guid && Ids.Contains(id.ToString())) rects.Add(id.ToString(), rect);
            Assert.That(rects.Keys, Is.EquivalentTo(Ids));
            var owner = root.GetComponents<LayoutGroup>().Single(layout => layout.GetType().FullName == "AstralOath.Client.Common.EnhanceMatLayout");
            var errors = new List<string>(); var property = owner.GetType().GetProperty("PageRects");
            var configured = property == null ? new RectTransform[0] : ((IEnumerable<RectTransform>)property.GetValue(owner)).ToArray();
            if (configured.Length != 47 || configured.Distinct().Count() != 47) errors.Add("The existing root owner must serialize all47 remaining page roles; no second owner or wrapper.");
            foreach (var target in rects)
            {
                Vector2 min = new Vector2(Left.Contains(target.Key) ? 0 : Right.Contains(target.Key) ? 1 : .5f, .5f), max = min;
                if (target.Key == Shade) { min = new Vector2(1, 0); max = Vector2.one; }
                if (!target.Value.anchorMin.Equals(min) || !target.Value.anchorMax.Equals(max)) errors.Add(target.Key + "/" + target.Value.name + " expected " + min + ".." + max + " actual " + target.Value.anchorMin + ".." + target.Value.anchorMax);
            }
            Assert.That(errors, Is.Empty);
        }
    }
}
#endif
