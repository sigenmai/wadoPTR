using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using BlockWorld;

namespace BlockWorld.Tests
{
    /// <summary>
    /// 確認画像用に、本物の MineGen で鉱山を 1 つ作って書き出す（環境変数 BW_MINE_DUMP に出力先、BW_MINE_SEED に種）。
    /// 書き出しは tools/lobby の mesh_lobby.py と同じ形（size・names・rle・props）＋ 生成物の場所（centers）。
    /// </summary>
    public class MineDumpTool
    {
        static readonly string[] NAMES = { "air", "dirt", "stone", "gravel", "hardstone", "blackrock", "coal_ore", "copper_ore", "iron_ore", "silver_ore",
            "teal_ore", "gold_ore", "red_ore", "diamond_ore", "rainbow_ore", "planks_light", "water", "lava", "stone_bricks", "moss_stone", "magma", "stone_bricks_dark", "polished_stone", "bone", "silk", "star_iron",
            "dark_tiles", "planks_dark", "log_dark", "window_lit", "roof_tiles", "cracked_bricks", "vein_stone", "mossy_bricks", "carved_stone", "gold_block",
            "slab_dark", "stairs_dark_n", "stairs_dark_s", "stairs_dark_e", "stairs_dark_w", "roof_n", "roof_s", "roof_e", "roof_w", "slab_planks", "post",
            "beam_x", "beam_z", "fence_x", "fence_z", "chain_post", "lantern",
            "deep_bricks", "deep_tiles", "deep_cracked", "deep_chiseled", "sculk", "soul_lantern", "deep_slab", "deep_stairs_n", "deep_stairs_s", "deep_stairs_e", "deep_stairs_w", "deep_column", "deep_water", "hot_ore" };

        [Test]
        public void Dump()
        {
            string path = Environment.GetEnvironmentVariable("BW_MINE_DUMP");
            Assert.AreEqual(MineGen.BLOCK_TYPES, NAMES.Length);
            if (string.IsNullOrEmpty(path)) { Assert.Pass("BW_MINE_DUMP が無いので書き出さない"); return; }
            // 種の指定が無ければ、10 種の生成物が全部出る種を探す（確認画像で全部見せるため）
            string given = Environment.GetEnvironmentVariable("BW_MINE_SEED");
            var b = new byte[MineGen.SX * MineGen.SY * MineGen.SZ];
            var props = new int[MineDeco.MAX_PROPS * MineDeco.PROP_STRIDE]; var count = new int[1]; var placed = new int[MineDeco.STRUCTURES];
            var centers = new int[MineDeco.MAX_CENTERS * 4 + 1];
            int seed = given != null ? int.Parse(given) : 1;
            // BW_MINE_WANT：その生成物が出る種を探す（大・特大の確認画像用）。BW_MINE_RANK：ランク（既定 1）
            string want = Environment.GetEnvironmentVariable("BW_MINE_WANT");
            string rk = Environment.GetEnvironmentVariable("BW_MINE_RANK");
            int rank = rk != null ? int.Parse(rk) : 1;
            for (; ; seed++)
            {
                Array.Clear(b, 0, b.Length);
                MineGen.GenerateAll(b, seed, rank, props, count, placed, centers);
                if (given != null || seed > 600) break;
                if (want != null ? placed[int.Parse(want)] > 0 : placed.Take(MineDeco.ST_SPRING + 1).All(n => n > 0)) break;
            }
            TestContext.WriteLine("種 " + seed);
            var sb = new StringBuilder();
            sb.Append("{\"size\":[" + MineGen.SX + "," + MineGen.SY + "," + MineGen.SZ + "],\"names\":[" + string.Join(",", NAMES.Select(n => "\"" + n + "\"")) + "],\"rle\":[");
            int cur = b[0], run = 0; bool first = true;
            foreach (var v in b)
            {
                if (v == cur) { run++; continue; }
                sb.Append((first ? "" : ",") + cur + "," + run); first = false; cur = v; run = 1;
            }
            sb.Append((first ? "" : ",") + cur + "," + run + "],\"props\":[");
            for (int i = 0; i < count[0]; i++)
            {
                int m = props[i * 5];
                sb.Append((i > 0 ? "," : "") + "[\"" + MineDeco.ModelName(m) + "\"," + (props[i * 5 + 1] / 16f) + "," + (props[i * 5 + 2] / 16f) + "," + (props[i * 5 + 3] / 16f) + "," + props[i * 5 + 4] + "]");
            }
            sb.Append("],\"centers\":[");
            int nc = centers[MineDeco.MAX_CENTERS * 4];
            for (int i = 0; i < nc; i++) sb.Append((i > 0 ? "," : "") + "[" + centers[i * 4] + "," + centers[i * 4 + 1] + "," + centers[i * 4 + 2] + "," + centers[i * 4 + 3] + "]");
            sb.Append("],\"structureNames\":[" + string.Join(",", Enumerable.Range(0, MineDeco.STRUCTURES).Select(s => "\"" + MineDeco.StructureName(s) + "\"")) + "]}");
            File.WriteAllText(path, sb.ToString());
            TestContext.WriteLine("書き出し：" + path + "  小物 " + count[0] + "、生成物 " + nc);
        }
    }
}
