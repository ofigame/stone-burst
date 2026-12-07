using KatKat.Game;
using NUnit.Framework;
using UnityEngine;

namespace KatKat.Tests
{
    /// <summary>2026-12-07: katalog blok indirme bölümlerini (Resources/Drop) adlarla kurar; bölüm istenince okunur.</summary>
    public class CatalogIndexTests
    {
        [Test]
        public void Load_DropCatalog_LazyParse()
        {
            var c = LevelCatalog.Load();
            Assert.AreEqual("drop", LevelCatalog.LastSource);
            Assert.AreEqual(1000, c.Count);
            Assert.AreEqual("drop_0038", c.IdAt(37));
            Assert.AreEqual("drop_0038", c.Levels[37].Id, "bölüm istenince okunuyor");
            Assert.AreEqual("drop3d", c.Levels[0].TrialType);
        }
    }
}

namespace KatKat.Tests
{
    /// <summary>v10 P1.5: dünya katmanı oyunun bölge yapısıyla uyumlu.</summary>
    public class WorldWiringTests
    {
        [Test]
        public void WorldConfig_LoadsFromResources_AndMatchesMapRegions()
        {
            Assert.AreEqual(KatKat.View.ThemeDefinition.RegionSize, KatKat.Meta.WorldCatalog.RegionSize, "harita bölgesi = dünya bölgesi");
            var w = KatKat.Meta.WorldCatalog.Parse(Resources.Load<TextAsset>("Worlds/worlds")?.text);
            var c = LevelCatalog.Load();
            var all = w.All(c.Count);
            Assert.AreEqual(2, all.Count);
            Assert.AreEqual("drop_0500", c.IdAt(all[0].LastIndex));
            Assert.AreEqual("drop_0501", c.IdAt(all[1].FirstIndex));
            foreach (var d in all) Assert.AreEqual(0, d.FirstIndex % KatKat.View.ThemeDefinition.RegionSize);
        }
    }
}
