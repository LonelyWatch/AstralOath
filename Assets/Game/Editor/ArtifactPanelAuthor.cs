using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    // Editor-only authoring for the39 positive, fixed-parent Worn-dialog roles.
    // Native fitters retain the dialog and portrait boundaries; no runtime owner is needed.
    public static class ArtifactPanelAuthor
    {
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Guid = "5df659e978850ac4abd5aaa2b21c121a";
        sealed class Role
        {
            internal readonly string Id, Path;
            internal Role(string id,string path) { Id=id; Path=path; }
        }
        static readonly Role[] Roles = {
            new Role("1605314349010620223", "DetailsPanel/DetailContents/Break3"),
            new Role("7742597569692607282", "DetailsPanel/DetailContents/SeWArtifUnavaila4891/Sell"),
            new Role("2624160867538615650", "DetailsPanel/DetailContents/Thumbnail/CardProportions/WearingHero"),
            new Role("3097037312945665026", "DetailsPanel/DetailContents/SkillTab"),
            new Role("1537877822140464011", "DetailsPanel/DetailContents/BreakSlot0"),
            new Role("5684308220254248304", "DetailsPanel/DetailContents"),
            new Role("3467810910903401407", "DetailsPanel/DetailContents/PopupName"),
            new Role("5466228592040676380", "DetailsPanel/DetailContents/BreakSlot3"),
            new Role("5307604371928552874", "DetailsPanel/DetailContents/BreakSlot4"),
            new Role("1949629555419245435", "DetailsPanel/DetailContents/Thumbnail/CardProportions/ArtifactEmblem"),
            new Role("4760173533892068502", "DetailsPanel/DetailContents/BreakSlot1"),
            new Role("3007098257031598142", "DetailsPanel/DetailContents/HealthCaption"),
            new Role("361220411101042643", "DetailsPanel/DetailContents/BreakSlot2"),
            new Role("1058949175772902989", "DetailsPanel/DetailContents/StoryTab"),
            new Role("7416447122957245239", "DetailsPanel/DetailContents/PopupHealth"),
            new Role("9155961497634971373", "DetailsPanel/DetailContents/PopupLevel"),
            new Role("6130218019653552237", "DetailsPanel/DetailContents/StoryTab/Caption"),
            new Role("4494493224408104211", "DetailsPanel/DetailContents/ToggleLock"),
            new Role("78290318463348159", "DetailsPanel/DetailContents/PopupGrade"),
            new Role("4886122813311493331", "DetailsPanel/DetailContents/Break2"),
            new Role("1713496049939042786", "DetailsPanel/DetailContents/Thumbnail/CardProportions/OriginalCardSurround"),
            new Role("2269719292673495647", "DetailsPanel/DetailContents/SkillTab/ArtifactSkill"),
            new Role("3832338760337961272", "DetailsPanel/DetailContents/Thumbnail/CardProportions/Star1"),
            new Role("7848595534392057361", "DetailsPanel/DetailContents/Thumbnail/CardProportions/Star0"),
            new Role("3624887391819778529", "DetailsPanel/DetailContents/Thumbnail/CardProportions/ViewIllustration"),
            new Role("4208763729896847260", "DetailsPanel/DetailContents/Thumbnail/CardProportions/Star3"),
            new Role("6807899606376873030", "DetailsPanel/DetailContents/SeWArtifUnavaila4891"),
            new Role("8159322117234867994", "DetailsPanel/DetailContents/Thumbnail/CardProportions/ViewIllustration/Magnify"),
            new Role("5283872000669348002", "DetailsPanel/DetailContents/Break4"),
            new Role("4705651221835017532", "DetailsPanel/DetailContents/PopupAttack"),
            new Role("5054981983015622269", "DetailsPanel/DetailContents/AttackCaption"),
            new Role("1550187540272504930", "DetailsPanel/DetailContents/ToggleLock/Lock"),
            new Role("4628331825181931083", "DetailsPanel/DetailContents/SkillTab/Caption"),
            new Role("4373375420669848516", "DetailsPanel/DetailContents/Thumbnail/CardProportions/Star4"),
            new Role("4664013046799896645", "DetailsPanel/DetailContents/Thumbnail/CardProportions/Star2"),
            new Role("3141165579713289388", "DetailsPanel/DetailContents/Thumbnail"),
            new Role("6114571077988832590", "DetailsPanel/DetailContents/Break0"),
            new Role("4732838295870062957", "DetailsPanel/DetailContents/Thumbnail/CardProportions/EmblemFiligree"),
            new Role("7754187189302258166", "DetailsPanel/DetailContents/Break1"),
        };
        internal static void ConfigureNew(BindingMap page)
        {
            var popup = page.Require<GameObject>("popup"); var pageRect = (RectTransform)page.transform;
            // The page is an owned child of a connected Hero prefab instance. Unity
            // rejects reparenting that child; frame the complete host and retain every
            // internal parent instead, as in the real full-Hero measurement fixture.
            var chain = new List<RectTransform>();
            for (var current=pageRect; current; current=current.parent as RectTransform) chain.Add(current);
            var host=chain[chain.Count-1];
            var active=chain.ToDictionary(rect=>rect,rect=>rect.gameObject.activeSelf);
            bool popupActive=popup.activeSelf;
            var originalScene=host.gameObject.scene;
            Exception frameError=null;
            try
            {
            EnhanceLayoutAuthor.WithFrame(host, () =>
            {
                try
                {
                    foreach (var rect in chain.AsEnumerable().Reverse()) rect.gameObject.SetActive(true);
                    popup.SetActive(true);
                    if (Mathf.Abs(pageRect.rect.height - 1080) > .003f) throw new InvalidOperationException("Worn dialog must retain its measured1080 design height; actualPage="+pageRect.rect.size+", host="+host.rect.size);
                    var dialog = (RectTransform)page.Require<GameText>("popupName").transform.parent.parent;
                    var portrait = page.Require<Image>("popupPortrait").rectTransform.parent.GetComponent<AspectRatioFitter>();
                    var frame = dialog.GetComponent<AspectRatioFitter>();
                    if (!frame || frame.aspectMode != AspectRatioFitter.AspectMode.HeightControlsWidth || frame.aspectRatio != 442f/650f ||
                        !portrait || portrait.aspectMode != AspectRatioFitter.AspectMode.FitInParent || portrait.aspectRatio != 378f/598f)
                        throw new InvalidOperationException("Worn native dialog/portrait fitter ownership changed.");
                    // OnEnable synchronously runs each native fitter's UpdateRect, in parent-first order.
                    Refit(frame); Refit(portrait);
                    var targets = Roles.Select(role => Require((RectTransform)popup.transform,role)).ToArray();
                    var changes = targets.ToDictionary(rect => rect, Center);
                    foreach (var pair in changes)
                    {
                        pair.Key.anchorMin=pair.Key.anchorMax=Vector2.one*.5f;
                        pair.Key.anchoredPosition=pair.Value[0]; pair.Key.sizeDelta=pair.Value[1];
                    }
                }
                finally
                {
                    popup.SetActive(popupActive);
                    foreach (var rect in chain) rect.gameObject.SetActive(active[rect]);
                }
            });
            }
            catch(Exception error){frameError=error;throw;}
            finally
            {
                try
                {
                    if(host && host.gameObject.scene!=originalScene)
                    {
                        if(host.parent)throw new InvalidOperationException("Worn frame failed to restore its original root parent before scene ownership.");
                        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host.gameObject,originalScene);
                    }
                }
                catch(Exception cleanupError) when(frameError!=null)
                {throw new AggregateException("Worn authoring and scene ownership restoration both failed.",frameError,cleanupError);}
            }
        }
        static void Refit(AspectRatioFitter fitter)
        {
            if (!fitter.enabled || !fitter.gameObject.activeInHierarchy) throw new InvalidOperationException("Worn native fitter must be active during authoring.");
            fitter.enabled=false; fitter.enabled=true;
        }
        static RectTransform Require(RectTransform popup,Role role)
        {
            var rect = popup.Find(role.Path) as RectTransform;
            if (!rect) throw new InvalidOperationException("Worn fixed-role source path changed: " + role.Path);
            return rect;
        }
        static Vector2[] Center(RectTransform rect)
        {
            var parent=rect.parent as RectTransform;
            if (!parent || parent.rect.width <= 0 || parent.rect.height <= 0 || rect.rect.width <= 0 || rect.rect.height <= 0)
                throw new InvalidOperationException("Worn fixed-role conversion requires actual positive parent and own dimensions: " + rect.name);
            var reference=rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot);
            return new[] { rect.anchoredPosition+Vector2.Scale(reference-Vector2.one*.5f,parent.rect.size),rect.rect.size };
        }
        [MenuItem("Tools/游戏主页/更新已穿神器弹窗锚点")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_PANEL_GEN");
            if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) || Directory.Exists(output)) throw new InvalidDataException("Use a new absolute Worn generation directory.");
            Directory.CreateDirectory(output);
            var assets=NameAssetDb.GetDependencies(Hero).Where(path => path.StartsWith("Assets/Game/",StringComparison.Ordinal) && path.EndsWith(".prefab",StringComparison.Ordinal)).Append(AssetNamePaths.ResolveAsset(Hero)).Distinct();
            var original=assets.SelectMany(path => new[] { path,path+".meta" }).ToDictionary(path => path,File.ReadAllBytes);
            string hero=AssetNamePaths.ResolveAsset(Hero); byte[] merged=null; GameObject instance=null;
            var errors=new List<string>();
            Application.LogCallback observe=(message,stack,type) => { if (type==LogType.Error || type==LogType.Exception || type==LogType.Assert) errors.Add(message); };
            Application.logMessageReceived+=observe;
            try
            {
                if (NameAssetDb.AssetPathToGUID(Hero)!=Guid) throw new InvalidOperationException("Worn Hero source GUID changed.");
                File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),original[hero]); File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),original[hero+".meta"]);
                instance=(GameObject)PrefabUtility.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Hero));
                var page=instance.GetComponent<BindingMap>().Require<BindingMap>("artifactHeroEquipment"); var popup=(RectTransform)page.Require<GameObject>("popup").transform;
                var targets=Roles.ToDictionary(role => role.Id,role => Require(popup,role));
                foreach (var pair in targets)
                    if (Id(pair.Value)!=pair.Key) throw new InvalidOperationException("Worn source GUID/fileID/path closure changed: " + pair.Key);
                ConfigureNew(page);
                var changes=targets.ToDictionary(pair => pair.Key,pair => new[] { pair.Value.anchorMin,pair.Value.anchorMax,pair.Value.anchoredPosition,pair.Value.sizeDelta });
                if (changes.Count!=39) throw new InvalidOperationException("Worn fixed-role source closure must contain39 Rects.");
                merged=EnhanceLayoutAuthor.MergeRects(original[hero],changes);
                File.WriteAllBytes(hero,merged); NameAssetDb.ImportAsset(Hero,ImportAssetOptions.ForceSynchronousImport);
                foreach (var file in original)
                    if (!File.ReadAllBytes(file.Key).SequenceEqual(file.Key==hero ? merged : file.Value)) throw new InvalidOperationException("Worn narrow authoring changed undeclared raw bytes: " + file.Key);
                if (errors.Count!=0) throw new InvalidOperationException("Worn authoring emitted a Unity error: " + errors[0]);
                File.WriteAllBytes(Path.Combine(output,"CandidateHero.prefab"),merged);
            }
            catch (Exception operationError)
            {
                var rollbackErrors=new List<Exception>();
                void Restore() { foreach (var file in original) try { File.WriteAllBytes(file.Key,file.Value); } catch (Exception error) { rollbackErrors.Add(error); } }
                Restore();
                try { NameAssetDb.ImportAsset(Hero,ImportAssetOptions.ForceSynchronousImport); } catch (Exception error) { rollbackErrors.Add(error); }
                Restore();
                if (rollbackErrors.Count!=0) throw new AggregateException("Worn authoring and exact rollback failed.",new[] { operationError }.Concat(rollbackErrors));
                throw;
            }
            finally { if (instance) Object.DestroyImmediate(instance); Application.logMessageReceived-=observe; }
        }
        static string Id(RectTransform rect)
        {
            var source=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
            if (!source || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id) || guid!=Guid) throw new InvalidOperationException("Worn original persistent source identity lost.");
            return id.ToString(CultureInfo.InvariantCulture);
        }
    }
}
