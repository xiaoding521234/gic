"""Synthesize original short, mono building cues; no sampled game audio."""
from pathlib import Path
from math import exp, sin, tau
from random import Random
from uuid import NAMESPACE_URL, uuid5
import struct
import wave

from render import ASSETS


def sound(name, duration, modes, rattle, decay, hits):
    path = ASSETS/'Resources'/'Audios'/'Building'
    path.mkdir(exist_ok=True)
    metadata(path,'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n')
    rate = 24000
    noise = Random(3581)
    last = 0.0
    output = bytearray()
    for frame in range(round(duration*rate)):
        t = frame/rate
        raw = noise.uniform(-1,1)
        last += (raw-last)*(.16 if name=='collapse' else .42)
        a = 0.0
        for offset,weight in hits:
            p = t-offset
            if p < 0: continue
            a += weight * min(1,p*470) * (rattle*last*exp(-decay*p) + sum(
                volume * exp(-loss*p) * sin(tau*freq*p) for freq,volume,loss in modes))
        a *= min(1,(duration-t)*45)
        output += struct.pack('<h',round(max(-1,min(1,a))*32767))
    file = path/(name+'.wav')
    with wave.open(str(file),'wb') as wav:
        wav.setparams((1,2,rate,0,'NONE','not compressed'))
        wav.writeframes(output)
    metadata(file,'AudioImporter:\n  serializedVersion: 7\n  defaultSettings:\n    serializedVersion: 2\n    loadType: 0\n    sampleRateSetting: 0\n    sampleRateOverride: 24000\n    compressionFormat: 1\n    quality: 0.76\n    conversionMode: 0\n  forceToMono: 1\n  normalize: 0\n  preloadAudioData: 1\n  loadInBackground: 0\n  3D: 0\n')


def metadata(file, suffix):
    meta = file.with_name(file.name+'.meta')
    if not meta.exists():
        meta.write_text(f'fileFormatVersion: 2\nguid: {uuid5(NAMESPACE_URL,"gic:BuildingFoley/"+file.name).hex}\n'+suffix)


if __name__ == '__main__':
    sound('stone',.38,[(95,.47,19),(192,.23,20),(772,.11,34),(1700,.07,50)],.36,26,[(0,1),(.075,.28)])
    sound('timber',.33,[(162,.46,24),(219,.23,31),(636,.17,47),(915,.07,64)],.29,40,[(0,1),(.069,.31)])
    sound('bell',1.12,[(483,.31,3),(782,.13,5),(1199,.17,6),(1898,.06,9)],.12,50,[(0,1)])
    sound('lock',.67,[(407,.26,10),(609,.22,7),(1218,.14,12),(1750,.09,19)],.19,36,[(0,1),(.085,.53)])
    sound('collapse',.95,[(63,.31,6),(103,.23,11),(211,.12,15)],.86,8,[(0,.65),(.13,.78),(.29,.48),(.44,.20)])
