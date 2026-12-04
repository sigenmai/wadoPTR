using UnityEditor;
using UnityEngine;
using UdonSharp;
using UdonSharpEditor;

namespace BlockWorld.EditorTools
{
    /// <summary>
    /// 拠点の物に働きを付ける：いす・ベッドに座れる（LobbySeat ＋ VRCStation）、人・本棚・かかしに話しかける（TalkTips）。
    /// 拠点の根は z を −1 倍にしているので、座る所や話しかける箱はゲームの根に世界の位置で置く。
    /// </summary>
    public static class TownBuilder
    {
        static readonly string[] ENGINEER = {
            "……この縫い目、もう一段いけるな",
            "重いだろ。袋は正直だ",
            "いい傷だ。生きて帰った証拠だよ",
        };
        static readonly string[] NURSE = {
            "また擦りむいてる",
            "深い所の空気は甘い匂いがするの。気をつけて",
            "無事でよかった",
        };
        static readonly string[] BARTENDER = {
            "一杯どうだ",
            "昨日の隊は半分しか戻らなかった",
            "鉱山の歌は、低くなるほど危ない",
        };
        static readonly string[] BOOKS = {
            "『坑夫の手帖』……赤い光の奥には、なにかが眠っている",
            "『坑夫の手帖』……金の羽音を聞いたら、追え",
            "『坑夫の手帖』……祭壇は、捧げた者を忘れない",
            "『古い地図』……線の先が、黒く塗りつぶされている",
        };

        static readonly string[] FOLK = {
            "今日も潜るのかい",
            "ゆうべ、鉱山の奥で歌が聞こえたんだって",
            "うちの人、まだ帰ってこないの",
            "この町は鉱石でできてる",
            "いい靴だね。泥だらけだけど",
            "トロッコの鐘が鳴ると、みんな窓を見るんだ",
        };

        static string FolkName(string k)
        {
            switch (k)
            {
                case "miner": return "坑夫"; case "woman": return "町の人"; case "elder": return "長老"; case "merchant": return "行商人"; case "kid": return "子ども";
                case "wizard": return "魔法使い"; case "adventurer": return "冒険者"; case "cook": return "料理人"; case "dwarf": return "ドワーフ";
                case "sage": return "賢者"; case "noble": return "旦那"; case "brute": return "石割り"; case "ginger": return "赤ひげ";
            }
            return "町の人";
        }

        public static void Build(Transform lobbyRoot, Transform game, LobbyBuilder.LData d, PlayerState state, Hud hud)
        {
            if (d == null || d.propInstances == null) return;
            var root = new GameObject("TownFunctions"); root.transform.SetParent(game, false);
            int seats = 0, talks = 0;
            foreach (var pi in d.propInstances)
            {
                float fx = 0f, fz = -1f;
                for (int k = 0; k < pi.rot % 4; k++) { float t = fx; fx = fz; fz = -t; }
                Vector3 data = new Vector3(pi.pos[0], pi.pos[1], pi.pos[2]);
                Vector3 frontW = lobbyRoot.TransformVector(new Vector3(fx, 0f, fz)).normalized;
                float top = TopOf(d, pi.model);
                if (pi.model == "stool" || pi.model == "bed")
                {
                    var seat = new GameObject("Seat_" + pi.model + "_" + seats);
                    seat.transform.SetParent(root.transform, false);
                    seat.transform.position = lobbyRoot.TransformPoint(data + Vector3.up * top);
                    seat.transform.rotation = Quaternion.LookRotation(frontW);
                    var col = seat.AddComponent<BoxCollider>(); col.isTrigger = true;
                    col.size = pi.model == "bed" ? new Vector3(1.0f, 0.4f, 1.8f) : new Vector3(0.6f, 0.4f, 0.6f); col.center = new Vector3(0f, 0.15f, 0f);
                    var st = seat.AddComponent<VRC.SDK3.Components.VRCStation>();
                    st.PlayerMobility = VRC.SDKBase.VRCStation.Mobility.Immobilize;
                    st.seated = true;
                    st.stationEnterPlayerLocation = seat.transform;
                    st.stationExitPlayerLocation = seat.transform;
                    var ls = UdonSharpUndo.AddComponent<LobbySeat>(seat);
                    ls.station = st;
                    SetText(ls, pi.model == "bed" ? "休む" : "座る");
                    seats++;
                    continue;
                }
                string[] lines = null; string speaker = ""; int mode = 0; string label = "";
                switch (pi.model)
                {
                    case "npc_engineer": lines = ENGINEER; speaker = "技師"; label = "話す"; break;
                    case "npc_nurse": lines = NURSE; speaker = "看護師"; label = "話す"; break;
                    case "npc_bartender": lines = BARTENDER; speaker = "酒場の主人"; mode = 1; label = "話す"; break;
                    case "bookshelf": lines = BOOKS; label = "読む"; break;
                    case "training_dummy": lines = new string[0]; mode = 2; label = "試す"; break;
                }
                if (lines == null) continue;
                var go = new GameObject("Talk_" + pi.model + "_" + talks);
                go.transform.SetParent(root.transform, false);
                go.transform.position = lobbyRoot.TransformPoint(data + Vector3.up * (top * 0.5f));
                go.transform.rotation = Quaternion.LookRotation(frontW);
                var bc = go.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = new Vector3(1.0f, Mathf.Max(0.8f, top), 0.9f);
                var tt = UdonSharpUndo.AddComponent<TalkTips>(go);
                tt.lines = lines; tt.speaker = speaker; tt.mode = mode; tt.hud = hud; tt.state = state;
                SetText(tt, label);
                talks++;
            }
            // 町の人（tools/lobby/npc_routes.py の道）
            int folks = 0;
            if (d.npcs != null)
                foreach (var n in d.npcs)
                {
                    var go = new GameObject("Folk_" + n.kind + "_" + folks);
                    go.transform.SetParent(root.transform, false);
                    go.transform.localScale = Vector3.one * n.scale;
                    const float HIP = 10f / 16f;
                    var body = WorkshopBuilder.Prop(go.transform, "folk_" + n.kind, "Body");
                    body.transform.localPosition = new Vector3(0f, HIP, 0f);
                    var lL = WorkshopBuilder.Prop(go.transform, "folk_leg", "LegL"); lL.transform.localPosition = new Vector3(-2f / 16f, HIP, 0f);
                    var lR = WorkshopBuilder.Prop(go.transform, "folk_leg", "LegR"); lR.transform.localPosition = new Vector3(2f / 16f, HIP, 0f);
                    if (n.mode == 1) { lL.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); lR.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); body.transform.localPosition = Vector3.zero; lL.transform.localPosition = new Vector3(-2f / 16f, 0f, 0f); lR.transform.localPosition = new Vector3(2f / 16f, 0f, 0f); }
                    var npc = UdonSharpUndo.AddComponent<TownNpc>(go);
                    npc.lobbyRoot = lobbyRoot; npc.body = body.transform; npc.legL = lL.transform; npc.legR = lR.transform;
                    npc.mode = n.mode; npc.speed = n.speed; npc.phase = n.phase;
                    int np = n.pts.Length / 3; npc.pts = new Vector3[np];
                    for (int i = 0; i < np; i++) npc.pts[i] = new Vector3(n.pts[i * 3], n.pts[i * 3 + 1], n.pts[i * 3 + 2]);
                    npc.waits = n.waits; npc.faceDir = new Vector3(n.dir[0], 0f, n.dir[1]);
                    go.transform.position = lobbyRoot.TransformPoint(npc.pts[0]);
                    // 話しかける（町の人のひとこと）
                    var bc = go.AddComponent<CapsuleCollider>(); bc.isTrigger = true; bc.center = new Vector3(0f, 0.8f, 0f); bc.height = 1.7f; bc.radius = 0.35f;
                    var tt = UdonSharpUndo.AddComponent<TalkTips>(go);
                    tt.lines = FOLK; tt.speaker = FolkName(n.kind); tt.hud = hud; tt.state = state;
                    UdonSharpEditorUtility.CopyProxyToUdon(npc); EditorUtility.SetDirty(npc);
                    SetText(tt, "話す");
                    folks++;
                }
            Debug.Log("[BlockWorld] 拠点の働き：座れる所 " + seats + "・話しかける所 " + talks + "・町の人 " + folks);
        }

        /// <summary>モデルの一番上の高さ（ブロック単位）。</summary>
        static float TopOf(LobbyBuilder.LData d, string model)
        {
            if (d.propModels != null)
                foreach (var m in d.propModels)
                {
                    if (m.name != model || m.v == null) continue;
                    float maxY = 0f;
                    for (int i = 1; i < m.v.Length; i += 3) if (m.v[i] > maxY) maxY = m.v[i];
                    return maxY;
                }
            return 0.5f;
        }

        static void SetText(UdonSharpBehaviour b, string text)
        {
            UdonSharpEditorUtility.CopyProxyToUdon(b);
            var ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(b);
            if (ub != null) ub.interactText = text;
            EditorUtility.SetDirty(b);
        }
    }
}
