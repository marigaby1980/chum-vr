"""Downloads the CC0 scans that textures.py starts from (about 60 MB, kept outside the project).
Usage: CHUM_TEX_SRC=/some/scratch/dir python3 fetch_sources.py"""
import io
import json
import os
import tempfile
import urllib.request
import zipfile

UA = {'User-Agent': 'Mozilla/5.0 (texture-fetch)'}
DEST = os.environ.get('CHUM_TEX_SRC', os.path.join(tempfile.gettempdir(), 'chum-texture-sources'))
AMBIENTCG = ['Wood062', 'Wood050', 'Rock058', 'Rock062', 'Rock022', 'Metal056C', 'Metal064', 'Metal021', 'Leather014',
             'Ground060', 'Ground093C', 'Ground055S', 'Ground068', 'Grass007']
POLYHAVEN = ['palm_tree_bark', 'rock_boulder_cracked', 'brown_mud_leaves_01', 'marble_cliff_03', 'coral_mud_01', 'coral_fort_wall_01']
ACG_MAPS = {'_color': 'A', '_normalgl': 'N', '_roughness': 'R', '_displacement': 'H', '_metalness': 'M'}
PH_MAPS = {'Diffuse': 'A', 'nor_gl': 'N', 'Rough': 'R', 'Displacement': 'H'}


def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=110).read()


def main():
    for i in AMBIENTCG:
        d = os.path.join(DEST, i)
        if os.path.exists(d + '/A.jpg'):
            continue
        os.makedirs(d, exist_ok=True)
        z = zipfile.ZipFile(io.BytesIO(get(f'https://ambientcg.com/get?file={i}_1K-JPG.zip')))
        for n in z.namelist():
            for key, tag in ACG_MAPS.items():
                if key in n.lower() and n.lower().endswith('.jpg'):
                    with open(f'{d}/{tag}.jpg', 'wb') as f:
                        f.write(z.read(n))
        print(i)
    for i in POLYHAVEN:
        d = os.path.join(DEST, i)
        if os.path.exists(d + '/A.jpg'):
            continue
        os.makedirs(d, exist_ok=True)
        files = json.loads(get(f'https://api.polyhaven.com/files/{i}'))
        for k, tag in PH_MAPS.items():
            with open(f'{d}/{tag}.jpg', 'wb') as f:
                f.write(get(files[k]['1k']['jpg']['url']))
        print(i)


if __name__ == '__main__':
    main()
