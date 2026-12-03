using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 体力と鉱山の危険（溶岩・マグマ・水・落石）。Static only (UdonSharp-safe)。
    ///   溶岩の上：毎秒 40（2.5 秒で倒れる）／マグマの上：毎秒 8／水の中：歩きが 6 割
    ///   落石（残り 1 分から）：毎秒 20% で 15
    ///   6 秒ダメージを受けなければ毎秒 4 回復
    /// </summary>
    public class SurvivalMath : UdonSharp.UdonSharpBehaviour
    {
        public const float MAX_HP = 100f;
        public const float LAVA_DPS = 40f, MAGMA_DPS = 8f;
        public const float ROCK_HIT = 15f, ROCK_CHANCE = 0.2f;
        public const float REGEN_DELAY = 6f, REGEN_PER_SEC = 4f;
        public const float WATER_SPEED = 0.6f, SILK_SPEED = 0.45f;

        /// <summary>足元（立っているブロック）か体のあるブロックから受ける毎秒のダメージ。</summary>
        public static float FloorDps(int under, int at)
        {
            if (under == MineGen.LAVA || at == MineGen.LAVA) return LAVA_DPS;
            if (under == MineGen.MAGMA) return MAGMA_DPS;
            return 0f;
        }

        /// <summary>歩く速さの倍率（水の中・水の上で遅い）。</summary>
        public static float SpeedMul(int under, int at)
        {
            if (under == MineGen.SILK || at == MineGen.SILK) return SILK_SPEED;
            return under == MineGen.WATER || at == MineGen.WATER || under == MineGen.DEEP_WATER || at == MineGen.DEEP_WATER ? WATER_SPEED : 1f;
        }

        /// <summary>回復（最後にダメージを受けてからの秒 since、dt 秒）。</summary>
        public static float Regen(float hp, float since, float dt)
        {
            if (hp <= 0f || since < REGEN_DELAY) return hp;
            return Mathf.Min(MAX_HP, hp + REGEN_PER_SEC * dt);
        }
    }
}
