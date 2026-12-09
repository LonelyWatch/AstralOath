"""Capture and import only the original calendar sample cues and Japanese courier events."""
import argparse
from array import array
import hashlib
import io
import json
from pathlib import Path
import sys
import re
import shutil
import subprocess
import uuid
import wave

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools"))
from SourceOrigins import SourceOrigins
DEST=Path('Assets/Game/Modules/Home/Res/Sounds/Attendance')
CACHE=ROOT/'.artifacts/attendance-audio/Raw'
CLAIM_SAMPLE='se_ui_calendar_eff'
VOICE_BANKS='voc.event|ja/voc1.audio_ja'
VOICE_IDS=('791c0968-0c9d-4b58-9dae-021011bab5f1','5df88590-afbd-4577-8c57-ebf082375192',
           'af8d5ead-3458-4164-b210-fb26d66fd5fa','0d10af92-933d-4673-9946-d635e3071126')


def require(condition,message):
    if not condition:raise ValueError(message)


def active_frames(raw,channels):
    values=array('h');values.frombytes(raw)
    require(channels in (1,2) and len(values)%channels==0,'Invalid PCM frame structure.')
    return [i for i in range(len(values)//channels) if max(abs(values[i*channels+c]) for c in range(channels))>100]


def trim_audio(raw,channels,rate):
    active=active_frames(raw,channels)
    require(active,'Silent capture must never become a product sound.')
    return max(0,active[0]-rate//100),min(len(raw)//(channels*2),active[-1]+1+rate//50)


def split_claim(raw,channels,rate):
    active=active_frames(raw,channels)
    require(active,'Calendar sample is silent.')
    groups=[];start=0
    for i in range(1,len(active)):
        if active[i]-active[i-1]>rate//2:
            groups.append((active[start],active[i-1]+1));start=i
    groups.append((active[start],active[-1]+1))
    require(len(groups)==4,'Calendar source no longer contains exactly four cue regions; inspect before changing.')
    count=len(raw)//(channels*2)
    return [(max(0,a-rate//100),min(count,b+rate//50)) for a,b in groups]


def read_audio(path):
    with wave.open(str(path),'rb') as clip:
        require(clip.getsampwidth()==2 and clip.getframerate()==48000 and clip.getnchannels()==2,'Expected native 48kHz stereo PCM16.')
        return clip.readframes(clip.getnframes()),clip.getnchannels(),clip.getframerate()


def encode(raw,channels,rate,start,end):
    buffer=io.BytesIO()
    with wave.open(buffer,'wb') as target:
        target.setparams((channels,2,rate,0,'NONE','not compressed'))
        target.writeframes(raw[start*channels*2:end*channels*2])
    return buffer.getvalue()


def metadata(path,check):
    meta=Path(str(path)+'.meta')
    if check:
        require(meta.is_file() and re.search(r'(?m)^guid: [0-9a-f]{32}$',meta.read_text()),'Missing original sound metadata.')
        require('compressionFormat: 0' in meta.read_text(),'Source clips must use PCM for waveform validation.')
    elif not meta.exists():
        meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'''\nAudioImporter:
  externalObjects: {}
  serializedVersion: 7
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 48000
    compressionFormat: 0
    quality: 1
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {}
  forceToMono: 0
  normalize: 0
  loadInBackground: 0
  ambisonic: 0
  3D: 0
  userData: AstralOath.ImportOverride
  assetBundleName:
  assetBundleVariant:
''',encoding='utf8')


def capture(source):
    local=ROOT/'.tools/dotnet/dotnet.exe'
    dotnet=str(local) if local.is_file() else shutil.which('dotnet')
    require(dotnet,'The configured .NET10 toolchain is required.')
    CACHE.mkdir(parents=True,exist_ok=True)
    build=str(ROOT/'.artifacts/attendance-audio/Build')
    subprocess.run([dotnet,'run','--project',str(ROOT/'Tools/Attendance/BankSample/BankSample.csproj'),'--artifacts-path',build,'--',
                    str(ROOT),str(source/'ui1.bank'),CLAIM_SAMPLE,'734',str(CACHE/'CalendarBank.wav')],check=True,cwd=ROOT)
    args=[dotnet,'run','--project',str(ROOT/'Tools/Summon/AudioProbe/AudioProbe.csproj'),'--artifacts-path',build,'--',str(ROOT),str(source)]
    for i,guid in enumerate(VOICE_IDS,1):args.extend([f'event:/voc/npc/meruring_in_{i}','{'+guid+'}',VOICE_BANKS,str(CACHE/f'MerurinVoice{i}.wav')])
    subprocess.run(args,check=True,cwd=ROOT)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source',type=Path,default=None)
    parser.add_argument('--capture',action='store_true')
    parser.add_argument('--check',action='store_true')
    args=parser.parse_args()
    if args.source is None:
        args.source = SourceOrigins(project=ROOT).resolve("SevenEpicRaw/sound")
    require(not(args.capture and args.check),'Capture and validation are separate operations.')
    if args.capture:capture(args.source)
    rows=[]
    raw,channels,rate=read_audio(CACHE/'CalendarBank.wav')
    proof=json.loads((CACHE/'CalendarBank.wav.json').read_text())
    require(proof['sample']==CLAIM_SAMPLE and proof['index']==734,'Native FSB identity was not verified.')
    require(proof['bankSha256']==hashlib.sha256((args.source/'ui1.bank').read_bytes()).hexdigest(),'Calendar source bank changed.')
    def add(name,raw,channels,rate,bounds,identity,raw_path):
        start,end=bounds;content=encode(raw,channels,rate,start,end);path=ROOT/DEST/(name+'.wav')
        if args.check:require(path.is_file() and path.read_bytes()==content,'Imported attendance cue differs: '+name)
        else:path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(content)
        metadata(path,args.check)
        rows.append(dict(file=path.relative_to(ROOT).as_posix(),source=identity,trimFrames=[start,end],sampleRate=rate,channels=channels,
                         rawCaptureSha256=hashlib.sha256(raw_path.read_bytes()).hexdigest(),sha256=hashlib.sha256(content).hexdigest()))
    for i,bounds in enumerate(split_claim(raw,channels,rate),1):
        add(f'CalendarClaim{i}',raw,channels,rate,bounds,dict(bank='ui1.bank',sample=CLAIM_SAMPLE,index=734,
            event='event:/effect/ui_calendar_eff',eventGuid='d99cea60-8b2e-4b90-b54e-a73e36c8b4c1'),CACHE/'CalendarBank.wav')
    for i,guid in enumerate(VOICE_IDS,1):
        path=CACHE/f'MerurinVoice{i}.wav';raw,channels,rate=read_audio(path)
        add(f'MerurinVoice{i}',raw,channels,rate,trim_audio(raw,channels,rate),dict(event=f'event:/voc/npc/meruring_in_{i}',
            eventGuid=guid,programmerKey=f'meruring_in_{i}',locale='ja',banks=VOICE_BANKS),path)
    banks=['ui1.bank','master.bank','master.strings.bank','voc.event.bank','ja/voc1.audio_ja.bank']
    manifest=dict(schemaVersion=1,sourceBanks=[dict(path=path,sha256=hashlib.sha256((args.source/path).read_bytes()).hexdigest()) for path in banks],
        clips=rows,notes=['Native calendar event probe was silent; named FSB sample734 was independently resolved and decoded.',
            'Four original cues retained. Video correlation is insufficient to identify an exact Japanese utterance or a fixed claim variant.'])
    content=(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n').encode();path=ROOT/DEST/'SourceManifest.json'
    if args.check:require(path.read_bytes()==content,'Attendance source manifest differs.')
    else:path.write_bytes(content)
    print('Attendance: 4 verified calendar cues and 4 original Japanese courier events; no banks copied.')


if __name__=='__main__':main()
