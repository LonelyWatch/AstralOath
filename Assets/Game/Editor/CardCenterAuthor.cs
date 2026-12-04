using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
namespace AstralOath.Editor
{
    internal static class CardCenterAuthor
    {
        const string Source="Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab";
        [MenuItem("Tools/UI/修正装备选框精确中心")]
        public static void GenerateCardCenter()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_CARD_CENTER_GENERATE");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use a fresh empty absolute ASTRAL_CARD_CENTER_GENERATE.");
            var before=File.ReadAllBytes(Source);var meta=File.ReadAllBytes(Source+".meta");var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Source);var owner=asset.GetComponent<EquipmentCardLayout>();var rect=asset.GetComponent<BindingMap>().Require<Image>("highlight").rectTransform;
            if(!owner||owner.SquareArtwork||owner.StackOutline||rect.anchorMin!=Vector2.zero||rect.anchorMax!=Vector2.one||rect.pivot!=Vector2.one*.5f||!rect.IsChildOf(asset.transform))throw new InvalidDataException("The original default symmetric selection surface changed.");
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Source))throw new InvalidDataException("The original selection outline identity is not local to its source.");
            var size=((RectTransform)asset.transform).rect.size;var expected=new Vector2(size.x*.033f,size.y*.025f)*2;if(size.x<=0||size.y<=0||Vector2.Distance(rect.sizeDelta,expected)>.00002f)throw new InvalidDataException("The selection source is not its original symmetric default outset.");
            string text=Encoding.UTF8.GetString(before);var document=Regex.Match(text,@"(?ms)^--- !u!224 &"+id.ToString(CultureInfo.InvariantCulture)+@"\r?\nRectTransform:\r?\n.*?(?=^--- !u!|\z)");if(!document.Success)throw new InvalidDataException("Missing concrete original selection Rect.");
            var field=Regex.Match(document.Value,@"(?m)^  m_AnchoredPosition: (\{x: ([^,\r\n]+), y: ([^}\r\n]+)\})\r?$");if(!field.Success)throw new InvalidDataException("Missing original position vector.");
            float x=float.Parse(field.Groups[2].Value,CultureInfo.InvariantCulture),y=float.Parse(field.Groups[3].Value,CultureInfo.InvariantCulture);if(float.IsNaN(x)||float.IsNaN(y)||Mathf.Abs(x)>.00001f||Mathf.Abs(y)>.00001f)throw new InvalidDataException("Refuse to erase an intentional selection offset.");
            const string zero="{x: 0, y: 0}";int start=document.Index+field.Groups[1].Index;string planned=text.Substring(0,start)+zero+text.Substring(start+field.Groups[1].Length);var after=Encoding.UTF8.GetBytes(planned);bool changed=!after.SequenceEqual(before);Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforeCard.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeCard.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(output,"PlannedCard.prefab"),after);File.WriteAllText(Path.Combine(output,"Commands.json"),new JObject{[id.ToString(CultureInfo.InvariantCulture)]=new JObject{["m_AnchoredPosition"]=zero}}.ToString());bool written=false;
            try
            {
                if(changed)
                {
                    if(!File.ReadAllBytes(Source).SequenceEqual(before)||!File.ReadAllBytes(Source+".meta").SequenceEqual(meta))throw new IOException("Source changed during center planning.");File.WriteAllBytes(Source,after);written=true;AssetDatabase.ImportAsset(Source,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
                    if(!File.ReadAllBytes(Source).SequenceEqual(after)||!File.ReadAllBytes(Source+".meta").SequenceEqual(meta))throw new InvalidDataException("Import exceeded the exact two-float position boundary.");
                    var current=AssetDatabase.LoadAssetAtPath<GameObject>(Source).GetComponent<BindingMap>().Require<Image>("highlight").rectTransform;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(current,out string currentGuid,out long currentId)||currentGuid!=guid||currentId!=id||BitConverter.ToInt32(BitConverter.GetBytes(current.anchoredPosition.x),0)!=0||BitConverter.ToInt32(BitConverter.GetBytes(current.anchoredPosition.y),0)!=0)throw new InvalidDataException("Selection identity or exact positive-zero center changed.");
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=changed?"OnlySelectionCenterTwoFloatsGenerated":"AlreadyExactCenterNoAssetWrite",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["rectID"]=id.ToString(CultureInfo.InvariantCulture),["oldPosition"]=new JArray(x,y),["newPosition"]=new JArray(0,0),["boundary"]="Only original SelectionOutline m_AnchoredPosition.xy. Allotherfields/IDs/docorder/Map/GUID/Meta preserved;noSave/noOverrideDeletion. Runtime andexistingfresh/existing builder Configure sharestable symmetricFill. Restore exact de6consumer separately and require actualimport/exitraw stability."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Source,before);File.WriteAllBytes(Source+".meta",meta);AssetDatabase.ImportAsset(Source,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);}throw;}
        }
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
