using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// 自分の足音（自分の手元だけ）：歩いた距離ごとに、足もとの地面に合った音（石・砂利・木・水）。
    /// 同じ音が続かないように、高さと大きさを毎回少しずらす。拠点は木の床。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class Footsteps : UdonSharpBehaviour
    {
        public RunController run;
        public MineWorld world;
        public AudioSource source;
        public AudioClip stone, gravel, wood, water;
        public float stride = 0.75f;
        Vector3 last; float walked; bool has;
        int[] q3 = new int[3];

        void Update()
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp == null || source == null) return;
            Vector3 p = lp.GetPosition();
            if (!has) { last = p; has = true; return; }
            Vector3 d = p - last; d.y = 0f; last = p;
            if (!lp.IsPlayerGrounded() || d.magnitude > 2f) { walked = 0f; return; }   // 空中・ワープは数えない
            walked += d.magnitude;
            float sp = lp.GetVelocity().magnitude;
            if (walked < stride * (sp > 4f ? 1.25f : 1f)) return;
            walked = 0f;
            AudioClip c = wood;
            if (run != null && run.InMine() && world != null && world.IsReady())
            {
                world.ToBlock(p + Vector3.down * 0.3f, q3);
                int b = world.BlockAt(q3[0], q3[1], q3[2]);
                c = b == MineGen.GRAVEL || b == MineGen.DIRT || b == MineGen.SILK || b == MineGen.MOSS ? gravel
                  : b == MineGen.WATER ? water : b == MineGen.PLANKS ? wood : stone;
            }
            if (c == null) return;
            source.transform.position = p;
            source.pitch = Random.Range(0.9f, 1.1f);
            source.PlayOneShot(c, Random.Range(0.35f, 0.5f) * (sp > 4f ? 1.3f : 1f));   // 足音は一番小さい（大事な音を埋めない）
        }
    }
}
