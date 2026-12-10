#!/usr/bin/env python3
"""Check production building atlases and intact silhouettes without launching Unity."""
from pathlib import Path
import json
import math
import re

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
ATLAS = ROOT/'Assets/Resources/Battle/BuildingMotion'
STAND = ROOT/'Assets/Art/PaperDoll'
BUILDINGS = {'alchemy_workshop', 'favonius_banner', 'favonius_cathedral', 'good_hunter',
             'knights_of_favonius', 'protocol_core'}


def atlas_rect(values, size):
    x,y,w,h = values
    W,H = size
    return tuple(round(p) for p in (x*W, (1-y-h)*H, (x+w)*W, (1-y)*H))


def verify():
    assert {p.stem for p in ATLAS.glob('*.json')} == BUILDINGS
    count = 0
    for key in sorted(BUILDINGS):
        data = json.loads((ATLAS/(key+'.json')).read_text())
        with Image.open(ATLAS/(key+'_paint.png')) as paint, Image.open(ATLAS/(key+'_light.png')) as light:
            assert paint.size == light.size == (data['width'],data['height'])
            assert paint.mode == 'RGBA' and light.mode == 'RGB' and max(paint.size) <= 2048
            assert all(n & (n-1) == 0 for n in paint.size)
            icons = data['parts']
            parts = {p['id']:p for p in icons}
            assert len(icons) == len(parts) <= 12 and 'base' in parts and data['feature'] in parts
            wet = Image.open(STAND/(key+'_stand.png')).convert('RGBA')
            full = Image.new('RGBA',wet.size)
            rest = Image.new('RGBA',wet.size)
            rects = []
            for part in icons:
                x,y,w,h = part['uv']
                assert 0 <= x < x+w <= 1 and 0 <= y < y+h <= 1
                assert all(math.isfinite(p) and -.10 < p < 1.1 for p in part['bounds']+part['pivot'])
                assert 0 <= part['start'] < part['end'] <= 1
                a,b,c,d = rect = atlas_rect(part['uv'],paint.size)
                assert all(max(a,p)>=min(c,r) or max(b,q)>=min(d,s) for p,q,r,s in rects), key
                rects.append(rect)
                tile = paint.crop(rect)
                assert tile.getbbox(), (key, part['id'])
                sx,sy,ex,ey = atlas_rect(part['bounds'],wet.size)
                tile = tile.resize((ex-sx,ey-sy),Image.Resampling.BILINEAR)
                if part['id']!='shell': full.alpha_composite(tile,(sx,sy))
                if part['id']=='shell' or 'shell' not in parts or part['motion'] in {'cloth','door','canopy','sign'}:
                    # Shell is drawn first in the runtime batch.
                    if part['id']=='shell':
                        under = Image.new('RGBA',wet.size)
                        under.alpha_composite(tile,(sx,sy)); under.alpha_composite(rest); rest = under
                    else: rest.alpha_composite(tile,(sx,sy))
                count += 1
            ref = wet.getchannel('A').resize((192,192)).point(lambda a: a>=128, '1')
            for actual in (rest,full):
                got = actual.getchannel('A').resize((192,192)).point(lambda a: a>=128,'1')
                pairs = list(zip(ref.getdata(),got.getdata()))
                union = sum(bool(a or b) for a,b in pairs)
                overlap = sum(bool(a and b) for a,b in pairs)
                assert overlap/union >= .96, (key, overlap/union)
            print(f'PASS {key}: {len(parts)} tiles, {paint.width}x{paint.height}, aligned silhouette')

    metas = [p for p in ATLAS.iterdir() if p.suffix != '.meta']
    guids = [re.search(r'^guid: ([0-9a-f]{32})$', Path(str(p)+'.meta').read_text(),re.M)[1] for p in metas]
    assert len(set(guids)) == len(guids)
    print(f'PASS: {len(BUILDINGS)} buildings, {count} independently baked tiles')


if __name__ == '__main__':
    verify()
