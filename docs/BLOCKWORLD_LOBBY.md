# 鉱山ワールド：拠点（地下の鍛冶の都）

設計書「7. ロビー（拠点）」の初版です。場所ごとの確認画像は [docs/preview/blockworld/lobby/](preview/blockworld/lobby/)（一覧は `contact.jpg`）。

> Unity ではまだ一度も組み立てていません。エラーが出たら Console の赤い行を送ってください。

## つくり
大きな洞窟（80×62×64 ブロック、1 ブロック = 1m）の中に、吹き抜けを囲む 3 段の建物。

| 段 | 床の高さ | 場所 |
|---|---|---|
| 上の段 | 28 | 売り場（金・銅・鉄の山とカウンター）、相場の掲示板、稼ぎのランキング（金の枠）、倉庫（木箱・樽・宝箱）、レールとトロッコ |
| 中の段 | 16 | 工房（作業台・棚・金床）、救護所（寝台と赤い天幕）、依頼の掲示板、見張り台（吹き抜けへ張り出す）、番人の石像 2 体と奥の門 |
| 下の段 | 4 | 鍛冶場（溶岩の炉 4 つ・炉・煙突・金床）、出動口（手前の壁のトロッコの坑道と出動ランクの掲示板）、脇の洞穴の練習場 |

- 天井の真ん中に地上への穴（光が差し込む）。天井から吹き抜けへ鎖とランタン
- 下 → 中、中 → 上は吹き抜けのふちに沿った木の階段
- スポーンは下の段の真ん中（出動口の方を向く）

## Unity で組み立てる
1. `Assets/BlockWorld` を Unity プロジェクトに入れる（性能テストと同じ）
2. メニュー **BlockWorld/拠点を作る** → `Assets/Scenes/BlockWorld_Lobby.unity` ができる
   - 区画ごとのメッシュは `Assets/BlockWorld/Generated/Lobby/`（作り直すたびに消して作る）
3. 光を焼く：Window > Rendering > Lighting → **Generate Lighting**（数分）。光は全部 Baked（溶岩・ランタン・結晶の発光も焼き込みに入る）
4. Build & Test で歩いてみる

## 作り直し方（配置や見た目を変えたとき）
```
python3 tools/blocktex/gen_blocks.py Assets/BlockWorld/Textures            # テクスチャとアトラス（拠点用も）
python3 tools/lobby/gen_lobby.py Assets/BlockWorld/Lobby/lobby.json        # 配置
python3 tools/lobby/export_unity.py Assets/BlockWorld/Lobby/lobby.json Assets/BlockWorld/Textures/atlas.json Assets/BlockWorld/Lobby/lobby_unity.json
# 確認画像（three.js と playwright が要る。three は npm install three@0.160.0）
python3 tools/lobby/mesh_lobby.py Assets/BlockWorld/Lobby/lobby.json Assets/BlockWorld/Textures/atlas.json <作業フォルダ>/lobby
node tools/lobby/render/render.js <three.min.js> <作業フォルダ>/lobby Assets/BlockWorld/Textures <作業フォルダ>/shots
python3 tools/lobby/label_shots.py Assets/BlockWorld/Lobby/lobby.json <作業フォルダ>/shots docs/preview/blockworld/lobby
```
確認画像は three.js のリアルタイムの光なので、Unity の焼き込みの光とは明るさや色が少しちがいます。
