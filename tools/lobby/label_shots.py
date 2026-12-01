"""確認画像に場所の名前（日本語）を入れ、一覧（contact.png）も作る。
python3 tools/lobby/label_shots.py <lobby.json> <撮った画像のフォルダ> <出力フォルダ>"""
import json, os, sys
from PIL import Image, ImageDraw, ImageFont

FONT = os.path.join(os.path.dirname(__file__), '../../Assets/HorseRace/Fonts/ipag.ttf')

def main():
    lob = json.load(open(sys.argv[1])); src, out = sys.argv[2], sys.argv[3]
    os.makedirs(out, exist_ok=True)
    f = ImageFont.truetype(FONT, 30); fs = ImageFont.truetype(FONT, 18)
    thumbs = []
    for L in lob['locations']:
        p = os.path.join(src, L['name'] + '.png')
        if not os.path.exists(p): continue
        im = Image.open(p).convert('RGB')
        d = ImageDraw.Draw(im, 'RGBA')
        d.rectangle([0, 0, im.width, 54], fill=(8, 10, 14, 170))
        d.text((18, 11), L['title'], font=f, fill=(245, 236, 214))
        im.save(os.path.join(out, L['name'] + '.jpg'), quality=90)
        t = im.resize((480, 270)); thumbs.append(t)
    cols = 3; rows = (len(thumbs) + cols - 1) // cols
    sheet = Image.new('RGB', (480 * cols, 270 * rows), (0, 0, 0))
    for i, t in enumerate(thumbs): sheet.paste(t, ((i % cols) * 480, (i // cols) * 270))
    sheet.save(os.path.join(out, 'contact.jpg'), quality=88)

if __name__ == '__main__':
    main()
