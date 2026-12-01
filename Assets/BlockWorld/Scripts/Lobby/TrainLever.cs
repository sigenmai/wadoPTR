using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>先頭車のレバー（隊長が Use で引く）と、ランクの台の結晶（rankValue ≥ 1 なら、そのランクを選ぶ）。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class TrainLever : UdonSharpBehaviour
    {
        public DepartureTrain train;
        public int rankValue;   // 0 = 出発のレバー、1〜5 = ランクを選ぶ結晶

        public override void Interact()
        {
            if (train == null) return;
            if (rankValue > 0) train.SelectRank(rankValue);
            else train.PullLever();
        }
    }
}
