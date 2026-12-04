using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AstralOath.Editor
{
    // Prefab Save may serialize ExecuteAlways caches outside the edited control.
    // Preserve their original raw documents/overrides, including absent fields.
    internal sealed class CaptionSaveGuard
    {
        sealed class Record
        {
            internal string Id, Raw;
            internal int Kind;
        }
        sealed class Entry
        {
            internal string Guid, Id, Property, Raw;
            internal string Key => Guid + ":" + Id + ":" + Property;
        }
        static readonly Regex Documents = new Regex(@"(?ms)^--- !u!(\d+) &(-?\d+)[^\n]*\n.*?(?=^--- !u!|\z)");
        static readonly Regex Modifications = new Regex(@"(?ms)(^    m_Modifications:)(.*?)(?=^    m_RemovedComponents:)");
        static readonly Regex Entries = new Regex(@"(?ms)^    - target: \{fileID: (-?\d+), guid: ([0-9a-f]+), type: 3\}\r?\n.*?(?=^    - target:|\z)");
        static readonly Regex Geometry = new Regex(@"^m_(AnchorMin|AnchorMax|AnchoredPosition|LocalPosition|SizeDelta|Pivot)\.[xyz]$");
        readonly string basePath, baseGuid, rootId, labelId, labelObjectId;
        readonly IDictionary<string, byte[]> before;
        readonly IDictionary<string, string> guids;
        Dictionary<string, string> scope;
        Dictionary<string, string> roles;

        internal CaptionSaveGuard(string basePath, string baseGuid, string rootId, string labelId,
            string labelObjectId, IDictionary<string, byte[]> before, IDictionary<string, string> guids)
        {
            this.basePath=basePath; this.baseGuid=baseGuid; this.rootId=rootId;
            this.labelId=labelId; this.labelObjectId=labelObjectId; this.before=before; this.guids=guids;
        }

        internal byte[] Merge(string path, byte[] raw, IDictionary<string, string> baseRoles)
        {
            if(scope==null) BuildScope(baseRoles);
            string oldText=Encoding.UTF8.GetString(before[path]), rawText=Encoding.UTF8.GetString(raw);
            var old=Parse(oldText); var next=Parse(rawText); var nextMap=next.ToDictionary(r=>r.Id);
            if(Prefix(oldText)!=Prefix(rawText)) throw new InvalidDataException("Prefab header changed: "+path);
            var oldIds=new HashSet<string>(old.Select(r=>r.Id));
            var added=next.Where(r=>!oldIds.Contains(r.Id)).ToArray();
            if(path!=basePath && added.Length!=0 || path==basePath && added.Any(r=>!roles.ContainsKey(r.Id)))
                throw new InvalidDataException("Unexpected new prefab records: "+path);
            if(path==basePath && added.Length!=0 && added.Length!=10)
                throw new InvalidDataException("Incomplete caption wrapper.");
            var result=new StringBuilder(Prefix(oldText));
            foreach(var record in old)
            {
                if(!nextMap.TryGetValue(record.Id,out var candidate)||record.Kind!=candidate.Kind)
                    throw new InvalidDataException("Existing identity changed: "+path+"/"+record.Id);
                if(record.Kind==1001 && record.Raw!=candidate.Raw) result.Append(MergeInstance(record.Raw,candidate.Raw));
                else if(path==basePath && record.Raw!=candidate.Raw &&
                    (record.Id==rootId||record.Id==labelId||record.Id==labelObjectId))
                    result.Append(MergeStructure(record,candidate));
                else result.Append(record.Raw);
            }
            foreach(var record in added) result.Append(record.Raw);
            return Encoding.UTF8.GetBytes(result.ToString());
        }

        void BuildScope(IDictionary<string,string> baseRoles)
        {
            var names=new[]{"OwnerGameObject","OwnerRect","LayoutGroup","LeftGameObject","LeftRect","LeftElement","RightGameObject","RightRect","RightElement","LabelElement"};
            if(baseRoles==null||baseRoles.Count!=10||!new HashSet<string>(baseRoles.Values).SetEquals(names))
                throw new InvalidDataException("Caption wrapper role closure changed.");
            roles=new Dictionary<string,string>(baseRoles); scope=new Dictionary<string,string>();
            Add(baseGuid,labelId,"LabelRect"); foreach(var role in roles) Add(baseGuid,role.Key,role.Value);
            // Resolve real source chains in saved prefabs. The same XOR provenance is
            // used by the project's naming/reference auditor; no external ID table.
            bool changed;
            do
            {
                int count=scope.Count;
                foreach(var pair in before)
                {
                    string guid=guids[pair.Key]; var records=Parse(Encoding.UTF8.GetString(pair.Value));
                    foreach(var record in records)
                    {
                        if(record.Kind==1001)
                        {
                            var source=Regex.Match(record.Raw,@"m_SourcePrefab: \{fileID: 100100000, guid: ([0-9a-f]+), type: 3\}");
                            if(!source.Success)throw new InvalidDataException("Missing source prefab.");
                            foreach(var item in scope.Where(p=>p.Key.StartsWith(source.Groups[1].Value+":",StringComparison.Ordinal)).ToArray())
                            {
                                long sourceId=long.Parse(item.Key.Substring(item.Key.IndexOf(':')+1));
                                Add(guid,(sourceId^long.Parse(record.Id)).ToString(),item.Value);
                            }
                        }
                        else if(record.Raw.IndexOf(" stripped",StringComparison.Ordinal)>=0)
                        {
                            var source=Regex.Match(record.Raw,@"m_CorrespondingSourceObject: \{fileID: (-?\d+), guid: ([0-9a-f]+), type: 3\}");
                            if(source.Success&&scope.TryGetValue(source.Groups[2].Value+":"+source.Groups[1].Value,out var role)) Add(guid,record.Id,role);
                        }
                    }
                }
                changed=count!=scope.Count;
                if(scope.Count>20000)throw new InvalidDataException("Caption source chain did not converge.");
            } while(changed);
        }

        void Add(string guid,string id,string role)
        {
            string key=guid+":"+id;
            if(scope.TryGetValue(key,out var prior)&&prior!=role)throw new InvalidDataException("Ambiguous caption provenance: "+key);
            scope[key]=role;
        }
        bool Allowed(Entry entry)
        {
            if(!scope.TryGetValue(entry.Guid+":"+entry.Id,out string role))return false;
            return role.EndsWith("Rect",StringComparison.Ordinal)&&Geometry.IsMatch(entry.Property)||
                role=="LayoutGroup"&&entry.Property=="m_Enabled"||
                role.EndsWith("Element",StringComparison.Ordinal)&&entry.Property=="m_FlexibleWidth";
        }
        string MergeInstance(string old,string raw)
        {
            var oldSection=Modifications.Match(old); var rawSection=Modifications.Match(raw);
            if(!oldSection.Success||!rawSection.Success)throw new InvalidDataException("Missing modifications boundary.");
            if(Outside(old,oldSection)!=Outside(raw,rawSection))throw new InvalidDataException("Non-caption instance structure changed.");
            var prior=ReadEntries(oldSection); var after=ReadEntries(rawSection);
            var priorMap=prior.ToDictionary(e=>e.Key); var afterMap=after.ToDictionary(e=>e.Key);
            var entries=new List<string>();
            foreach(var entry in prior)
            {
                if(!Allowed(entry))entries.Add(entry.Raw);
                else if(afterMap.TryGetValue(entry.Key,out var replacement))entries.Add(replacement.Raw);
            }
            foreach(var entry in after)if(!priorMap.ContainsKey(entry.Key)&&Allowed(entry))entries.Add(entry.Raw);
            string replacementText=entries.Count==0?" []\n":"\n"+string.Concat(entries);
            if(old.Contains("\r\n"))replacementText=replacementText.Replace("\r\n","\n").Replace("\n","\r\n");
            var content=oldSection.Groups[2]; return old.Substring(0,content.Index)+replacementText+old.Substring(content.Index+content.Length);
        }
        string MergeStructure(Record old,Record raw)
        {
            string find, replace;
            string owner=roles.Single(p=>p.Value=="OwnerRect").Key;
            if(old.Id==rootId){find="  - {fileID: "+labelId+"}";replace="  - {fileID: "+owner+"}";}
            else if(old.Id==labelId){find="  m_Father: {fileID: "+rootId+"}";replace="  m_Father: {fileID: "+owner+"}";}
            else
            {
                string element=roles.Single(p=>p.Value=="LabelElement").Key;
                // The label Rect is first; append the new component after the existing list.
                var lines=Regex.Matches(old.Raw,@"(?m)^  - component: \{fileID: (-?\d+)\}\r?$");
                if(lines.Count<2)throw new InvalidDataException("Caption component closure changed.");
                find=lines[lines.Count-1].Value.TrimEnd('\r'); replace=find+"\n  - component: {fileID: "+element+"}";
            }
            if(old.Raw.Contains("\r\n"))replace=replace.Replace("\n","\r\n");
            if(old.Raw.Split(new[]{find},StringSplitOptions.None).Length!=2||old.Raw.Replace(find,replace)!=raw.Raw)
                throw new InvalidDataException("Caption structural edit exceeded its declared field.");
            return raw.Raw;
        }
        static string Outside(string raw,Match section) => raw.Substring(0,section.Groups[2].Index)+"<MODS>"+raw.Substring(section.Groups[2].Index+section.Groups[2].Length);
        static List<Entry> ReadEntries(Match section)
        {
            var result=new List<Entry>(); string text=section.Groups[2].Value;
            foreach(Match entry in Entries.Matches(text))
            {
                var property=Regex.Match(entry.Value,@"(?m)^      propertyPath: (.*)\r?$");
                if(!property.Success)throw new InvalidDataException("Missing override property.");
                result.Add(new Entry{Guid=entry.Groups[2].Value,Id=entry.Groups[1].Value,Property=property.Groups[1].Value.TrimEnd('\r'),Raw=entry.Value});
            }
            string rest=Entries.Replace(text,"").Trim();
            if(rest!=""&&rest!="[]"||result.Select(e=>e.Key).Distinct().Count()!=result.Count)throw new InvalidDataException("Unknown/duplicate override syntax.");
            return result;
        }
        static List<Record> Parse(string text)
        {
            var result=Documents.Matches(text).Cast<Match>().Select(m=>new Record{Id=m.Groups[2].Value,Kind=int.Parse(m.Groups[1].Value),Raw=m.Value}).ToList();
            if(result.Count==0||result.Select(r=>r.Id).Distinct().Count()!=result.Count)throw new InvalidDataException("Missing/duplicate prefab documents.");
            return result;
        }
        static string Prefix(string text) => text.Substring(0,Documents.Match(text).Index);
    }
}
