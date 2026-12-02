"""Network proof tests; these do not claim Unity visual acceptance."""
import importlib.util
import http.client
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import tempfile
import threading
import unittest
from unittest import mock

spec=importlib.util.spec_from_file_location("replaycheck",Path(__file__).with_name("ReplayCheck.py"))
replay=importlib.util.module_from_spec(spec);spec.loader.exec_module(replay)

class Upstream(BaseHTTPRequestHandler):
    calls=[]
    def handle_request(self):
        type(self).calls.append((self.command,self.path,self.headers.get("Authorization")))
        body=b'{"ok":true}';self.send_response(200);self.send_header("Content-Length",str(len(body)));self.end_headers();self.wfile.write(body)
    do_GET=do_POST=handle_request
    def log_message(self,*args):pass

class RelayTests(unittest.TestCase):
    def setUp(self):
        base=Path(__file__).resolve().parents[2]/".artifacts"/"battle-record-review"/"RelayTests";base.mkdir(parents=True,exist_ok=True)
        self.temp=tempfile.TemporaryDirectory(dir=base);self.root=Path(self.temp.name);Upstream.calls=[]
        self.upstream=ThreadingHTTPServer(("127.0.0.1",0),Upstream);self.upstream.daemon_threads=True
        self.thread=threading.Thread(target=self.upstream.serve_forever,daemon=True);self.thread.start()
        self.relay=replay.ReplayRelay(("127.0.0.1",0),f"http://127.0.0.1:{self.upstream.server_port}",self.root)
        self.worker=threading.Thread(target=self.relay.serve_forever,daemon=True);self.worker.start()
    def tearDown(self):
        self.relay.shutdown();self.relay.server_close();self.upstream.shutdown();self.upstream.server_close();self.temp.cleanup()
    def request(self,method,path,body=None):
        c=http.client.HTTPConnection("127.0.0.1",self.relay.server_port,timeout=4)
        c.request(method,path,body,headers={"Authorization":"Bearer secret-token"});r=c.getresponse();status=r.status;data=r.read();c.close();return status,data
    def test_actual_get_forwards_auth_without_logging_credentials_or_queries(self):
        (self.root/"ReadOnlyArmed.flag").write_text("armed")
        self.assertEqual(200,self.request("GET","/api/battle-records?scope=mine&query=private-search")[0])
        self.assertEqual("Bearer secret-token",Upstream.calls[0][2]);proof=self.relay.receipt()
        self.assertEqual(1,proof["reads"]);self.assertEqual(0,proof["writes"])
        encoded=json.dumps(proof);self.assertNotIn("secret-token",encoded);self.assertNotIn("private-search",encoded)
    def test_armed_relay_blocks_actual_post_before_it_can_reach_game_service(self):
        (self.root/"ReadOnlyArmed.flag").write_text("armed")
        self.assertEqual(409,self.request("POST","/api/arena/rooms/room/battle/commands",b"{}")[0])
        self.assertEqual([],Upstream.calls);self.assertEqual(1,self.relay.receipt()["writes"])
    def test_startup_write_is_allowed_before_armed_boundary(self):
        self.assertEqual(200,self.request("POST","/api/attendance/merurin/claim",b"{}")[0])
        self.assertEqual(1,len(Upstream.calls));self.assertEqual(0,self.relay.receipt()["writes"])
    def test_absolute_external_target_is_never_forwarded(self):
        self.assertEqual(400,self.request("GET","http://example.com/api/battle-records")[0]);self.assertEqual([],Upstream.calls)
    def test_oversized_write_is_rejected_without_reading_or_forwarding(self):
        self.assertEqual(413,self.request("POST","/api/test",b"x"*(1024*1024+1))[0]);self.assertEqual([],Upstream.calls)
    def test_non_loopback_and_main_service_are_rejected(self):
        for value in ["http://example.com:7855","http://127.0.0.1:7728","https://127.0.0.1:7855","http://user:pass@127.0.0.1:7855","http://127.0.0.1:7855/api"]:
            with self.subTest(value=value),self.assertRaises(ValueError):replay.validate_upstream(value)
    def test_main_trial_7852_is_rejected_even_without_strict_port_policy(self):
        for strict in (False,True):
            with self.subTest(strict=strict),self.assertRaises(ValueError):replay.validate_upstream("http://127.0.0.1:7852",strict)

    @unittest.skipUnless(os.name=="nt","Actual listening-process proof uses Windows Get-NetTCPConnection")
    def test_actual_loopback_listener_pid_is_verified_without_reading_credentials(self):
        self.assertEqual(os.getpid(),replay.listener_identity(self.upstream.server_port))

    def test_root_isolation_receipt_matches_listener_config_and_unique_database(self):
        value={"kind":"ReplayIsolation","gameUrl":"http://127.0.0.1:7855","processId":1234,"databaseName":"replay_qa_"+"a"*32,"startupConfigSha256":"b"*64,"isolatedDatabase":True}
        replay.validate_isolation(value,"http://127.0.0.1:7855",1234,"b"*64)
        for key,bad in [("gameUrl","http://127.0.0.1:7852"),("processId",1235),("databaseName","astraloath_main"),("startupConfigSha256","c"*64),("isolatedDatabase",False)]:
            changed=dict(value);changed[key]=bad
            with self.subTest(key=key),self.assertRaises(ValueError):replay.validate_isolation(changed,"http://127.0.0.1:7855",1234,"b"*64)

    def test_fixture_requires_actual_distinct_ids_and_identity(self):
        f={"bearer":"secret","playerId":"a"*32,"playerName":"ReplayQATest","arenaId":"1","towerId":"2","arenaArchive":"a"*32,"towerArchive":"b"*32,"currentArchive":"a"*32}
        replay.validate_fixture(f)
        current_only=dict(f);current_only["towerArchive"]=current_only["currentArchive"]
        with self.assertRaises(ValueError):replay.validate_fixture(current_only)
        for key,value in [("arenaId","0"),("towerId","1"),("arenaArchive","foundation-60"),("playerName","NormalUser")]:
            bad=dict(f);bad[key]=value
            with self.subTest(key=key),self.assertRaises(ValueError):replay.validate_fixture(bad)

    def test_actual_tower_qa_account_can_reuse_its_real_battle_without_renaming(self):
        f={"bearer":"secret","playerId":"a"*32,"playerName":"TowerQAPrepared","arenaId":"1","towerId":"2","arenaArchive":"a"*32,"towerArchive":"b"*32,"currentArchive":"a"*32}
        replay.validate_fixture(f)
        for name in ["OrdinaryPlayer","Tower","Replay","QAAccount"]:
            bad=dict(f);bad["playerName"]=name
            with self.subTest(name=name),self.assertRaises(ValueError):replay.validate_fixture(bad)

class EntryArgsTests(unittest.TestCase):
    def test_real_runner_arguments_reuse_the_existing_dev_entry_bypass_without_quitting(self):
        base=Path(__file__).resolve().parents[2]/'.artifacts/battle-record-review/RelayArgs';base.mkdir(parents=True,exist_ok=True)
        with tempfile.TemporaryDirectory(dir=base) as folder:
            root=Path(folder);player=root/'ActualContract.exe';player.write_bytes(b'fixture; never executed')
            config=root/'Config.json';config.write_text('{}',encoding='utf-8')
            fixture=root/'Fixture.json';fixture.write_text(json.dumps({'bearer':'fixture-only','playerId':'a'*32,'playerName':'ReplayQAArgs',
                'arenaId':'1','towerId':'2','arenaArchive':'a'*32,'towerArchive':'b'*32,'currentArchive':'a'*32}),encoding='utf-8')
            receipt=root/'Isolation.json';receipt.write_text(json.dumps({'kind':'ReplayIsolation','gameUrl':'http://127.0.0.1:7855','processId':1234,
                'databaseName':'replay_qa_'+'a'*32,'isolatedDatabase':True,'startupConfigFile':str(config),'startupConfigSha256':replay.hashlib.sha256(config.read_bytes()).hexdigest()}),encoding='utf-8')
            relay=mock.Mock();relay.receipt.return_value={'armed':True,'reads':1,'writes':0}
            process=mock.Mock();process.wait.return_value=0;process.poll.return_value=0
            args=['ReplayCheck.py','--upstream','http://127.0.0.1:7855','--relay-port','7869','--fixture',str(fixture),
                '--isolation-receipt',str(receipt),'--player',str(player),'--output',str(root/'Output'),'--player-arg=-custom-qa-option']
            # Exercise the actual main argv composition without a Player, service or fake acceptance receipt.
            with mock.patch('sys.argv',args),mock.patch.object(replay,'listener_identity',return_value=1234),mock.patch.object(replay,'preflight'), \
                 mock.patch.object(replay,'ReplayRelay',return_value=relay),mock.patch.object(replay.subprocess,'Popen',return_value=process) as launch, \
                 mock.patch.object(replay,'validate_result',side_effect=RuntimeError('ContractOnly; no Native acceptance')):
                with self.assertRaisesRegex(RuntimeError,'ContractOnly'):replay.main()
            launched=launch.call_args.args[0]
            self.assertIn('-astral-replay-check',launched)
            self.assertIn('-astral-arena-battle-smoke',launched,'The already built AOT only skips interactive EntryFlow with its existing Debug arena flag.')
            self.assertNotIn('-astral-startup-smoke',launched);self.assertNotIn('-astral-demo-echo',launched)
            self.assertNotIn('-nographics',launched);self.assertIn('-custom-qa-option',launched)
            self.assertEqual('2464',launched[launched.index('-screen-width')+1]);self.assertEqual('1200',launched[launched.index('-screen-height')+1])
            self.assertFalse((root/'Output/Acceptance.json').exists())

if __name__=="__main__":unittest.main()
