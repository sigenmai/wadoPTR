using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>取り付け台のバックパックに付いているモジュール（Use で外す）。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ModuleDisplay : UdonSharpBehaviour
    {
        public ModuleBench bench;
        public int slot;
        public override void Interact() { if (bench != null) bench.Equip(slot, BackpackMath.MOD_NONE); }
    }
}
