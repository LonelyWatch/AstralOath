using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class ManageLayoutAuthor
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Guid = "5df659e978850ac4abd5aaa2b21c121a";
        sealed class Target
        {
            internal readonly string Id,Path;
            internal Target(string id,string path) { Id = id; Path = path; }
        }
        // Exactly the126 nonstandard own Rects measured in the fixed management frame.
        // The20 already-standard fills are observation context, never conversion targets.
        static readonly Target[] Targets = {
            new Target("8536387020991171656","LoadoutSourcePanel"),
            new Target("5860204929986627023","CatalogSourGradi8575"),
            new Target("865492323966812150","SourceBlueGlow"),
            new Target("8867448495122470754","LoadouBottOrname6D79"),
            new Target("4451646360673062893","ManagementHeader"),
            new Target("8838047751929057658","ManagementHeader/Title"),
            new Target("8380381728528101937","ManagementHelpGlyph"),
            new Target("8387336062239401028","HeroPortrait"),
            new Target("8336337026650745865","CurrentlyWornLoadout"),
            new Target("277060988613109164","CurrentlyWornLoadout/AttributeBand"),
            new Target("12241524022476822","CurrentlyWornLoadout/LoadoutHeading"),
            new Target("75401588211926207","CurrentlyWornLoadout/SetBackground"),
            new Target("110168027540967136","CurrentlyWornLoadout/SetStatusIcon"),
            new Target("8276007594884944245","CurrentlyWornLoadout/ActiveSets"),
            new Target("3319657076219892706","ProposedLoadout"),
            new Target("5970595135560572950","ProposedLoadout/AttributeBand"),
            new Target("7335025746273774488","ProposedLoadout/LoadoutHeading"),
            new Target("4440444286463853297","ProposedLoadout/DifferenceAttack"),
            new Target("3279291495054207862","ProposedLoadout/DifferenceDefense"),
            new Target("3877046681181208266","ProposedLoadout/DifferenceHealth"),
            new Target("5882078603638882782","ProposedLoadout/DifferenceSpeed"),
            new Target("8922147348787559363","ProposedLoadout/DifferencCrChanB94E3"),
            new Target("7925389786800734102","ProposedLoadout/DifferencCrDamaB5221"),
            new Target("7511390253436511392","ProposedLoadout/DifferEffectiveBF683"),
            new Target("9017108628860648738","ProposedLoadout/DifferenResistaBF661"),
            new Target("7961014791301961828","ProposedLoadout/SetBackground"),
            new Target("6420868466728245931","ProposedLoadout/SetStatusIcon"),
            new Target("3826036889874115096","ProposedLoadout/ActiveSets"),
            new Target("7256515824342927674","CandidateDetails"),
            new Target("6519625612431497142","CandidateDetails/SourcEquiGradPanBA5A"),
            new Target("462533194334875853","CandidateDetails/SquareEquipmentArt"),
            new Target("6916637000160357617","CandidateDetails/Quality"),
            new Target("1850916565490924454","CandidateDetails/Name"),
            new Target("1689744502425403747","CandidateDetails/ItemDescription"),
            new Target("6600699280826717799","CandidateDetails/MainPropertySurface"),
            new Target("2996838206417818344","CandidateDetails/SourceSetDivider"),
            new Target("6488018653354830767","CandidateDetails/SetIcon"),
            new Target("455196517210280048","CandidateDetails/Set"),
            new Target("4337575926135101313","CandidateDetails/SetEffect"),
            new Target("8679270833860864197","CandidateDetails/SourceWearerDivider"),
            new Target("6840484907310434562","CandidateDetails/WearerInfoSymbol7DF8"),
            new Target("8904300935599146445","CandidateDetails/Wearer"),
            new Target("717289891269172927","CandidatePrompt"),
            new Target("5418699665658279280","FilterWeapon"),
            new Target("6805743778576749","FilterWeapon/Slot"),
            new Target("76641366091434094","FilterHelmet"),
            new Target("8796884554207272908","FilterHelmet/Slot"),
            new Target("7458688544621752596","FilterArmor"),
            new Target("3683930934340329013","FilterArmor/Slot"),
            new Target("3632434595845985277","FilterNecklace"),
            new Target("7790319295815484605","FilterNecklace/Slot"),
            new Target("440886605369637729","FilterRing"),
            new Target("2116245350251404869","FilterRing/Slot"),
            new Target("2983801293674035910","FilterBoots"),
            new Target("45698487616378813","FilterBoots/Slot"),
            new Target("3429615014966266454","FilterSet"),
            new Target("3212941565896624080","FilterSet/Caption"),
            new Target("3700003088322761765","FilterSet/FilterSourceSymbol"),
            new Target("9090996096451528089","CandidateSort"),
            new Target("3326241403389710710","CandidateSort/Caption"),
            new Target("4372195296054173082","CatalogueTopDivider"),
            new Target("4904589883163975682","CatalogueDivider"),
            new Target("7919549094684264555","CatalogBottDivid6A05"),
            new Target("6640103025079102977","ApplyLoadout"),
            new Target("2133128127447946963","ApplyLoadout/Caption"),
            new Target("1782257301638929849","ApplyLoadout/EquipActionIcon"),
            new Target("4919309645361948177","ResetPreview"),
            new Target("316624843424661887","ResetPreview/Caption"),
            new Target("60868814182814112","ResetPreview/ResetActionIcon"),
            new Target("4706150705568243375","EquipmentStatus"),
            new Target("3673087823642317710","Retry"),
            new Target("6380859701795319895","Retry/Caption"),
            new Target("2709030328736693174","AttributeFilter0"),
            new Target("4494846125772054123","AttributeFilter0/Caption"),
            new Target("6656531621154833102","AttributeFilter0/FilterSourceSymbol"),
            new Target("8778758441965073566","AttributeFilter1"),
            new Target("3005433040675264772","AttributeFilter1/Caption"),
            new Target("1610664911926213896","AttributeFilter1/FilterSourceSymbol"),
            new Target("7462078308066452228","AttributeFilter2"),
            new Target("6588201026737823878","AttributeFilter2/Caption"),
            new Target("4838755937436105514","AttributeFilter2/FilterSourceSymbol"),
            new Target("8251063697429465090","AttributeFilter3"),
            new Target("3736605369415884285","AttributeFilter3/Caption"),
            new Target("1704880663738964918","AttributeFilter3/FilterSourceSymbol"),
            new Target("4244821152354421903","AttributeFilter4"),
            new Target("39063385469614276","AttributeFilter4/Caption"),
            new Target("5075747593913365943","AttributeFilter4/FilterSourceSymbol"),
            new Target("2794828551829920065","AttributeMenu/AttributeChoices"),
            new Target("400455482679380890","AttributeMenu/AttributeChoices/SourcePopupFrame"),
            new Target("2398768978291280379","AttributeMenu/AttributeChoices/SourceColumnRule"),
            new Target("2021331781001068993","AttributeMenu/AttributeChoices/All6EF0"),
            new Target("6237691163847470707","AttributeMenu/AttributeChoices/All6EF0/StatSymbol"),
            new Target("8377684171974616874","AttributeMenu/AttributeChoices/All6EF0/Caption"),
            new Target("4100747351134107742","AttributeMenu/AttributeChoices/Attack1808"),
            new Target("8809905578965103014","AttributeMenu/AttributeChoices/Attack1808/StatSymbol"),
            new Target("2535274589330470834","AttributeMenu/AttributeChoices/Attack1808/Caption"),
            new Target("4980956015621430887","AttributeMenu/AttributeChoices/Defense"),
            new Target("7301922347642433424","AttributeMenu/AttributeChoices/Defense/StatSymbol"),
            new Target("2615846062047133270","AttributeMenu/AttributeChoices/Defense/Caption"),
            new Target("5505652173056895990","AttributeMenu/AttributeChoices/Health4181"),
            new Target("3430029869334008904","AttributeMenu/AttributeChoices/Health4181/StatSymbol"),
            new Target("7451038718237878982","AttributeMenu/AttributeChoices/Health4181/Caption"),
            new Target("4069617335036403966","AttributeMenu/AttributeChoices/AttackPct"),
            new Target("4908943459766574309","AttributeMenu/AttributeChoices/AttackPct/StatSymbol"),
            new Target("1935735564790507324","AttributeMenu/AttributeChoices/AttackPct/Caption"),
            new Target("7713328916722162138","AttributeMenu/AttributeChoices/DefensePct"),
            new Target("9045033872692710151","AttributeMenu/AttributeChoices/DefensePct/StatSymbol"),
            new Target("7457626209219175567","AttributeMenu/AttributeChoices/DefensePct/Caption"),
            new Target("6967566703653519600","AttributeMenu/AttributeChoices/HealthPct"),
            new Target("3170917823818291437","AttributeMenu/AttributeChoices/HealthPct/StatSymbol"),
            new Target("7211058345656238277","AttributeMenu/AttributeChoices/HealthPct/Caption"),
            new Target("5238598884376641680","AttributeMenu/AttributeChoices/Speed"),
            new Target("3124446915707683083","AttributeMenu/AttributeChoices/Speed/StatSymbol"),
            new Target("2778335592998442315","AttributeMenu/AttributeChoices/Speed/Caption"),
            new Target("3835960382854359670","AttributeMenu/AttributeChoices/CritChanceBp"),
            new Target("1635896947855717214","AttributeMenu/AttributeChoices/CritChanceBp/StatSymbol"),
            new Target("1764604805668576387","AttributeMenu/AttributeChoices/CritChanceBp/Caption"),
            new Target("6503503830494041847","AttributeMenu/AttributeChoices/CritDamageBp"),
            new Target("8017783391046795792","AttributeMenu/AttributeChoices/CritDamageBp/StatSymbol"),
            new Target("913711973165245008","AttributeMenu/AttributeChoices/CritDamageBp/Caption"),
            new Target("8065846290483958917","AttributeMenu/AttributeChoices/EffectivenessBp"),
            new Target("2008749129839255609","AttributeMenu/AttributeChoices/EffectivenessBp/StatSymbol"),
            new Target("1898687454105058552","AttributeMenu/AttributeChoices/EffectivenessBp/Caption"),
            new Target("4235622487051674703","AttributeMenu/AttributeChoices/ResistanceBp"),
            new Target("2198306315521178692","AttributeMenu/AttributeChoices/ResistanceBp/StatSymbol"),
            new Target("7590568857715612168","AttributeMenu/AttributeChoices/ResistanceBp/Caption"),
        };

        internal static void ConfigureNew(RectTransform composition)
        {
            ReferenceFrame(composition);
            foreach (var target in Targets) Place(Find(composition,target.Path),Anchor(target.Path));
        }
        static Vector2 Anchor(string path)
        {
            if (path == "ManagementHeader") return new Vector2(.5f,1);
            if (path == "ManagementHeader/Title" || path == "CurrentlyWornLoadout" || path == "ProposedLoadout") return new Vector2(0,.5f);
            if (path == "CandidateDetails") return Vector2.up;
            if (path == "CatalogSourGradi8575") return new Vector2(1,.5f);
            return Vector2.one*.5f;
        }
        static void ReferenceFrame(RectTransform composition)
        {
            if (Vector2.Distance(composition.rect.size,new Vector2(2217.6f,1080)) > .003f || composition.anchorMin != composition.anchorMax)
                throw new InvalidOperationException("管理设计容器不是实际2217.6×1080固定边界。");
        }
        static RectTransform Find(RectTransform root,string path) => root.Find(path) as RectTransform ?? throw new InvalidOperationException("管理固定节点消失："+path);
        static void Place(RectTransform rect,Vector2 anchor)
        {
            if (rect.anchorMin == rect.anchorMax && Axis(rect.anchorMin.x) && Axis(rect.anchorMin.y)) return;
            var parent = rect.parent as RectTransform;
            if (!parent || parent.rect.width <= 0 || parent.rect.height <= 0) throw new InvalidOperationException("管理节点没有真实正父尺寸："+rect.name);
            Vector2 size = rect.rect.size;
            Vector2 position = rect.anchoredPosition+Vector2.Scale(parent.rect.size,
                rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot)-anchor);
            rect.anchorMin = rect.anchorMax = anchor; rect.sizeDelta = size; rect.anchoredPosition = position;
        }
        static bool Axis(float value) => value == 0 || value == .5f || value == 1;

        [MenuItem("Tools/游戏主页/更新管理固定布局")]
        public static void Generate()
        {
            string path = AssetNamePaths.ResolveAsset(Page), meta = path+".meta";
            byte[] original = System.IO.File.ReadAllBytes(path), originalMeta = System.IO.File.ReadAllBytes(meta);
            var errors = new List<string>();
            Application.LogCallback observe = (message,stack,type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message); };
            Application.logMessageReceived += observe;
            try
            {
                var source = NameAssetDb.LoadAssetAtPath<GameObject>(Page);
                if (NameAssetDb.AssetPathToGUID(Page) != Guid) throw new InvalidOperationException("管理原预制GUID改变。");
                var composition = source.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser").Require<RectTransform>("manageComposition");
                ReferenceFrame(composition);
                foreach (var target in Targets)
                {
                    var rect = Find(composition,target.Path);
                    var originalObject = NamePrefabs.GetCorrespondingObjectFromOriginalSource(rect);
                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(originalObject ? originalObject : rect,out string guid,out long id) ||
                        guid != Guid || id.ToString(System.Globalization.CultureInfo.InvariantCulture) != target.Id)
                        throw new InvalidOperationException("管理固定节点路径与原UID不一致："+target.Path);
                }
                var root = NamePrefabs.LoadPrefabContents(Page);
                try
                {
                    ConfigureNew(root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser").Require<RectTransform>("manageComposition"));
                    if (!NamePrefabs.SaveAsPrefabAsset(root,Page)) throw new InvalidOperationException("管理固定布局保存失败。");
                }
                finally { NamePrefabs.UnloadPrefabContents(root); }
                byte[] merged = Merge(original,System.IO.File.ReadAllBytes(path),new HashSet<string>(Targets.Select(target => target.Id)));
                System.IO.File.WriteAllBytes(path,merged);
                if (!System.IO.File.ReadAllBytes(meta).SequenceEqual(originalMeta)) throw new InvalidOperationException("管理生成改写meta。");
                NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);
                if (!System.IO.File.ReadAllBytes(path).SequenceEqual(merged) || !System.IO.File.ReadAllBytes(meta).SequenceEqual(originalMeta) || errors.Count != 0)
                    throw new InvalidOperationException("管理生成导入更改事务或出现Unity错误。");
            }
            catch
            {
                System.IO.File.WriteAllBytes(path,original); System.IO.File.WriteAllBytes(meta,originalMeta);
                try { NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport); }
                finally { System.IO.File.WriteAllBytes(path,original); System.IO.File.WriteAllBytes(meta,originalMeta); }
                throw;
            }
            finally { Application.logMessageReceived -= observe; }
        }

        // Pure126-UID raw transaction. Every other byte comes from the execution start.
        static readonly Regex Header = new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        static Dictionary<string,string> Documents(string text,out string[] order)
        {
            var parts = Regex.Split(text,@"(?=^---)",RegexOptions.Multiline);
            if (!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z")) throw new InvalidOperationException("管理YAML头无效。");
            var docs = new Dictionary<string,string> { { "Header",parts[0] } }; var ids = new List<string> { "Header" };
            foreach (string part in parts.Skip(1))
            {
                var match = Header.Match(part);
                if (!match.Success || docs.ContainsKey(match.Groups[2].Value)) throw new InvalidOperationException("管理文档ID重复或无效。");
                docs.Add(match.Groups[2].Value,part); ids.Add(match.Groups[2].Value);
            }
            order = ids.ToArray(); return docs;
        }
        static byte[] Merge(byte[] beforeBytes,byte[] candidateBytes,HashSet<string> ids)
        {
            var utf8 = new UTF8Encoding(false,true); var before = Documents(utf8.GetString(beforeBytes),out var order); var after = Documents(utf8.GetString(candidateBytes),out _);
            foreach (string id in ids)
            {
                if (!before.ContainsKey(id) || !after.ContainsKey(id) || Header.Match(before[id]).Groups[1].Value != "224" || Header.Match(after[id]).Groups[1].Value != "224" ||
                    Header.Match(before[id]).Groups[3].Success || Header.Match(after[id]).Groups[3].Success) throw new InvalidOperationException("管理原自有Rect身份改变："+id);
                string min = Regex.Match(after[id],@"(?m)^  m_AnchorMin: ([^\r\n]+)\r?$").Groups[1].Value;
                string max = Regex.Match(after[id],@"(?m)^  m_AnchorMax: ([^\r\n]+)\r?$").Groups[1].Value;
                if (min != max || !Regex.IsMatch(min,@"^\{x: (?:0|0\.5|1), y: (?:0|0\.5|1)\}$")) throw new InvalidOperationException("管理节点未迁移到标准点锚："+id);
                foreach (string field in new[] { "m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta" })
                {
                    var a = Regex.Match(before[id],@"(?m)^  "+field+@": [^\r\n]*(\r?\n|$)"); var b = Regex.Match(after[id],@"(?m)^  "+field+@": ([^\r\n]*)(?:\r?\n|$)");
                    if (!a.Success || !b.Success) throw new InvalidOperationException("管理Rect缺少布局字段："+id);
                    string newline = a.Value.EndsWith("\r\n",StringComparison.Ordinal) ? "\r\n" : "\n";
                    before[id] = before[id].Remove(a.Index,a.Length).Insert(a.Index,"  "+field+": "+b.Groups[1].Value+newline);
                }
            }
            return utf8.GetBytes(string.Concat(order.Select(id => before[id])));
        }
        // End pure126-UID raw transaction.
    }
}
