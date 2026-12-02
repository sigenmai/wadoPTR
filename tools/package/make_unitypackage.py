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


_TAIL = '  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
# EditorTools/BWAssetFix.cs と同じ中身（どちらかを変えたら両方）
IMPORTERS = {
    '.png': ('TextureImporter:\n  internalIDToNameTable: []\n  serializedVersion: 12\n  mipmaps:\n    enableMipMap: 0\n    sRGBTexture: 1\n'
             '  textureSettings:\n    serializedVersion: 2\n    filterMode: 0\n    aniso: 1\n    wrapU: 1\n    wrapV: 1\n    wrapW: 1\n'
             '  alphaUsage: 1\n  alphaIsTransparency: 1\n  textureType: 0\n  textureShape: 1\n' + _TAIL),
    '.wav': 'AudioImporter:\n  serializedVersion: 6\n  defaultSettings:\n    loadType: 0\n    sampleRateSetting: 0\n    compressionFormat: 1\n    quality: 1\n  forceToMono: 0\n  loadInBackground: 0\n  preloadAudioData: 1\n' + _TAIL,
    '.ttf': 'TrueTypeFontImporter:\n  serializedVersion: 4\n  fontSize: 16\n  forceTextureCase: -2\n  characterSpacing: 0\n  characterPadding: 1\n  includeFontData: 1\n  fontNames: []\n  fallbackFontReferences: []\n  customCharacters: \n  fontRenderingMode: 0\n  ascentCalculationMode: 1\n  useLegacyBoundsCalculation: 0\n  shouldRoundAdvanceValue: 1\n' + _TAIL,
    '.shader': 'ShaderImporter:\n  defaultTextures: []\n  nonModifiableTextures: []\n' + _TAIL,
}


def meta_text(p, isdir):
    g = guid(p)
    if isdir:
        imp = 'DefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
        return 'fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\n%s' % (g, imp)
    ext = os.path.splitext(p)[1].lower()
    if ext == '.cs':
        imp = ('MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n'
               '  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
    elif ext in IMPORTERS:
        imp = IMPORTERS[ext]   # 種類ごとの読み込み方を必ず書く（書かないと Unity が絵を「ただのファイル」として読むことがある＝全部白くなる）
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
    # 今ある Assets フォルダへそのまま入れる zip：中は BlockWorld フォルダと BlockWorld.meta だけ。
    # 版の印（BlockWorld/version.txt）を入れる。OneClickBuild は前に作った版と違えば、聞かずに作り直す
    import subprocess
    try: ver = subprocess.check_output(['git', 'rev-parse', '--short', 'HEAD'], cwd=ROOT).decode().strip()
    except Exception: ver = 'dev'
    ver = ver + '-' + time.strftime('%Y%m%d%H%M%S', time.gmtime(NOW))
    za = os.path.join(out, 'BlockWorld_Assets.zip')
    with zipfile.ZipFile(za, 'w', zipfile.ZIP_DEFLATED) as zf:
        for p, isdir in paths:
            rel = p[len('Assets/'):]
            zf.writestr(rel + '.meta', meta_text(p, isdir))
            if not isdir: zf.write(os.path.join(ROOT, p), rel)
        vp = SRC + '/version.txt'
        zf.writestr('BlockWorld/version.txt', ver + '\n')
        zf.writestr('BlockWorld/version.txt.meta', meta_text(vp, False))
        zf.writestr('はじめに（入れ方）.txt', (
            "このzipの中の「BlockWorld」フォルダ（と BlockWorld.meta）を、Unity の Project ウィンドウの Assets、\n"
            "またはエクスプローラーでプロジェクトの Assets フォルダに入れてください（上書きで OK）。→ Assets/BlockWorld\n\n"
            "Unity に戻ると、読み込みのあと自動で作り始めます（聞かれません。新しい版を入れるたびに作り直します）。\n"
            "止まったら、プロジェクトのフォルダの BlockWorld_build_log.txt を送ってください。\n"
            "手で作るとき：上のメニュー「BlockWorld/★ ワンボタンで全部作る」。\n").encode('utf-8'))
    print(len(paths), 'entries ->', pkg, os.path.getsize(pkg) // 1024, 'KB;', z, os.path.getsize(z) // 1024, 'KB;', za, os.path.getsize(za) // 1024, 'KB')


if __name__ == '__main__':
    main()
