"""Assets/BlockWorld を .unitypackage（ダブルクリックで Unity に入る）と配布用の zip にまとめる。

python3 tools/package/make_unitypackage.py <出力フォルダ>
  BlockWorld.unitypackage … tar.gz（GUID ごとに asset・asset.meta・pathname）。GUID はパスから決まる（入れ直しても同じ）
  BlockWorld.zip          … unitypackage ＋ はじめに.txt
.meta の中身は GUID だけ。読み込みの設定は Unity の既定で、必要な物（テクスチャの点の拡大など）は BlockWorld のエディタの道具が設定する。
"""
import hashlib, io, os, sys, tarfile, zipfile

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
SRC = 'Assets/BlockWorld'


def guid(path):
    return hashlib.md5(('blockworld:' + path).encode()).hexdigest()


def add(tar, name, data):
    ti = tarfile.TarInfo(name)
    ti.size = len(data)
    ti.mode = 0o644
    tar.addfile(ti, io.BytesIO(data))


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    paths = []
    for d, dirs, files in os.walk(os.path.join(ROOT, SRC)):
        dirs[:] = sorted(x for x in dirs if x != '__pycache__')
        rel = os.path.relpath(d, ROOT).replace(os.sep, '/')
        paths.append((rel, True))
        for f in sorted(files):
            if f.endswith('.meta'):
                continue
            paths.append((rel + '/' + f, False))
    pkg = os.path.join(out, 'BlockWorld.unitypackage')
    with tarfile.open(pkg, 'w:gz') as tar:
        for p, isdir in paths:
            g = guid(p)
            if isdir:
                meta = ('fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n'
                        '  userData: \n  assetBundleName: \n  assetBundleVariant: \n') % g
            else:
                meta = 'fileFormatVersion: 2\nguid: %s\n' % g
                add(tar, g + '/asset', open(os.path.join(ROOT, p), 'rb').read())
            add(tar, g + '/asset.meta', meta.encode())
            add(tar, g + '/pathname', p.encode('utf-8'))
    z = os.path.join(out, 'BlockWorld.zip')
    with zipfile.ZipFile(z, 'w', zipfile.ZIP_DEFLATED) as zf:
        zf.write(pkg, 'BlockWorld/BlockWorld.unitypackage')
        zf.write(os.path.join(ROOT, SRC, 'はじめに.txt'), 'BlockWorld/はじめに.txt')
    print(len(paths), 'entries ->', pkg, os.path.getsize(pkg) // 1024, 'KB;', z, os.path.getsize(z) // 1024, 'KB')


if __name__ == '__main__':
    main()
