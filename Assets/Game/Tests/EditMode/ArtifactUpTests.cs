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
    public sealed class ArtifactUpTests
    {
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Guid = "5df659e978850ac4abd5aaa2b21c121a";
        static readonly string[] Ids = { "548203341499764139", "850201797546322163", "8478087518914815646", "8252501634180105539", "3146086244870864148", "6335551005084702129", "9072167214405340828", "9110438428500825782", "4781785082785401730", "5122773543883815609", "823864397174594321", "4552770437124043913", "3741999884547303136", "2701200048073041884", "5666901468305815536", "6362385286894807635", "496084824732635000", "593878960131186336", "5255397976518728861", "5908647787691490357", "1155274117464966496", "4729184035267836335", "6972116801641721483", "3073756949150547546", "8955425493507171404", "2390249582434388898", "8081740697512924388", "46995502471102294", "3981528198048519658", "2405986482495006015", "2215412186783457180", "8545442811985270165", "95603409803354378", "9187466700597895276", "6010560659982557843", "1992509327412364100", "529126618984069349", "8293220993957073881", "33292535487946503", "7766312604049685962", "5681217680832781576", "7313032857881441465", "1770122433923931624", "7578643260372726424", "594137399134296495", "4308148170431784018", "3299297661475585240", "8316977662589133744", "7878398767111599452", "1987765246344246021", "7219449543838835024", "8821244111212958865", "6999961758666032468", "8724247056908813864", "3802154782475507602", "3483206911278178025", "5963027072037565970", "2681590750996915438", "2877348320339983817", "5242971025847881781", "4764794908715939042", "7076440921234349764", "448886800709795649", "7161200024811043379", "2765683916005884789", "3537211210593809566", "8265697326709082784", "3659111226060025221", "873545428540678987", "4204676432855308642", "2078804337016423943", "3562069041443774995", "1957664911593307857", "7455981040180254913", "8169661648971054262", "5655014488392235961" };
        static readonly string[] Left = { "8265697326709082784", "8478087518914815646" };
        static readonly string[] Right = { "3299297661475585240", "33292535487946503", "5666901468305815536", "8955425493507171404", "496084824732635000" };
        static readonly string[] Tiles = { "548203341499764139", "8252501634180105539", "6335551005084702129", "9072167214405340828", "9110438428500825782", "5122773543883815609", "3741999884547303136", "3981528198048519658", "2215412186783457180", "8545442811985270165", "7313032857881441465", "7878398767111599452", "8821244111212958865", "8724247056908813864", "3802154782475507602", "5963027072037565970", "3659111226060025221", "4204676432855308642", "8169661648971054262", "5655014488392235961" };
        [Test]
        public void NativeArtifactRolesRetainIdentityAndCanonicalOwnership()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Hero); Assert.That(root, Is.Not.Null);
            var map = root.GetComponent<BindingMap>().Require<BindingMap>("artifactEnhancement");
            var rects = new Dictionary<string, RectTransform>();
            foreach (var rect in map.GetComponentsInChildren<RectTransform>(true))
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect, out string guid, out long id) && guid == Guid && Ids.Contains(id.ToString())) rects.Add(id.ToString(), rect);
            Assert.That(rects.Keys, Is.EquivalentTo(Ids));
            var errors = new List<string>();
            var owners = map.GetComponents<LayoutGroup>().Where(owner => owner.GetType().FullName == "AstralOath.Client.Common.ArtifactUpLayout").ToArray();
            if (owners.Length != 1) errors.Add("The actual inline ArtifactEnhancement must have one semantic76 owner.");
            else
            {
                var configured = ((IEnumerable<RectTransform>)owners[0].GetType().GetProperty("OwnedRects").GetValue(owners[0])).ToArray();
                if (configured.Length != 76 || configured.Distinct().Count() != 76 || !new HashSet<RectTransform>(configured).SetEquals(rects.Values)) errors.Add("The owner must reference exactly the original76 source Rects.");
                owners[0].CalculateLayoutInputHorizontal(); owners[0].CalculateLayoutInputVertical();
                if (owners[0].minWidth != 0 || owners[0].minHeight != 0 || owners[0].preferredWidth != 0 || owners[0].preferredHeight != 0 || owners[0].flexibleWidth != 0 || owners[0].flexibleHeight != 0) errors.Add("A local page owner must not request parent layout space.");
            }
            foreach (var entry in rects)
            {
                Vector2 min = new Vector2(Left.Contains(entry.Key) ? 0 : Right.Contains(entry.Key) ? 1 : .5f, Tiles.Contains(entry.Key) ? 1 : .5f), max = min;
                if (entry.Key == "448886800709795649") { min = new Vector2(0,1); max = Vector2.one; }
                if (!entry.Value.anchorMin.Equals(min) || !entry.Value.anchorMax.Equals(max)) errors.Add(entry.Key + "/" + entry.Value.name + " expected " + min + ".." + max + " actual " + entry.Value.anchorMin + ".." + entry.Value.anchorMax);
            }
            Assert.That(errors, Is.Empty);
        }
    }
}
#endif
