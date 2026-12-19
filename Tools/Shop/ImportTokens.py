"""Register the four store tokens shared by the shop, bag and mail."""
from pathlib import Path
import re
import sys
import uuid

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'Tools'))
from SourceOrigins import SourceOrigins

source = SourceOrigins(project=ROOT).resolve('SevenEpicRaw') / 'item'
out = ROOT / 'Assets/Game/Common/Res/Textures/ItemIcon'
texture = (out / 'SpHerobox3.png.meta').read_text(encoding='utf-8')
for name, stem in [('Voucher', 'ma_exchangeshop_coupon'), ('NameTicket', 'ma_coupon_name'),
                   ('Potential', 'ma_devotion1'), ('Stigma', 'token_stigma')]:
    path = out / (name + '.png')
    meta = path.with_suffix('.png.meta')
    if not meta.exists():
        key = uuid.uuid5(uuid.NAMESPACE_URL, 'AstralOath/Commerce/' + path.relative_to(ROOT).as_posix())
        meta.write_text(re.sub(r'^guid: .*$', 'guid: ' + key.hex, texture, flags=re.M), encoding='utf-8')
    path.write_bytes((source / (stem + '.png')).read_bytes())
