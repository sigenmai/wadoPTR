"""Assets/BlockWorld を .unitypackage（ダブルクリックで Unity に入る）と配布用の zip にまとめる。

python3 tools/package/make_unitypackage.py <出力フォルダ>
  BlockWorld.unitypackage … tar.gz（GUID ごとに asset・asset.meta・pathname）。GUID はパスから決まる（入れ直しても同じ）
  BlockWorld.zip          … unitypackage ＋ はじめに.txt
.meta の中身は GUID だけ。読み込みの設定は Unity の既定で、必要な物（テクスチャの点の拡大など）は BlockWorld のエディタの道具が設定する。
"""
import hashlib, io, os, sys, tarfile, time, zipfile

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
SRC = 'Assets/BlockWorld'


def guid(path):
    return hashlib.md5(('blockworld:' + path).encode()).hexdigest()


NOW = int(time.time())


def add_dir(tar, name):
    ti = tarfile.TarInfo(name)
    ti.type = tarfile.DIRTYPE
    ti.mode = 0o755
    ti.mtime = NOW
    tar.addfile(ti)


def add(tar, name, data):
    ti = tarfile.TarInfo(name)
    ti.size = len(data)
    ti.mode = 0o644
    ti.mtime = NOW
    tar.addfile(ti, io.BytesIO(data))


def meta_text(p, isdir):
    g = guid(p)
    if isdir:
        imp = 'DefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
        return 'fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\n%s' % (g, imp)
    ext = os.path.splitext(p)[1].lower()
    if ext == '.cs':
        imp = ('MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n'
               '  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    elif ext in ('.png', '.wav', '.ttf', '.shader'):
        imp = ''   # Unity が種類ごとの既定で作る（テクスチャの設定は BlockWorld のエディタの道具が直す）
    else:
        imp = 'DefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
        if ext in ('.json', '.txt'):
            imp = 'TextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
    return 'fileFormatVersion: 2\nguid: %s\n%s' % (g, imp)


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
    with tarfile.open(pkg, 'w:gz', format=tarfile.GNU_FORMAT) as tar:
        for p, isdir in paths:
            g = guid(p)
            add_dir(tar, g)
            if not isdir:
                add(tar, g + '/asset', open(os.path.join(ROOT, p), 'rb').read())
            add(tar, g + '/asset.meta', meta_text(p, isdir).encode())
            add(tar, g + '/pathname', p.encode('utf-8'))
    # zip：unitypackage と、うまく入らないとき用に Assets へそのまま入れるフォルダ（.meta つき）
    z = os.path.join(out, 'BlockWorld.zip')
    with zipfile.ZipFile(z, 'w', zipfile.ZIP_DEFLATED) as zf:
        zf.write(pkg, 'BlockWorld/BlockWorld.unitypackage')
        zf.write(os.path.join(ROOT, SRC, 'はじめに.txt'), 'BlockWorld/はじめに.txt')
        for p, isdir in paths:
            inzip = 'BlockWorld/Assets_folder/' + p[len('Assets/'):]
            zf.writestr(inzip + '.meta', meta_text(p, isdir))
            if not isdir: zf.write(os.path.join(ROOT, p), inzip)
    # Assets へそのまま展開する zip（unitypackage を使わない。プロジェクトのフォルダに展開すると Assets/BlockWorld ができる）
    za = os.path.join(out, 'BlockWorld_Assets.zip')
    with zipfile.ZipFile(za, 'w', zipfile.ZIP_DEFLATED) as zf:
        for p, isdir in paths:
            zf.writestr(p + '.meta', meta_text(p, isdir))
            if not isdir: zf.write(os.path.join(ROOT, p), p)
        zf.writestr('はじめに（入れ方）.txt', (
            "このzipの中の「Assets」フォルダを、Unity プロジェクトのフォルダ（Assets・Packages・ProjectSettings が並んでいる所）に\n"
            "そのまま展開（上書き）してください。→ Assets/BlockWorld ができます（Assets/Assets にならないように）。\n\n"
            "Unity に戻ると読み込みが始まり、終わると「鉱山ワールドのシーンを今すぐ全部作りますか？」と出ます →「作る」。\n"
            "出ないときは上のメニュー「BlockWorld/★ ワンボタンで全部作る」。\n").encode('utf-8'))
    print(len(paths), 'entries ->', pkg, os.path.getsize(pkg) // 1024, 'KB;', z, os.path.getsize(z) // 1024, 'KB;', za, os.path.getsize(za) // 1024, 'KB')


if __name__ == '__main__':
    main()
