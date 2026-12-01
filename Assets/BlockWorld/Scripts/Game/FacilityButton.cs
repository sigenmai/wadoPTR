using UdonSharp;

namespace BlockWorld
{
    /// <summary>施設の強化の掲示板の 1 行（Use で強化）。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class FacilityButton : UdonSharpBehaviour
    {
        public FacilityBoard board;
        public int facility;
        public override void Interact() { if (board != null) board.Upgrade(facility); }
    }
}
