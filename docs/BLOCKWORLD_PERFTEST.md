# 鉱山ワールド：性能の試作の動かし方

設計書（[docs/superpowers/specs/2026-12-01-vrc-mine-design.md](superpowers/specs/2026-12-01-vrc-mine-design.md)）の「11. 一番の心配」を確かめるための試作です。
**Udon で毎回ちがう鉱山（128×128×128 ブロック、512 区画（最初は 64×128×64 で測る予定だった））を、エレベーターの 30 秒のうちに作り切れるか**を測ります。

> まだ Unity で一度も動かしていません。コンパイルエラーや動かないところがあったら、Console の赤い行をそのまま送ってください。

## 入っているもの
| パス | 内容 |
|---|---|
| `Assets/BlockWorld/Scripts/Logic/MineGen.cs` | 鉱山のブロックを作る（層・洞窟・部屋・砂利・鉱石）。乱数の種が同じなら全員同じ鉱山 |
| `Assets/BlockWorld/Scripts/Logic/MineMesher.cs` | 区画（16³）の見えている面だけでメッシュを作る |
| `Assets/BlockWorld/Scripts/Runtime/MinePerfTest.cs` | 上の 2 つを 1 フレームに少しずつ動かし、時間を測って看板とログに出す |
| `Assets/BlockWorld/Editor/PerfTestBuilder.cs` | メニュー「BlockWorld/性能テストのシーンを作る」 |
| `Assets/BlockWorld/Shaders/BlockLit.shader` | ブロック用のシェーダー（アトラス × 面の陰、ランプの光、霧） |
| `Assets/BlockWorld/Textures/` | 16x16 のテクスチャとアトラス（128x128、鉱石 8 種と深い層の石 2 種を追加） |
| `tests/BlockWorld.Tests/` | 鉱山と形のテスト（`dotnet test tests/BlockWorld.Tests`） |

## 手順
1. `Assets/BlockWorld` を、ホースレースと同じ Unity プロジェクトにコピーする（日本語フォントはホースレースのものを使うので、`Assets/HorseRace` も入っていること）
2. メニュー **BlockWorld/性能テストのシーンを作る**
   - 1 回目は UdonSharp のプログラムアセットを作ってコンパイルを始めるので、右下の読み込みが止まってから**もう一度**同じメニューを実行
   - `Assets/Scenes/BlockWorld_PerfTest.unity` ができる（今開いているシーンは保存を聞かれる）
3. VRChat SDK の **Build & Test**（できれば PC VR とデスクトップの両方）で入る
   - Unity の Play（ClientSim）でも動くが、Udon の速さは実際の VRChat とちがうので、**数字は Build & Test のものを送ってください**
4. 入ると入口の部屋に立ち、目の前の看板に進み具合が出る。終わると結果が出る
   - 箱を Use すると、新しい乱数の種で測り直す（3 回くらい測ってもらえると助かります）
   - 終わったあと、デスクトップはクリック、VR は右手の引き金で目の前のブロックを掘れる（掘ったときの作り直しの時間が出る）

## 送ってほしいもの
看板の写真か、`output_log`（`%AppData%\..\LocalLow\VRChat\VRChat\output_log_*.txt`）の `[BlockWorld] 結果` の行。特に：
- **全部できるまで（実際の時間）**：30 秒以内なら、このままの作り方で行ける
- **1 区画の平均・最大**：形・メッシュ・当たり判定のどれが重いか
- **掘ったときの作り直し**：数 ms なら気にならない。数十 ms を超えると掘るたびにカクつく
- 歩いてみて、カクつき・見た目のおかしい所（面の抜け・テクスチャのずれ）

## 間に合わなかったときの手（設計書「11.」）
- 1 フレームの予算（`frameBudgetMs`、今は 6 ms）を上げる。エレベーターの中は止まって見えても困らないので 12 ms くらいまでは上げられる
- 区画を 8³ に小さくする／見えている区画から順に作る
- 当たり判定（MeshCollider）が重ければ、近くの区画だけに付ける
- 形の部品をエディタで前もって作っておいて組み合わせる
