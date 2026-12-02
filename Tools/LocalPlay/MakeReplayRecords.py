"""Generate actual settled QA battles through normal HTTP APIs. No SQL, simulation or tape edits."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import time
import uuid
from urllib.error import HTTPError
from urllib.parse import urlsplit
from urllib.request import build_opener,ProxyHandler,HTTPRedirectHandler,Request

ROOT=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('replay_check',Path(__file__).with_name('ReplayCheck.py'))
replay=importlib.util.module_from_spec(spec);spec.loader.exec_module(replay)
IDENTITY=re.compile(r'[a-f0-9]{32}\Z')

def validate_target(value):
    target=replay.validate_upstream(value,True)
    if target.port!=7855:raise ValueError('Normal QA writes require the explicitly isolated 7855 listener')
    return target

def check_deployment(receipt,settings,state,archive):
    validate_target(receipt.get('gameUrl',''))
    if receipt.get('gameUrl')!=state.get('gameUrl') or receipt.get('databaseName')!=state.get('databaseName') or not re.fullmatch(r'replay_qa_[a-f0-9]{32}',state.get('databaseName','')):
        raise ValueError('QA service identity does not match its unique prepared database')
    if str(settings.get('Server__Port'))!='7855' or settings.get('Server__BindAddress')!='127.0.0.1' or settings.get('BattleReplay__PresentationArchiveId')!=archive or not settings.get('ConnectionStrings__MySql'):
        raise ValueError('The retained startup configuration is not this isolated archive deployment')
    connection=settings['ConnectionStrings__MySql']
    # InitReplayQA uses the existing conservative unquoted ASCII admin-CNF pipeline. Refuse
    # more complex quoting instead of trying to interpret a possible password as a DB field.
    databases=re.findall(r'(?:^|;)\s*(?:database|initial catalog)\s*=\s*([^;]*)',connection,re.I)
    if "'" in connection or '"' in connection or len(databases)!=1 or databases[0].strip()!=state['databaseName']:
        raise ValueError('The actual retained connection targets a different or ambiguous database')

class ApiProblem(Exception):
    def __init__(self,status,code):self.status=status;self.code=code;super().__init__(f'QA API rejected request ({status}, {code})')

class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self,*args,**kwargs):return None

class ApiClient:
    def __init__(self,endpoint,archive,bearer=None):
        # Public CLI performs the stricter fixed-7855 check before constructing a client.
        # Independent fixtures use an ephemeral loopback peer, still never main7852/7728.
        self.endpoint=replay.validate_upstream(endpoint).geturl().rstrip('/')
        if not IDENTITY.fullmatch(archive):raise ValueError('A real signed archive identity is required')
        self.archive=archive;self.bearer=bearer;self.calls=0
        self.opener=build_opener(ProxyHandler({}),NoRedirect())
    def request(self,method,route,body=None):
        if not route.startswith('/api/') or '\\' in route or '://' in route or '#' in route:raise ValueError('Only normal local API routes are allowed')
        headers={'Content-Type':'application/json','X-Astral-Presentation':self.archive}
        if self.bearer:headers['Authorization']='Bearer '+self.bearer
        raw=None if body is None else json.dumps(body,separators=(',',':')).encode()
        request=Request(self.endpoint+route,data=raw,method=method,headers=headers);self.calls+=1
        try:
            with self.opener.open(request,timeout=20) as response:
                data=response.read(16*1024*1024+1)
                if len(data)>16*1024*1024:raise ValueError('QA API response exceeds the explicit bound')
                return json.loads(data) if data else None
        except HTTPError as error:
            try:code=json.loads(error.read(4096)).get('code','http_rejected')
            except (ValueError,AttributeError):code='http_rejected'
            # No response body, request body, bearer or URL query is included in diagnostics.
            raise ApiProblem(error.code,code) from None
    def get(self,route):return self.request('GET',route)
    def post(self,route,body):return self.request('POST',route,body)

def play_battle(host,guest,route,content_hash,duel,wait_seconds=1.15,max_commands=1000):
    state=host.get(route)['snapshot'];accepted=0;waited=set();waiting=[];started=time.monotonic()
    while state['outcome']==0:
        if accepted>=max_commands or time.monotonic()-started>1200:raise ValueError('The actual API battle did not finish within its bounded QA budget')
        actor=next((unit for unit in state['units'] if unit['instanceId']==state['currentActorId']),None)
        if actor is None:raise ValueError('The actual current battle actor was not present')
        side=actor['slot']['side']
        if not duel and side!=0:raise ValueError('The tower server did not finish its automatic enemy turn')
        client=host if side==0 else guest
        if duel:
            ready={'battleId':state['battleId'],'commandSequence':state['lastCommandSequence'],'eventSequence':state['lastEventSequence'],'actorId':actor['instanceId']}
            host.post(route+'/ready',ready);guest.post(route+'/ready',ready)
            if side not in waited:
                before=time.monotonic();time.sleep(wait_seconds);waiting.append({'side':side,'wallMilliseconds':round((time.monotonic()-before)*1000)})
                waited.add(side)
        alive=[unit for unit in state['units'] if unit.get('isAlive',unit.get('health',0)>0)]
        enemies=sorted((unit for unit in alive if unit['slot']['side']!=side),key=lambda unit:(unit.get('health',0),unit['instanceId']))
        allies=[unit for unit in alive if unit['slot']['side']==side]
        targets=enemies+allies
        result=None
        # Basic skills first, then other actual actor skill slots if the authoritative rules reject
        # this form's basic intent. Every accepted action still goes through the normal server path.
        for skill in actor['form']['skillIds']:
            for target in targets:
                command={'battleId':state['battleId'],'rulesVersion':state['rulesVersion'],'sequence':state['lastCommandSequence']+1,
                    'commandId':uuid.uuid4().hex,'actorId':actor['instanceId'],'skillId':skill,'targetId':target['instanceId'],'useSoulBurn':False,'contentHash':content_hash}
                try:reply=client.post(route+'/commands',command)
                except ApiProblem as problem:
                    if problem.status==400:continue
                    raise
                if reply.get('status')==0:result=reply;break
                if reply.get('status') in (2,3,4,5,8,9):raise ValueError('Battle identity/cursor changed while generating normal QA actions')
            if result is not None:break
        if result is None:raise ValueError('The authoritative server rejected all actual skill/target intents')
        state=result['snapshot'];accepted+=1;time.sleep(.075)
    return {'snapshot':state,'commands':accepted,'waiting':waiting}

def verify_record(detail,mode,archive,battle_id):
    record=detail.get('record',{})
    if record.get('mode')!=mode or record.get('outcome',0)==0 or record.get('replayAvailable') is not True or detail.get('presentation',{}).get('archiveId')!=archive or detail.get('initial',{}).get('battleId')!=battle_id or detail.get('result',{}).get('outcome',0)==0:
        raise ValueError('The record is not an actual completed same-source battle under the requested signed archive')


def verify_duel_waits(frames):
    delayed={frame.get('side') for frame in frames if frame.get('decisionMilliseconds',0)>=1000
        and isinstance(frame.get('command'),dict) and bool(frame['command']) and frame.get('serverTimeout') is False}
    if not {0,1}.issubset(delayed):
        raise ValueError('Both actual seats must persist an accepted decision wait of at least one second; no time values will be fabricated')

def tape(peer,record_id):
    result=[];after=-1
    for _ in range(100):
        page=peer.get(f'/api/battle-records/{record_id}/replay?after={after}&limit=50');result.extend(page['steps']);after=page.get('nextCursor')
        if after is None:
            if [row['index'] for row in result]!=list(range(len(result))):raise ValueError('Authoritative replay tape has a cursor gap')
            return result
    raise ValueError('The actual record exceeds the bounded QA tape reader')

def find_record(peer,mode,archive,battle_id):
    before=None
    for _ in range(50):
        suffix='' if before is None else '&before='+str(before)
        page=peer.get('/api/battle-records?scope=mine&limit=50'+suffix)
        for summary in page['records']:
            if summary['mode']!=mode:continue
            detail=peer.get('/api/battle-records/'+summary['id'])
            if detail.get('initial',{}).get('battleId')!=battle_id:continue
            verify_record(detail,mode,archive,battle_id);frames=tape(peer,summary['id'])
            if not frames or frames[-1]['update']['snapshot']!=detail['result']:raise ValueError('Saved tape does not end at the actual settled result')
            return detail,frames
        before=page.get('nextCursor')
        if before is None:break
    raise ValueError('The actual completed battle was absent from its own record list')

def make_arena(host,guest):
    room=host.post('/api/arena/rooms',{'name':'Replay QA','rule':'basic','allowChat':False,'prebanCount':0,'firstPick':'host','banProtection':False})['room']['id']
    if not IDENTITY.fullmatch(room):raise ValueError('Actual room identity is invalid')
    route='/api/arena/rooms/'+room;guest.post(route+'/join',{})
    draft=host.post(route+'/draft/start',{'requestId':uuid.uuid4().hex})
    def action(peer,kind,heroes):
        nonlocal draft
        draft=peer.post(route+'/draft/actions',{'requestId':uuid.uuid4().hex,'draftId':draft['id'],'version':draft['version'],'kind':kind,'heroIds':heroes})
    heroes=draft['eligibleHeroIds'][:10]
    if len(heroes)!=10:raise ValueError('Actual draft needs ten eligible heroes')
    for hero in heroes:
        if draft['phase']!='pick':raise ValueError('The actual draft did not enter its normal pick phase')
        action(host if draft['activeSide']=='host' else guest,'pick',[hero])
    allies=list(draft['host']['picks']);enemies=list(draft['guest']['picks'])
    action(host,'ban',[enemies[0]]);action(guest,'ban',[allies[0]])
    action(host,'formation',allies[1:]);action(guest,'formation',enemies[1:])
    if draft['phase']!='battle':raise ValueError('The actual completed formation did not start a battle')
    battle=play_battle(host,guest,route+'/battle',draft['contentHash'],True)
    detail,frames=find_record(host,'arena',host.archive,battle['snapshot']['battleId'])
    verify_duel_waits(frames)
    # Release only this completed QA room via the normal protocol; do not depend on
    # a 60-second membership lease expiring before the next archive phase starts.
    guest.post(route+'/leave',{});host.post(route+'/leave',{})
    retained,retained_frames=find_record(host,'arena',host.archive,battle['snapshot']['battleId'])
    if retained!=detail or retained_frames!=frames:raise ValueError('The completed source record or tape changed after normal room departure')
    return detail,frames,battle

def make_tower(host):
    owned=host.get('/api/inventory/heroes')['heroes'];heroes=[row['instanceId'] for row in owned[:4]]
    if len(heroes)<2:raise ValueError('The actual QA account has too few owned heroes')
    host.get('/api/arena/tower')
    opened=host.post('/api/arena/tower/stages/1/challenge',{'requestId':uuid.uuid4().hex,'heroInstanceIds':heroes})
    room=opened['roomId']
    if not re.fullmatch(r'tower-[a-f0-9]{32}',room):raise ValueError('Actual tower battle identity is invalid')
    battle=play_battle(host,None,'/api/arena/tower/battles/'+room,opened['contentHash'],False)
    detail,frames=find_record(host,'tower',host.archive,room)
    return detail,frames,battle

def no_links(path):
    candidate=Path(os.path.abspath(path))
    for part in [candidate,*candidate.parents]:
        try:info=os.lstat(part)
        except FileNotFoundError:continue
        if part.is_symlink() or getattr(info,'st_file_attributes',0)&0x400:raise ValueError('Linked QA paths are not allowed')
    return candidate


def validate_qa_output(path):
    candidate=no_links(path).resolve()
    roots=[(ROOT/'.artifacts/battle-record-review').resolve(),Path('D:/AstralOathData/ReplayQa').resolve()]
    if not any(candidate!=root and candidate.is_relative_to(root) for root in roots):
        raise ValueError('Use a prepared QA child directory under the two controlled D-drive roots')
    return candidate

def load(path):return json.loads(Path(path).read_text(encoding='utf-8-sig'))
def digest(path):return hashlib.sha256(Path(path).read_bytes()).hexdigest()

def verify_publish(root,rows):
    root=no_links(root)
    if not isinstance(rows,list) or not 1<=len(rows)<=4096:raise ValueError('Prepared publish file inventory is missing or oversized')
    expected={};names=set()
    for row in rows:
        name=row.get('path','')
        if not re.fullmatch(r'(?:[A-Za-z0-9_.-]+/)*[A-Za-z0-9_.-]+',name) or any(part in ('.','..') or part.endswith('.') for part in name.split('/')) or name.casefold() in names:
            raise ValueError('Prepared publish file path is invalid or duplicated')
        names.add(name.casefold());expected[name]=row
    actual={}
    for parent,dirs,files in os.walk(root,followlinks=False):
        for name in dirs+files:no_links(Path(parent)/name)
        for name in files:
            path=Path(parent)/name;actual[path.relative_to(root).as_posix()]=path
    if set(actual)!=set(expected):raise ValueError('The complete prepared publish file set changed')
    for name,path in actual.items():
        row=expected[name]
        if not re.fullmatch(r'[a-f0-9]{64}',row.get('sha256','')) or path.stat().st_size!=row.get('size') or digest(path)!=row['sha256']:
            raise ValueError('A prepared publish dependency changed')

def write_private(path,value):
    with Path(path).open('x',encoding='utf-8') as stream:json.dump(value,stream,ensure_ascii=False,indent=2)

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    for name in ('qa','publish','seed-release','final-release'):parser.add_argument('--'+name,type=Path,required=True)
    parser.add_argument('--phase',choices=['seed','current'],default='seed');args=parser.parse_args()
    qa=validate_qa_output(args.qa);private=no_links(qa/'private')
    if not private.is_dir():raise ValueError('Use the protected prepared QA output directory')
    state=load(qa/'State.json');archive=state['seedArchive'] if args.phase=='seed' else state['finalArchive']
    for requested,field,hash_file,hash_field in [(args.publish,'publish','AstralOath.Server.dll','publishSha256'),(args.seed_release,'seedRelease','manifest.json','seedManifestSha256'),(args.final_release,'finalRelease','manifest.json','finalManifestSha256')]:
        target=no_links(requested).resolve()
        if target!=Path(state[field]).resolve() or digest(target/hash_file)!=state[hash_field]:raise ValueError('Prepared QA immutable input changed: '+field)
    for requested,key in [(args.seed_release,'seedIdentitySha256'),(args.final_release,'finalIdentitySha256')]:
        if digest(no_links(requested/'ReplayIdentity.json'))!=state[key]:raise ValueError('A prepared signed presentation identity changed')
    verify_publish(args.publish,state.get('publishFiles'))
    receipt=load(qa/('SeedIsolation.json' if args.phase=='seed' else 'FinalIsolation.json'));target=validate_target(receipt['gameUrl'])
    settings_file=no_links(receipt['startupConfigFile']);settings=load(settings_file)
    replay.validate_isolation(receipt,target.geturl(),replay.listener_identity(target.port),digest(settings_file))
    check_deployment(receipt,settings,state,archive)
    marker=private/('SeedStarted.json' if args.phase=='seed' else 'CurrentStarted.json')
    write_private(marker,{'startedUtc':time.time(),'archive':archive,'note':'Do not delete this marker to hide a partially created real battle; use a new isolated QA run.'})
    peer=ApiClient(target.geturl(),archive)
    if args.phase=='seed':
        owner=peer.post('/api/arena/sessions',{'displayName':'TowerQA'+uuid.uuid4().hex[:10],'avatarId':'c1001'})
        opponent=peer.post('/api/arena/sessions',{'displayName':'ReplayQA'+uuid.uuid4().hex[:10],'avatarId':'c1005'})
        write_private(private/'Account.json',owner);write_private(private/'Opponent.json',opponent)
    else:owner=load(private/'Account.json');opponent=load(private/'Opponent.json')
    host=ApiClient(target.geturl(),archive,owner['token']);guest=ApiClient(target.geturl(),archive,opponent['token'])
    arena,arena_tape,arena_run=make_arena(host,guest);tower,tower_tape,tower_run=make_tower(host)
    prefix='Seed' if args.phase=='seed' else 'Current'
    for kind,detail,frames in [('Arena',arena,arena_tape),('Tower',tower,tower_tape)]:
        write_private(private/(prefix+kind+'Detail.json'),detail);write_private(private/(prefix+kind+'Tape.json'),frames)
    if args.phase=='seed':
        fixture={'bearer':owner['token'],'playerId':owner['player']['id'],'playerName':owner['player']['displayName'],'arenaId':arena['record']['id'],'towerId':tower['record']['id'],
            'arenaArchive':archive,'towerArchive':archive,'currentArchive':state['finalArchive']}
        replay.validate_fixture(fixture);write_private(private/'FinalFixture.json',fixture)
    else:
        seed_tower=load(private/'SeedTowerDetail.json')
        fixture={'bearer':owner['token'],'playerId':owner['player']['id'],'playerName':owner['player']['displayName'],'arenaId':arena['record']['id'],'towerId':seed_tower['record']['id'],
            'arenaArchive':archive,'towerArchive':state['seedArchive'],'currentArchive':state['finalArchive']}
        replay.validate_fixture(fixture);write_private(private/'CurrentFixture.json',fixture)
    replay.validate_isolation(receipt,target.geturl(),replay.listener_identity(target.port),digest(settings_file))
    proof={'phase':args.phase,'archive':archive,'arenaId':arena['record']['id'],'towerId':tower['record']['id'],'arenaCommands':arena_run['commands'],'towerCommands':tower_run['commands'],
        'actualArenaWaits':arena_run['waiting'],'frozenMetadataVerified':True,'normalApiOnly':True,'sqlWritesByTool':0,'fixture':str(private/('FinalFixture.json' if args.phase=='seed' else 'CurrentFixture.json'))}
    write_private(qa/(prefix+'Records.json'),proof)
    print(json.dumps({key:value for key,value in proof.items() if key!='fixture'},ensure_ascii=False))

if __name__=='__main__':main()
