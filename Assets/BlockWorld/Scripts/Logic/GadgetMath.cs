namespace BlockWorld
{
    /// <summary>
    /// 持ち込む道具とモジュールの名前・値段・見た目・効き目の数字（設計書「5. バックパックと持ち物」）。Static only (UdonSharp-safe)。
    /// 物の種類は BackpackMath.ITEM_*、モジュールは BackpackMath.MOD_*。
    ///   ガジェット（フック・ジャンプパッド・ジップライン・はしご）は 1 度買えばずっと持っている（置いて拾えばまた使える）
    ///   消耗品（目印の石・松明・支え木・爆薬・燃料・弁当・煙玉・笛）は 1 回ごとに買う
    /// </summary>
    public class GadgetMath : UdonSharp.UdonSharpBehaviour
    {
        public static string ItemName(int k)
        {
            switch (k)
            {
                case BackpackMath.ITEM_MARKER: return "目印の石"; case BackpackMath.ITEM_HOOK: return "フック"; case BackpackMath.ITEM_JUMPPAD: return "ジャンプパッド";
                case BackpackMath.ITEM_ZIPLINE: return "ジップライン"; case BackpackMath.ITEM_LADDER: return "はしご"; case BackpackMath.ITEM_TORCH: return "松明";
                case BackpackMath.ITEM_SUPPORT: return "支え木"; case BackpackMath.ITEM_BOMB: return "爆薬"; case BackpackMath.ITEM_FUEL: return "ドリルの燃料";
                case BackpackMath.ITEM_FOOD: return "弁当"; case BackpackMath.ITEM_SMOKE: return "煙玉"; case BackpackMath.ITEM_WHISTLE: return "帰還の笛";
                case BackpackMath.ITEM_PART_WOOD: return "木の部材"; case BackpackMath.ITEM_PART_POWDER: return "火薬"; case BackpackMath.ITEM_PART_SPRING: return "バネ";
                case BackpackMath.ITEM_PART_ROPE: return "ロープ"; case BackpackMath.ITEM_PART_RELIC: return "古い笛";
            }
            return "";
        }

        // ---- 道具の解放（部品・条件）----
        /// <summary>道具 k を解放するのに要る部品 part の数（0 なら要らない）。</summary>
        public static int PartNeed(int k, int part)
        {
            switch (k)
            {
                case BackpackMath.ITEM_LADDER: return part == BackpackMath.ITEM_PART_WOOD ? 3 : 0;
                case BackpackMath.ITEM_SUPPORT: return part == BackpackMath.ITEM_PART_WOOD ? 4 : 0;
                case BackpackMath.ITEM_BOMB: return part == BackpackMath.ITEM_PART_POWDER ? 3 : 0;
                case BackpackMath.ITEM_SMOKE: return part == BackpackMath.ITEM_PART_POWDER ? 2 : part == BackpackMath.ITEM_PART_ROPE ? 1 : 0;
                case BackpackMath.ITEM_JUMPPAD: return part == BackpackMath.ITEM_PART_SPRING ? 2 : part == BackpackMath.ITEM_PART_WOOD ? 2 : 0;
                case BackpackMath.ITEM_HOOK: return part == BackpackMath.ITEM_PART_ROPE ? 2 : part == BackpackMath.ITEM_PART_SPRING ? 2 : 0;
                case BackpackMath.ITEM_ZIPLINE: return part == BackpackMath.ITEM_PART_ROPE ? 4 : part == BackpackMath.ITEM_PART_WOOD ? 2 : 0;
                case BackpackMath.ITEM_WHISTLE: return part == BackpackMath.ITEM_PART_RELIC ? 1 : 0;
            }
            return 0;
        }

        /// <summary>部品のほかの条件：ドリルの燃料はドリル（ツルハシの段階 9〜）を持っていること。</summary>
        public static bool NeedsDrill(int k) { return k == BackpackMath.ITEM_FUEL; }

        /// <summary>はじめから使える（部品も条件も要らない）。</summary>
        public static bool FreeFromStart(int k)
        {
            if (NeedsDrill(k)) return false;
            for (int p = BackpackMath.ITEM_PART_WOOD; p <= BackpackMath.ITEM_PART_RELIC; p++) if (PartNeed(k, p) > 0) return false;
            return true;
        }

        /// <summary>解放に要る物の文（「木の部材 ×3・バネ ×2」）。have が null でなければ持っている数も。</summary>
        public static string NeedText(int k, int[] have)
        {
            if (NeedsDrill(k)) return "ドリルを持つと解放";
            string s = "";
            for (int p = BackpackMath.ITEM_PART_WOOD; p <= BackpackMath.ITEM_PART_RELIC; p++)
            {
                int n = PartNeed(k, p);
                if (n <= 0) continue;
                s += (s.Length > 0 ? "・" : "") + ItemName(p) + " " + (have != null ? have[p] + "/" : "×") + n;
            }
            return s;
        }

        /// <summary>鉱山の小物のそばに落ちている部品（MineDeco のモデル → 部品。無ければ -1）。r は 0〜1。</summary>
        public static int PartNear(int model, float r)
        {
            switch (model)
            {
                case MineDeco.MODEL_CRATES: case MineDeco.MODEL_SUPPORT: case MineDeco.MODEL_CAMPFIRE: return BackpackMath.ITEM_PART_WOOD;
                case MineDeco.MODEL_BARREL: return BackpackMath.ITEM_PART_POWDER;
                case MineDeco.MODEL_SACKS: case MineDeco.MODEL_BEDROLL: case MineDeco.MODEL_ROPE_POST: return BackpackMath.ITEM_PART_ROPE;
                case MineDeco.MODEL_MINECART: case MineDeco.MODEL_RAIL: case MineDeco.MODEL_ANVIL: return BackpackMath.ITEM_PART_SPRING;
                case MineDeco.MODEL_COFFIN: return r < 0.3f ? BackpackMath.ITEM_PART_RELIC : BackpackMath.ITEM_PART_POWDER;
                case MineDeco.MODEL_ALTAR: case MineDeco.MODEL_THRONE: return BackpackMath.ITEM_PART_RELIC;
            }
            return -1;
        }

        /// <summary>その小物のそばに部品が落ちている割合。</summary>
        public static float PartChance(int model)
        {
            switch (model)
            {
                case MineDeco.MODEL_SUPPORT: case MineDeco.MODEL_RAIL: return 0.08f;   // たくさんあるので少なめ
                case MineDeco.MODEL_ALTAR: case MineDeco.MODEL_THRONE: case MineDeco.MODEL_COFFIN: return 0.5f;
            }
            return 0.4f;
        }

        /// <summary>道具棚と鉱山で使う見た目（tools/props/models.py の名前）。</summary>
        public static string ItemModel(int k)
        {
            switch (k)
            {
                case BackpackMath.ITEM_MARKER: return "marker_yellow"; case BackpackMath.ITEM_HOOK: return "hook_gun"; case BackpackMath.ITEM_JUMPPAD: return "jump_pad";
                case BackpackMath.ITEM_ZIPLINE: return "zip_post"; case BackpackMath.ITEM_LADDER: return "ladder"; case BackpackMath.ITEM_TORCH: return "torch_stick";
                case BackpackMath.ITEM_SUPPORT: return "support_timber"; case BackpackMath.ITEM_BOMB: return "bomb"; case BackpackMath.ITEM_FUEL: return "fuel_can";
                case BackpackMath.ITEM_FOOD: return "bento"; case BackpackMath.ITEM_SMOKE: return "smoke_ball"; case BackpackMath.ITEM_WHISTLE: return "whistle";
                case BackpackMath.ITEM_PART_WOOD: return "part_wood"; case BackpackMath.ITEM_PART_POWDER: return "part_powder"; case BackpackMath.ITEM_PART_SPRING: return "part_spring";
                case BackpackMath.ITEM_PART_ROPE: return "part_rope"; case BackpackMath.ITEM_PART_RELIC: return "part_relic";
            }
            return "";
        }

        /// <summary>ずっと持っている道具か（消耗品でない）。</summary>
        public static bool IsGadget(int k)
        {
            return k == BackpackMath.ITEM_HOOK || k == BackpackMath.ITEM_JUMPPAD || k == BackpackMath.ITEM_ZIPLINE || k == BackpackMath.ITEM_LADDER;
        }

        /// <summary>値段（ガジェットは 1 度だけ、消耗品は 1 マス分＝重ねられる数ごと）。</summary>
        public static int Price(int k)
        {
            switch (k)
            {
                case BackpackMath.ITEM_MARKER: return 20; case BackpackMath.ITEM_TORCH: return 30; case BackpackMath.ITEM_FOOD: return 40;
                case BackpackMath.ITEM_SMOKE: return 90; case BackpackMath.ITEM_BOMB: return 120; case BackpackMath.ITEM_SUPPORT: return 60;
                case BackpackMath.ITEM_FUEL: return 150; case BackpackMath.ITEM_WHISTLE: return 600;
                case BackpackMath.ITEM_LADDER: return 400; case BackpackMath.ITEM_JUMPPAD: return 1200; case BackpackMath.ITEM_HOOK: return 2500;
                case BackpackMath.ITEM_ZIPLINE: return 4000;
            }
            return 0;
        }

        /// <summary>工房のレベルいくつから棚に並ぶか（設計書：工房の強化で種類が増える）。</summary>
        public static int WorkshopLevel(int k)
        {
            switch (k)
            {
                case BackpackMath.ITEM_LADDER: case BackpackMath.ITEM_BOMB: case BackpackMath.ITEM_SUPPORT: return 2;
                case BackpackMath.ITEM_JUMPPAD: case BackpackMath.ITEM_SMOKE: case BackpackMath.ITEM_FUEL: return 3;
                case BackpackMath.ITEM_HOOK: case BackpackMath.ITEM_WHISTLE: return 4;
                case BackpackMath.ITEM_ZIPLINE: return 5;
            }
            return 1;
        }

        /// <summary>棚に並べる順（使う物の種類）。</summary>
        public const int SHELF = 12;
        public static int ShelfItem(int i)
        {
            switch (i)
            {
                case 0: return BackpackMath.ITEM_MARKER; case 1: return BackpackMath.ITEM_TORCH; case 2: return BackpackMath.ITEM_FOOD;
                case 3: return BackpackMath.ITEM_LADDER; case 4: return BackpackMath.ITEM_BOMB; case 5: return BackpackMath.ITEM_SUPPORT;
                case 6: return BackpackMath.ITEM_JUMPPAD; case 7: return BackpackMath.ITEM_SMOKE; case 8: return BackpackMath.ITEM_FUEL;
                case 9: return BackpackMath.ITEM_HOOK; case 10: return BackpackMath.ITEM_WHISTLE;
            }
            return BackpackMath.ITEM_ZIPLINE;
        }

        // ---- 使い方の数字 ----
        public const float HOOK_RANGE = 16f;          // ブロック
        public const float HOOK_PULL_SPEED = 11f;     // m/秒
        public const float PAD_HEIGHT = 6f;           // ブロック
        public const float ZIP_MAX = 32f;
        public const float ZIP_DOWN_SPEED = 9f, ZIP_UP_SPEED = 3f;
        public const int LADDER_STEPS = 8;
        public const float LADDER_CLIMB = 2.5f;
        public const float FOOD_HEAL = 45f;
        public const float SMOKE_RADIUS = 7f, SMOKE_SECONDS = 6f;
        public const int BOMB_RADIUS = 1;             // 3×3×3
        public const float BOMB_FUSE = 2.0f;
        public const float SUPPORT_RADIUS = 8f;       // この中では落石が当たらない
        public const float FUEL_SECONDS = 180f;       // ドリルの燃料 1 本
        public const float TORCH_RANGE = 9f;

        /// <summary>ジャンプパッドで上へ飛ばす速さ（重力 9.81 で PAD_HEIGHT ブロック）。</summary>
        public static float PadVelocity() { return UnityEngine.Mathf.Sqrt(2f * 9.81f * (PAD_HEIGHT + 0.6f)); }

        /// <summary>ジップラインの速さ：下りは速く、上りは遅い（傾き dy/len で 2 つの間）。</summary>
        public static float ZipSpeed(float dy, float len)
        {
            if (len <= 0.01f) return 0f;
            float s = -dy / len;                       // 下り = 正
            float t = UnityEngine.Mathf.Clamp01((s + 1f) * 0.5f);
            return ZIP_UP_SPEED + (ZIP_DOWN_SPEED - ZIP_UP_SPEED) * t;
        }

        // ---- モジュール ----
        public const int MODULES = 10;   // 0 は「無し」
        public static string ModuleName(int m)
        {
            switch (m)
            {
                case BackpackMath.MOD_COMPRESS: return "圧縮袋"; case BackpackMath.MOD_POUCH: return "外付けポーチ"; case BackpackMath.MOD_MAGNET: return "磁石";
                case BackpackMath.MOD_DETECTOR: return "探知機"; case BackpackMath.MOD_SILENCER: return "防音材"; case BackpackMath.MOD_LIGHT_FRAME: return "軽量フレーム";
                case BackpackMath.MOD_INSURANCE: return "保険の小箱"; case BackpackMath.MOD_BATTERY: return "予備電池"; case BackpackMath.MOD_COOLANT: return "冷却材";
            }
            return "";
        }

        public static string ModuleModel(int m)
        {
            switch (m)
            {
                case BackpackMath.MOD_COMPRESS: return "module_compress"; case BackpackMath.MOD_POUCH: return "module_pouch"; case BackpackMath.MOD_MAGNET: return "module_magnet";
                case BackpackMath.MOD_DETECTOR: return "module_detector"; case BackpackMath.MOD_SILENCER: return "module_silencer"; case BackpackMath.MOD_LIGHT_FRAME: return "module_frame";
                case BackpackMath.MOD_INSURANCE: return "module_insurance"; case BackpackMath.MOD_BATTERY: return "module_battery"; case BackpackMath.MOD_COOLANT: return "module_cooler";
            }
            return "module_cap";
        }

        public static int ModulePrice(int m)
        {
            switch (m)
            {
                case BackpackMath.MOD_COMPRESS: return 900; case BackpackMath.MOD_POUCH: return 2500; case BackpackMath.MOD_MAGNET: return 1500;
                case BackpackMath.MOD_DETECTOR: return 5000; case BackpackMath.MOD_SILENCER: return 3500; case BackpackMath.MOD_LIGHT_FRAME: return 6000;
                case BackpackMath.MOD_INSURANCE: return 8000; case BackpackMath.MOD_BATTERY: return 1200; case BackpackMath.MOD_COOLANT: return 4000;
            }
            return 0;
        }

        /// <summary>工房のレベルいくつから買えるか。</summary>
        public static int ModuleWorkshopLevel(int m)
        {
            switch (m)
            {
                case BackpackMath.MOD_COMPRESS: case BackpackMath.MOD_BATTERY: case BackpackMath.MOD_MAGNET: return 1;
                case BackpackMath.MOD_POUCH: case BackpackMath.MOD_SILENCER: case BackpackMath.MOD_COOLANT: return 2;
                case BackpackMath.MOD_DETECTOR: case BackpackMath.MOD_LIGHT_FRAME: return 3;
            }
            return 4;
        }

        public const float SILENCER_MUL = 0.5f;
        public const float MAGNET_RANGE = 4f;
        public const float DETECTOR_RANGE = 10f;
        public const float BATTERY_RANGE_MUL = 1.4f;
        public const float COOLANT_MUL = 0.5f;
    }
}
