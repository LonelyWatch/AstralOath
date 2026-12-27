// 从项目内战斗清单追踪待机时间轴的依赖。生成独立的编队引用清单，不复制贴图或技能包。
import {randomUUID} from 'node:crypto'
import {existsSync,mkdirSync,readdirSync,readFileSync,writeFileSync} from 'node:fs'
import {fileURLToPath} from 'node:url'
import {join} from 'node:path'

const root=fileURLToPath(new URL('../../Assets/Game/Modules/',import.meta.url))
const roster=join(root,'BattleScene/Res/Roster')
const characters=join(root,'CharacterPresentation/Res/Characters')
const folder=join(root,'BattleScene/Res/Formation')
const files=new Map(), changes=[], actors=[]
const read=path=>readFileSync(path,'utf8').replace(/\r\n/g,'\n')
for(const id of readdirSync(characters)){
    for(const sub of ['Configs/Model','Animations/Model','Effects/Effect']){
        const folder=join(characters,id,sub)
        if(!existsSync(folder))continue
        for(const name of readdirSync(folder).filter(f=>f.endsWith('.json.meta'))){
            const path=join(folder,name)
            files.set(/^guid: (\w+)$/m.exec(read(path))[1],path.slice(0,-5))
        }
    }
}
// 输入 string YAML，返回以逻辑路径为键的资源行。粒子和骨骼按战斗包中的原始引用保留。
function rows(yaml){
    return Array.from(yaml.matchAll(/^  - source: (.+)\n(?:    .*\n)*?    scale: .*$/gm),m=>[m[1],m[0]])
}
const common=rows(read(join(roster,'Shared.asset')))
const documentId=row=>/document: \{fileID: 4900000, guid: (\w+)/.exec(row)[1]
function parse(guid){
    if(!files.has(guid))throw Error('找不到文档 '+guid)
    return JSON.parse(read(files.get(guid)))
}
// 输入 string 战斗包和模型 YAML，返回仅由待机动作使用的时间轴、CFX、骨骼、粒子与贴图。
function dependencies(pack,art){
    const source=/^  model:\n    source: (?:characterlab\/source\/)?(model\/.+)\.scsp$/m.exec(pack)
    if(!source)return []
    const entries=new Map([...common,...rows(pack)])
    const timeline=source[1]+'.timeline'
    if(!entries.has(timeline))return []
    const clips=parse(documentId(entries.get(timeline))).timeline?.default
    const active=clip=>clips?.[clip]?.frames?.filter(f=>f.func==='effect'&&f.param?.source)??[]
    if(!active('idle').length&&!active('b_idle').length)return []
    const guid=/^  skeleton: \{fileID: 4900000, guid: (\w+)/m.exec(art)[1]
    if(guid!==documentId(pack))throw Error('模型与战斗包不匹配 '+source[1])
    const frames=active(parse(guid).animations.idle?'idle':'b_idle')
    if(!frames.length)return []
    const used=new Set()
    function include(key){
        if(!entries.has(key))throw Error('待机依赖缺失 '+source[1]+' '+key)
        used.add(key)
        return entries.get(key)
    }
    include(timeline)
    for(const frame of frames){
        const cfx=include('effect/'+frame.param.source+'.cfx')
        for(const part of parse(documentId(cfx)).primitive){
            const key='effect/'+part.source
            if(part.format==='spine')include(key+'.scsp')
            else if(part.format==='particle'){
                const particle=include(key+'.particle')
                for(const m of read(files.get(documentId(particle))).matchAll(/"textureFileName":\s*"([^"]+)"/g))include(m[1])
            }else throw Error('未知待机特效 '+key+' '+part.format)
        }
    }
    return Array.from(used,key=>entries.get(key))
}
// path 是输出位置，after 是生成文本。仅为新资源分配 GUID，重复运行保留原有 meta。
function emit(path,after){
    if(!existsSync(path)||read(path)!==after)changes.push({path,after})
}
function meta(path,attributes){
    if(existsSync(path+'.meta'))return
    emit(path+'.meta','fileFormatVersion: 2\nguid: '+randomUUID().replaceAll('-','')+'\n'+attributes+
        '  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
}
meta(folder,'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n')
for(const name of readdirSync(roster).filter(f=>/^C\d+\.asset$/.test(f)).sort()){
    const id=name.slice(0,-6),path=join(characters,id,'Ui/Model.asset')
    if(!existsSync(path))continue
    const pack=read(join(roster,name)),refs=dependencies(pack,read(path))
    if(!refs.length)continue
    const target=join(folder,name)
    actors.push(id.toLowerCase())
    // 复用 BattleHeroAssets 类型。只登记必需的挂件，不引用角色本体、战斗图和技能演出。
    const head=pack.slice(0,pack.indexOf('\n  label:'))
    if(!head.endsWith('heroId: '+id.toLowerCase()))throw Error('异常战斗清单 '+name)
    emit(target,head+'\n  skillAssets:\n'+refs.join('\n')+'\n')
    meta(target,'NativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 11400000\n')
}
if(!actors.length)throw Error('未找到待机时间轴')
const script=join(root,'Arena/Scripts/FormationFx.cs')
emit(script,[
    '// 由 Tools/CharacterAssets/IndexFormationFx.mjs 生成。无独立挂件时不发起额外读取。',
    'namespace AstralOath.Client.Arena',
    '{',
    '    internal static class FormationFx',
    '    {',
    '        // string id 为英雄模板，返回 string 待机特效地址或 null。',
    '        internal static string Address(string id) => id switch',
    '        {',
    ...actors.map(id=>'            "'+id+'" => "battle/formation/'+id+'",'),
    '            _ => null',
    '        };',
    '    }',
    '}',''
].join('\n'))
meta(script,'MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n')
console.log('包含待机特效的模型',actors.length,actors.join(' '),'待更新',changes.length)
if(process.argv.includes('--check')){
    process.exitCode=changes.length?1:0
    if(!changes.length){
        const unityPath='Assets/Game/Modules/BattleScene/Res/Formation'
        const settings=read(join(root,'FoundationDemo/AssBunCollecSett16F1.asset'))
        const config=settings.split('  - PackageName: Foundation\n')[1]?.split('\n  - PackageName: ')[0]
        const collectors=config?.split('      - CollectPath: ').filter(c=>c.startsWith(unityPath))??[]
        const guid=path=>/^guid: (\w{32})$/m.exec(read(path+'.meta'))?.[1]
        if(collectors.length!==1||!collectors[0].startsWith(unityPath+'\n')||!guid(folder))
            throw Error('请执行 BattleRosterCollect.SyncFormation，确保只登记一次编队目录')
        const collector=collectors[0].split('\n    - GroupName: ')[0]
        for(const line of ['CollectorGUID: '+guid(folder),'CollectorType: 0','AddressRuleName: BattleRosterRule',
            'PackRuleName: PackSeparately','FilterRuleName: CollectAll']){
            if(!collector.includes('\n        '+line+'\n'))throw Error('编队采集规则异常 '+line)
        }
        const names=readdirSync(folder).filter(name=>name.endsWith('.asset'))
        const guids=new Set()
        if(names.length!==actors.length)throw Error('编队特效索引与采集目录数量不一致')
        for(const name of names){
            const id=guid(join(folder,name))
            if(!id||guids.has(id))throw Error('编队挂件 GUID 缺失或重复 '+name)
            guids.add(id)
            const keys=rows(read(join(folder,name))).map(([key])=>key)
            if(!keys[0]?.endsWith('.timeline')||new Set(keys).size!==keys.length)
                throw Error('编队时间轴缺失或资源重复 '+name)
        }
        console.log('已核对 Foundation 采集器、独立挂件 GUID、时间轴和资源去重')
    }
}
else{
    mkdirSync(folder,{recursive:true})
    for(const {path,after} of changes)writeFileSync(path,after)
}
