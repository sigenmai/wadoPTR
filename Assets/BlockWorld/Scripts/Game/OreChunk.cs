using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 掘って出た鉱石のかたまり（物理で転がる。自分の手元だけ）。持って Use でバックパックへ入れる。
    /// バックパックを開いて、板の上で離しても入る。磁石のモジュールがあれば近くの物は勝手に入る。
    /// プールと中身（種類・数）は GadgetController が持つ。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class OreChunk : UdonSharpBehaviour
    {
        public GadgetController owner;
        public int index;

        public override void OnPickupUseDown() { if (owner != null) owner.StoreChunk(index); }
        public override void OnDrop() { if (owner != null) owner.ChunkDropped(index); }
    }
}
