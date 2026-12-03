using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>工房の遺物の飾り棚：持っている遺物だけ並ぶ（自分の手元だけ）。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ArtifactShelf : UdonSharpBehaviour
    {
        public PlayerState state;
        public GameObject[] items;
        float next;

        void Update()
        {
            if (Time.time < next || state == null || state.artifacts == null || items == null) return;
            next = Time.time + 1f;
            for (int k = 0; k < items.Length && k < state.artifacts.Length; k++)
                if (items[k] != null && items[k].activeSelf != (state.artifacts[k] > 0)) items[k].SetActive(state.artifacts[k] > 0);
        }
    }
}
