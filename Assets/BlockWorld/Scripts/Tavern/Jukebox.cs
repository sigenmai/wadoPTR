using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>酒場のジュークボックス：Use で次の曲（最後の次は止める）。曲の番号は同期して、みんなに同じ曲が聞こえる。</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class Jukebox : UdonSharpBehaviour
    {
        public AudioSource music;
        public AudioClip[] clips;
        public string[] titles;
        public Hud hud;
        [UdonSynced] int track = 1;      // 0 = 止める、1〜 = clips[track - 1]
        int playing = -1;

        void Start() { Apply(); }

        public override void Interact()
        {
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
            int n = clips != null ? clips.Length : 0;
            track = n == 0 ? 0 : (track + 1) % (n + 1);
            RequestSerialization();
            Apply();
            if (hud != null) hud.Message(track == 0 ? "音楽を止めた" : "♪ " + (titles != null && track - 1 < titles.Length ? titles[track - 1] : "曲 " + track), 2f);
        }

        public override void OnDeserialization() { Apply(); }

        void Apply()
        {
            if (music == null || track == playing) return;
            playing = track;
            if (track <= 0 || clips == null || track > clips.Length) { music.Stop(); return; }
            music.clip = clips[track - 1];
            music.loop = true;
            music.Play();
        }
    }
}
