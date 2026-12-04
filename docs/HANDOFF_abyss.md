# 引き継ぎ：大縦穴（アビス）の地形

PC 上の Claude Code が、クラウドのセッションの続きを正確に引き継ぐためのメモ。

## 最初にやること（PC の Claude Code が自動で）

1. このリポジトリ `sigenmai/wadoPTR` のブランチ `claude/determined-cray-onkn4h` を取り込む。
   - PC の Unity プロジェクトがこのリポジトリの clone でなければ、clone してから Unity で開く。
   - これまでの配布は `python3 tools/package/make_unitypackage.py <出力>` で作る `BlockWorld_Assets.zip` だった。
2. Unity でプロジェクトを開き、コンパイルエラーが無いことを確かめる。

## 決まっていること（ユーザーの指示）

- 返答は日本語。説明は短く。見た目は自分で描画して確かめる。品質を下げない。
- メイドインアビスの構造（層ごとの生態系、上りの負担）だけを借りる。名前・見た目・中身はすべてオリジナル。
- 縦穴は固定で 1 つ。毎回作り直さない。
- 縦穴のどこへでも行けるようにする（坂だけでなく棚・塔・洞窟・底も）。詰みは無し。
- 見た目の目標：苔むした煉瓦の峡谷、アーチ、段々の壁と滝、霞と光の筋。単調な箱にしない。ブロックの流れを作る。
- 試作の円形縦穴（`tools/abyss/shaft.py` の画像）は「いい感じ」と承認済み。

## 今ある物

| 物 | 場所 | 状態 |
|---|---|---|
| 縦穴の形の式（壁・段・棚・らせんの坂・坂の上の頭上空間・洞窟） | `Assets/BlockWorld/Scripts/Logic/AbyssGen.cs` | 済み。坂が上から下まで歩けるテストあり |
| 遠景（4×4 にまとめた粗い壁）を焼く | `Assets/BlockWorld/Editor/Abyss/AbyssLodCore.cs`、`AbyssLodBake.cs`。メニュー「BlockWorld/Abyss/Bake Far Walls」 | 済み。Unity での実行は未確認 |
| シーンに置く | メニュー「BlockWorld/Abyss/Place In Scene」 | 済み。Unity での実行は未確認 |
| 近くの地形をその場で作る | `Assets/BlockWorld/Scripts/Game/AbyssWorld.cs` | 動くが、Udon では重すぎる見込み（下を参照） |
| テクスチャ読み出しの確かめ | `Assets/BlockWorld/Scripts/Test/TexReadProbe.cs` | 未実行 |
| 景色の試作（Python + three.js で描画） | `tools/abyss/`（`tex.py`、`vista.py`、`shaft.py`、`mesh.py`、`render.html`、`render.js`、`weigh.py`） | 済み |
| 層の生態系の設計 | `docs/abyss_ecology.md` | 済み |

## 測った数字

- 区画（16³）1 つの生成：C# で約 0.5ms。Udon は数百倍遅いので、その場で作ると 1 区画で 0.1〜0.5 秒止まる。
- 遠景の粗い壁：全体で約 120 万面（同じ向き・同じ色の面はまとめた後）。
- 縦穴全体の中身を「空気か岩か」だけ詰めた大きさ：壁の奥 160 まで約 160MB、表面から 40 まで約 56MB。

## 次にやること（順番）

1. **Udon でテクスチャを読めるか確かめる。**
   - 読み書き可・圧縮なし（RGBA32）のテクスチャを作り、`TexReadProbe` に入れて ClientSim で再生する。
   - Console の `[TexReadProbe]` の行で、読めたかとかかった時間を見る。
2. **読めたら：縦穴の中身を前もって作る。**
   - 範囲は壁の表面から 40 まで。エディタで 1 回作り、テクスチャに詰めて保存する。
   - 鉱石と床の色は保存しない。その場で計算しても軽い。
3. **`AbyssWorld` を作り替える。**
   - その場で形を計算するのをやめ、詰めた中身を読んで面だけを作る。
   - 表面から 40 より奥の洞窟は、入った時に少しずつ作る（1 区画を高さで分けて、1 フレームで止まらないように）。
4. **Unity で実際に動かす。**
   - 坂を降りて、重さ（フレームの時間）と見た目を確かめる。
5. **近くの地形の飾りを入れる。**
   - 苔・ツタ・木・滝・廃墟の煉瓦。今は `tools/abyss/shaft.py` の試作の中にしかない。
6. **すべての場所に行けることを確かめる。**
   - 坂から外れた棚・塔・洞窟へ行く手段（登る、ロープ、跳ぶ、洞窟どうしをつなぐ）と、それを確かめるテストを作る。

## テストとコンパイル確認（リポジトリの中で）

```
cd tests/BlockWorld.Tests && dotnet test
cd tests/UdonCompileCheck && dotnet build
cd tests/EditorCompileCheck && dotnet build
```

- 遠景の確かめ画像：`ABYSS_LOD_DUMP=<フォルダ> dotnet test --filter AbyssLod` で書き出し、`tools/abyss/render.js` で描く。
- データ量の見積もり：`ABYSS_SIZE=1 dotnet test --filter AbyssDataSize`。

## コミットの決まり

- ブランチ `claude/determined-cray-onkn4h` に積む。PR は作らない。
- コミットメッセージにモデルの名前を書かない。
- コミットの末尾：

```
Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_011Hzhfkf5pC5mq3HdJXCERL
```
