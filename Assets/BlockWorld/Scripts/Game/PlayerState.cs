using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Persistence;

namespace BlockWorld
{
    /// <summary>
    /// 自分（ローカルのプレイヤー）の持ち物と成長：お金・ツルハシの段階・バックパックの段階とマス目・倉庫の鉱石。
    /// お金・段階・倉庫は VRChat の Persistence（PlayerData）に保存し、ワールドを出ても残る（キーは "bw." で始まる）。
    /// バックパックの中身は 1 回の潜りの間だけ（死ぬと失う。生還したら持ったまま拠点へ）。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PlayerState : UdonSharpBehaviour
    {
        public Hud hud;

        [System.NonSerialized] public int money;
        [System.NonSerialized] public int tier;            // ツルハシ 0〜11
        [System.NonSerialized] public int packLevel = 1;    // バックパック 1〜6
        [System.NonSerialized] public int[] storage;        // 倉庫の鉱石（ブロックの番号ごとの数）
        [System.NonSerialized] public bool loaded;

        // バックパック：マス目と、入っている物（鉱石）
        [System.NonSerialized] public int[] cells;
        [System.NonSerialized] public int gridW, gridH;
        int[] itemOre;     // 物の番号 → 鉱石（0 = 空き）
        int[] itemCount;   // 重ねた数
        const int MAX_ITEMS = 64;

        const string K_MONEY = "bw.money", K_TIER = "bw.tier", K_PACK = "bw.pack", K_STORE = "bw.store.";

        void Start() { Ensure(); }

        /// <summary>配列を用意する（Start と OnPlayerRestored のどちらが先でもよいように）。</summary>
        void Ensure()
        {
            if (storage != null) return;
            storage = new int[MineGen.BLOCK_TYPES];
            itemOre = new int[MAX_ITEMS]; itemCount = new int[MAX_ITEMS];
            ResizeBackpack();
        }

        public override void OnPlayerRestored(VRCPlayerApi player)
        {
            if (player == null || !player.isLocal) return;
            Ensure();
            int v;
            if (PlayerData.TryGetInt(player, K_MONEY, out v)) money = v;
            if (PlayerData.TryGetInt(player, K_TIER, out v)) tier = Mathf.Clamp(v, 0, PickaxeMath.TIERS - 1);
            if (PlayerData.TryGetInt(player, K_PACK, out v)) packLevel = Mathf.Clamp(v, 1, BackpackMath.LEVELS);
            for (int o = 0; o < MineGen.BLOCK_TYPES; o++)
                if (PlayerData.TryGetInt(player, K_STORE + o, out v)) storage[o] = v;
            loaded = true;
            ResizeBackpack();
        }

        void Save()
        {
            PlayerData.SetInt(K_MONEY, money);
            PlayerData.SetInt(K_TIER, tier);
            PlayerData.SetInt(K_PACK, packLevel);
            for (int o = MineGen.COAL; o <= MineGen.RAINBOW; o++) PlayerData.SetInt(K_STORE + o, storage[o]);
        }

        // ---- バックパック ----
        void ResizeBackpack()
        {
            gridW = BackpackMath.GridW(packLevel); gridH = BackpackMath.GridH(packLevel, false);
            cells = new int[gridW * gridH];
            BackpackMath.Clear(cells);
            for (int i = 0; i < MAX_ITEMS; i++) { itemOre[i] = 0; itemCount[i] = 0; }
        }

        public int UsedCells() { return BackpackMath.UsedCells(cells); }
        public int TotalCells() { return gridW * gridH; }

        /// <summary>鉱石を 1 個入れる。入れば true（重ねられる所があれば重ね、なければ空きのマスへ）。</summary>
        public bool AddOre(int ore)
        {
            int kind = BackpackMath.OreItemKind(ore);
            int stack = BackpackMath.StackMax(kind, ore, false);
            for (int i = 0; i < MAX_ITEMS; i++)
                if (itemOre[i] == ore && itemCount[i] < stack) { itemCount[i]++; return true; }
            int id = -1;
            for (int i = 0; i < MAX_ITEMS; i++) if (itemOre[i] == 0) { id = i; break; }
            if (id < 0) return false;
            int w = BackpackMath.ItemW(kind), h = BackpackMath.ItemH(kind);
            int spot = BackpackMath.FindSpot(cells, gridW, gridH, w, h);
            if (spot < 0) return false;
            bool rot = BackpackMath.SpotRotated(spot, gridW, gridH);
            BackpackMath.Place(cells, gridW, BackpackMath.SpotX(spot, gridW, gridH), BackpackMath.SpotY(spot, gridW, gridH), rot ? h : w, rot ? w : h, id);
            itemOre[id] = ore; itemCount[id] = 1;
            return true;
        }

        /// <summary>バックパックの鉱石の数（種類ごと）を counts に足す。</summary>
        public void CountOres(int[] counts)
        {
            for (int i = 0; i < MAX_ITEMS; i++) if (itemOre[i] != 0) counts[itemOre[i]] += itemCount[i];
        }

        public void ClearBackpack()
        {
            BackpackMath.Clear(cells);
            for (int i = 0; i < MAX_ITEMS; i++) { itemOre[i] = 0; itemCount[i] = 0; }
        }

        /// <summary>重さで走る速さを変える（満杯で −20%）。</summary>
        public void ApplySpeed(float baseWalk, float baseRun)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null) return;
            float f = BackpackMath.SpeedFactor(UsedCells(), TotalCells(), false);
            lp.SetWalkSpeed(baseWalk * f); lp.SetRunSpeed(baseRun * f);
        }

        // ---- 拠点の窓口 ----
        public static int Today()
        {
            System.TimeSpan t = System.DateTime.UtcNow - new System.DateTime(1970, 1, 1, 0, 0, 0, System.DateTimeKind.Utc);
            return MarketMath.DayIndexFromUnix((long)t.TotalSeconds);
        }

        /// <summary>買い取り所：バックパックの鉱石を全部、今日の相場で売る。売上を返す。</summary>
        public int SellAll()
        {
            int day = Today(), sum = 0;
            for (int i = 0; i < MAX_ITEMS; i++)
                if (itemOre[i] != 0) sum += MarketMath.Price(itemOre[i], day) * itemCount[i];
            money += sum;
            ClearBackpack();
            Save();
            return sum;
        }

        /// <summary>倉庫：バックパックの鉱石を全部預ける（強化の材料になる）。預けた数を返す。</summary>
        public int DepositAll()
        {
            int n = 0;
            for (int i = 0; i < MAX_ITEMS; i++)
                if (itemOre[i] != 0) { storage[itemOre[i]] += itemCount[i]; n += itemCount[i]; }
            ClearBackpack();
            Save();
            return n;
        }

        /// <summary>鍛冶屋：次のツルハシに上げる（お金 ＋ 倉庫の鉱石。遺物の要る段階は、遺物を集められるようになるまで止める）。</summary>
        public string TryUpgradePickaxe(int shopLevel)
        {
            int t = tier + 1;
            if (t >= PickaxeMath.TIERS) return "もう一番上のツルハシです";
            if (t > PickaxeMath.MaxTierForShop(shopLevel)) return "道具屋のレベルが足りません";
            if (ArtifactMath.PickaxeReqA(t) != ArtifactMath.NONE) return ArtifactMath.Name(ArtifactMath.PickaxeReqA(t)) + " が要ります（遺物はこれから）";
            int m = PickaxeMath.UpgradeMoney(t), ore = PickaxeMath.UpgradeOre(t), oc = PickaxeMath.UpgradeOreCount(t);
            if (money < m) return "お金が足りません（" + m + "）";
            if (storage[ore] < oc) return "倉庫の " + OreName(ore) + " が足りません（" + storage[ore] + " / " + oc + "）";
            money -= m; storage[ore] -= oc; tier = t;
            Save();
            return "ツルハシを強化しました：" + PickaxeName(t);
        }

        /// <summary>工房：バックパックを次の段階へ（中身を空にしてから）。</summary>
        public string TryUpgradeBackpack()
        {
            int b = packLevel + 1;
            if (b > BackpackMath.LEVELS) return "もう一番大きいバックパックです";
            if (UsedCells() > 0) return "先にバックパックを空にしてください";
            if (ArtifactMath.BackpackReq(b) != ArtifactMath.NONE) return ArtifactMath.Name(ArtifactMath.BackpackReq(b)) + " が要ります（遺物はこれから）";
            int m = BackpackMath.UpgradeMoney(b), ore = BackpackMath.UpgradeOre(b), oc = BackpackMath.UpgradeOreCount(b);
            if (money < m) return "お金が足りません（" + m + "）";
            if (storage[ore] < oc) return "倉庫の " + OreName(ore) + " が足りません（" + storage[ore] + " / " + oc + "）";
            money -= m; storage[ore] -= oc; packLevel = b;
            ResizeBackpack();
            Save();
            return "バックパックが広くなりました：" + gridW + "×" + gridH;
        }

        public static string OreName(int ore)
        {
            switch (ore)
            {
                case MineGen.COAL: return "石炭"; case MineGen.COPPER: return "銅"; case MineGen.IRON: return "鉄"; case MineGen.SILVER: return "銀";
                case MineGen.TEAL: return "青緑の結晶"; case MineGen.GOLD: return "金"; case MineGen.RED: return "赤い結晶"; case MineGen.DIAMOND: return "ダイヤ";
                case MineGen.RAINBOW: return "虹色の宝石";
            }
            return "";
        }

        public static string PickaxeName(int t)
        {
            switch (t)
            {
                case 0: return "木のツルハシ"; case 1: return "銅のツルハシ"; case 2: return "鉄のツルハシ"; case 3: return "金のツルハシ";
                case 4: return "ダイヤのツルハシ"; case 5: return "強化銅のツルハシ"; case 6: return "強化鉄のツルハシ"; case 7: return "強化金のツルハシ";
                case 8: return "強化ダイヤのツルハシ"; case 9: return "鉄のドリル"; case 10: return "金のドリル"; case 11: return "ダイヤのドリル";
            }
            return "";
        }

        public static bool IsOre(int b) { return b >= MineGen.COAL && b <= MineGen.RAINBOW; }
    }
}
