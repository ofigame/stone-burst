using System.IO;
using System.Linq;
using KatKat.Levels;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>
    /// Yayın bölümleri (2026-12-07: blok indirme, Resources/Drop/drop_0001…1000, tools/drop-levels.js).
    /// <see cref="LevelsDir"/> diğer testlerin Resources kökünü bulmak için de kullanılır.
    /// </summary>
    public class ProductionLevelTests
    {
        public static string LevelsDir()
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), System.AppContext.BaseDirectory })
            {
                var d = new DirectoryInfo(start);
                while (d != null)
                {
                    var p = Path.Combine(d.FullName, "Assets", "KatKat", "Resources", "Drop");
                    if (Directory.Exists(p)) return p;
                    d = d.Parent;
                }
            }
            Assert.Fail("Resources/Drop bulunamadı");
            return null;
        }

        [Test]
        public void DropLevels_1000_Sequential_Drop3d()
        {
            var files = Directory.GetFiles(LevelsDir(), "drop_*.json").OrderBy(f => f, System.StringComparer.Ordinal).ToArray();
            Assert.AreEqual(1000, files.Length, "1000 ana bölüm");
            for (int i = 0; i < files.Length; i++)
            {
                var d = LevelParser.Parse(File.ReadAllText(files[i]), Path.GetFileName(files[i]));
                Assert.AreEqual($"drop_{i + 1:0000}", d.Id);
                Assert.AreEqual("drop3d", d.TrialType, d.Id);
                Assert.AreEqual(i + 1, d.DropLevel, d.Id);
                Assert.LessOrEqual(d.Width, 11, d.Id + ": en çok 11 kolon");
                Assert.IsTrue(d.Goals.Count > 0 || d.DropWater > 0, d.Id + ": görev ya da akış malzemesi var");
            }
        }
    }
}
