using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using KatKat.Core;
using KatKat.Game;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>
    /// Master V2 A1 kabul testleri (17_ACCEPTANCE A1, DECISIONS D1/D8):
    /// korunan varlıklar değişmedi; yerleşim %18/%68/%14, kare hücre, 7–9 sütun, en çok 4 hedef, 4 yuva, tablet sütunu;
    /// başlangıç tahtasında hazır eşleşme yok; bayrak varsayılan kapalı.
    /// </summary>
    public sealed class SwipeA1Tests
    {
        [Serializable] private class Item { public string path; public string sha256; public string guid; }
        [Serializable] private class Baseline { public Item[] items; }

        private static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        [Test]
        public void ProtectedAssets_Unchanged()
        {
            var json = File.ReadAllText(Path.Combine(Application.dataPath, "KatKat/Tests/EditMode/Data/protected_assets.json"));
            var b = JsonUtility.FromJson<Baseline>(json);
            Assert.That(b.items.Length, Is.GreaterThanOrEqualTo(37), "Korunan varlık listesi eksik.");
            using var sha = SHA256.Create();
            foreach (var it in b.items)
            {
                var full = Path.Combine(ProjectRoot, it.path);
                Assert.That(File.Exists(full), Is.True, "Korunan dosya yok: " + it.path);
                var hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(full))).Replace("-", "").ToLowerInvariant();
                Assert.That(hash, Is.EqualTo(it.sha256), "İçerik değişti: " + it.path);
                var guid = Regex.Match(File.ReadAllText(full + ".meta"), @"guid: (\w+)").Groups[1].Value;
                Assert.That(guid, Is.EqualTo(it.guid), "GUID değişti: " + it.path);
            }
        }

        [Test]
        public void SaveSchema_VersionUnchanged()
        {
            Assert.That(KatKat.Save.SaveData.CurrentVersion, Is.EqualTo(3), "Kayıt şeması A1'de değişmez (D1).");
        }

        [Test]
        public void SwipeMode_DefaultOff()
        {
            SwipeMode.Override = null;
            bool had = PlayerPrefs.HasKey(SwipeMode.PrefKey);
            int keep = PlayerPrefs.GetInt(SwipeMode.PrefKey, 0);
            try
            {
                PlayerPrefs.DeleteKey(SwipeMode.PrefKey);
                Assert.That(SwipeMode.On, Is.False, "newSwipeMode varsayılan kapalı olmalı (D1).");
            }
            finally { if (had) PlayerPrefs.SetInt(SwipeMode.PrefKey, keep); }
        }

        private static readonly (string name, float w, float h)[] Screens =
        {
            ("telefon 16:9", 1080f, 1920f),
            ("telefon 19.5:9", 1036f, 2245f),
            ("tablet 4:3", 1247f, 1663f),
            ("ipad 2048x2732", 1243f, 1658f),
            ("dar telefon 20:9", 1005f, 2234f),
        };

        [Test]
        public void Layout_SharesAndSquareCells([Values(7, 8, 9)] int cols, [Values(6, 7, 8, 9)] int rows)
        {
            foreach (var (name, w, h) in Screens)
            {
                var safe = new LayoutRect(0f, h * 0.02f, w, h * 0.94f);
                var l = SwipeLayout.Compute(safe, cols, rows, 2.6f);
                string tag = $"{name} {cols}x{rows}";
                Assert.That(l.Top.H / safe.H, Is.EqualTo(0.18f).Within(0.001f), tag);
                Assert.That(l.BoardArea.H / safe.H, Is.EqualTo(0.68f).Within(0.001f), tag);
                Assert.That(l.Bottom.H / safe.H, Is.EqualTo(0.14f).Within(0.001f), tag);
                Assert.That(l.Bottom.Y, Is.EqualTo(safe.Y).Within(0.01f), tag);
                Assert.That(l.Top.YMax, Is.EqualTo(safe.YMax).Within(0.01f), tag);
                Assert.That(l.Cell, Is.GreaterThan(60f), tag + " hücre çok küçük");
                Assert.That(l.Grid.W, Is.EqualTo(cols * l.Cell + (cols - 1) * SwipeLayout.CellGap).Within(0.01f), tag + " kare hücre");
                Assert.That(l.Grid.H, Is.EqualTo(rows * l.Cell + (rows - 1) * SwipeLayout.CellGap).Within(0.01f), tag + " kare hücre");
                Assert.That(l.BoardArea.Contains(l.Frame), Is.True, tag + " çerçeve tahta alanına sığmalı " + l.Frame + " / " + l.BoardArea);
                Assert.That(safe.Contains(l.Column), Is.True, tag);
                Assert.That(l.Column.W, Is.LessThanOrEqualTo(safe.H * SwipeLayout.ColumnPerHeight + 0.01f), tag + " tablet sütunu sınırlı");
                for (int i = 0; i < SwipeLayout.BoosterSlots; i++)
                {
                    var (x, y) = l.SlotCenter(i);
                    Assert.That(x - l.SlotSize * 0.5f, Is.GreaterThanOrEqualTo(l.Bottom.X - 0.01f), tag + " yuva " + i);
                    Assert.That(x + l.SlotSize * 0.5f, Is.LessThanOrEqualTo(l.Bottom.XMax + 0.01f), tag + " yuva " + i);
                    Assert.That(l.SlotSize, Is.LessThanOrEqualTo(l.Bottom.H), tag);
                }
                Assert.That(l.PauseSize, Is.LessThanOrEqualTo(64f * 2.6f + 0.01f), tag + " duraklat 64 dp");
            }
        }

        [Test]
        public void Layout_RejectsOutOfRangeColumnsAndGoals()
        {
            var safe = new LayoutRect(0, 0, 1080, 1920);
            Assert.Throws<ArgumentOutOfRangeException>(() => SwipeLayout.Compute(safe, 6, 7, 2.6f));
            Assert.Throws<ArgumentOutOfRangeException>(() => SwipeLayout.Compute(safe, 10, 7, 2.6f));
            var l = SwipeLayout.Compute(safe, 7, 6, 2.6f);
            Assert.Throws<ArgumentOutOfRangeException>(() => l.GoalCenter(0, 5, 100f));
            Assert.DoesNotThrow(() => l.GoalCenter(3, 4, 100f));
        }

        [Test]
        public void FirstLevel_IsSevenBySix_NoReadyMatch()
        {
            var d = GameController.SwipeA1Level(1);
            Assert.That(d.Grid.GetLength(1), Is.EqualTo(7), "D8: 7 sütun");
            Assert.That(d.Grid.GetLength(0), Is.EqualTo(6), "D8: 6 satır");
            Assert.That(SwipeSeedBoard.HasMatch(d.Grid), Is.False);
            Assert.That(d.Goals.Count, Is.LessThanOrEqualTo(SwipeLayout.MaxGoals));
            Assert.That(d.Boosters.Length, Is.EqualTo(SwipeLayout.BoosterSlots));
        }

        [Test]
        public void SeedBoard_NoMatchAcrossSeeds()
        {
            for (int seed = 0; seed < 300; seed++)
            {
                var g = SwipeSeedBoard.Generate(7 + seed % 3, 6 + seed % 4, seed % 2 == 0 ? "RWBT" : "RWBPT", seed);
                Assert.That(SwipeSeedBoard.HasMatch(g), Is.False, "tohum " + seed);
            }
            var a = SwipeSeedBoard.Generate(7, 6, "RWBT", 42);
            var b2 = SwipeSeedBoard.Generate(7, 6, "RWBT", 42);
            Assert.That(a, Is.EqualTo(b2), "Aynı tohum aynı tahta");
        }
    }
}
