"""Import only the two original cash-detail rules; reuse Common ornaments, counter and actions."""
from pathlib import Path
import hashlib,re,uuid,json

root=Path(__file__).resolve().parents[2]
import sys
sys.path.insert(0, str(root / 'Tools'))
from SourceOrigins import SourceOrigins
for original,name,expected,border in [
    ('z_tile_bar.png','CashDivider','71bc4f474863e96eb4d15ecc0d4079e8af5931ff4eebca620a8d85112e20517b',(1,0,1,0)),
    ('_white.png','CashLine','cb800045f3248a8956eb2935805bb29fd189cb0d1c97c34d6533603cc09102fb',(0,0,0,0))]:
    source=SourceOrigins(project=root).resolve('SevenEpicRaw/img')/original
    target=root/('Assets/Game/Modules/Shop/Res/Textures/Commerce/'+name+'.png')
    data=source.read_bytes()
    if hashlib.sha256(data).hexdigest()!=expected:raise ValueError('Original cash rule changed: '+original)
    identity=uuid.uuid5(uuid.NAMESPACE_URL,'AstralOath/CashDetail/'+target.relative_to(root).as_posix()).hex
    meta=target.with_name(target.name+'.meta')
    template=(root/'Assets/Game/Common/Res/Textures/Bar1.png.meta').read_text(encoding='utf-8-sig')
    template=re.sub(r'(?m)^guid: [0-9a-f]{32}$','guid: '+identity,template)
    template=re.sub(r'(?m)^  spriteID:.*$','  spriteID: '+uuid.uuid5(uuid.NAMESPACE_URL,'Sprite/'+identity).hex,template)
    template=re.sub(r'(?m)^  spriteBorder:.*$','  spriteBorder: {x: %d, y: %d, z: %d, w: %d}'%border,template)
    if target.exists() and target.read_bytes()!=data:raise ValueError('Existing cash rule differs: '+name)
    if meta.exists() and meta.read_text(encoding='utf-8-sig')!=template:raise ValueError('Existing cash rule importer or GUID differs: '+name)
    if not target.exists():target.write_bytes(data)
    if not meta.exists():meta.write_text(template,encoding='utf-8')
    print(json.dumps({'asset':target.relative_to(root).as_posix(),'sha256':expected,'guid':identity,'bytes':len(data)}))
