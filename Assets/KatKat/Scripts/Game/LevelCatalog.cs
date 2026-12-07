using System;
using System.Collections;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Ana bölümler: Resources/Drop/drop_0001…1000.json. Açılışta yalnız adlar kurulur; bölüm ilk istendiğinde ayrıştırılır ve saklanır.
    /// </summary>
    public sealed class LevelCatalog
    {
        public readonly LazyLevels Levels;
        public readonly List<string> LoadErrors = new List<string>();
        private readonly string[] _names;
        private readonly Dictionary<string, int> _index;

        public int Count => _names.Length;

        private LevelCatalog(string[] names)
        {
            _names = names;
            _index = new Dictionary<string, int>(names.Length);
            for (int i = 0; i < names.Length; i++) _index[names[i]] = i;
            Levels = new LazyLevels(this);
        }

        /// <summary>Son yüklemenin kaynağı ("drop").</summary>
        public static string LastSource { get; private set; } = "";

        /// <summary>2026-12-07: ana oyun blok indirme bölümleri (Resources/Drop/drop_0001…, tools/drop-levels.js). Eski 1000 bölüm silindi.</summary>
        public const bool MainDrop = true;
        public const int MainDropCount = 1000;

        public static string IdFor(int number) => "drop_" + number.ToString("0000");

        public static LevelCatalog Load()
        {
            var dn = new string[MainDropCount];
            for (int i = 0; i < dn.Length; i++) dn[i] = IdFor(i + 1);
            LastSource = "drop";
            return new LevelCatalog(dn);
        }

        /// <summary>Bölüm kimliği (ayrıştırmadan): dosya adı.</summary>
        public string IdAt(int i) => _names[i];

        public int IndexOf(string id) => id != null && _index.TryGetValue(id, out int i) ? i : -1;

        /// <summary>Bütün bölümleri ayrıştırır (testler/araçlar). Hataları döndürür; kimlik ≠ dosya adı da hatadır.</summary>
        public List<string> ParseAll()
        {
            for (int i = 0; i < Count; i++)
            {
                var l = Levels[i];
                if (l != null && l.Id != _names[i]) LoadErrors.Add($"{_names[i]}.json: kimlik '{l.Id}' dosya adıyla aynı değil");
            }
            return LoadErrors;
        }

        private readonly Dictionary<int, LevelData> _parsed = new Dictionary<int, LevelData>();

        private LevelData Get(int i)
        {
            if (i < 0 || i >= _names.Length) throw new ArgumentOutOfRangeException(nameof(i));
            if (_parsed.TryGetValue(i, out var d)) return d;
            var ta = KatKat.View.Res.Load<TextAsset>("Drop/" + _names[i]);
            try
            {
                d = ta != null ? LevelParser.Parse(ta.text, _names[i] + ".json") : null;
                if (d == null) LoadErrors.Add(_names[i] + ".json: bulunamadı");
            }
            catch (FormatException e)
            {
                d = null;
                LoadErrors.Add(e.Message);
                Debug.LogError("[KatKat] Seviye okunamadı: " + e.Message);
            }
            if (ta != null) Resources.UnloadAsset(ta);
            _parsed[i] = d; // hatalı bölüm de saklanır (her erişimde yeniden denenmez)
            return d;
        }

        /// <summary>Levels[i]: ilk erişimde ayrıştırır. Okunamayan bölüm null döner (StartLevel hata ekranı gösterir).</summary>
        public sealed class LazyLevels : IReadOnlyList<LevelData>
        {
            private readonly LevelCatalog _c;
            internal LazyLevels(LevelCatalog c) { _c = c; }
            public LevelData this[int index] => _c.Get(index);
            public int Count => _c.Count;
            public IEnumerator<LevelData> GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
