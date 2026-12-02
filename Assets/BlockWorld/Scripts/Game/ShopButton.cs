using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>店の看板のボタン：窓口（ShopCounter）と同じことをして、看板をすぐ書き直す。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ShopButton : UdonSharpBehaviour
    {
        public ShopCounter counter;
        public ShopUI ui;

        public override void Interact()
        {
            if (counter != null) counter.Interact();
            if (ui != null) ui.Kick();
        }
    }
}
