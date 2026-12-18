"""Render original dungeon UI events through the existing FMOD probe."""
from pathlib import Path
import argparse
import hashlib
import io
import json
import os
import re
import struct
import subprocess
import sys
import tempfile
import wave

ROOT=Path(__file__).resolve().parents[2]
sys.path[:0]=[str(ROOT/'Tools'),str(ROOT/'Tools/CharacterAssets'),str(ROOT/'Tools/Arena')]
from SourceOrigins import SourceOrigins
from NamePaths import read_path,write_path
from ImportArenaArt import metadata

OUTPUT=ROOT/'Assets/Game/Modules/BattleScene/Res/DungeonWaves'
CLIPS=(('BossWarning','effect/ui_warning_mark','a6dfd3f5-c18a-4f18-8a6b-1579596427fd'),
       ('BossEncounter','effect/ui_boss_encounter','2cd23a8e-76e5-4161-b910-3bc3d3b68a7e'),
       ('StageClear','effect/stageclear_base','9ec3cbba-52bd-4140-9a5a-85c12e232edf'),
       ('EntryEncounter','effect/ui_encounter_baner','8d365a04-1586-4e69-9b25-6d0ea6d92c15'),
       ('UnitDeath','battle/die','de302a08-820c-4055-9cba-6f647a60bd2a'),
       ('StageFail','effect/stageclear_fail','0d69a3fb-3118-40fa-b17c-d43b6ed0bc99'))
STARTUP_FRAMES=5120
def sha(data):return hashlib.sha256(data).hexdigest()

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--source',type=Path,default=None)
    p.add_argument('--dotnet',type=Path,default=ROOT/'.tools/dotnet/dotnet.exe')
    p.add_argument('--probe',type=Path,required=True,help='Fresh output of Tools/BattleScene/AudioProbe; old task artifacts are not a tool default.')
    p.add_argument('--clip',choices=[row[0] for row in CLIPS],help='Import or check one clip without rewriting existing clips or their provenance.')
    p.add_argument('--check',action='store_true');a=p.parse_args()
    if not a.probe.is_file():p.error('Build Tools/BattleScene/AudioProbe and pass its AudioProbe.dll with --probe.')
    raw=SourceOrigins().resolve('SevenEpicRaw',a.source)
    events=(raw/'sound/events.yml').read_text(encoding='utf-8-sig')
    template=read_path(ROOT/'Assets/Game/Common/Res/Sounds/UiConfirm.wav.meta').read_text(encoding='utf-8-sig')
    # Keep the shared audio import policy; PCM is the source WAV encoding, not a Unity codec override.
    importer='\n'.join(template.splitlines()[2:])+'\n'
    report={'schemaVersion':1,'method':'Original FMOD event render, one logical event per UI transition. No recorder doubling.',
        'mixerStartupFramesRemoved':STARTUP_FRAMES,'probeSha256':sha(read_path(a.probe).read_bytes()),'sources':[],'events':[]}
    for name in ('master.bank','master.strings.bank','ui1.bank','ui1.yml','events.yml'):
        report['sources'].append({'source':'SevenEpicRaw/sound/'+name,'sha256':sha((raw/'sound'/name).read_bytes())})
    provenance=OUTPUT/'AudioSource.json'
    previous=json.loads(read_path(provenance).read_text(encoding='utf-8-sig')) if read_path(provenance).is_file() else None
    probe_sha=report['probeSha256']
    if a.clip:
        if previous is None or previous['schemaVersion']!=1 or previous['sources']!=report['sources']:
            raise ValueError('Single-clip import requires unchanged existing original bank/source provenance.')
        report=json.loads(json.dumps(previous))
    elif a.check and previous is not None:
        # A check re-renders PCM, but preserves the historical renderer identity
        # recorded when those files were authored. The invocation supplies its fresh probe.
        report['probeSha256']=previous['probeSha256']
    selected=[row for row in CLIPS if a.clip is None or row[0]==a.clip]
    with tempfile.TemporaryDirectory(prefix='DungeonAudio',dir=ROOT/'.artifacts') as folder:
        folder=Path(folder)
        for name,event,identity in selected:
            key=event.replace('/','\\');match=re.search(r'(?m)^'+re.escape(key)+r':\n((?: +.+\n)+)',events)
            if not match or identity not in match[1] or 'Bank Name: ui1' not in match[1]:raise ValueError('Original UI event identity changed: '+event)
            native=folder/(name+'.wav')
            subprocess.run([str(a.dotnet),str(a.probe),str(ROOT),str(raw/'sound'),'--record-ui-event',str(native),
                'event:/'+event,'{'+identity+'}','15000'],check=True,env=dict(os.environ,TEMP=str(folder),TMP=str(folder)))
            with wave.open(str(native),'rb') as sound:
                if (sound.getnchannels(),sound.getsampwidth(),sound.getframerate())!=(2,2,48000):raise ValueError('Unexpected source PCM shape.')
                sound.setpos(STARTUP_FRAMES);data=sound.readframes(sound.getnframes()-STARTUP_FRAMES)
            samples=struct.unpack('<'+'h'*(len(data)//2),data)
            audible=[index//2 for index,value in enumerate(samples) if abs(value)>8]
            if not audible:raise ValueError('Original event produced silence: '+event)
            frames=min(len(data)//4,max(audible)+1+4800);data=data[:frames*4]
            encoded=io.BytesIO()
            with wave.open(encoded,'wb') as sound:sound.setparams((2,2,48000,frames,'NONE','not compressed'));sound.writeframes(data)
            payload=encoded.getvalue();target=OUTPUT/(name+'.wav')
            if a.check:
                if read_path(target).read_bytes()!=payload:raise ValueError('Generated PCM changed: '+name)
            else:write_path(target.parent).mkdir(parents=True,exist_ok=True);write_path(target).write_bytes(payload)
            metadata(target,a.check,importer)
            row={'event':'event:/'+event,'eventId':identity,'bank':'ui1','asset':target.name,
                'sha256':sha(payload),'sampleFrames':frames,'sampleRate':48000,'channels':2,'peak':max(abs(value) for value in samples)}
            old=next((item for item in (previous or {}).get('events',[]) if item['asset']==target.name),None)
            if a.clip:
                row['probeSha256']=old.get('probeSha256',previous['probeSha256']) if a.check and old else probe_sha
                position=next((i for i,item in enumerate(report['events']) if item['asset']==target.name),None)
                if position is None:report['events'].append(row)
                else:report['events'][position]=row
            else:
                if a.check and old and 'probeSha256' in old:row['probeSha256']=old['probeSha256']
                report['events'].append(row)
    target=OUTPUT/'AudioSource.json';content=(json.dumps(report,indent=2)+'\n').encode()
    if a.check:
        if read_path(target).read_bytes()!=content:raise ValueError('Audio provenance changed.')
    else:write_path(target).write_bytes(content)
    metadata(target,a.check,'TextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    print(('Verified' if a.check else 'Imported')+' '+str(len(selected))+' original dungeon UI events.')

if __name__=='__main__':main()
