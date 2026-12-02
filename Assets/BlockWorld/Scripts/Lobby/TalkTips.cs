using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 話しかける・読む（拠点の人・本棚・かかし）。Use で 1 行ずつ順に見せる。
    ///   mode 0：決まった言葉を順に／1：酒場の主人（今日の相場のうわさ ＋ 言葉）／2：かかし（今の剣の強さ）
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class TalkTips : UdonSharpBehaviour
    {
        public string speaker;
        public string[] lines;
        public int mode;
        public Hud hud;
        public PlayerState state;
        int next;

        public override void Interact()
        {
            if (hud == null) return;
            string s = "";
            if (mode == 2 && state != null)
            {
                int t = state.weaponTier;
                s = t <= 0 ? "かかし：剣がないと素手（ツルハシ）で叩くだけ。鍛冶屋で剣を作ろう"
                           : "かかし：" + WeaponMath.Name(t) + " のダメージは " + WeaponMath.Damage(t) + (WeaponMath.HunterStagger(t) > 0f ? "。ハンターもひるむ" : "");
                hud.Message(s, 3.5f);
                return;
            }
            if (mode == 1 && next == 0)
            {
                int day = PlayerState.Today();
                int ev = MarketMath.EventOre(day);
                if (ev != 0)
                {
                    bool boom = MarketMath.EventOf(ev, day) == MarketMath.EVENT_BOOM;
                    s = PlayerState.OreName(ev) + " が今日は" + (boom ? "高く売れるらしい" : "安いらしい。売るのは明日にしな");
                }
                else s = "今日の相場は落ち着いてるよ。おすすめは " + PlayerState.OreName(MineEvents.BestOre(day));
            }
            else if (lines != null && lines.Length > 0) s = lines[(mode == 1 ? next - 1 : next) % lines.Length];
            int count = (lines != null ? lines.Length : 0) + (mode == 1 ? 1 : 0);
            next = count > 0 ? (next + 1) % count : 0;
            if (s.Length == 0) return;
            hud.Message((speaker != null && speaker.Length > 0 ? speaker + "：" : "") + s, 4f);
        }
    }
}
