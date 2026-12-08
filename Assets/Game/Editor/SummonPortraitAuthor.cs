using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase=AstralOath.Editor.NameAssetDb;
using PrefabUtility=AstralOath.Editor.NamePrefabs;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    // Only the existing UP portrait's driven width and aspect; preserve all other saved bytes.
    public static class SummonPortraitAuthor
    {
        public static void Refresh()
        {
            const string asset="Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab";
            string file=AssetNamePaths.ResolveAsset(asset);
            byte[] before=File.ReadAllBytes(file),meta=File.ReadAllBytes(file+".meta");
            string output=Environment.GetEnvironmentVariable("ASTRAL_RAVI_PORTRAIT_AUTHOR");
            string permitted=Path.GetFullPath(".artifacts/RankFix")+Path.DirectorySeparatorChar;
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||
                !Path.GetFullPath(output).StartsWith(permitted,StringComparison.OrdinalIgnoreCase)||Directory.Exists(output))
                throw new InvalidDataException("Use a fresh absolute ASTRAL_RAVI_PORTRAIT_AUTHOR directory under RankFix.");
            Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"Before.prefab"),before);File.WriteAllBytes(Path.Combine(output,"Before.meta"),meta);
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(asset).GetComponent<BindingMap>().Require<RawImage>("upPortrait");
            string Id(Object item)
            {
                if(!global::UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(item,out string _,out long id))throw new InvalidDataException("The saved portrait identity is missing.");
                return id.ToString(CultureInfo.InvariantCulture);
            }
            string rect=Id(source.rectTransform),aspect=Id(source.GetComponent<AspectRatioFitter>());
            GameObject loaded=null;
            try
            {
                loaded=PrefabUtility.LoadPrefabContents(asset);loaded.SetActive(false);
                var image=loaded.GetComponent<BindingMap>().Require<RawImage>("upPortrait");
                var fitter=image.GetComponent<AspectRatioFitter>();
                if(fitter.aspectMode!=AspectRatioFitter.AspectMode.HeightControlsWidth)throw new InvalidDataException("The UP portrait must keep its existing height-driven ownership.");
                fitter.aspectRatio=ArenaUiBuilder.PickupPortraitAspect;
                image.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,1701*fitter.aspectRatio);
                if(!PrefabUtility.SaveAsPrefabAsset(loaded,asset))throw new InvalidDataException("Portrait prefab save failed.");
                var encoding=new UTF8Encoding(false);
                var docs=new Regex(@"(?ms)^--- !u!(\d+) &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- !u!|\z)");
                var old=docs.Matches(encoding.GetString(before)).Cast<Match>().ToDictionary(m=>m.Groups[2].Value);
                var next=docs.Matches(File.ReadAllText(file)).Cast<Match>().ToDictionary(m=>m.Groups[2].Value);
                if(old.Keys.Except(next.Keys).Any()||next.Keys.Except(old.Keys).Any())throw new InvalidDataException("Portrait author changed saved local identities.");
                const string size=@"(?m)^  m_SizeDelta: \{x: ([^,]+), y: ([^}]+)\}\r?$";
                var previous=Regex.Match(old[rect].Value,size);var updated=Regex.Match(next[rect].Value,size);
                float Read(string number)=>float.Parse(number,CultureInfo.InvariantCulture);
                if(!previous.Success||!updated.Success||Read(previous.Groups[2].Value)!=Read(updated.Groups[2].Value))throw new InvalidDataException("Portrait author changed its original height.");
                if(Math.Abs(Read(updated.Groups[1].Value)-1701*ArenaUiBuilder.PickupPortraitAspect)>.001f)throw new InvalidDataException("Portrait author width does not match the shared source aspect.");
                string rectDoc=Regex.Replace(old[rect].Value,size,_=>updated.Value);
                const string ratio=@"(?m)^  m_AspectRatio: [^\r\n]+\r?$";
                string authoredRatio=Regex.Match(next[aspect].Value,ratio).Value;
                if(string.IsNullOrWhiteSpace(authoredRatio))throw new InvalidDataException("Portrait aspect field is absent.");
                string aspectDoc=Regex.Replace(old[aspect].Value,ratio,_=>authoredRatio);
                string merged=docs.Replace(encoding.GetString(before),m=>m.Groups[2].Value==rect?rectDoc:m.Groups[2].Value==aspect?aspectDoc:m.Value);
                byte[] result=encoding.GetBytes(merged);File.WriteAllBytes(file,result);
                AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
                if(!File.ReadAllBytes(file).SequenceEqual(result)||!File.ReadAllBytes(file+".meta").SequenceEqual(meta))throw new InvalidDataException("Import changed undeclared portrait bytes or meta.");
                File.WriteAllBytes(Path.Combine(output,"After.prefab"),result);
                string Hash(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
                File.WriteAllText(Path.Combine(output,"Receipt.json"),"{\"status\":\"Passed\",\"beforeSha256\":\""+Hash(before)+"\",\"afterSha256\":\""+Hash(result)+"\",\"rectId\":\""+rect+"\",\"aspectId\":\""+aspect+"\",\"aspect\":"+ArenaUiBuilder.PickupPortraitAspect.ToString("R",CultureInfo.InvariantCulture)+",\"height\":1701,\"allOtherBytesPreserved\":true,\"metaUnchanged\":true}");
            }
            catch{File.WriteAllBytes(file,before);File.WriteAllBytes(file+".meta",meta);throw;}
            finally{if(loaded)PrefabUtility.UnloadPrefabContents(loaded);}
        }
    }
}
