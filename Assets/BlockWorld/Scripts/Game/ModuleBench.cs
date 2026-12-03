using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// モジュールの取り付け台：台に置いたバックパックの左右の差し込み口。
    /// 押し当てると付く（カチッと音・両手の振動・差し込み口が光る）。付いているモジュールを Use すると外れる（ModuleDisplay）。
    /// まだ開いていない差し込み口はふたが閉じている（バックパック 2 段階目で右、4 段階目で左が開く）。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ModuleBench : UdonSharpBehaviour
    {
        public PlayerState state;
        public Hud hud;
        public BackpackWear wear;
        public Transform socketR, socketL;
        public GameObject[] displayR, displayL;   // モジュールの番号ごと（0 = ふた）
        public GameObject glowR, glowL;
        public AudioSource clickSound;
        public float snapDistance = 0.22f;
        float glowUntilR, glowUntilL, refresh;

        public bool TrySnap(int module, Vector3 p)
        {
            if (socketR != null && Vector3.Distance(p, socketR.position) < snapDistance) return Equip(0, module);
            if (socketL != null && Vector3.Distance(p, socketL.position) < snapDistance) return Equip(1, module);
            return false;
        }

        public void EquipFirst(int module)
        {
            int slots = BackpackMath.ModuleSlots(state.packLevel);
            if (slots >= 1 && (state.modR == 0 || slots < 2)) { Equip(0, module); return; }
            if (slots >= 2) { Equip(1, module); return; }
            Equip(0, module);   // 開いていない知らせ
        }

        public bool Equip(int slot, int module)
        {
            int before = slot == 0 ? state.modR : state.modL;
            state.Equip(slot, module);
            int after = slot == 0 ? state.modR : state.modL;
            if (after == before) { hud.Deny(); return false; }
            if (after != 0) hud.PopIcon(hud.modIcons, after, GadgetMath.ModuleName(after));   // 付けたモジュールを絵で
            if (clickSound != null) { Transform so = slot == 0 ? socketR : socketL; if (so != null) clickSound.transform.position = so.position; clickSound.Play(); }
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null)
            {
                lp.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.08f, 0.8f, 160f);
                lp.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.08f, 0.8f, 160f);
            }
            if (slot == 0) glowUntilR = Time.time + 0.6f; else glowUntilL = Time.time + 0.6f;
            Refresh();
            if (wear != null) wear.Broadcast();
            return true;
        }

        void Update()
        {
            refresh -= Time.deltaTime;
            if (refresh <= 0f) { refresh = 0.5f; Refresh(); }
            if (glowR != null) glowR.SetActive(Time.time < glowUntilR);
            if (glowL != null) glowL.SetActive(Time.time < glowUntilL);
        }

        public void Refresh()
        {
            if (state == null) return;
            int slots = BackpackMath.ModuleSlots(state.packLevel);
            Show(displayR, slots >= 1 ? state.modR : 0);
            Show(displayL, slots >= 2 ? state.modL : 0);
        }

        static void Show(GameObject[] d, int m)
        {
            if (d == null) return;
            for (int i = 0; i < d.Length; i++) if (d[i] != null) d[i].SetActive(i == m);
        }
    }
}
