using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace BlockWorld.Tests
{
    /// <summary>UdonSharp が受け付けない書き方が、U# のスクリプトに入っていないか（Unity で初めて分かるので先に調べる）。</summary>
    public class UdonRulesTests
    {
        static string Scripts()
        {
            string d = TestContext.CurrentContext.TestDirectory;
            while (d != null && !Directory.Exists(Path.Combine(d, "Assets", "BlockWorld", "Scripts"))) d = Path.GetDirectoryName(d);
            Assert.IsNotNull(d, "Assets/BlockWorld/Scripts が見つからない");
            return Path.Combine(d, "Assets", "BlockWorld", "Scripts");
        }

        [Test]
        public void NoStaticFieldsNoOutRefNoGenerics()
        {
            var staticField = new Regex(@"^\s*(public |private |internal )?static (readonly )?[\w\[\]<>,]+ \w+\s*(=|;)");
            var outRef = new Regex(@"\b(out|ref) [A-Za-z_][\w\[\]]* \w+\s*[,)]");
            string bad = "";
            foreach (string f in Directory.GetFiles(Scripts(), "*.cs", SearchOption.AllDirectories))
            {
                string[] lines = File.ReadAllLines(f);
                for (int i = 0; i < lines.Length; i++)
                {
                    string l = lines[i];
                    if (l.TrimStart().StartsWith("//")) continue;
                    if (staticField.IsMatch(l) && !l.Contains(" const ")) bad += Path.GetFileName(f) + ":" + (i + 1) + " static の変数: " + l.Trim() + "\n";
                    if (outRef.IsMatch(l) && (l.Contains("public ") || l.Contains("static ") || l.Contains("void ") || Regex.IsMatch(l, @"^\s*(bool|int|float|string|Vector3) \w+\("))) bad += Path.GetFileName(f) + ":" + (i + 1) + " out/ref の引数: " + l.Trim() + "\n";
                    if (Regex.IsMatch(l, @"\bList<|\bDictionary<")) bad += Path.GetFileName(f) + ":" + (i + 1) + " ジェネリクス: " + l.Trim() + "\n";
                }
            }
            Assert.IsEmpty(bad, bad);
        }

        [Test]
        public void NoPlainStaticClassesInUdonScripts()
        {
            // UdonSharp からは UdonSharpBehaviour の静的メソッドしか呼べない（ただの static class は実機でエラー）
            string dir = System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../Assets/BlockWorld/Scripts");
            foreach (var f in System.IO.Directory.GetFiles(dir, "*.cs", System.IO.SearchOption.AllDirectories))
                StringAssert.DoesNotContain("static class", System.IO.File.ReadAllText(f), System.IO.Path.GetFileName(f));
        }
    
        [Test]
        public void NoUnsignedMath()
        {
            // Udon は uint の % やシフトなどが使えない（実機で「Method is not exposed to Udon」）
            string dir = System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../Assets/BlockWorld/Scripts");
            var rx = new System.Text.RegularExpressions.Regex(@"\buint\b|\b\d+u\b|\bulong\b");
            foreach (var f in System.IO.Directory.GetFiles(dir, "*.cs", System.IO.SearchOption.AllDirectories))
                foreach (var line in System.IO.File.ReadAllLines(f))
                {
                    string code = line.Split(new[] { "//" }, System.StringSplitOptions.None)[0];
                    Assert.IsFalse(rx.IsMatch(code), System.IO.Path.GetFileName(f) + ": " + line.Trim());
                }
        }

        [Test]
        public void NoTextMeshProTransform()
        {
            // Udon は TextMeshPro.transform を使えない（実機で「Method is not exposed to Udon」）。位置を動かすなら Transform を別に持つ
            string dir = System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../Assets/BlockWorld/Scripts");
            var decl = new System.Text.RegularExpressions.Regex(@"TextMeshPro(?:\[\])? +(\w+)");
            foreach (var f in System.IO.Directory.GetFiles(dir, "*.cs", System.IO.SearchOption.AllDirectories))
            {
                string src = System.IO.File.ReadAllText(f);
                foreach (System.Text.RegularExpressions.Match m in decl.Matches(src))
                {
                    string n = m.Groups[1].Value;
                    Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(src, @"\b" + n + @"(\[[^\]\n]*\])?\.transform\b"), System.IO.Path.GetFileName(f) + ": " + n + ".transform");
                }
            }
        }
    }
}
