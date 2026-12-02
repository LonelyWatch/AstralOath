"""Explicit development Player replay acceptance; never starts or migrates a game database."""
import argparse
import hashlib
import http.client
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import re
import subprocess
import threading
from urllib.parse import urlsplit

IDENTITY=re.compile(r"[a-f0-9]{32}\Z")
NUMBER=re.compile(r"[1-9][0-9]{0,19}\Z")
HOP={"host","connection","proxy-connection","transfer-encoding","keep-alive","upgrade","trailer"}
MAX_BODY=1024*1024


def validate_upstream(value,strict=False):
    u=urlsplit(value)
    if u.scheme!="http" or u.hostname not in {"127.0.0.1","localhost","::1"} or u.username or u.password or u.path not in {"","/"} or u.query or u.fragment or not u.port or u.port in {7728,7852} or strict and not 7850<=u.port<=7899:
        raise ValueError("Use the explicitly isolated loopback game service, never the main player service")
    return u


def validate_fixture(f):
    if not isinstance(f,dict) or not f.get("bearer") or not IDENTITY.fullmatch(f.get("playerId","")) or not f.get("playerName","").startswith(("ReplayQA","TowerQA")):
        raise ValueError("An authenticated isolated ReplayQA or TowerQA fixture is required")
    for mode in ("arena","tower"):
        if not NUMBER.fullmatch(f.get(mode+"Id","")) or int(f[mode+"Id"])>18446744073709551615 or not IDENTITY.fullmatch(f.get(mode+"Archive","")):
            raise ValueError("Actual positive record IDs and frozen signed archive IDs are required")
    if f["arenaId"]==f["towerId"]:raise ValueError("Two distinct actual mode records are required")
    if not IDENTITY.fullmatch(f.get("currentArchive","")) or all(f[mode+"Archive"]==f["currentArchive"] for mode in ("arena","tower")):
        raise ValueError("History acceptance requires a distinct actual older archive, never two current-only records")


def validate_isolation(receipt,upstream,listener_pid,config_hash):
    u=validate_upstream(upstream,True)
    if not isinstance(receipt,dict) or receipt.get("kind")!="ReplayIsolation" or receipt.get("isolatedDatabase") is not True:
        raise ValueError("A Root-generated isolated-service receipt is required")
    db=receipt.get("databaseName","")
    if not re.fullmatch(r"(?:replay_qa|battle_record)_[a-f0-9]{32}",db):
        raise ValueError("The receipt must name a new uniquely named replay QA database")
    if validate_upstream(receipt.get("gameUrl",""),True).geturl().rstrip("/")!=u.geturl().rstrip("/") or receipt.get("processId")!=listener_pid or listener_pid<1:
        raise ValueError("The actual listening process does not match the isolated-service receipt")
    expected=receipt.get("startupConfigSha256","")
    if not re.fullmatch(r"[a-f0-9]{64}",expected) or expected!=config_hash:
        raise ValueError("The launch configuration file changed after the Root isolation receipt")


def listener_identity(port):
    # The port is an already validated integer; only address/PID JSON is captured, never command lines or environments.
    command=f"@(Get-NetTCPConnection -LocalPort {int(port)} -State Listen -ErrorAction Stop | Select-Object LocalAddress,OwningProcess) | ConvertTo-Json -Compress"
    result=subprocess.run(["powershell.exe","-NoProfile","-NonInteractive","-Command",command],capture_output=True,text=True,check=True,creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
    rows=json.loads(result.stdout);rows=rows if isinstance(rows,list) else [rows]
    if not rows or any(row.get("LocalAddress") not in {"127.0.0.1","::1"} for row in rows) or len({row["OwningProcess"] for row in rows})!=1:
        raise ValueError("The isolated game process must listen only on loopback")
    return int(rows[0]["OwningProcess"])


class ReplayRelay(ThreadingHTTPServer):
    daemon_threads=True
    block_on_close=False
    def __init__(self,address,upstream,output):
        self.upstream=validate_upstream(upstream);self.output=Path(output);self.events=[];self.lock=threading.Lock()
        super().__init__(address,RelayHandler)
    def receipt(self):
        with self.lock:events=list(self.events)
        return {"armed":(self.output/"ReadOnlyArmed.flag").exists(),"reads":sum(e["method"] in {"GET","HEAD"} for e in events),"writes":sum(e["method"] not in {"GET","HEAD"} for e in events),"requests":events}
    def note(self,method,path,blocked):
        if not (self.output/"ReadOnlyArmed.flag").exists():return
        # No query, body, headers, tokens or search terms enter the receipt.
        with self.lock:self.events.append({"method":method,"path":urlsplit(path).path,"blocked":blocked})


class RelayHandler(BaseHTTPRequestHandler):
    protocol_version="HTTP/1.0"
    def log_message(self,*args):pass
    def fail(self,status,code):
        body=json.dumps({"code":code}).encode();self.send_response(status);self.send_header("Content-Type","application/json");self.send_header("Content-Length",str(len(body)));self.end_headers()
        if self.command!="HEAD":self.wfile.write(body)
    def forward(self):
        target=urlsplit(self.path)
        if target.scheme or target.netloc or not self.path.startswith("/api/") or "\\" in self.path or target.fragment:
            self.fail(400,"invalid_replay_target");return
        try:length=int(self.headers.get("Content-Length","0"))
        except ValueError:self.fail(400,"invalid_replay_request");return
        if length<0 or length>MAX_BODY or self.headers.get("Transfer-Encoding"):
            self.fail(413,"replay_body_too_large");return
        armed=(self.server.output/"ReadOnlyArmed.flag").exists();blocked=armed and self.command not in {"GET","HEAD"}
        self.server.note(self.command,self.path,blocked)
        if blocked:self.fail(409,"replay_write_forbidden");return
        body=self.rfile.read(length) if length else None;u=self.server.upstream
        upstream=http.client.HTTPConnection(u.hostname,u.port,timeout=25)
        try:
            headers={key:value for key,value in self.headers.items() if key.lower() not in HOP}
            upstream.request(self.command,self.path,body,headers);response=upstream.getresponse()
            self.send_response(response.status)
            for key,value in response.getheaders():
                if key.lower() not in HOP:self.send_header(key,value)
            self.end_headers()
            if self.command!="HEAD":
                while True:
                    part=response.read1(65536)
                    if not part:break
                    self.wfile.write(part);self.wfile.flush()
        except (OSError,http.client.HTTPException):
            self.close_connection=True
        finally:upstream.close()
    do_GET=do_HEAD=do_POST=do_PUT=do_PATCH=do_DELETE=do_OPTIONS=forward


def preflight(upstream,fixture):
    u=validate_upstream(upstream,True)
    def get(path):
        c=http.client.HTTPConnection(u.hostname,u.port,timeout=20)
        try:
            c.request("GET",path,headers={"Authorization":"Bearer "+fixture["bearer"]})
            r=c.getresponse();body=r.read(16*1024*1024+1)
            if r.status!=200 or len(body)>16*1024*1024:raise ValueError("Actual record GET preflight failed")
            return json.loads(body)
        finally:c.close()
    for mode in ("arena","tower"):
        d=get("/api/battle-records/"+fixture[mode+"Id"])
        record=d.get("record",{});presentation=d.get("presentation",{})
        if record.get("id")!=fixture[mode+"Id"] or record.get("mode")!=mode or record.get("outcome",0)==0 or record.get("replayAvailable") is not True or presentation.get("archiveId")!=fixture[mode+"Archive"]:
            raise ValueError("Actual completed source record does not match the requested mode, identity and ID")


def validate_result(output,network,code):
    product=json.loads((output/"ReplayCheck.json").read_text(encoding="utf-8-sig"))
    if code!=0 or product.get("status")!="passed" or not product.get("walletUnchanged") or not product.get("sourceTapeUnchanged") or not product.get("historicalArchiveExercised") or not network["armed"] or network["writes"]!=0 or network["reads"]<1:
        raise ValueError("Player replay proof or zero-write network boundary did not pass")
    checks=product.get("checks",[])
    if sorted(c.get("mode") for c in checks)!=["arena","tower"] or any(not c.get("reopened") or not c.get("fullSnapshotMatched") or c.get("characterMeshes",0)<1 or c.get("framesConsumed")!=c.get("frameCount") for c in checks):
        raise ValueError("Both real mode tapes must finish and reopen through the actual Player controls")
    captures=[]
    for p in sorted(output.glob("*.png")):
        if p.stat().st_size<1024:raise ValueError("A Player capture is incomplete")
        captures.append({"file":p.name,"sha256":hashlib.sha256(p.read_bytes()).hexdigest()})
    if len(captures)<13:raise ValueError("The expected Player comparison captures are missing")
    return {"status":"passed","player":product,"network":network,"captures":captures,"visualReview":"Required separately; file hashes and successful controls do not certify pixels or sound"}


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--upstream",required=True);parser.add_argument("--relay-port",type=int,required=True)
    parser.add_argument("--fixture",type=Path,required=True);parser.add_argument("--player",type=Path,required=True)
    parser.add_argument("--isolation-receipt",type=Path,required=True)
    parser.add_argument("--output",type=Path,required=True);parser.add_argument("--wait-seconds",type=int,default=1800)
    parser.add_argument("--player-arg",action="append",default=[])
    a=parser.parse_args();u=validate_upstream(a.upstream,True)
    if not 7850<=a.relay_port<=7899 or a.relay_port in {7728,7852,u.port} or not 30<=a.wait_seconds<=2400:raise ValueError("Use a separate isolated relay port and a bounded timeout")
    isolation=json.loads(a.isolation_receipt.read_text(encoding="utf-8-sig"))
    config_path=Path(isolation.get("startupConfigFile","")).resolve()
    if not config_path.is_file():raise ValueError("The Root receipt must retain its exact private startup configuration file")
    config_hash=hashlib.sha256(config_path.read_bytes()).hexdigest();listener_pid=listener_identity(u.port)
    validate_isolation(isolation,a.upstream,listener_pid,config_hash)
    f=json.loads(a.fixture.read_text(encoding="utf-8-sig"));validate_fixture(f);preflight(a.upstream,f)
    output=a.output.resolve();roots=[Path("D:/UnityProjects/AstralOath/.artifacts").resolve(),Path("D:/AstralOathData").resolve()]
    if not any(output.is_relative_to(root) and output!=root for root in roots) or output.exists():raise ValueError("Use a new D drive artifact output directory")
    if not a.player.is_file() or a.player.suffix.lower()!=".exe" or any(x.lower()=="-nographics" for x in a.player_arg):raise ValueError("An actual graphics Player executable is required")
    output.mkdir(parents=True);f.update(output=str(output),relayPort=a.relay_port,upstreamPort=u.port,isolationDbName=isolation["databaseName"],isolationProcessId=listener_pid,isolationConfigSha256=config_hash)
    relay=ReplayRelay(("127.0.0.1",a.relay_port),a.upstream,output);worker=threading.Thread(target=relay.serve_forever,daemon=True);worker.start()
    process=None;code=-1
    try:
        env=dict(os.environ);env.update(ASTRAL_REPLAY_QA_FIXTURE=json.dumps(f),ASTRAL_FOUNDATION_URL=f"http://127.0.0.1:{a.relay_port}",NO_PROXY="127.0.0.1,localhost",ASTRAL_REPLAY_CACHE=str(output/"ReplayCache"))
        # The shipped Debug mother already recognizes this entry bypass; the hot entry
        # prioritizes replay-check over arena smoke. Startup/echo flags would quit early.
        args=[str(a.player.resolve()),"-astral-arena-battle-smoke","-astral-replay-check","-logFile",str(output/"Player.log"),"-screen-width","2464","-screen-height","1200",*a.player_arg]
        process=subprocess.Popen(args,cwd=a.player.resolve().parent,env=env)
        code=process.wait(timeout=a.wait_seconds)
    finally:
        if process is not None and process.poll() is None:process.terminate();process.wait(timeout=15)
        relay.shutdown();relay.server_close();network=relay.receipt();(output/"Network.json").write_text(json.dumps(network,indent=2),encoding="utf-8")
    validate_isolation(isolation,a.upstream,listener_identity(u.port),hashlib.sha256(config_path.read_bytes()).hexdigest())
    result=validate_result(output,network,code);result["isolation"]={"databaseName":isolation["databaseName"],"processId":listener_pid,"startupConfigSha256":config_hash,"boundary":"Root launcher receipt + live listener/config-file match; no claim of remote DB introspection"}
    result["entryMode"]={"existingDevArenaBypass":True,"normalLoginAndTouchValidated":False}
    (output/"Acceptance.json").write_text(json.dumps(result,indent=2),encoding="utf-8")
    print(json.dumps({"status":result["status"],"captures":len(result["captures"]),"httpWrites":network["writes"],"report":str(output/"Acceptance.json")}))


if __name__=="__main__":main()
