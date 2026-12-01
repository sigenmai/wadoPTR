namespace BlockWorld
{
    /// <summary>
    /// 武器（剣）。一般の敵を倒すための物。ハンターは倒せないが、金の剣から叩くと一瞬ひるむ。Static only (UdonSharp-safe)。
    /// 0 は剣なし（ツルハシで叩く：2）。敵の体力は EnemyMath.Hp。
    /// </summary>
    public class WeaponMath : UdonSharp.UdonSharpBehaviour
    {
        public const int TIERS = 7;
        public const int PICKAXE_DAMAGE = 2;

        public static string Name(int t)
        {
            switch (t)
            {
                case 1: return "木の剣"; case 2: return "銅の剣"; case 3: return "鉄の剣"; case 4: return "金の剣";
                case 5: return "ダイヤの剣"; case 6: return "星の大剣";
            }
            return "剣なし（ツルハシで叩く）";
        }

        public static int Damage(int t)
        {
            switch (t) { case 1: return 4; case 2: return 6; case 3: return 9; case 4: return 13; case 5: return 18; case 6: return 26; }
            return PICKAXE_DAMAGE;
        }

        /// <summary>金の剣から、ハンターを叩くと一瞬ひるむ（秒）。</summary>
        public static float HunterStagger(int t) { return t >= 6 ? 1.4f : t >= 4 ? 0.8f : 0f; }

        public static int UpgradeMoney(int t)
        {
            switch (t) { case 1: return 100; case 2: return 400; case 3: return 1500; case 4: return 5000; case 5: return 15000; case 6: return 40000; }
            return 0;
        }

        public static int UpgradeOre(int t)
        {
            switch (t) { case 2: return MineGen.COPPER; case 3: return MineGen.IRON; case 4: return MineGen.GOLD; case 5: return MineGen.DIAMOND; case 6: return MineGen.STAR; }
            return 0;
        }

        public static int UpgradeOreCount(int t)
        {
            switch (t) { case 2: return 8; case 3: return 10; case 4: return 8; case 5: return 6; case 6: return 2; }
            return 0;
        }

        /// <summary>道具屋のレベルで買える一番上の剣。</summary>
        public static int MaxTierForShop(int shopLevel) { int m = 1 + shopLevel; return m > TIERS - 1 ? TIERS - 1 : m; }

        /// <summary>剣の色（モデル・アイコン）。</summary>
        public static string ModelName(int t) { return "sword_" + t; }
    }
}
