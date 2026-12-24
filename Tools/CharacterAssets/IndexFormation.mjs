// 运行 node Tools/CharacterAssets/IndexFormation.mjs。只生成原文区间，不另存骨骼、贴图或角色数据。
import {existsSync,readdirSync,readFileSync,writeFileSync} from 'node:fs'
import {fileURLToPath} from 'node:url'
import {join} from 'node:path'
const root=fileURLToPath(new URL('../../Assets/Game/Modules/CharacterPresentation/',import.meta.url))
const source=join(root,'Res/Characters')
const rows=new Map()
// bytes 是 UTF-8 原模型 Buffer。返回待机片段的头长、起点与长度及导出标识，未知格式返回 null。
function locate(bytes){
    const id=/^\{"skeleton":\{"hash":"([A-Za-z0-9_+/=-]+)","spine":"2\.1\.27"/.exec(bytes.toString('ascii',0,128))
    if(!id || !bytes.toString('ascii',-4+bytes.length).endsWith(']}}}'))return null
    const key=',"animations":{',map=bytes.indexOf(key)
    if(map<0)return null
    const head=map+key.length
    let start=bytes.indexOf('"idle":',head)
    if(start<0)start=bytes.indexOf('"b_idle":',head)
    if(start<0||start!==head&&bytes.toString('ascii',start-3,start)!==']},')return null
    // 先确定完整的顶层动画边界，避免子对象或字符串中的同名字段。
    let depth=0,quoted=false,end=0
    for(let i=start;i<bytes.length;i++){
        const b=bytes[i]
        if(quoted&&b===92){i++;continue}
        if(b===34)quoted=!quoted
        if(quoted)continue
        if(b===123)depth++
        if(b===125&&--depth===0){end=i+1;break}
    }
    if(!end||head+end-start+2>=bytes.length||bytes[end-2]!==93)return null
    const preview=Buffer.concat([bytes.subarray(0,head),bytes.subarray(start,end),Buffer.from('}}')])
    const clips=Object.keys(JSON.parse(preview).animations)
    if(clips.length!==1||!['idle','b_idle'].includes(clips[0]))return null
    return [id[1],head,start,end-start]
}
for(const hero of readdirSync(source).sort()){
    const folder=join(source,hero,'Animations/Model')
    for(const name of existsSync(folder)?readdirSync(folder):[]){
        if(!name.endsWith('Spine.json'))continue
        const bytes=readFileSync(join(folder,name))
        const offsets=locate(bytes)
        if(!offsets)continue
        const [id,head,start,size]=offsets
        const row='            ['+bytes.length+'] = ("'+id+'", '+head+', '+start+', '+size+'),'
        if(rows.has(bytes.length)&&rows.get(bytes.length)!==row)throw Error('字节数冲突 '+hero)
        rows.set(bytes.length,row)
    }
}
const output=[
    '// 由 Tools/CharacterAssets/IndexFormation.mjs 生成。索引失效时回退到完整读取。',
    'using System.Collections.Generic;',
    'namespace AstralOath.Client.CharacterPresentation',
    '{',
    '    internal static class FormationRanges',
    '    {',
    '        internal static readonly IReadOnlyDictionary<int,(string Hash,int Head,int Start,int Length)> Models = new Dictionary<int,(string,int,int,int)>',
    '        {', ...rows.values(), '        };','    }','}',''
].join('\n')
writeFileSync(join(root,'Scripts/FormationRanges.cs'),output)
console.log('待机区间 '+rows.size)
