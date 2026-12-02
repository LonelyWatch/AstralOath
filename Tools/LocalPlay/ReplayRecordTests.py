"""QA provision protocol fixtures only. Never connect to a real game service or database."""
import copy
import importlib.util
import json
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
from pathlib import Path
import threading
import tempfile
import time
import unittest
from unittest.mock import patch

ROOT=Path(__file__).resolve().parents[2]

def product():
    path=Path(__file__).with_name('MakeReplayRecords.py')
    spec=importlib.util.spec_from_file_location('make_records',path)
    module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

def snapshot():
    return {'battleId':'actual-battle','rulesVersion':7,'lastCommandSequence':0,'lastEventSequence':5,'currentActorId':'ally-1','outcome':0,
        'units':[{'instanceId':'ally-1','health':60,'isAlive':True,'slot':{'side':0},'form':{'skillIds':['basic']}},
                 {'instanceId':'enemy-a','health':5,'isAlive':True,'slot':{'side':1}},
                 {'instanceId':'enemy-b','health':35,'isAlive':True,'slot':{'side':1}}]}

class Peer(BaseHTTPRequestHandler):
    calls=[];ready=[];accepted=None;trap=None
    def do_GET(self):
        type(self).calls.append((self.command,self.path))
        if self.path=='/api/redirect':
            self.send_response(302);self.send_header('Location',type(self).trap);self.end_headers();return
        self.reply(200,{'snapshot':snapshot(),'contentHash':'a'*64})
    def do_POST(self):
        body=json.loads(self.rfile.read(int(self.headers.get('Content-Length','0'))))
        type(self).calls.append((self.command,self.path,body,self.headers.get('Authorization'),self.headers.get('X-Astral-Presentation')))
        if self.path.endswith('/ready'):
            type(self).ready.append(time.monotonic());self.reply(200,{'snapshot':snapshot()});return
        if body['targetId']!='enemy-b':self.reply(400,{'code':'invalid_target'});return
        type(self).accepted=time.monotonic();state=snapshot();state.update(outcome=1,lastCommandSequence=1,lastEventSequence=12)
        self.reply(200,{'status':0,'snapshot':state})
    def reply(self,status,data):
        body=json.dumps(data).encode();self.send_response(status);self.send_header('Content-Length',str(len(body)));self.end_headers();self.wfile.write(body)
    def log_message(self,*args):pass

class RecordsTests(unittest.TestCase):
    def test_completed_room_is_left_normally_before_the_next_phase_reuses_both_accounts(self):
        m=product();calls=[];room='d'*32
        draft={'id':'draft','version':0,'phase':'pick','activeSide':'host','eligibleHeroIds':['hero'+str(i) for i in range(10)],
            'host':{'picks':[]},'guest':{'picks':[]},'contentHash':'a'*64}
        original_draft=copy.deepcopy(draft)
        counters={'ban':0,'formation':0}
        class Account:
            archive='a'*32
            def __init__(self,side):self.side=side
            def post(self,route,body):
                calls.append((self.side,route))
                if route=='/api/arena/rooms':return {'room':{'id':room}}
                if route.endswith('/join') or route.endswith('/leave'):return None
                if route.endswith('/draft/start'):return copy.deepcopy(draft)
                if route.endswith('/draft/actions'):
                    kind=body['kind'];draft['version']+=1
                    if kind=='pick':
                        draft[self.side]['picks'].extend(body['heroIds']);draft['activeSide']='guest' if self.side=='host' else 'host'
                        if sum(len(draft[seat]['picks']) for seat in ('host','guest'))==10:draft['phase']='ban'
                    else:
                        counters[kind]+=1
                        if counters[kind]==2:draft['phase']='formation' if kind=='ban' else 'battle'
                    return copy.deepcopy(draft)
                raise AssertionError('Unexpected protocol fixture route')
        frames=[{'side':seat,'decisionMilliseconds':1150,'command':{'sequence':seat+1},'serverTimeout':False} for seat in (0,1)]
        detail={'record':{'id':'1'}};frozen_frames=copy.deepcopy(frames)
        with patch.object(m,'play_battle',return_value={'snapshot':{'battleId':'actual-battle'}}),patch.object(m,'find_record',return_value=(detail,frames)) as reader:
            result=m.make_arena(Account('host'),Account('guest'))
        self.assertEqual([('guest','/api/arena/rooms/'+room+'/leave'),('host','/api/arena/rooms/'+room+'/leave')],calls[-2:])
        self.assertEqual(2,reader.call_count);self.assertEqual(detail,result[0]);self.assertEqual(frozen_frames,result[1])
        # A failed/uncompleted battle is retained for inspection, not silently destroyed.
        calls.clear();draft.clear();draft.update(copy.deepcopy(original_draft));counters.update(ban=0,formation=0)
        with patch.object(m,'play_battle',side_effect=ValueError('fixture_incomplete')):
            with self.assertRaises(ValueError):m.make_arena(Account('host'),Account('guest'))
        self.assertFalse(any(route.endswith('/leave') for _,route in calls))

    def test_both_seats_require_their_own_persisted_accepted_wait(self):
        m=product()
        actual=[{'side':0,'decisionMilliseconds':1150,'command':{'sequence':1},'serverTimeout':False},
                {'side':1,'decisionMilliseconds':1100,'command':{'sequence':2},'serverTimeout':False}]
        m.verify_duel_waits(actual)
        cases=[[],actual[:1]]
        for side,field,value in [(1,'decisionMilliseconds',0),(0,'decisionMilliseconds',0),(0,'decisionMilliseconds',999),(1,'command',None),(0,'serverTimeout',True)]:
            frames=copy.deepcopy(actual);frames[side][field]=value;cases.append(frames)
        for frames in cases:
            with self.subTest(frames=frames),self.assertRaises(ValueError):m.verify_duel_waits(frames)

    def test_prepared_output_accepts_the_same_two_controlled_roots_as_the_initializer(self):
        m=product()
        for path in [ROOT/'.artifacts/battle-record-review/PathFixture','D:/AstralOathData/ReplayQa/PathFixture']:
            self.assertEqual(m.no_links(path).resolve(),m.validate_qa_output(path))
        for path in [ROOT,ROOT/'.artifacts/battle-record-review','D:/AstralOathData/ReplayQa','D:/AstralOathData/Other/PathFixture',ROOT/'.artifacts/battle-record-review/../Other/PathFixture']:
            with self.subTest(path=path),self.assertRaises(ValueError):m.validate_qa_output(path)

    def test_full_publish_freeze_detects_dependency_changes_and_unlisted_files(self):
        m=product()
        scratch=ROOT/'.artifacts/battle-record-review/ProvisionFixtures';scratch.mkdir(parents=True,exist_ok=True)
        with tempfile.TemporaryDirectory(prefix='ReplayPublish',dir=scratch) as folder:
            root=Path(folder);(root/'AstralOath.Server.dll').write_bytes(b'server');(root/'AstralOath.Shared.dll').write_bytes(b'shared')
            rows=[{'path':p.name,'size':p.stat().st_size,'sha256':m.digest(p)} for p in sorted(root.iterdir())]
            m.verify_publish(root,rows)
            (root/'AstralOath.Shared.dll').write_bytes(b'changed')
            with self.assertRaises(ValueError):m.verify_publish(root,rows)
            (root/'AstralOath.Shared.dll').write_bytes(b'shared');(root/'Extra.dll').write_bytes(b'extra')
            with self.assertRaises(ValueError):m.verify_publish(root,rows)
            for path in ['../outside.dll','dir/../../outside.dll','C:/outside.dll','dir\\outside.dll']:
                with self.subTest(path=path),self.assertRaises(ValueError):m.verify_publish(root,[dict(rows[0],path=path)])

    def test_fixed_qa_listener_rejects_actual_main_and_other_hosts_before_any_post(self):
        m=product();self.assertEqual(7855,m.validate_target('http://127.0.0.1:7855').port)
        for value in ['http://127.0.0.1:7852','http://127.0.0.1:7728','http://127.0.0.1:7856','http://example.com:7855','http://user:pwd@127.0.0.1:7855','http://127.0.0.1:7855/api']:
            with self.subTest(value=value),self.assertRaises(ValueError):m.validate_target(value)

    def test_root_receipt_and_actual_startup_settings_must_match_the_requested_archive(self):
        m=product();state={'gameUrl':'http://127.0.0.1:7855','databaseName':'replay_qa_'+'1'*32}
        receipt={'gameUrl':state['gameUrl'],'databaseName':state['databaseName']}
        settings={'Server__Port':'7855','Server__BindAddress':'127.0.0.1','BattleReplay__PresentationArchiveId':'a'*32,'ConnectionStrings__MySql':'database='+state['databaseName']+';password=fixture-only'}
        m.check_deployment(receipt,settings,state,'a'*32)
        for key,value in [('Server__Port','7852'),('Server__BindAddress','0.0.0.0'),('BattleReplay__PresentationArchiveId','b'*32),('ConnectionStrings__MySql','')]:
            altered=dict(settings);altered[key]=value
            with self.subTest(key=key),self.assertRaises(ValueError):m.check_deployment(receipt,altered,state,'a'*32)
        altered=dict(receipt);altered['databaseName']='astraloath_uid_20261128'
        with self.assertRaises(ValueError):m.check_deployment(altered,settings,state,'a'*32)
        altered=dict(settings);altered['ConnectionStrings__MySql']='database=astraloath_uid_20261128;password=fixture-only'
        with self.assertRaises(ValueError):m.check_deployment(receipt,altered,state,'a'*32)

    def test_normal_http_commands_use_both_real_ready_calls_and_wait_before_acceptance(self):
        m=product();Peer.calls=[];Peer.ready=[];Peer.accepted=None
        server=ThreadingHTTPServer(('127.0.0.1',0),Peer);worker=threading.Thread(target=server.serve_forever,daemon=True);worker.start()
        try:
            endpoint=f'http://127.0.0.1:{server.server_port}'
            host=m.ApiClient(endpoint,'a'*32,'host-fixture-token');guest=m.ApiClient(endpoint,'a'*32,'guest-fixture-token')
            result=m.play_battle(host,guest,'/api/arena/rooms/r/battle','a'*64,True,wait_seconds=1.05,max_commands=4)
            self.assertEqual(1,result['snapshot']['outcome']);self.assertEqual(1,result['commands'])
            self.assertEqual(2,len(Peer.ready));self.assertGreaterEqual(Peer.accepted-max(Peer.ready),1.0)
            commands=[c for c in Peer.calls if c[0]=='POST' and c[1].endswith('/commands')]
            self.assertEqual(['enemy-a','enemy-b'],[c[2]['targetId'] for c in commands])
            self.assertTrue(all(c[2]['battleId']=='actual-battle' and c[2]['sequence']==1 and c[2]['rulesVersion']==7 for c in commands))
            self.assertTrue(all(c[3]=='Bearer host-fixture-token' and c[4]=='a'*32 for c in commands))
        finally:server.shutdown();server.server_close()

    def test_no_redirect_can_carry_auth_to_a_different_listener(self):
        m=product();Peer.calls=[];trap=ThreadingHTTPServer(('127.0.0.1',0),Peer);server=ThreadingHTTPServer(('127.0.0.1',0),Peer)
        for target in [trap,server]:threading.Thread(target=target.serve_forever,daemon=True).start()
        Peer.trap=f'http://127.0.0.1:{trap.server_port}/api/trap'
        try:
            with self.assertRaises(m.ApiProblem):m.ApiClient(f'http://127.0.0.1:{server.server_port}','a'*32,'fixture-token').get('/api/redirect')
            self.assertEqual([('GET','/api/redirect')],Peer.calls)
        finally:
            for target in [trap,server]:target.shutdown();target.server_close()

    def test_only_an_actual_completed_same_source_record_can_become_a_fixture(self):
        m=product();detail={'record':{'id':'1','mode':'arena','outcome':1,'replayAvailable':True},'presentation':{'archiveId':'a'*32},'initial':{'battleId':'actual-battle'},'result':{'outcome':1}}
        m.verify_record(detail,'arena','a'*32,'actual-battle')
        for key,value in [('mode','tower'),('outcome',0),('replayAvailable',False)]:
            changed=copy.deepcopy(detail);changed['record'][key]=value
            with self.subTest(key=key),self.assertRaises(ValueError):m.verify_record(changed,'arena','a'*32,'actual-battle')
        with self.assertRaises(ValueError):m.verify_record(detail,'arena','b'*32,'actual-battle')
        with self.assertRaises(ValueError):m.verify_record(detail,'arena','a'*32,'invented-source')

if __name__=='__main__':unittest.main()
