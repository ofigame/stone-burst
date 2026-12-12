using System;
using System.Collections.Generic;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// Level Art görsel bağlama tablosu (K1, kullanıcı 2026-12-12). Kaynak: <c>Resources/SwipeArt/bindings.txt</c>.
    /// Her satır bir görsel anahtarını dosyaya bağlar: yol, durum, ölçek ve çapa. Nihai görsel gelince yalnız tablo satırı
    /// değişir; kod ve bölüm geometrisi değişmez.
    /// Durumlar:
    /// - <c>final</c>: nihai, her yapıda.
    /// - <c>proto</c>: Master V2 prototip (Resources/SwipeDev), yalnız geliştirme ve test yapısında.
    /// - <c>draft</c>: Level Art konsepti (Resources/SwipeDraft), yalnız geliştirme ve test yapısında, ekranda TASLAK etiketi.
    /// - <c>missing</c>: pakette uygun parça yok; ASSET_GAP raporuna girer.
    /// Mağaza yapısında SwipeDev ve SwipeDraft klasörleri derleme dışıdır (SwipeDevBuildGuard).
    /// </summary>
    public static class SwipeArt
    {
        public const string TablePath = "SwipeArt/bindings";

        public sealed class Binding
        {
            public string Key, Path, State, Note;
            /// <summary>Bir hücre boyuna karşılık gelen görsel pikseli (ölçek).</summary>
            public float RefPx;
            /// <summary>Çapa noktası (görsel pikseli; x soldan, y üstten): hücre sınırına oturan nokta.</summary>
            public float AnchorX, AnchorY;
            public bool IsDraft => State == "draft";
            public bool IsFinal => State == "final";
        }

        private static Dictionary<string, Binding> _table;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        /// <summary>Geçici (proto/draft) görsellere izin: editör, geliştirme yapısı ve iOS test yapısı (SwipeMode.Allowed).</summary>
        public static bool TemporaryAllowed => KatKat.Game.SwipeMode.Allowed;

        /// <summary>Son ekran kurulumunda taslak görsel kullanıldı mı (TASLAK etiketi).</summary>
        public static bool UsedDraft { get; private set; }

        /// <summary>Son ekran kurulumunda istenip bulunamayan anahtarlar (rapor için).</summary>
        public static readonly List<string> Missing = new List<string>();

        public static void BeginScreen() { UsedDraft = false; Missing.Clear(); }

        /// <summary>Bağlama tablosu dışı taslak (konsept sahnesi) kullanıldı: TASLAK etiketi.</summary>
        public static void MarkDraft() => UsedDraft = true;

        public static IReadOnlyDictionary<string, Binding> Table
        {
            get
            {
                if (_table == null) _table = Parse(Resources.Load<TextAsset>(TablePath)?.text ?? "");
                return _table;
            }
        }

        /// <summary>Tabloyu yeniden okur (editör araçları ve testler).</summary>
        public static void Reload() { _table = null; Cache.Clear(); }

        public static Dictionary<string, Binding> Parse(string text)
        {
            var d = new Dictionary<string, Binding>();
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var f = line.Split('|');
                if (f.Length < 3) throw new FormatException("bindings: en az anahtar | yol | durum: " + line);
                var b = new Binding { Key = f[0].Trim(), Path = f[1].Trim(), State = f[2].Trim(), Note = f.Length > 6 ? f[6].Trim() : "" };
                if (b.State != "final" && b.State != "proto" && b.State != "draft" && b.State != "missing") throw new FormatException("bindings: bilinmeyen durum " + b.State);
                b.RefPx = f.Length > 3 ? Num(f[3], 0f) : 0f;
                b.AnchorX = f.Length > 4 ? Num(f[4], 0f) : 0f;
                b.AnchorY = f.Length > 5 ? Num(f[5], 0f) : 0f;
                if (d.ContainsKey(b.Key)) throw new FormatException("bindings: tekrar eden anahtar " + b.Key);
                d[b.Key] = b;
            }
            return d;
        }

        private static float Num(string s, float def) =>
            float.TryParse(s.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : def;

        /// <summary>
        /// Anahtarın görseli: önce verilen sırayla anahtarlar (örn. tema özel, sonra genel). Geçici görsele izin yoksa ya da
        /// dosya yoksa null; taslak kullanılırsa <see cref="UsedDraft"/>.
        /// </summary>
        public static Sprite Get(out Binding binding, params string[] keys)
        {
            binding = null;
            foreach (var k in keys)
            {
                if (!Table.TryGetValue(k, out var b) || b.State == "missing") continue;
                if (!b.IsFinal && !TemporaryAllowed) continue;
                if (!Cache.TryGetValue(b.Path, out var s)) Cache[b.Path] = s = Resources.Load<Sprite>(b.Path);
                if (s == null) continue;
                binding = b;
                if (b.IsDraft) UsedDraft = true;
                return s;
            }
            if (keys.Length > 0 && !Missing.Contains(keys[keys.Length - 1])) Missing.Add(keys[keys.Length - 1]);
            return null;
        }
    }
}
