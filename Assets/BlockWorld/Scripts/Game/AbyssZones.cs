using UdonSharp;
using UnityEngine;

namespace BlockWorld
{
    /// <summary>
    /// 大縦穴の区域（二層ごと）の出し入れ。自分のいる区域だけを出す（各自の画面ごと。同期はしない）。
    /// 区域の中身（zoneRoots[z] の子）は 1 フレームに perFrame 個ずつ出す・消す（一気に出すと止まるので、エレベーターに乗っている間に少しずつ）。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class AbyssZones : UdonSharpBehaviour
    {
        public GameObject[] zoneRoots;   // 区域 0..3（各区域の中身の親）
        public int perFrame = 6;
        [System.NonSerialized] public int current = 0;

        int loadZone = -1, loadIdx, unloadZone = -1, unloadIdx;

        void Start()
        {
            for (int z = 0; z < zoneRoots.Length; z++) if (zoneRoots[z] != null) zoneRoots[z].SetActive(z == current);
        }

        /// <summary>区域 z を少しずつ出し始める（親は出し、子は全部隠してから 1 つずつ出す）。</summary>
        public void BeginLoad(int z)
        {
            if (z < 0 || z >= zoneRoots.Length || zoneRoots[z] == null || z == current) return;
            GameObject r = zoneRoots[z];
            Transform t = r.transform;
            for (int i = 0; i < t.childCount; i++) t.GetChild(i).gameObject.SetActive(false);
            r.SetActive(true);
            loadZone = z; loadIdx = 0;
        }

        /// <summary>読み込みが終わったか（全部出し終えた）。</summary>
        public bool Loaded(int z)
        {
            if (z == current) return true;
            return loadZone != z ? false : loadIdx >= zoneRoots[z].transform.childCount;
        }

        /// <summary>区域 z に移った：今の区域を少しずつ消し始める。</summary>
        public void Arrive(int z)
        {
            if (z == current) return;
            // まだ出し切っていなければ残りを一気に（着いた後に穴が見えないように）
            if (loadZone == z) { Transform t = zoneRoots[z].transform; for (int i = loadIdx; i < t.childCount; i++) t.GetChild(i).gameObject.SetActive(true); loadZone = -1; }
            unloadZone = current; unloadIdx = 0;
            current = z;
        }

        void Update()
        {
            if (loadZone >= 0)
            {
                Transform t = zoneRoots[loadZone].transform;
                for (int k = 0; k < perFrame && loadIdx < t.childCount; k++) t.GetChild(loadIdx++).gameObject.SetActive(true);
            }
            if (unloadZone >= 0)
            {
                Transform t = zoneRoots[unloadZone].transform;
                for (int k = 0; k < perFrame && unloadIdx < t.childCount; k++) t.GetChild(unloadIdx++).gameObject.SetActive(false);
                if (unloadIdx >= t.childCount) { zoneRoots[unloadZone].SetActive(false); unloadZone = -1; }
            }
        }
    }
}
