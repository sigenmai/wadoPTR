using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace BlockWorld
{
    /// <summary>
    /// モジュールの棚の品物（つかめる）。つかむと、持っていなければ買う。
    /// VR：バックパックの横の差し込み口に押し当てると、カチッとはまる（ModuleBench）。
    /// デスクトップ：つかんでクリックすると、空いている差し込み口に付く。離すと棚に戻る。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ModuleItem : UdonSharpBehaviour
    {
        public int module;
        public PlayerState state;
        public Hud hud;
        public ModuleBench bench;
        public TMPro.TextMeshPro label;

        Vector3 homePos; Quaternion homeRot;
        bool held; float returnAt = -1f, refresh;
        VRC_Pickup pickup;

        void Start()
        {
            homePos = transform.position; homeRot = transform.rotation;
            pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
        }

        bool Owned() { return state != null && (state.ownedMods & (1 << module)) != 0; }

        public override void OnPickup()
        {
            held = true;
            if (Owned()) return;
            if (!state.loaded) { hud.Message("記録を読み込んでいます…少し待って", 2f); if (pickup != null) pickup.Drop(); return; }
            string msg = state.BuyModule(module, state.FacilityLevel(RunRules.F_WORKSHOP));
            hud.Message(msg, 3f);
            if (!Owned() && pickup != null) pickup.Drop();
        }

        public override void OnDrop() { held = false; returnAt = Time.time + 0.4f; }

        public override void OnPickupUseDown()
        {
            if (!Owned() || bench == null) return;
            bench.EquipFirst(module);
            if (pickup != null) pickup.Drop();
        }

        void Update()
        {
            if (held && bench != null && Owned() && bench.TrySnap(module, transform.position))
            {
                if (pickup != null) pickup.Drop();
            }
            if (!held && returnAt > 0f && Time.time > returnAt) { returnAt = -1f; transform.SetPositionAndRotation(homePos, homeRot); }
            refresh -= Time.deltaTime;
            if (refresh <= 0f && label != null && state != null)
            {
                refresh = 1f;
                string n = GadgetMath.ModuleName(module);
                int need = GadgetMath.ModuleWorkshopLevel(module);
                if (state.FacilityLevel(RunRules.F_WORKSHOP) < need) label.text = "<color=#888888>" + n + "\n工房 Lv" + need + "</color>";
                else label.text = n + "\n" + (Owned() ? (state.modR == module || state.modL == module ? "<color=#7dff8a>付けている</color>" : "持っている") : "<color=#ffd24a>" + GadgetMath.ModulePrice(module) + " G</color>");
            }
        }
    }
}
