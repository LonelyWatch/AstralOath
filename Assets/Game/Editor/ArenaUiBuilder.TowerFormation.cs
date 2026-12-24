using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Arena;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.TextCore.LowLevel;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        public static void GenerateTowerFormationFeedback()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            labels=JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows.ToDictionary(x=>x.key,x=>x.text);
            var catalog=Load<ArenaDraftArt>(DraftArtPath);
            SetFormationEffects(catalog);
            EditorUtility.SetDirty(catalog);
            Save(BuildArenaTower(),ArenaTowerPath);
            AssetDatabase.SaveAssets();
        }

        // The PvP footer stays with Arena when the shared TeamFormation is extracted.
        // Keep TowerPanelLayout's three responsive hosts and anchor the artwork to their inner edges.
        private static GameText ConfigureTowerStreak(GameText streak, RectTransform icons, GameText bonus)
        {
            var boost = Artwork(icons,"Boost",Load<Sprite>(Home+"Res/Textures/Header/BoosterIcon.png"));
            var arrow = Artwork(icons,"Arrow",Load<Sprite>(Arena+"Res/Textures/LobbyIcons/CmIconEtcarrow2.png"));
            var token = Artwork(bonus.rectTransform,"Conquest",ShopArt("token_pvpgold"));
            Position(boost.rectTransform,1,-36,-4,52,44);
            Position(arrow.rectTransform,1,4,-13,20,32);
            arrow.rectTransform.localRotation=Quaternion.Euler(0,0,-90);
            arrow.color=new Color32(255,125,0,255);
            Position(token.rectTransform,0,154,-5,60,60);

            streak.fontSize=26;
            streak.margin=new Vector4(11,20,0,0);
            bonus.fontSize=26;
            bonus.margin=new Vector4(13,8,0,0);
            var current=bonus.transform.Find("RewardTotal");
            var total=current ? current.GetComponent<GameText>() : Text(bonus.rectTransform,"RewardTotal",null,26,0,0,1,1);
            Position(total.rectTransform,0,186,-4,84,40);
            total.rectTransform.pivot=new Vector2(0,.5f);
            return total;

            Image Artwork(RectTransform parent,string name,Sprite sprite)
            {
                var node=parent.Find(name);
                var image=node ? node.GetComponent<Image>() : Picture(parent,name,sprite,0,0,1,1,true);
                image.sprite=sprite;
                return image;
            }

            void Position(RectTransform rect,float edge,float x,float y,float width,float height)
            {
                rect.anchorMin=rect.anchorMax=new Vector2(edge,.5f);
                rect.anchoredPosition=new Vector2(x,y);
                rect.sizeDelta=new Vector2(width,height);
            }
        }

        public static void RefreshTowerStreak()
        {
            var root=PrefabUtility.LoadPrefabContents(ArenaTowerPath);
            try
            {
                var ui=root.GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>();
                var streak=ui.Require<GameText>("streak");
                var icons=(RectTransform)streak.transform.parent.Find("WinStreakPlus");
                var single=icons.GetComponent<Image>();
                if(single) Object.DestroyImmediate(single);
                font=streak.font;
                var total=ConfigureTowerStreak(streak,icons,ui.Require<GameText>("reward"));
                AddRoomBinding(ui,"rewardTotal",total);
                ui.Validate();
                if(!PrefabUtility.SaveAsPrefabAsset(root,ArenaTowerPath))
                    throw new InvalidDataException("Tower streak save failed.");
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }

        private static Image ConfigureFormationRank(GameText value,bool right)
        {
            BitmapNumeralLabel(value,Load<TMP_FontAsset>(Common+"Fonts/HeroLevelDigits.asset"));
            value.text="";value.fontSize=33.75f;value.color=Color.white;
            value.alignment=right?TextAlignmentOptions.MidlineRight:TextAlignmentOptions.MidlineLeft;
            value.margin=right?Vector4.zero:new Vector4(94.5f,0,0,0);
            var child=value.transform.Find("RankPrefix");
            var prefix=child?child.GetComponent<Image>():null;
            if(!prefix)
            {
                var created=new GameObject("RankPrefix",typeof(RectTransform),typeof(Image));
                created.transform.SetParent(value.transform,false);prefix=created.GetComponent<Image>();
            }
            prefix.sprite=Load<Sprite>(Home+"Res/Textures/Header/HeroRank.png");
            prefix.color=Color.white;prefix.raycastTarget=false;prefix.preserveAspect=true;
            var rect=prefix.rectTransform;
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(right?1:0,.5f);
            rect.sizeDelta=new Vector2(94.5f,33.75f);rect.anchoredPosition=Vector2.zero;
            return prefix;
        }

        // Refresh only the two existing label roles. Keep all unrelated saved bytes,
        // original local IDs and the prefab meta rather than regenerating the page.
        public static void RefreshTowerRankArtwork()
        {
            var path=AssetNamePaths.ResolveAsset(ArenaTowerPath);
            var before=File.ReadAllBytes(path);var meta=File.ReadAllBytes(path+".meta");
            string output=System.Environment.GetEnvironmentVariable("ASTRAL_RANK_AUTHOR");
            var permitted=System.IO.Path.GetFullPath(".artifacts/RankFix")+System.IO.Path.DirectorySeparatorChar;
            if(string.IsNullOrWhiteSpace(output)||!System.IO.Path.IsPathRooted(output)||
                !System.IO.Path.GetFullPath(output).StartsWith(permitted,System.StringComparison.OrdinalIgnoreCase)||Directory.Exists(output))
                throw new InvalidDataException("Use a fresh absolute ASTRAL_RANK_AUTHOR directory under .artifacts/RankFix.");
            Directory.CreateDirectory(output);File.WriteAllBytes(System.IO.Path.Combine(output,"BeforeTower.prefab"),before);
            File.WriteAllBytes(System.IO.Path.Combine(output,"BeforeTower.meta"),meta);
            var original=Load<GameObject>(ArenaTowerPath).GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>();
            string Id(Object item)
            {
                if(!global::UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(item,out string _,out long id))
                    throw new InvalidDataException("Tower rank source identity is missing.");
                return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            var textIds=new[]{"playerRank","opponentRank"}.Select(key=>Id(original.Require<GameText>(key))).ToArray();
            var rectIds=new[]{"playerRank","opponentRank"}.Select(key=>Id(original.Require<GameText>(key).rectTransform)).ToArray();
            string mapId=Id(original);
            GameObject loaded=null;
            try
            {
                loaded=PrefabUtility.LoadPrefabContents(ArenaTowerPath);loaded.SetActive(false);
                var ui=loaded.GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>();
                var additions=new[]{("playerRankPrefix",ConfigureFormationRank(ui.Require<GameText>("playerRank"),false)),
                    ("opponentRankPrefix",ConfigureFormationRank(ui.Require<GameText>("opponentRank"),true))};
                var serialized=new SerializedObject(ui);var entries=serialized.FindProperty("entries");
                foreach(var pair in additions)
                {
                    SerializedProperty target=null;
                    for(int i=0;i<entries.arraySize;i++)if(entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue==pair.Item1)
                        target=entries.GetArrayElementAtIndex(i);
                    if(target==null){int i=entries.arraySize;entries.arraySize++;target=entries.GetArrayElementAtIndex(i);}
                    target.FindPropertyRelative("key").stringValue=pair.Item1;
                    target.FindPropertyRelative("component").objectReferenceValue=pair.Item2;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();ui.Validate();
                if(!PrefabUtility.SaveAsPrefabAsset(loaded,ArenaTowerPath))throw new InvalidDataException("Tower rank save failed.");
                var encoding=new System.Text.UTF8Encoding(false);
                var pattern=new System.Text.RegularExpressions.Regex(@"(?ms)^--- !u!(\d+) &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- !u!|\z)");
                string old=encoding.GetString(before),candidate=encoding.GetString(File.ReadAllBytes(path));
                var oldDocs=pattern.Matches(old).Cast<System.Text.RegularExpressions.Match>().ToDictionary(m=>m.Groups[2].Value);
                var nextDocs=pattern.Matches(candidate).Cast<System.Text.RegularExpressions.Match>().ToDictionary(m=>m.Groups[2].Value);
                if(oldDocs.Keys.Except(nextDocs.Keys).Any())throw new InvalidDataException("Tower rank generation removed an existing local ID.");
                var added=nextDocs.Keys.Except(oldDocs.Keys).ToArray();
                if(added.Length!=0&&added.Length!=8)throw new InvalidDataException("Tower rank generation must add only two Image objects.");
                var replacements=new Dictionary<string,string>();
                foreach(string id in textIds)
                {
                    foreach(string field in new[]{"m_GameObject","m_Script"})
                    {
                        string Read(string doc)=>System.Text.RegularExpressions.Regex.Match(doc,@"(?m)^  "+field+@":.*$").Value.TrimEnd('\r');
                        if(Read(oldDocs[id].Value)!=Read(nextDocs[id].Value))throw new InvalidDataException("Tower rank label binding identity changed.");
                    }
                    replacements[id]=nextDocs[id].Value;
                }
                foreach(string id in rectIds)
                {
                    const string children=@"(?ms)^  m_Children:.*?(?=^  m_Father:)";
                    string block=System.Text.RegularExpressions.Regex.Match(nextDocs[id].Value,children).Value;
                    if(string.IsNullOrEmpty(block))throw new InvalidDataException("Tower rank child block is missing.");
                    replacements[id]=System.Text.RegularExpressions.Regex.Replace(oldDocs[id].Value,children,_=>block);
                }
                var oldEntries=System.Text.RegularExpressions.Regex.Matches(oldDocs[mapId].Value,@"(?m)^  - key:.*\r?\n    component:.*").Cast<System.Text.RegularExpressions.Match>();
                foreach(var entry in oldEntries)if(!nextDocs[mapId].Value.Replace("\r\n","\n").Contains(entry.Value.Replace("\r\n","\n")))
                    throw new InvalidDataException("Tower rank generation changed an original binding.");
                replacements[mapId]=nextDocs[mapId].Value;
                string merged=pattern.Replace(old,m=>replacements.TryGetValue(m.Groups[2].Value,out var value)?value:m.Value);
                foreach(string id in added)merged+=nextDocs[id].Value;
                byte[] result=encoding.GetBytes(merged);File.WriteAllBytes(path,result);
                AssetDatabase.ImportAsset(ArenaTowerPath,ImportAssetOptions.ForceSynchronousImport);
                if(!File.ReadAllBytes(path).SequenceEqual(result)||!File.ReadAllBytes(path+".meta").SequenceEqual(meta))
                    throw new InvalidDataException("Tower rank import changed undeclared saved bytes or meta.");
                File.WriteAllBytes(System.IO.Path.Combine(output,"AfterTower.prefab"),result);
            }
            catch{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);throw;}
            finally{if(loaded)PrefabUtility.UnloadPrefabContents(loaded);}
        }

        private static void SetFormationEffects(ArenaDraftArt catalog)
        {
            const string folder=Arena+"Res/Animations/Formation/";
            ArenaDraftArt.NativeEffect Effect(string layer,string emitter)
            {
                string rig=folder+"ui_hero_config_poseff_"+layer;
                return new ArenaDraftArt.NativeEffect
                {
                    Skeleton=Load<TextAsset>(rig+".spine.json"),Atlas=Load<TextAsset>(rig+".atlas.txt"),
                    Page=Load<Texture2D>(rig+".png"),Particles=Load<TextAsset>(folder+"Particles/"+emitter+".particle.json")
                };
            }
            catalog.FormationBack=Effect("back","ui_hero_config_bar_pati1");
            catalog.FormationFront=Effect("front","ui_hero_config_pos_pati1");
            catalog.FormationStar=Load<Texture2D>(folder+"Particles/zodiac_star1.png");
        }

        // Generate this shared font without rebuilding the arena or any of its consumers.
        public static void GenerateDinmedNumbers()=>AssetDatabase.SaveAssetIfDirty(FormationPowerFont());

        private static TMP_FontAsset FormationPowerFont()
        {
            const string path="Assets/Game/Common/Res/Fonts/DinmedNumbers.asset";
            var asset=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if(asset&&asset.characterTable.Any(c=>c.unicode=='/'))return asset;
            var source=Load<Font>(Common+"Fonts/MailCount.ttf");
            bool create=!asset;
            if(create)
            {
                asset=TMP_FontAsset.CreateFontAsset(source,72,6,GlyphRenderMode.SDFAA,512,512,AtlasPopulationMode.Dynamic,false);
                if(!asset.TryAddCharacters("0123456789,_ "))throw new InvalidDataException("Missing Dinmed number glyphs.");
            }
            // Append to the original atlas so existing glyph UVs and subasset references stay valid.
            if(asset.isMultiAtlasTexturesEnabled||asset.atlasTextures.Length!=1||!asset.atlasTexture.isReadable)
                throw new InvalidDataException("DinmedNumbers requires its single readable atlas.");
            try
            {
                asset.atlasPopulationMode=AtlasPopulationMode.Dynamic;
                if(asset.sourceFontFile!=source||!asset.TryAddCharacters("/"))
                    throw new InvalidDataException("Cannot add the Dinmed ratio separator to the original atlas.");
            }
            finally{asset.atlasPopulationMode=AtlasPopulationMode.Static;}
            if(!create)
            {
                EditorUtility.SetDirty(asset.atlasTexture);
                EditorUtility.SetDirty(asset);
                return asset;
            }
            asset.name="DinmedNumbers";
            asset.atlasTexture.name="DinmedNumbers Atlas";
            asset.material.name="DinmedNumbers Material";
            AssetDatabase.CreateAsset(asset,path);
            AssetDatabase.AddObjectToAsset(asset.atlasTexture,asset);
            AssetDatabase.AddObjectToAsset(asset.material,asset);
            return asset;
        }


        private static void FormationRosterRule(RectTransform directory)
        {
            // pvp_ready.csb places two mirrored scale-nine bars at the same inner endpoint.
            foreach(bool upper in new[]{true,false})
            {
                var half=Area(directory,upper?"Upper roster edge":"Lower roster edge",0,upper?0:.5f,0,.5f);
                var square=Area(half,"Rule length",0,0,0,1);
                var fitter=square.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode=AspectRatioFitter.AspectMode.HeightControlsWidth;
                fitter.aspectRatio=1;
                var line=Area(square,"Gold edge",0,.5f,1,0);
                line.sizeDelta=new Vector2(0,25.5f);
                line.localRotation=Quaternion.Euler(0,0,upper?90:-90);
                Paint(line,Art("_bar_4"),new Color32(146,109,62,255),sliced:true).pixelsPerUnitMultiplier=1f/1.5f;
            }
        }

        private static void BuildFormationRename(RectTransform scene,List<(string,Object)> keys)
        {
            var layer=Area(scene,"Rename squad dialog",0,0,1,1);
            Paint(layer,null,Color.clear,true);
            var panel=TowerPoint(layer,"Team name",.5f,.49f,744,523);
            Paint(panel,TowerArt("_box_r_w2"),new Color32(4,8,14,255),true,true);
            Picture(panel,"Blue gradient",Art("renew_popup_bg_alpha"),0,0,1,1).type=Image.Type.Sliced;
            Text(panel,"Title","tower.rename_title",39,.07f,.068f,.86f,.13f,Color.white,TextAlignmentOptions.Center);
            NativeRule(panel,"Title divider",.063f,.192f,.874f,.022f,new Color32(210,210,210,144));
            var input=Input(panel,"Team name input",null,16,.124f,.25f,.75f,.143f);
            // TMP limits UTF-16 code units. Preserve surrogate pairs for the account's 14-character names.
            input.characterLimit=28;
            var plate=(Image)input.targetGraphic;
            plate.sprite=Art("_box_w4");
            plate.color=Color.white;
            input.textComponent.color=new Color32(31,30,26,255);
            var hint=Text(panel,"Name rules","tower.rename_rules",24,.09f,.442f,.82f,.21f,Mist,TextAlignmentOptions.Center,true);
            keys.Add(("renameRules",hint));
            keys.Add(("renameCancel",InventoryAction(panel,"Cancel","arena.cancel",29,.12f,.742f,.37f,.16f,out _,"Gold")));
            keys.Add(("renameConfirm",InventoryAction(panel,"Confirm","arena.confirm",29,.505f,.742f,.37f,.16f,out _,"Green")));
            keys.Add(("renameDialog",layer.gameObject));
            keys.Add(("renameInput",input));
            layer.gameObject.SetActive(false);
        }
        // Cocos hit areas and square badges use the same height-based design units as the source.
        private static RectTransform TowerPoint(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var rect = Area(parent, name, x, y, 0, 0);
            rect.anchorMin = rect.anchorMax = new Vector2(x, 1f-y);
            rect.pivot = new Vector2(.5f,.5f);
            rect.sizeDelta = new Vector2(w,h);
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        private static Image TowerBadge(RectTransform parent, string name, float x, float y, float size, bool details, bool stars)
        {
            var anchor=TowerPoint(parent,name,x,y,size,size);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(HeroAvatarPath),anchor);
            Place((RectTransform)go.transform,0,0,1,1);
            var map=go.GetComponent<BindingMap>();
            var roleObject=map.Require<Image>("role").gameObject;
            var starObject=map.Require<GameObject>("stars");
            roleObject.SetActive(details);
            starObject.SetActive(stars);
            var level=map.Require<BindingMap>("level");
            SetTowerBadgeFrame(level);
            level.gameObject.SetActive(stars);
            PrefabUtility.RecordPrefabInstancePropertyModifications(roleObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(starObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(level.gameObject);
            RecordInventoryButton(go);
            return map.Require<Image>("face");
        }

        // BindingMap map 为通用编队预制的绑定表。返回 void，分别处理侧栏底板与控件，不改变英雄或选中行的显示曲线。
        internal static void ConfigureFormationAppearance(BindingMap map)
        {
            var rail=map.Require<ScrollRect>("squads").transform.parent;
            var shade=rail.Find(global::AstralOath.Client.Core.NodeLabel.Format("Squad list backdrop")).GetComponent<Image>();
            shade.material=Load<Material>(SourceOverlay.PanelMaterialPath);
            shade.color=new Color32(255,244,255,133);
            var directory=(RectTransform)map.Require<ScrollRect>("list").transform.parent;
            foreach(string name in new[]{"Upper roster edge","Lower roster edge"})
            {
                var edge=(RectTransform)directory.Find(global::AstralOath.Client.Core.NodeLabel.Path(name));
                // 两段金线贴住面板左侧，避免设计分辨率下的中心偏移在宽屏露出额外黑边。
                var low=edge.anchorMin;var high=edge.anchorMax;var position=edge.anchoredPosition;
                low.x=high.x=position.x=0;
                edge.anchorMin=low;edge.anchorMax=high;edge.anchoredPosition=position;
                edge.GetComponentInChildren<Image>(true).color=new Color32(108,85,61,255);
            }
            var caption=new Color32(190,190,190,255);
            var icon=new Color32(128,130,133,255);
            var order=map.Require<GameButton>("sort");
            order.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Filter icon")).GetComponent<Image>().color=icon;
            map.Require<GameText>("order").color=caption;
            map.Require<Image>("orderPowerIcon").color=caption;
            var search=map.Require<GameButton>("search");
            search.targetGraphic.color=new Color32(78,88,96,255);
            search.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Magnifier")).GetComponent<Image>().color=icon;
            var label=map.Require<GameText>("searchCaption");
            label.color=caption;
            label.fontSize=27;
        }

        // 编队外观增量生成入口。无入参，返回 void；保留原预制的绑定、嵌套实例及节点标识。
        public static void RefreshFormationAppearance()
        {
            foreach(string path in new[]{TeamFormAuthor.Path,ArenaTowerPath})
            {
                var root=PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var map=root.GetComponent<BindingMap>();
                    if(path==TeamFormAuthor.Path)ConfigureFormationAppearance(map);
                    else
                    {
                        var overlay=map.Require<GameObject>("overlay").GetComponent<BindingMap>();
                        foreach(var name in new[]{"playerTier","enemyInfo"})overlay.Require<GameText>(name).fontSize=30;
                    }
                    if(!PrefabUtility.SaveAsPrefabAsset(root,path))throw new InvalidDataException("Formation refresh failed: "+path);
                }
                finally{PrefabUtility.UnloadPrefabContents(root);}
            }
        }

        public static void GenerateSharedFormationSource()
        {
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            labels=JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows.ToDictionary(row=>row.key,row=>row.text);
            var host=Root("FormationSource");
            try{TeamFormAuthor.GenerateFrom(BuildTowerTeamOriginal(host).GetComponent<BindingMap>());}
            finally{Object.DestroyImmediate(host.gameObject);}
        }

        private static GameObject BuildTowerTeamOverlay(RectTransform root)=>TeamFormAuthor.ReplaceShared(BuildTowerTeamOriginal(root).GetComponent<BindingMap>());

        private static GameObject BuildTowerTeamOriginal(RectTransform root)
        {
            var overlay=Area(root,"Challenge and first clear",0,0,1,1);
            var keys=new List<(string,Object)>();
            var scene=Area(overlay,"Challenge formation",0,0,1,1);
            keys.Add(("scene",scene.gameObject));
            Cover(scene,"Original arena backdrop",TowerArt("base_pvp"), referenceBackdrop: true);
            var header=Area(scene,"Formation header",0,0,1,.092f);
            Paint(header,null,Black(.62f));
            keys.Add(("back",SharedHeaderBack(header)));
            var account=PlaceAccountHeader(header,AstralOath.Client.Home.AccountHeaderPage.TowerFormation);
            foreach(string key in new[]{"more","bag","notifications","help"})
                keys.Add((key,account.Require<GameButton>(key)));
            foreach(string key in new[]{"flags","conquest","gold","crystals"})
                keys.Add((key=="conquest"?"conquestPoints":key,account.Require<GameText>(key+"Value")));
            AccountPageTitle(header,"Arena","tower.title");
            DirectoryRule(header,"Header edge",.995f,100);
            var squad=Area(scene,"Squad navigation",0,.092f,.096f,.908f);
            var squadBacking=Picture(squad,"Squad list backdrop",Art("_box_blue2"),0,0,1,1);
            squadBacking.type=Image.Type.Sliced;
            squadBacking.pixelsPerUnitMultiplier=1f/1.5f;
            squadBacking.rectTransform.localScale=new Vector3(-1,1,1);
            squadBacking.color=new Color32(255,255,255,127);
            var squads=Scroll(squad,"Squads",0,0,1,.827f);
            squads.content.GetComponent<VerticalLayoutGroup>().spacing=0;
            keys.Add(("squads",squads));
            var squadRow=Area(squad,"Squad template",0,0,1,.092f);
            squadRow.gameObject.AddComponent<LayoutElement>().preferredHeight=90;
            var squadButton=Button(squadRow,null,Color.clear);
            // Keep the luminous column (x=84 in the 116 px texture) on the backing edge.
            // The existing list viewport clips the feather extending past the edge.
            var selected=Picture(squadRow,"Selected squad",InventoryArt("_tap_select_blue"),0,0,116f/84.5f,1);
            squads.viewport.offsetMax=new Vector2(-12f,0);
            var squadLabel=Text(squadRow,"Squad name",null,27,.035f,0,.93f,1,Mist,TextAlignmentOptions.Center);
            Bind(squadRow,("choose",squadButton),("selection",selected),("name",squadLabel));
            squadRow.gameObject.SetActive(false);keys.Add(("squadRow",squadRow.gameObject));
            DirectoryRule(squad,"List end",.834f,97);
            var add=Area(squad,"Add squad",0,.838f,1,.159f);
            keys.Add(("addSquad",Button(add,null,Color.clear)));
            Picture(add,"Add",RosterArt("_plus"),.35f,.11f,.30f,.38f,true);
            Text(add,"Add squad","tower.add_squad",25,.02f,.53f,.96f,.35f,Color.white,TextAlignmentOptions.Center);
            var pen=TowerPoint(scene,"Rename selected squad",.118f,.157f,68,68);
            pen.gameObject.AddComponent<CanvasGroup>();
            keys.Add(("rename",Button(pen,CommonArt("_btn_small_black"),Color.white)));
            Picture(pen,"Quill",TowerArt("icon_menu_name_set"),.10f,.10f,.80f,.80f,true);
            var x=new[]{.329f,.253f,.244f,.174f};
            var foot=new[]{.528f,.618f,.442f,.534f};
            foreach(bool enemy in new[]{false,true})
            {
                string team=enemy?"enemy":"ally";
                foreach(int i in new[]{2,3,0,1})
                {
                    float center=enemy?.915f-x[i]:x[i];
                    var pad=TowerPoint(scene,team+" position "+(i+1),center,foot[i],268,110);
                    string floor=i==0?"hero_config_panelleader":i==3?"hero_config_panelback":"hero_config_bg";
                    var ring=Picture(pad,"Floor",DraftSprite(floor),0,0,1,1,true);
                    if(!enemy)
                    {
                        var slot=Area(pad,"Choose position",.10f,-1.35f,.80f,2.32f);
                        keys.Add(("position"+i,Button(slot,null,Color.clear)));
                        keys.Add(("floor"+i,ring));
                    }
                    ring.color=enemy?new Color32(222,23,22,255):new Color32(54,159,235,255);
                    if(enemy) ring.rectTransform.localScale=new Vector3(-1,1,1);
                    const float seatHeight=2.81f;
                    const float floorFromBottom=50f/240f;
                    var modelSeat=Area(pad,"Actor",-.04f,.5f-seatHeight*(1-floorFromBottom),1.08f,seatHeight);
                    keys.Add((team+"Face"+i,Picture(modelSeat,"Hero face fallback",null,.27f,.03f,.46f,.54f,true)));
                    var model=Raw(modelSeat,"Original hero battle model",0,0,1,1);
                    if(enemy) model.uvRect=new Rect(1,0,-1,1);
                    keys.Add((team+"Model"+i,model));
                    var tag=Area(pad,"Unit info",.22f,-2.3346f,.57f,.43f);
                    keys.Add((team+"Tag"+i,tag.gameObject));
                    keys.Add((team+"Class"+i,Picture(tag,"Class",null,0,0,.38f,1,true)));
                    var levelBadge=PlaceLevelBadge(tag,.352f,.13f,.276f,.74f);
                    SetTowerBadgeFrame(levelBadge);
                    TowerBadgeAuthor.CenterNew(levelBadge);
                    keys.Add((team+"Level"+i,levelBadge));
                    if(!enemy)
                    {
                        // The origin of both native skeletons is the floor center. Allow space
                        // for the rising pillars, the ambient flash and the trailing sparks.
                        foreach(bool front in new[]{false,true})
                        {
                            var effect=Raw(pad,front?"Position light front":"Position light back",-1.5f,-4.37f,4f,9.74f);
                            if(front)effect.transform.SetSiblingIndex(tag.GetSiblingIndex());
                            else effect.transform.SetSiblingIndex(modelSeat.GetSiblingIndex());
                            keys.Add(((front?"positionFront":"positionBack")+i,effect));
                        }
                        keys.Add(("seat"+i,modelSeat));
                    }
                }
            }
            // Sibling controls draw above the overlapping characters.
            for(int i=0;i<4;i++)
            {
                var commands=TowerPoint(scene,"Position actions "+i,x[i],foot[i],268,110);
                var change=Button(Area(commands,"Swap",.258f,-1.25f,.481f,1.17f),DraftSprite("hero_config_btn_change"),Color.white);
                var remove=Button(Area(commands,"Remove",-.005f,-1.11f,.481f,1.17f),TowerArt("hero_config_btn_remove"),Color.white);
                var inspect=Button(Area(commands,"Inspect",.532f,-1.11f,.481f,1.17f),TowerArt("hero_config_btn_detail"),Color.white);
                keys.Add(("change"+i,change));keys.Add(("remove"+i,remove));keys.Add(("inspectAlly"+i,inspect));
                keys.Add(("commands"+i,commands.gameObject));
                commands.gameObject.SetActive(false);
            }
            // pvp_team_formation.csb sizes the VS image itself (including its transparent border) at 207 square.
            Paint(TowerPoint(scene,"Versus",.466f,.56f,310.5f,310.5f),Art("_battle_pvp_icon_vs"),Color.white).preserveAspect=true;
            var directory=Area(scene,"Owned heroes",.817f,.092f,.183f,.908f);
            Paint(directory,null,Black(.55f));
            FormationRosterRule(directory);
            var order=Area(directory,"Sort owned heroes",.030f,.012f,.473f,.061f);
            keys.Add(("sort",Button(order,null,Color.clear)));
            Picture(order,"Filter icon",Art("_sorting2"),.01f,.16f,.17f,.68f,true);
            var orderLabel=Text(order,"Sort label","arena.draft.filter.power",23,.20f,0,.61f,1,Mist,TextAlignmentOptions.MidlineLeft);
            orderLabel.enableAutoSizing=true;
            orderLabel.fontSizeMin=14;orderLabel.fontSizeMax=23;
            keys.Add(("order",orderLabel));
            var powerSymbol = Load<Sprite>(Common + "Textures/Hud/CmIconEtcbp.png");
            keys.Add(("orderPowerIcon",Picture(order,"Combat power",powerSymbol,.78f,.18f,.18f,.64f,true)));
            var searchButton=Button(Area(directory,"Search heroes",.52f,.01f,.46f,.072f),CommonArt("_btn_small_black"),Color.white);
            PressSmallBlack(searchButton);
            var searchBar=(RectTransform)searchButton.transform;
            Picture(searchBar,"Magnifier",Art("cm_icon_etczoomer"),.037f,.13f,.21f,.74f,true);
            keys.Add(("search",searchButton));
            keys.Add(("searchCaption",Text(searchBar,"Search caption","arena.search",24,.27f,0,.67f,1,Mist,TextAlignmentOptions.Center)));
            var search=NestedHeroSearch(scene,true);
            keys.Add(("searchPanel",search));
            keys.Add(("query",search.Require<TMP_InputField>("input")));
            keys.Add(("filters",NestedRosterFilter(scene,true)));
            var list=InventoryScroll(directory,"Owned hero list",0,.074f,1,.926f);
            list.gameObject.AddComponent<FocusedRosterScroll>().enabled=false;
            keys.Add(("list",list));keys.Add(("row",NestedHeroRosterCard(directory)));
            var action=TowerPoint(scene,"Focused hero action",.772f,.387f,115,106);
            var actionButton=Button(action,TowerArt("hero_config_btn_add2"),Color.white);
            actionButton.transition=Selectable.Transition.None;
            keys.Add(("rosterAction",actionButton));
            var powerDigits=Area(directory,"Hero combat power digits",0,0,0,0);
            powerDigits.gameObject.SetActive(false);
            keys.Add(("addIcon",Picture(powerDigits,"Add",TowerArt("hero_config_btn_add2"),0,0,0,0)));
            keys.Add(("removeIcon",Picture(powerDigits,"Remove",TowerArt("hero_config_btn_remove"),0,0,0,0)));
            var footer=Area(scene,"Formation information",.109f,.693f,.701f,.297f);
            var playerRank=Text(footer,"Player rank",null,33.75f,.0115f,.027f,.22f,.17f,Color.white);
            keys.Add(("playerRank",playerRank));keys.Add(("playerRankPrefix",ConfigureFormationRank(playerRank,false)));
            keys.Add(("playerName",Text(footer,"Player name",null,29,.0115f,.167f,.233f,.14f,Color.white)));
            keys.Add(("playerTier",Text(footer,"Player tier",null,30,.0115f,.292f,.23f,.14f,Gold)));
            var symbol=Area(footer,"Formation symbol",.239f,.125f,.072f,.316f);
            Paint(symbol,CommonArt("_btn_small_black"),Color.white,sliced:true);
            Picture(symbol,"Formation",TowerArt("hero_dedi_p_1"),.13f,.13f,.74f,.74f,true);
            var powerBlue=new Color32(51,152,238,255);
            Text(footer,"Combat power","tower.team_power",26,.35f,.10f,.31f,.16f,powerBlue);
            Picture(footer,"Team symbol",powerSymbol,.326f,.098f,.025f,.13f,true).color=powerBlue;
            var power=Text(footer,"Team combat power",null,70,.326f,.218f,.40f,.26f,Color.white);
            power.font=FormationPowerFont();
            power.fontSharedMaterial=power.font.material;
            power.fontStyle=FontStyles.Bold;
            power.overflowMode=TextOverflowModes.Overflow;
            power.enableAutoSizing=false;
            keys.Add(("teamSize",power));
            var opponentRank=Text(footer,"Opponent rank",null,33.75f,.73f,.027f,.26f,.17f,Color.white,TextAlignmentOptions.MidlineRight);
            keys.Add(("opponentRank",opponentRank));keys.Add(("opponentRankPrefix",ConfigureFormationRank(opponentRank,true)));
            keys.Add(("title",Text(footer,"Opponent stage",null,29,.72f,.167f,.27f,.14f,Color.white,TextAlignmentOptions.MidlineRight)));
            keys.Add(("enemyInfo",Text(footer,"Opponent tier",null,30,.71f,.292f,.28f,.14f,Gold,TextAlignmentOptions.MidlineRight)));
            DirectoryRule(footer,"Footer divider",.511f,135);
            var streak=Text(footer,"Win streak",null,26,.061f,.573f,.25f,.15f,Gold);
            var streakIcons=Area(footer,"Win streak plus",.013f,.632f,.035f,.18f);
            var bonus=Text(footer,"First clear reward",null,26,.061f,.724f,.30f,.16f,Color.white);
            keys.Add(("streak",streak));
            keys.Add(("reward",bonus));
            keys.Add(("rewardTotal",ConfigureTowerStreak(streak,streakIcons,bonus)));
            keys.Add(("feedback",Text(footer,"Formation feedback",null,22,.335f,.565f,.34f,.27f,Mist,TextAlignmentOptions.Center)));
            var startHost=TowerPoint(scene,"Battle command",.677f,.92f,378,108);
            var start=InventoryAction(startHost,"Battle start","tower.start",31,0,0,1,1,out var startText,"GreenCost");
            CommonButtonAuthor.ExcludeDefault(start);
            Place(startText.rectTransform,.455f,0,.516f,1);
            startText.enableWordWrapping=false;
            startText.enableAutoSizing=true; startText.fontSizeMax=31; startText.fontSizeMin=22;
            var cost=start.GetComponent<BindingMap>();
            Place(cost.Require<Image>("costPlate").rectTransform,.119f,.21f,.338f,.605f);
            Place(cost.Require<Image>("costIcon").rectTransform,.015f,.11f,.206f,.747f);
            Place(cost.Require<GameText>("cost").rectTransform,.185f,.155f,.245f,.70f);
            cost.Require<Image>("costIcon").sprite=TowerArt("token_pvpkey");
            RecordInventoryButton(start.gameObject);
            keys.Add(("confirm",start));keys.Add(("startLabel",cost.Require<GameText>("label")));
            keys.Add(("flagCost",cost.Require<GameText>("cost")));
            BuildFormationRename(scene,keys);

            var history=Area(overlay,"First clear",0,0,1,1);
            keys.Add(("history",history.gameObject));
            var close=Button(Area(history,"Dismiss backdrop",0,0,1,1),null,Black(.70f));
            close.transition=Selectable.Transition.None;
            keys.Add(("historyBack",close));
            var info=TowerPoint(history,"First clear overview",.5f,.505f,1200f,867f);
            var panelArt=Art("renew_popup_bg_alpha");
            Paint(info,panelArt,Color.black,true,true);
            Picture(info,"Native blue gradient",panelArt,0,0,1,1).type=Image.Type.Sliced;
            keys.Add(("historyTitle",Text(info,"First clear title",null,36,.05f,.034f,.90f,.101f,Color.white,TextAlignmentOptions.Center)));
            NativeRule(info,"Rule",.033f,.134f,.934f,.023f,new Color32(202,209,221,148));
            Picture(info,"Shield",TowerArt("icon_filter_knight"),.049f,.174f,.033f,.053f,true);
            Text(info,"Defenders","tower.defending",24,.088f,.164f,.6f,.071f);
            var defense=Area(info,"Defense strip",.036f,.242f,.928f,.181f);
            Paint(defense,TowerArt("_btn_white"),new Color32(104,160,208,14),sliced:true);
            for(int i=0;i<4;i++) keys.Add(("historyEnemy"+i,TowerBadge(defense,"Defending hero "+i,.25f+i*.165f,.5f,129,true,false)));
            Text(info,"Winning formation","tower.winning",24,.049f,.452f,.80f,.065f,Mist);
            var attack=Area(info,"Winning formation strip",.037f,.557f,.926f,.119f);
            Paint(attack,TowerArt("_btn_white"),new Color32(108,158,207,19),sliced:true);
            for(int i=0;i<4;i++) keys.Add(("historyAlly"+i,TowerBadge(attack,"Winning hero "+i,.066f+i*.095f,.5f,84,true,false)));
            Picture(attack,"Win",Art("battle_pvp_icon_win"),.426f,.21f,.076f,.59f,true);
            Text(attack,"Clear result","tower.cleared",25,.511f,.06f,.45f,.88f,Mist);
            Picture(history,"Close cross",Art("cm_icon_etcclose"),.47f,.953f,.018f,.025f,true);
            Text(history,"Tap to close","tower.tap_close",22,.488f,.938f,.16f,.05f,Mist);
            Bind(overlay,keys.ToArray());
            TowerRectAuthor.ConfigureNew(overlay.GetComponent<BindingMap>());
            OwnSeatAuthor.ConfigureNew(overlay.GetComponent<BindingMap>());
            FixedButtonAuthor.ConfigureFormation(overlay.GetComponent<BindingMap>());
            overlay.gameObject.SetActive(false);
            return overlay.gameObject;
        }
    }
}
