"""Render the production textures from the authored art sources (Pillow + NumPy)."""
from pathlib import Path
import argparse
from PIL import Image
from models import core, favonius_banner, hunter, workshop, cathedral, headquarters
from paint import bake
from plates import card, portrait, namecard


ASSETS = Path(__file__).resolve().parents[2] / 'Assets'
BUILDINGS = {
    'protocol_core': core, 'favonius_banner': favonius_banner, 'good_hunter': hunter,
    'alchemy_workshop': workshop, 'favonius_cathedral': cathedral, 'knights_of_favonius': headquarters,
}


def render(name, assets):
    model=BUILDINGS[name]()
    day, lamp=bake(model,bearing=26,elevation=24,resolution=1600)
    # Both textures use the same normalized full-rect canvas; no alpha outside the foundation.
    width,height=(round(day.width*.6),round(day.height*.6))
    day=day.resize((width,height),Image.Resampling.LANCZOS)
    lamp=lamp.resize(day.size,Image.Resampling.LANCZOS)
    canvas=Image.new('RGBA',(width+6,height+4)); canvas.paste(day,(3,2))
    emissive=Image.new('RGB',canvas.size); emissive.paste(lamp,(3,2))
    hero,_=bake(model,bearing=19 if name!='protocol_core' else -24,elevation=17,resolution=1560)
    art=card(name, hero)
    outputs={f'Art/PaperDoll/{name}_stand.png':canvas,
             f'Art/PaperDoll/BuildingEmission/{name}_emission.png':emissive,
             f'Resources/UI/Cards/{name}.png':art,
             f'Resources/UI/Avatars/{name}.png':portrait(art,hero,name),
             f'Resources/UI/NameCards/{name}.png':namecard(name)}
    for rel, image in outputs.items():
        path=assets/rel
        path.parent.mkdir(parents=True,exist_ok=True)
        image.save(path,optimize=True)
    print(name,canvas.size,flush=True)


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--assets',type=Path,default=ASSETS,help='Output directory (default: project Assets)')
    p.add_argument('--building',action='append',choices=BUILDINGS,help='Render only selected building(s)')
    args=p.parse_args()
    for name in args.building or BUILDINGS: render(name,args.assets)
