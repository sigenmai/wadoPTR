# 鉱山ワールド：拠点（地下の鍛冶の都）

設計書「7. ロビー（拠点）」の初版です。場所ごとの確認画像は [docs/preview/blockworld/lobby/](preview/blockworld/lobby/)（一覧は `contact.jpg`）。

> Unity ではまだ一度も組み立てていません。エラーが出たら Console の赤い行を送ってください。

## つくり
大きな洞窟（80×62×64 ブロック、1 ブロック = 1m）の 1 階建て（床の高さ 4）。柱の並ぶ広間のまわりに施設を置く。

| 場所 | 施設 |
|---|---|
| 手前の真ん中 | 出動口（トロッコの坑道・3 両の出動トロッコと乗り場・出動ランクの台）。両わきに溶岩の炉 |
| 広場 | たき火と、番人の石像 2 体 |
| 左の手前 | 工房（作業台・道具棚・モジュールの棚と取り付け台・バックパックの台） |
| 左の奥 | 鍛冶屋（ツルハシと剣の強化）・わら人形 |
| 奥の壁 | 買い取り所・相場の掲示板・稼ぎのランキング |
| 右の壁 | 救護所・依頼の掲示板（施設の強化） |
| 右の手前 | 倉庫 |
| 右奥の角 | 酒場：奥の壁に酒の棚、カウンターと注ぎ口、バーテンダー、高い椅子、樽のテーブル、食卓、入口の吊り看板（ジョッキの絵）、板張りの床 |

- 天井の真ん中に地上への穴（光が差し込む）。天井から広間へ鎖とランタン
- スポーンは広間の手前（出動口の方を向く）

## 専用モデル（屋台・店員・石像・小物）
家具や屋台は 1 マスのブロックではなく、物ごとの専用モデル（Blockbench の .bbmodel ＋ 専用のテクスチャ）。
`Assets/BlockWorld/Models/Props/`（44 種）、確認画像は [docs/preview/blockworld/props/](preview/blockworld/props/)。作り方は `tools/props/`：

- `kit.py`：部品ごとに、面の大きさに合わせて専用のドット絵を描く（木目の向き・明るい上の縁・暗い継ぎ目、ガラス・炎・結晶は光る）
- `models.py`：モデル。ルールは 6 つ（1/16 単位で輪郭を崩す／家具に物を載せる 大・中・小／部品ごとの専用の絵／土台 1〜2 色 ＋ 施設の差し色／意味の分かる物を大げさに／主役 ＋ 小物の場面）
- 施設の差し色：工房 青・救護所 赤・買い取り所 金・依頼 緑・鍛冶屋 橙・倉庫とランキング 紫。屋台の上に光るマーク、天井から施設の旗

| 場所 | 主役 | まわり |
|---|---|---|
| 買い取り所 | 屋台（金の日よけ・鉱石の箱・はかり・金貨・店員） | 敷物、木箱、袋、トロッコ |
| 相場の掲示板 | 金の枠の黒板（相場のグラフと上がり下がりの矢印） | ろうそく、仕切り壁 |
| ランキング | 1・2・3 位の台とトロフィー、王冠の旗 | 仕切り壁 |
| 倉庫 | 棚の屋台（木箱・樽・袋・宝箱）と帳簿の机・店員 | 敷物、木箱、袋 |
| 工房 | 作業台（穴あき板の工具・図面・バイス・工具箱）、バックパックの見本（光るモジュール） | 技師、本棚、工具の台、敷物 |
| 救護所 | 寝台 2 つ、薬棚（光る薬びん）、救急箱の台 | 看護役、薬の箱、敷物 |
| 依頼の掲示板 | 屋根つきの掲示板（絵つきの依頼の紙）と光る「！」 | 案内役（ランプの兜）、机と地図、本棚 |
| たまり場 | たき火と丸太の腰かけ | 食卓（マグ・パン）、本棚、樽 |
| 番人の石像 | ひげ・光る目・兜・金槌の坑夫の像（約 7 ブロック）×2 | 奥の門 |
| 鍛冶屋 | 屋台（橙の日よけ・ツルハシ 5 段階の掛け台・金床・インゴット・砥石・炭の樽）と鍛冶屋 | 工具の台、袋、樽 |
| 出動口 | 行き先の看板、出動ランクの台（★1〜★5 の光る宝石とレバー） | 鉱石のトロッコ、街灯 |
| 練習場 | わら人形と的の看板 | 鉱石の壁 |

## Unity で組み立てる
1. `Assets/BlockWorld` を Unity プロジェクトに入れる（性能テストと同じ）
2. メニュー **BlockWorld/拠点を作る** → `Assets/Scenes/BlockWorld_Lobby.unity` ができる
   - 区画ごとのメッシュと専用モデルのメッシュは `Assets/BlockWorld/Generated/Lobby/`（作り直すたびに消して作る）、専用モデルの材質は `Assets/BlockWorld/Materials/Props/`
3. 光を焼く：Window > Rendering > Lighting → **Generate Lighting**（数分）。光は全部 Baked（溶岩・ランタン・結晶の発光も焼き込みに入る）
4. Build & Test で歩いてみる

## 作り直し方（配置や見た目を変えたとき）
```
python3 tools/blocktex/gen_blocks.py Assets/BlockWorld/Textures            # テクスチャとアトラス（拠点用も）
python3 tools/props/build_props.py Assets/BlockWorld/Models/Props <確認画像のフォルダ>   # 専用モデル
python3 tools/lobby/gen_lobby.py Assets/BlockWorld/Lobby/lobby.json        # 配置
python3 tools/lobby/export_unity.py Assets/BlockWorld/Lobby/lobby.json Assets/BlockWorld/Textures/atlas.json Assets/BlockWorld/Lobby/lobby_unity.json
python3 tools/blockbench/gen_enemies.py Assets/BlockWorld/Models/Enemies <確認画像のフォルダ>    # 敵のモデル
python3 tools/blockbench/export_enemies.py Assets/BlockWorld/Models/Enemies                # 敵を部品ごとのメッシュに（enemies.json）
python3 tools/sound/gen_sounds.py Assets/BlockWorld/Audio                                  # 効果音
# 確認画像（three.js と playwright が要る。three は npm install three@0.160.0）
python3 tools/lobby/mesh_lobby.py Assets/BlockWorld/Lobby/lobby.json Assets/BlockWorld/Textures/atlas.json <作業フォルダ>/lobby
PROPS_DIR=Assets/BlockWorld/Models/Props node tools/lobby/render/render.js <three.min.js> <作業フォルダ>/lobby Assets/BlockWorld/Textures <作業フォルダ>/shots
python3 tools/lobby/label_shots.py Assets/BlockWorld/Lobby/lobby.json <作業フォルダ>/shots docs/preview/blockworld/lobby
```
確認画像は three.js のリアルタイムの光なので、Unity の焼き込みの光とは明るさや色が少しちがいます。

## 店の看板（店ごとの専用 UI）

窓口の上に、店ごとに見た目のちがう看板を出す（近くにいる間だけ 0.5 秒ごとに書き直す。ボタンは窓口と同じ）。

| 店 | 見た目 | 中身 |
|---|---|---|
| 買い取り所 | 羊皮紙の帳簿・金のふち | バックパックの鉱石 × 今日の相場（↑↓）・小計・合計・今日のできごと |
| 倉庫 | 木箱の板・鉄の角 | 預ける数・倉庫の棚（10 種の数） |
| 鍛冶屋（ツルハシ／剣） | 黒い鉄・リベット・火の色 | 今 → 次 の絵と性能・要る物（足りる物は緑、足りない物は赤） |
| 工房 | 青い設計図 | 今 → 次 のマス目（増えるマスは緑）・要る物・空にするよう案内 |
| 帰りのトロッコ | さびた鉄・黄と黒の縞 | ノルマの棒・積める鉱石・ボタンが「積む／帰る」 |
| 道具屋の棚 | 黒板 | 12 種の値段・持っている数・工房のレベル |

- 絵：`python3 tools/ui/gen_shop.py Assets/BlockWorld/Textures [確認フォルダ]` → `shop_atlas.png/json`
- 置き場所の確認：`tools/ui/shop_preview.py`（拠点の確認画像に看板を置いて撮る）
- Unity：`ShopUIBuilder`（シーン作りで自動）、`ShopUI`・`ShopButton`（U#）

![店の看板](preview/blockworld/shops/shops.png)
![拠点に置いたところ](preview/blockworld/shops/in_lobby.jpg)
