using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using BlockWorld;
using UnityEngine;

namespace BlockWorld.Tests
{
    /// <summary>敵の一撃の時刻（ルールの溜め）と、アニメーションの一撃の時刻（enemies.json）がそろっているか。</summary>
    public class AnimSyncTests
    {
        [Test]
        public void WindupMatchesAttackClipHitTime()
        {
            string d = TestContext.CurrentContext.TestDirectory;
            while (d != null && !File.Exists(Path.Combine(d, "Assets/BlockWorld/Models/Enemies/enemies.json"))) d = Path.GetDirectoryName(d);
            Assert.IsNotNull(d);
            string json = File.ReadAllText(Path.Combine(d, "Assets/BlockWorld/Models/Enemies/enemies.json"));
            for (int t = 0; t < EnemyMath.TYPES; t++)
            {
                string key = EnemyMath.ModelName(t);
                int at = json.IndexOf("\"name\":\"" + key + "\"");
                Assert.GreaterOrEqual(at, 0, key);
                var m = Regex.Match(json.Substring(at), "\"name\":\"attack\",\"length\":([0-9.]+),\"loop\":0,\"hit\":([0-9.]+)");
                Assert.IsTrue(m.Success, key + " の攻撃クリップ");
                Assert.AreEqual(float.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), EnemyMath.WindupSeconds(t), 0.01f, key);
            }
        }

        [Test]
        public void StrikeHitsInFrontButNotBehindOrFar()
        {
            for (int t = 0; t < EnemyMath.TYPES; t++)
            {
                Vector3 e = new Vector3(10, 5, 10);
                Vector3 f = EnemyMath.Forward(0f);
                Assert.IsTrue(EnemyMath.InStrike(t, e, 0f, e + f * (EnemyMath.HitRange(t) - 0.1f)), "前");
                Assert.IsFalse(EnemyMath.InStrike(t, e, 0f, e + f * (EnemyMath.HitRange(t) + 0.3f)), "遠い");
                Assert.IsFalse(EnemyMath.InStrike(t, e, 0f, e - f * 1.5f), "後ろ");
                Assert.Greater(EnemyMath.HitRange(t), EnemyMath.AttackStartRange(t));
            }
        }
    }
}
