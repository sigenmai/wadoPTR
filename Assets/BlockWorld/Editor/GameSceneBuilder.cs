using System.Collections.Generic;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// メニュー「BlockWorld/ゲームのシーンを作る」：最初に遊べる版のシーン Assets/Scenes/BlockWorld_Game.unity。
    ///   拠点（LobbyBuilder と同じ）＋ 拠点の下の深い所に鉱山（区画 128 個、Udon が実行時に作る）＋ 動く仕組み：
    ///   PlayerState（持ち物・保存）・PlayerMiner（掘る）・RunController（1 回の潜り）・MineWorld（鉱山）・Hud（頭について来る表示）・
    ///   拠点の窓口（売る・預ける・ツルハシ・バックパック）・鉱山の入口の帰りのトロッコ・頭のランプ。
    /// 出動トロッコ（DepartureTrain）が出発すると鉱山を作り始め、着くと鉱山の入口へ。時間内に帰りのトロッコで拠点へ戻る。
    /// </summary>
    public static class GameSceneBuilder
    {
        public const string SCENE_PATH = "Assets/Scenes/BlockWorld_Game.unity";
        static readonly Vector3 MINE_ORIGIN = new Vector3(-MineGen.SX / 2f, -260f, -MineGen.SZ / 2f);   // 鉱山のブロック (0,0,0) の角（拠点のずっと下）

        [MenuItem("BlockWorld/ゲームのシーンを作る（最初に遊べる版）")]
        public static void Build()
        {
            GameObject lobby = LobbyBuilder.BuildAt(SCENE_PATH);
            if (lobby == null) return;
            var d = LobbyBuilder.LoadData();
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var old = GameObject.Find("BlockWorld_Game");
            if (old != null) Object.DestroyImmediate(old);
            var game = new GameObject("BlockWorld_Game");

            // ---- 鉱山 ----
            var mineRoot = new GameObject("Mine");
            mineRoot.transform.SetParent(game.transform, false);
            // 確認画像（右手系）と同じ並びにするため、拠点と同じく z を −1 倍（中の座標はブロックのまま）
            mineRoot.transform.position = MINE_ORIGIN + new Vector3(-MineGen.START_R * MineGen.SX, 0f, MineGen.SZ + MineGen.START_R * MineGen.SZ);   // 広い世界：入口の区域が前の鉱山と同じ所に来るように
            mineRoot.transform.localScale = new Vector3(1f, 1f, -1f);
            MeshFilter[] filters; MeshCollider[] colliders;
            PerfTestBuilder.MakeChunks(mineRoot.transform, PerfTestBuilder.EnsureMaterial(), out filters, out colliders, MineWorld.POOL);
            Vector3 entryLocal = new Vector3(MineWorld.EntryGX() + 0.5f, MineGen.ENTRY_FLOOR_Y, MineWorld.EntryGZ() + 0.5f);   // 世界の座標（入口の区域）
            var floor = new GameObject("EntrySafetyFloor");                   // 入口の板の床ができるまで落ちないように
            floor.transform.SetParent(mineRoot.transform, false);
            floor.transform.localPosition = entryLocal + new Vector3(0f, -0.1f, 0f);
            floor.AddComponent<BoxCollider>().size = new Vector3(MineGen.ENTRY_HALF * 2 + 1, 0.2f, MineGen.ENTRY_HALF * 2 + 1);

            var gameObj = new GameObject("GameLogic");
            gameObj.transform.SetParent(game.transform, false);
            var world = UdonSharpUndo.AddComponent<MineWorld>(mineRoot);
            world.chunkFilters = filters; world.chunkColliders = colliders; world.mineRoot = mineRoot.transform;
            world.safetyFloor = floor;
            // 小物のプール（モデルごとに MaxOf 個、最初は隠す。同じモデルはまとめて描く）
            var pool = new List<GameObject>(); var starts = new int[MineDeco.MODELS]; var chests = new List<LootChest>(); var mprops = new List<MineProp>(); var logic = new List<UdonSharp.UdonSharpBehaviour>();
            var poolRoot = new GameObject("PropPool"); poolRoot.transform.SetParent(mineRoot.transform, false);
            for (int m = 0; m < MineDeco.MODELS; m++)
            {
                starts[m] = pool.Count;
                string model = MineDeco.ModelName(m);
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/BlockWorld/Generated/Lobby/Prop_" + model + ".asset");
                var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/BlockWorld/Materials/Props/" + model + ".mat");
                if (mesh == null || mat == null) Debug.LogWarning("[BlockWorld] 鉱山の小物のメッシュか材質がありません：" + model + "（拠点を作る前に props.json に入っているか）");
                if (mat != null) { mat.enableInstancing = true; EditorUtility.SetDirty(mat); }
                for (int k = 0; k < MineDeco.MaxOf(m); k++)
                {
                    var go = new GameObject(model + "_" + k);
                    UdonSharp.UdonSharpBehaviour lg0 = null;
                    go.transform.SetParent(poolRoot.transform, false);
                    if (mesh != null && mat != null) { go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = mat; }
                    if (m == MineDeco.MODEL_LOOT_CHEST)
                    {
                        var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0.4f, 0f); bc.size = new Vector3(1f, 0.8f, 0.8f);
                        var lc = UdonSharpUndo.AddComponent<LootChest>(go);
                        lc.body = go.GetComponent<MeshRenderer>();
                        chests.Add(lc); lg0 = lc;
                    }
                    else if (PropMath.KindOf(m) != PropMath.NONE && mesh != null)
                    {
                        // 使える小物（PropMath）：形に合わせた当たりと MineProp。層は Interactive（8）：掘る光線（Default）は通り抜ける
                        go.layer = 8;
                        var bc = go.AddComponent<BoxCollider>(); bc.center = mesh.bounds.center; var bs = mesh.bounds.size; bc.size = new Vector3(Mathf.Max(bs.x, 0.3f), Mathf.Max(bs.y, 0.3f), Mathf.Max(bs.z, 0.3f));
                        bool small = m == MineDeco.MODEL_MUSHROOM_SMALL || m == MineDeco.MODEL_MUSHROOM_BIG || m == MineDeco.MODEL_BEDROLL || m == MineDeco.MODEL_COCOON
                                     || PropMath.KindOf(m) == PropMath.CRYSTAL;
                        bc.isTrigger = small;   // 小さい物は通り抜けられる（Use はできる）
                        var mp = UdonSharpUndo.AddComponent<MineProp>(go);
                        mp.model = m;
                        if (m == MineDeco.MODEL_BRAZIER)
                        {
                            var lg = new GameObject("Fire"); lg.transform.SetParent(go.transform, false); lg.transform.localPosition = new Vector3(0f, mesh.bounds.max.y + 0.2f, 0f);
                            var li = lg.AddComponent<Light>(); li.type = LightType.Point; li.range = 12f; li.intensity = 1.6f; li.color = new Color(1f, 0.62f, 0.3f); li.shadows = LightShadows.None; li.enabled = false;
                            mp.fireLight = li;
                        }
                        mprops.Add(mp); lg0 = mp;
                    }
                    go.SetActive(false);
                    pool.Add(go); logic.Add(lg0);
                }
            }
            world.propPool = pool.ToArray(); world.poolStart = starts; world.propLogic = logic.ToArray();

            // ---- HUD（頭について来る 4 つの文字）----
            var hudRoot = new GameObject("HudRoot");
            hudRoot.transform.SetParent(game.transform, false);
            var hud = UdonSharpUndo.AddComponent<Hud>(gameObj);
            hud.root = hudRoot.transform;
            // ダンジョンズ風の HUD（体力の玉・道具のスロット・札・帯・垂れ幕。tools/ui/gen_hud.py の配置どおり）
            HudBuilder.Build(hudRoot.transform, hud, (p, n, lp, size) => Text(p, n, lp, size));
            // ダメージのとき一瞬見える赤い板
            var flash = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flash.name = "DamageFlash"; Object.DestroyImmediate(flash.GetComponent<MeshCollider>());
            flash.transform.SetParent(hudRoot.transform, false);
            flash.transform.localPosition = new Vector3(0f, 0f, 0.05f); flash.transform.localScale = new Vector3(3f, 2f, 1f);
            var fm = new Material(BWEditorUtil.Sh("BlockWorld/HudSprite")); fm.color = new Color(0.9f, 0.08f, 0.05f, 0.28f); fm.mainTexture = Texture2D.whiteTexture; fm.renderQueue = 4030;
            BWEditorUtil.Folder("Assets/BlockWorld/Materials");
            AssetDatabase.CreateAsset(fm, "Assets/BlockWorld/Materials/DamageFlash.mat");
            var fr = flash.GetComponent<MeshRenderer>(); fr.sharedMaterial = fm; fr.enabled = false;
            hud.flashQuad = fr;
            // 音（耳もと）
            hud.ui = Audio(hudRoot.transform, null, false, 0f, 0.7f);
            hud.oreClip = Clip("ore_get"); hud.coinClip = Clip("coin"); hud.levelClip = Clip("level_up"); hud.hurtClip = Clip("hurt"); hud.clickClip = Clip("click");

            var state = UdonSharpUndo.AddComponent<PlayerState>(gameObj); state.hud = hud;
            var run = UdonSharpUndo.AddComponent<RunController>(gameObj);
            var miner = UdonSharpUndo.AddComponent<PlayerMiner>(gameObj);

            // 掘っているブロックの枠（当たり判定なし、半透明）
            var hl = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hl.name = "MiningHighlight";
            Object.DestroyImmediate(hl.GetComponent<BoxCollider>());
            hl.transform.SetParent(game.transform, false);
            var hm = new Material(BWEditorUtil.Sh("Sprites/Default")); hm.color = new Color(1f, 0.95f, 0.7f, 0.18f);
            AssetDatabase.CreateAsset(hm, "Assets/BlockWorld/Materials/MiningHighlight.mat");
            hl.GetComponent<MeshRenderer>().sharedMaterial = hm;
            hl.SetActive(false);

            // 頭のランプ（鉱山の中だけ点く）
            var lampGo = new GameObject("HeadLamp");
            lampGo.transform.SetParent(game.transform, false);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point; lamp.range = 14f; lamp.intensity = 1.4f; lamp.color = new Color(1f, 0.86f, 0.66f); lamp.shadows = LightShadows.None;
            lampGo.SetActive(false);

            // ---- つなぐ ----
            var train = Object.FindObjectOfType<DepartureTrain>();
            var spawn = GameObject.Find("Spawn");
            run.train = train; run.world = world; run.state = state; run.hud = hud; run.headLamp = lampGo.transform;
            run.lobbySpawn = spawn != null ? spawn.transform : null;
            miner.world = world; miner.state = state; miner.run = run; miner.hud = hud; miner.highlight = hl.transform;
            miner.digSource = Audio(game.transform, null, false, 1f, 0.8f); miner.digSource.gameObject.name = "DigSound";
            miner.digClip = Clip("dig_hit"); miner.breakClip = Clip("block_break");
            miner.whooshClip = Clip("whoosh"); miner.clankClip = Clip("clink"); miner.oreCrackClip = Clip("ore_crack");
            miner.chips = Burst(game.transform, "DigChips", new Color(0.55f, 0.5f, 0.45f, 1f), 0.035f, 0.07f, 2.4f, 1.6f, 0.7f, 200);
            miner.sparks = Burst(game.transform, "OreSparks", new Color(1f, 0.85f, 0.35f, 1f), 0.02f, 0.045f, 3.2f, 0.6f, 0.9f, 150);
            HeldTool(game.transform, miner);
            // 金のコウモリ（まれに出て逃げる。叩けば金鉱石）
            var batGo = new GameObject("GoldBat"); batGo.transform.SetParent(game.transform, false);
            var bat = UdonSharpUndo.AddComponent<GoldBat>(batGo);
            var batModel = WorkshopBuilder.Prop(batGo.transform, "gold_bat", "Model"); batModel.transform.localScale = Vector3.one * 0.6f;
            var bl = new GameObject("Glow"); bl.transform.SetParent(batModel.transform, false);
            var bli = bl.AddComponent<Light>(); bli.type = LightType.Point; bli.range = 4f; bli.intensity = 1.2f; bli.color = new Color(1f, 0.8f, 0.3f); bli.shadows = LightShadows.None;
            bat.model = batModel.transform; bat.run = run; bat.world = world; bat.hud = hud;
            bat.squeak = Audio(batGo.transform, "clink", false, 1f, 0.9f);
            miner.bat = bat;
            // 足音は鳴らさない（オーナーの判断）
            run.caveLoop = Audio(hudRoot.transform, "cave_loop", true, 0f, 0.35f);
            if (train != null)
            {
                train.bell = Audio(train.train, "bell", false, 1f, 0.9f);
                train.rumble = Audio(train.train, "rumble_loop", true, 1f, 0.7f);
            }
            // 敵とハンター（持ち主が動きを決めて同期する。部品ごとのモデルは EnemyBuilder）
            var enemyGo = new GameObject("EnemyManager");
            enemyGo.transform.SetParent(game.transform, false);
            var enemies = UdonSharpUndo.AddComponent<EnemyManager>(enemyGo);
            EnemyBuilder.Build(enemies, mineRoot.transform);
            enemies.world = world; enemies.run = run; enemies.state = state; enemies.hud = hud; enemies.train = train;
            enemies.roar = Audio(hudRoot.transform, "nushi_roar", false, 0f, 1f);
            enemies.hum = Audio(hudRoot.transform, "nushi_hum_loop", true, 0f, 0.6f);
            enemies.hitSound = Audio(game.transform, "hit_enemy", false, 1f, 0.9f); enemies.dieClip = Clip("enemy_die"); enemies.whiffClip = Clip("whoosh");
            run.enemies = enemies; miner.enemies = enemies;
            UdonSharpEditorUtility.CopyProxyToUdon(enemies); EditorUtility.SetDirty(enemies);
            // 道具（鉱山で置く物）・工房（道具棚・モジュール）・背中のバックパック
            var gadgets = WorkshopBuilder.BuildGadgets(game.transform, world, state, run, enemies, hud);
            run.gadgets = gadgets; miner.gadgets = gadgets;
            enemies.gadgets = gadgets; UdonSharpEditorUtility.CopyProxyToUdon(enemies); EditorUtility.SetDirty(enemies);
            // 崩れる柱（音・土ぼこり）と、協力の合図
            world.run = run; world.hud = hud;
            world.collapseSound = Audio(game.transform, "collapse", false, 1f, 1f); world.collapseSound.maxDistance = 45f;
            world.dust = Burst(game.transform, "CollapseDust", new Color(0.5f, 0.46f, 0.4f, 1f), 0.08f, 0.22f, 2.5f, 0.8f, 1.6f, 400);
            UdonSharpEditorUtility.CopyProxyToUdon(world); EditorUtility.SetDirty(world);
            gadgets.pingSound = Audio(gadgets.transform, "knock", false, 1f, 1f); gadgets.pingSound.maxDistance = 60f;
            gadgets.togetherSound = Audio(gadgets.transform, "together", false, 1f, 0.8f);
            bat.gadgets = gadgets; UdonSharpEditorUtility.CopyProxyToUdon(bat); EditorUtility.SetDirty(bat);
            gadgets.useSound = Audio(gadgets.transform, "pad_boing", false, 1f, 0.9f);
            gadgets.blastSound = Audio(gadgets.transform, "blast", false, 1f, 1f);
            foreach (var lc in chests) lc.openSound = Audio(lc.transform, "chest_open", false, 1f, 0.8f);
            // 鉱山の使える小物（木箱・たき火・結晶・祭壇など。PropMath）
            var propSfx = Audio(game.transform, null, false, 1f, 0.9f); propSfx.gameObject.name = "PropSound";
            foreach (var mp in mprops)
            {
                mp.world = world; mp.state = state; mp.run = run; mp.gadgets = gadgets; mp.hud = hud; mp.sfx = propSfx;
                mp.breakClip = Clip("block_break"); mp.restClip = Clip("level_up"); mp.coinClip = Clip("coin"); mp.fireClip = Clip("whoosh");
                Interact(mp, PropMath.Label(mp.model));
                UdonSharpEditorUtility.CopyProxyToUdon(mp); EditorUtility.SetDirty(mp);
            }
            UdonSharpEditorUtility.CopyProxyToUdon(gadgets); EditorUtility.SetDirty(gadgets);
            var wear = WorkshopBuilder.BuildWear(game.transform, state);
            // バックパックを開く（目の前に下ろしてマス目を並べ替える）
            var bag = HudBuilder.BuildBag(game.transform, state, run, gadgets, hud, (p, n, lp, size) => Text(p, n, lp, size), Clip);
            run.bag = bag; miner.bag = bag; gadgets.bag = bag;
            UdonSharpEditorUtility.CopyProxyToUdon(gadgets); EditorUtility.SetDirty(gadgets);
            WorkshopBuilder.BuildWorkshop(lobby.transform, game.transform, state, hud, wear, (p, n, wp, size) =>
            {
                var t = Text(p, n, Vector3.zero, size); t.transform.position = wp; return t;
            });
            bool shopUI = ShopUIBuilder.Load((p, n, lp, size) => Text(p, n, lp, size));   // 店の看板と掲示板の板の絵
            WorkshopBuilder.BuildBoards(lobby.transform, game.transform, d, state, hud, (p, n, wp, size) =>
            {
                var t = Text(p, n, Vector3.zero, size); t.transform.position = wp; return t;
            });
            TownBuilder.Build(lobby.transform, game.transform, d, state, hud);   // いす・ベッドに座る、人・本棚・かかしに話しかける
            TavernBuilder.Build(lobby.transform, game.transform, hud, Clip, (p, n, wp, size) =>
            {
                var t = Text(p, n, Vector3.zero, size); t.transform.position = wp; return t;
            });
            foreach (var lc in chests)
            {
                lc.world = world; lc.state = state; lc.hud = hud; lc.train = train;
                Interact(lc, "宝箱を開ける"); EditorUtility.SetDirty(lc);
            }
            if (train != null)
            {
                train.onArrive = run; train.onArriveEvent = "OnTrainArrived"; train.arrival = null;   // 鉱山の入口へは RunController が送る
                train.player = state; train.world = world;
                UdonSharpEditorUtility.CopyProxyToUdon(train); EditorUtility.SetDirty(train);
            }

            // ---- 拠点の窓口（専用モデルの前に、Use で話しかける見えない箱）と、店ごとの看板 ----
            uiParent = game.transform; uiTrain = train; uiOn = shopUI; uiBag = bag;
            Counter(lobby.transform, d, "market_stall", 1.4f, 1.1f, ShopCounter.SELL, "売る", state, run, hud, new Vector3(4f, 1.4f, 0.8f));
            Counter(lobby.transform, d, "warehouse_stall", 1.6f, 1.1f, ShopCounter.DEPOSIT, "倉庫", state, run, hud, new Vector3(3f, 1.4f, 0.8f));
            Counter(lobby.transform, d, "smith_stall", 1.6f, 1.1f, ShopCounter.PICKAXE, "ツルハシを鍛える", state, run, hud, new Vector3(1.7f, 1.4f, 0.8f), -0.9f);
            Counter(lobby.transform, d, "smith_stall", 1.6f, 1.1f, ShopCounter.WEAPON, "剣を鍛える", state, run, hud, new Vector3(1.7f, 1.4f, 0.8f), 0.9f);
            Counter(lobby.transform, d, "workshop_bench", 1.6f, 1.1f, ShopCounter.BACKPACK, "バックパックを広げる", state, run, hud, new Vector3(3f, 1.4f, 0.8f));

            // ---- 鉱山の入口の帰りのトロッコ ----
            var back = new GameObject("ReturnCart");
            back.transform.SetParent(mineRoot.transform, false);
            back.transform.localPosition = entryLocal + new Vector3(-3.0f, 0f, 1.0f);   // 部屋の横（+z の出口は大階段の入口なのでふさがない）
            back.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            MeshFromProp(back, "minecart_gold");
            back.AddComponent<BoxCollider>().size = new Vector3(1.2f, 1.2f, 1.6f);
            var rc = UdonSharpUndo.AddComponent<ShopCounter>(back);
            rc.mode = ShopCounter.RETURN; rc.state = state; rc.run = run; rc.hud = hud;
            Interact(rc, "帰りのトロッコ");
            run.returnCart = back.transform;
            run.cartSmoke = Burst(mineRoot.transform, "CartSmoke", new Color(0.35f, 0.33f, 0.32f, 0.8f), 0.25f, 0.6f, 1.2f, -0.05f, 2.2f, 80);
            run.cartSparks = Burst(mineRoot.transform, "CartSparks", new Color(1f, 0.7f, 0.25f, 1f), 0.03f, 0.07f, 3.5f, 1.2f, 0.6f, 60);
            run.escapeSting = Audio(hudRoot.transform, "nushi_roar", false, 0f, 0.7f);
            if (shopUI)
            {
                // 帰りのトロッコの上に看板（鉱山の入口のほうへ向ける）
                Vector3 cartW = back.transform.position, entryW = mineRoot.transform.TransformPoint(entryLocal);
                Vector3 toEntry = entryW - cartW; toEntry.y = 0f;
                if (toEntry.sqrMagnitude < 0.01f) toEntry = back.transform.forward;
                ShopUIBuilder.Build(game.transform, "RETURN", ShopCounter.RETURN, cartW + Vector3.up * 1.9f,
                                    Quaternion.LookRotation(-toEntry.normalized) * Quaternion.Euler(10f, 0f, 0f), rc, state, run, train);
                // 道具棚の上に黒板
                ShopUIBuilder.Build(game.transform, "GADGETS", ShopUI.GADGETS, lobby.transform.TransformPoint(WorkshopBuilder.RACK + new Vector3(-0.05f, 3.25f, 0f)),
                                    Quaternion.LookRotation(Vector3.left), null, state, run, train);
                ShopUIBuilder.Finish();
            }

            foreach (var b in new UdonSharpBehaviour[] { world, hud, state, run, miner, rc })
            { UdonSharpEditorUtility.CopyProxyToUdon(b); EditorUtility.SetDirty(b); }

            // 落ちたら拠点へ戻る高さ：鉱山（拠点の 260m 下）より下に。拠点の -20 のままだと、鉱山へ送った瞬間に「落ちた」と見なされて拠点へ戻される
            foreach (var desc in Object.FindObjectsOfType<VRC.SDK3.Components.VRCSceneDescriptor>(true))
            { desc.RespawnHeightY = MINE_ORIGIN.y - 60f; EditorUtility.SetDirty(desc); }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, SCENE_PATH);
            Debug.Log("[BlockWorld] ゲームのシーンを作りました：" + SCENE_PATH + "。光を焼いてから（Lighting の Generate Lighting）Build & Test で。");
        }

        static TMPro.TextMeshPro Text(Transform parent, string name, Vector3 lp, float size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lp;
            var t = go.AddComponent<TMPro.TextMeshPro>();
            var font = BWFont.Font(); if (font != null) t.font = font;
            t.fontSize = size; t.alignment = TMPro.TextAlignmentOptions.Center;
            t.rectTransform.sizeDelta = new Vector2(1.6f, 0.3f);
            t.text = "";
            return t;
        }

        /// <summary>専用モデル model の最初の置き場所の前（その向きの前へ front ブロック）に、Use で話しかける箱を置く。</summary>
        static void Counter(Transform lobbyRoot, LobbyBuilder.LData d, string model, float front, float height, int mode, string label,
                            PlayerState state, RunController run, Hud hud, Vector3 size)
        {
            Counter(lobbyRoot, d, model, front, height, mode, label, state, run, hud, size, 0f);
        }

        /// <summary>side：窓口の右（モデルの +X）へずらす量（1 つの店に窓口を 2 つ並べる）。</summary>
        static void Counter(Transform lobbyRoot, LobbyBuilder.LData d, string model, float front, float height, int mode, string label,
                            PlayerState state, RunController run, Hud hud, Vector3 size, float side)
        {
            if (d == null || d.propInstances == null) return;
            foreach (var pi in d.propInstances)
            {
                if (pi.model != model) continue;
                // 前（モデルの -Z）を rot 回だけ (x, z) → (z, −x) で回す（gen_lobby.py の rot_xz と同じ）
                float fx = 0f, fz = -1f;
                for (int k = 0; k < pi.rot % 4; k++) { float t = fx; fx = fz; fz = -t; }
                var go = new GameObject("Counter_" + model);
                go.transform.SetParent(lobbyRoot, false);
                go.transform.localPosition = new Vector3(pi.pos[0] + fx * front - fz * side, pi.pos[1] + height, pi.pos[2] + fz * front + fx * side);
                go.name = "Counter_" + model + "_" + mode;
                go.transform.localRotation = Quaternion.Euler(0f, 90f * pi.rot, 0f);
                go.AddComponent<BoxCollider>().size = size;
                var c = UdonSharpUndo.AddComponent<ShopCounter>(go);
                c.mode = mode; c.state = state; c.run = run; c.hud = hud; c.bag = mode == ShopCounter.DEPOSIT ? uiBag : null;
                if (mode == ShopCounter.WEAPON && !uiOn)   // 看板があれば次の剣は看板に描く
                {
                    // 窓口の上に、次に買える剣を立てて飾る（くるくる回る）
                    c.displays = new GameObject[WeaponMath.TIERS];
                    for (int t = 1; t < WeaponMath.TIERS; t++)
                    {
                        var sw = new GameObject("NextSword_" + t);
                        sw.transform.SetParent(go.transform, false);
                        sw.transform.localPosition = new Vector3(0f, 0.9f, 0f); sw.transform.localScale = Vector3.one * 1.6f;
                        MeshFromProp(sw, WeaponMath.ModelName(t));
                        sw.SetActive(false);
                        c.displays[t] = sw;
                    }
                }
                Interact(c, label);
                UdonSharpEditorUtility.CopyProxyToUdon(c); EditorUtility.SetDirty(c);
                if (uiOn)
                {
                    // 窓口の上（頭の少し上）に店の看板。手前へ向けて、上を少し奥へ倒す
                    Vector3 fdir = lobbyRoot.TransformVector(new Vector3(fx, 0f, fz)); fdir.y = 0f; fdir = fdir.normalized;   // TransformDirection は根の z の −1 倍を無視する（看板が裏を向いた）
                    Vector3 wp = go.transform.position + Vector3.up * (2.65f - height) - fdir * 0.1f;
                    string key = mode == ShopCounter.SELL ? "SELL" : mode == ShopCounter.DEPOSIT ? "DEPOSIT" : mode == ShopCounter.PICKAXE ? "PICKAXE"
                               : mode == ShopCounter.WEAPON ? "WEAPON" : "BACKPACK";
                    ShopUIBuilder.Build(uiParent, key, mode, wp, Quaternion.LookRotation(-fdir) * Quaternion.Euler(12f, 0f, 0f), c, state, run, uiTrain);
                }
                return;
            }
        }

        /// <summary>
        /// 手に持つツルハシと剣（自分の手元だけ。PlayerMiner が手か目の前に置いて振る）。
        /// 根が握る所。ツルハシは頭の先が前（根の +Z）、柄が上（+Y）。ドリルは先を前へ寝かせる。
        /// </summary>
        static void HeldTool(Transform game, PlayerMiner miner)
        {
            var root = new GameObject("HeldTool"); root.transform.SetParent(game, false);
            miner.toolRoot = root.transform;
            miner.pickModels = new GameObject[PickaxeMath.TIERS];
            for (int t = 0; t < PickaxeMath.TIERS; t++)
            {
                var m = WorkshopBuilder.Prop(root.transform, "pickaxe_" + t, "Pick_" + t);
                bool drill = PickaxeMath.IsDrill(t) || PickaxeMath.IsLaser(t);
                const float S = 0.2f;   // 4 ブロックの大きさのモデル → 80cm
                m.transform.localScale = Vector3.one * S;
                m.transform.localRotation = drill ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.Euler(0f, 90f, 0f);   // 頭（モデルの -X）を前へ／ドリルは先（+Y）を前へ
                m.transform.localPosition = drill ? new Vector3(0f, 0f, -0.1f) : new Vector3(0f, -0.6f * S, 0f);
                foreach (var c in m.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                m.SetActive(false);
                miner.pickModels[t] = m;
            }
            // 採掘レーザーの光（ピンク、自分の手元だけ）
            var beam = new GameObject("LaserBeam"); beam.transform.SetParent(game, false);
            var lr = beam.AddComponent<LineRenderer>();
            lr.positionCount = 2; lr.useWorldSpace = true; lr.widthMultiplier = 0.04f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
            var bm = new Material(BWEditorUtil.Sh("Sprites/Default")); bm.color = new Color(1f, 0.35f, 0.85f, 0.9f);
            AssetDatabase.CreateAsset(bm, "Assets/BlockWorld/Generated/laser_beam.mat");
            lr.sharedMaterial = bm; lr.enabled = false;
            miner.laserBeam = lr;
            miner.swordModels = new GameObject[WeaponMath.TIERS];
            for (int t = 1; t < WeaponMath.TIERS; t++)
            {
                var m = WorkshopBuilder.Prop(root.transform, WeaponMath.ModelName(t), "Sword_" + t);
                const float S = 0.36f;
                m.transform.localScale = Vector3.one * S;
                m.transform.localPosition = new Vector3(0f, -0.22f * S, 0f);
                foreach (var c in m.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                m.SetActive(false);
                miner.swordModels[t] = m;
            }
            root.SetActive(false);
        }

        /// <summary>叩いた所で一度に出す粒（Emit で出す。止めておく）。</summary>
        static ParticleSystem Burst(Transform parent, string name, Color col, float sizeMin, float sizeMax, float speed, float gravity, float life, int max)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = false; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life); main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax); main.startColor = col; main.gravityModifier = gravity; main.maxParticles = max;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.08f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (r != null) r.sharedMaterial = BWEditorUtil.ParticleMat();
            ps.Stop();
            return ps;
        }

        static Transform uiParent;
        static DepartureTrain uiTrain;
        static BackpackView uiBag;
        static bool uiOn;

        static void Interact(UdonSharpBehaviour b, string text)
        {
            UdonSharpEditorUtility.CopyProxyToUdon(b);
            var ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(b);
            if (ub != null) ub.interactText = text;
        }

        static AudioClip Clip(string name)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/BlockWorld/Audio/" + name + ".wav");
            if (c == null) Debug.LogWarning("[BlockWorld] 音がありません：" + name + "（python3 tools/sound/gen_sounds.py Assets/BlockWorld/Audio）");
            return c;
        }

        /// <summary>音の出口。spatial 0 = 耳もと（2D）、1 = その場所から（3D、20m で消える）。</summary>
        static AudioSource Audio(Transform parent, string clip, bool loop, float spatial, float volume)
        {
            var go = new GameObject(clip != null ? "Sound_" + clip : "Sound");
            go.transform.SetParent(parent, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false; a.loop = loop; a.spatialBlend = spatial; a.volume = volume;
            a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 1f; a.maxDistance = 20f;
            if (clip != null) a.clip = Clip(clip);
            return a;
        }

        static void MeshFromProp(GameObject go, string model)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/BlockWorld/Generated/Lobby/Prop_" + model + ".asset");
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/BlockWorld/Materials/Props/" + model + ".mat");
            if (mesh == null || mat == null) return;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }
    }
}
