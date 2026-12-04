using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string EquipmentReviewPath=Home+"Res/Prefab/EquipmentReview.prefab";

        [MenuItem("Tools/游戏主页/生成装备整理预览")]
        public static void GenerateEquipmentReview()
        {
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            labels=JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows.ToDictionary(x=>x.key,x=>x.text);
            BuildEquipmentReview();AssetDatabase.SaveAssets();
        }

        private static void AttachEquipmentReview(RectTransform parent,List<(string Key,Object Target)> keys)
        {
            BuildEquipmentReview();
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(EquipmentReviewPath),parent);
            Place((RectTransform)instance.transform,0,0,1,1);instance.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            keys.Add(("gearReview",instance.GetComponent<BindingMap>()));
        }

        private static void BuildEquipmentReview()
        {
            const string prefix="home.gear.review.";
            var root=Root("EquipmentReview");
            SourceOverlay.Apply(Picture(root,"Dim",Art("_dim"),0,0,1,1));
            var popup=Prefab(root,"ChoicePopup",0,0,1,1);
            var shared=popup.GetComponent<BindingMap>();
            var choice=shared.Require<GameButton>("choiceTemplate").gameObject;choice.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(choice);
            var body=shared.Require<RectTransform>("body");
            // Source pixels follow the 720p height, not the whole widescreen width.
            // 1040x670 at 720p becomes 1560x1005 in the 1080p Canvas reference.
            body.anchorMin=body.anchorMax=new Vector2(.5f,.5f);
            body.pivot=new Vector2(.5f,.5f);body.sizeDelta=new Vector2(1560,1005);body.anchoredPosition=Vector2.zero;
            var surface=shared.Require<Image>("background");surface.sprite=EquipmentReviewFrame();
            surface.type=Image.Type.Sliced;surface.pixelsPerUnitMultiplier=2f/3f;surface.raycastTarget=true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(surface);
            PrefabUtility.RecordPrefabInstancePropertyModifications(body);
            var keys=new List<(string,Object)>{("body",body),("surface",surface),("dismiss",shared.Require<GameButton>("dismiss"))};
            var title=Text(body,"Title",prefix+"title",41,.04f,.025f,.88f,.065f,Color.white,TextAlignmentOptions.MidlineLeft);title.fontStyle=FontStyles.Bold;
            keys.Add(("title",title));
            Picture(body,"TitleRule",Art("_bar_2"),.035f,.102f,.93f,.008f);
            keys.Add(("notice",Text(body,"PreviewNotice",prefix+"notice",22,.04f,.825f,.92f,.035f,Mist,TextAlignmentOptions.Center)));
            keys.Add(("empty",Text(body,"Empty",prefix+"empty",30,.12f,.37f,.76f,.12f,Mist,TextAlignmentOptions.Center,true)));
            for(int i=0;i<3;i++)
            {
                var column=Area(body,"Column"+i,.055f+i*.305f,.14f,.28f,.68f);
                var row=new List<(string,Object)>();
                var card=InstantiateEquipmentItemCard(column,"Card");
                Place((RectTransform)card.transform,0,0,.314f,.259f);
                card.Require<GameText>("stat").transform.parent.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(card.transform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(card.Require<GameText>("stat").transform.parent.gameObject);
                row.Add(("card",card));
                row.Add(("grade",Text(column,"Grade",null,30,.34f,.005f,.45f,.065f)));
                row.Add(("name",Text(column,"Name",null,33,.34f,.075f,.61f,.135f,Color.white,TextAlignmentOptions.TopLeft,true)));
                var lockButton=CommonButton(column,"Styles/Black/ConfirmButton",prefix+"lock",.84f,.005f,.16f,.075f);
                lockButton.interactable=false;var lockLabel=lockButton.GetComponent<BindingMap>().Require<GameText>("label");lockLabel.text="";
                var lockSurface=(Image)lockButton.targetGraphic;lockSurface.sprite=CommonArt("_btn_small_white");
                Picture((RectTransform)lockButton.transform,"LockIcon",BagArt("cm_icon_etclocked"),.25f,.10f,.50f,.80f,true).color=Color.black;
                PrefabUtility.RecordPrefabInstancePropertyModifications(lockButton);PrefabUtility.RecordPrefabInstancePropertyModifications(lockLabel);PrefabUtility.RecordPrefabInstancePropertyModifications(lockSurface);
                row.Add(("lock",lockButton));
                Stat("main",.25f,.075f,true);
                for(int s=0;s<4;s++)Stat("sub"+s,.39f+s*.055f,.055f,false);
                var score=AddEquipmentScoreRow(column,0,.60f,1,.065f);row.Add(("score",score));
                foreach(string part in new[]{"label","value"}){var t=score.Require<GameText>(part);t.fontSize=31;PrefabUtility.RecordPrefabInstancePropertyModifications(t);}
                Picture(column,"SetRule",Art("_bar_2"),0,.665f,1,.007f);
                row.Add(("setIcon",Picture(column,"SetIcon",null,0,.69f,.11f,.075f,true)));
                row.Add(("set",Text(column,"Set",null,29,.14f,.69f,.86f,.075f,Color.white)));
                Control("remove",0,.76f,1,.075f);
                Control("delete",0,.86f,.21f,.08f);
                Control("extract",.24f,.86f,.21f,.08f);
                Control("keep",.49f,.86f,.51f,.08f);
                ((GameText)row.First(p=>p.Item1=="deleteLabel").Item2).text="";
                ((GameText)row.First(p=>p.Item1=="extractLabel").Item2).text="";
                PrefabUtility.RecordPrefabInstancePropertyModifications(row.First(p=>p.Item1=="deleteLabel").Item2);
                PrefabUtility.RecordPrefabInstancePropertyModifications(row.First(p=>p.Item1=="extractLabel").Item2);
                Picture((RectTransform)((GameButton)row.First(p=>p.Item1=="delete").Item2).transform,"DeleteIcon",BagArt("cm_icon_etcbin"),.30f,.14f,.40f,.72f,true).color=new Color32(255,255,255,90);
                Picture((RectTransform)((GameButton)row.First(p=>p.Item1=="extract").Item2).transform,"ExtractIcon",Load<Sprite>(Home+"Res/Textures/Inventory/Bag/IconMenuExtract.png"),.25f,.12f,.50f,.76f,true).color=new Color32(255,255,255,90);
                Bind(column,row.ToArray());keys.Add(("column"+i,column.GetComponent<BindingMap>()));
                if(i<2)Paint(Area(body,"ColumnRule"+i,.345f+i*.305f,.14f,.001f,.67f),null,new Color32(255,255,255,45));

                void Stat(string key,float y,float h,bool primary)
                {
                    var obj=AddEquipmentStatRow(column,key);Place((RectTransform)obj.transform,0,y,1,h);
                    var map=obj.GetComponent<BindingMap>();
                    foreach(string part in new[]{"label","value"})
                    {var t=map.Require<GameText>(part);t.fontSize=primary?35:31;t.fontStyle=primary?FontStyles.Bold:FontStyles.Normal;t.color=primary?Color.white:Mist;PrefabUtility.RecordPrefabInstancePropertyModifications(t);}
                    PrefabUtility.RecordPrefabInstancePropertyModifications(obj.transform);row.Add((key,map));
                }
                void Control(string key,float x,float y,float w,float h)
                {
                    var b=CommonButton(column,"Styles/Black/ConfirmButton",prefix+key,x,y,w,h);b.interactable=false;
                    var t=b.GetComponent<BindingMap>().Require<GameText>("label");t.fontSize=23;Place(t.rectTransform,.025f,0,.95f,1);
                    CommonUiPrefabs.ConfigureCaption(b,.025f);
                    row.Add((key,b));row.Add((key+"Label",t));
                    PrefabUtility.RecordPrefabInstancePropertyModifications(t.rectTransform);PrefabUtility.RecordPrefabInstancePropertyModifications(t);PrefabUtility.RecordPrefabInstancePropertyModifications(b);
                }
            }
            var skip=Button(Area(body,"Skip",.03f,.89f,.39f,.065f),null,Color.clear);skip.interactable=false;
            Picture((RectTransform)skip.transform,"Unchecked",CommonArt("cm_checkbg"),0,.08f,.065f,.84f,true).color=Mist;
            keys.Add(("skip",skip));keys.Add(("skipLabel",Text((RectTransform)skip.transform,"Label",prefix+"skip",28,.085f,0,.915f,1,Mist,TextAlignmentOptions.MidlineLeft,true)));
            var refresh=CommonButton(body,"Styles/Gold/CancelButton",prefix+"refresh",.427f,.867f,.27f,.105f);refresh.interactable=false;
            CommonButtonAuthor.ExcludeDefault(refresh);
            var close=CommonButton(body,"Styles/Blue/ConfirmButton",prefix+"close",.704f,.867f,.27f,.105f);
            foreach(var pair in new[]{("refresh",refresh),("close",close)})
            {keys.Add((pair.Item1,pair.Item2));keys.Add((pair.Item1+"Label",pair.Item2.GetComponent<BindingMap>().Require<GameText>("label")));}
            Bind(root,keys.ToArray());ReviewRectAuthor.ConfigureNew(root.GetComponent<BindingMap>());ReviewPlaceAuthor.ConfigureNew(root.GetComponent<BindingMap>());Save(root.gameObject,EquipmentReviewPath);
            UIViewRegistry.ValidatePrefab<EquipmentReview>(Load<GameObject>(EquipmentReviewPath));
        }

        private static Sprite EquipmentReviewFrame()
        {
            const string path=Home+"Res/Textures/EquipmentReviewFrame.asset";
            var source=Art("renew_popup_bg_alpha");
            var frame=Sprite.Create(source.texture,source.rect,new Vector2(.5f,.5f),source.pixelsPerUnit,0,SpriteMeshType.FullRect,new Vector4(54,54,54,54));
            frame.name="EquipmentReviewFrame";
            var existing=AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if(!existing){AssetDatabase.CreateAsset(frame,path);return frame;}
            EditorUtility.CopySerialized(frame,existing);Object.DestroyImmediate(frame);EditorUtility.SetDirty(existing);return existing;
        }
    }
}
