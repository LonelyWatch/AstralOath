using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Scripting;

namespace AstralOath.Client.Arena
{
    public static class BattleRecordLabels
    {
        public const string Address="arena/battle-record-text";
        [Serializable,Preserve] private sealed class Row{public string key,text;}
        [Serializable,Preserve] private sealed class Table{public Row[] rows;}
        public static async Task<ILocaleService> LoadAsync(IAssetService assets,BindingScope scope,string textLocale="zh-Hans",string voiceLocale="ja")
        {
            var source=await assets.LoadAsync<TextAsset>(Address,scope);
            var labels=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var row in JsonUtility.FromJson<Table>(source.text).rows)labels.Add(row.key,row.text);
            return new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>>{{"zh-Hans",labels}},textLocale,voiceLocale,"ja");
        }
    }
}
