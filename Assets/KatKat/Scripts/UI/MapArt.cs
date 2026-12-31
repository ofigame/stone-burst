using System;
using System.Collections.Generic;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// Takımadalar haritasının verisi (ChatGPT P03–P03.2, yapımcı onayı 2026-12-31): Resources/Rescue/Map. Projelerin dizini
    /// (yerlesim.json "rows" sırası) kayıtta kimlikle tutulur; kurulum sırası kamera.json'daki ada sırasıdır.
    /// </summary>
    public static class MapArt
    {
        public const string Dir = "Rescue/Map/";

        [Serializable] public sealed class Row
        {
            public string id, art, role;
            public int level, gold, index;
            public float x, y, w, h;
            public string[] requires;
            public bool flip;
            /// <summary>Şehir: toz ve gölge iki ayakta (köprü, kemer).</summary>
            public bool split;
            /// <summary>Ayağın merkeze uzaklığı (genişliğin oranı).</summary>
            public float foot;
            public Vector2 Pos => new Vector2(x, y);
        }
        [Serializable] private sealed class Layout { public string name; public float sea; public Row[] @base, rows; }

        [Serializable] public sealed class Island { public string id; public float x, y, fitW, fitH, zoom; public string[] projects; }
        [Serializable] public sealed class Camera { public float panMaxX, panMaxY, returnDelay, returnSec; public Island[] rows; }

        [Serializable] public sealed class CloudPart
        {
            public string art;
            public float x, y, w, h, ampX, ampY, period, phase, exitX, exitY, delay, duration;
            public bool flip;
            public int layer;
        }
        [Serializable] public sealed class CloudRow { public string id; public CloudPart[] parts; }
        [Serializable] public sealed class Timing { public float duration, cloudStart, landStart, landEnd, coastStart, coastEnd; }
        [Serializable] public sealed class Clouds { public CloudRow[] rows; public Timing transition; }

        private static T Json<T>(string file) => JsonUtility.FromJson<T>(Resources.Load<TextAsset>(Dir + file).text);

        private static Layout _layout;
        private static Layout Data => _layout ??= Json<Layout>("yerlesim");
        /// <summary>Ada zeminleri ve iki palmiye.</summary>
        public static Row[] Ground => Data.@base;

        // ---- Şehir (101. bölümden sonra; ChatGPT P05+): her semt kendi klasöründe, hepsi aynı biçimde. Klasörü olmayan semt bulutlu kalır.
        [Serializable] public sealed class Path { public float x, y; }
        [Serializable] public sealed class Resident { public string unlock, species, mode; public float w, h, secondsOneWay; public Path[] path; }
        [Serializable] private sealed class Residents { public Resident[] rows; }
        /// <summary>Bir semt: zemin, yapılar, inşaat temelleri (yapıyla aynı sırada) ve sakinler.</summary>
        public sealed class District { public string Id, Name; public int First, Island; public float Sea; public Row[] Ground, Rows, Bases; public Resident[] Animals; }

        /// <summary>Takımadaların proje ve ada sayısı; şehir bunların ardından gelir.</summary>
        public const int IslandProjects = 16, IslandCount = 7;
        private static readonly string[] Packs = { "M002", "M003", "M004", "M005" };
        private static District[] _city;
        private static Row[] _projects;
        public static District[] City { get { Merge(); return _city; } }
        /// <summary>16 ada projesi, ardından semtlerin projeleri (dizin kayda yazılmaz, kimlik yazılır).</summary>
        public static Row[] Projects { get { Merge(); return _projects; } }
        /// <summary>Projenin semti; ada projesiyse null.</summary>
        public static District DistrictOf(int project) { foreach (var d in City) if (project >= d.First && project < d.First + d.Rows.Length) return d; return null; }

        private static void Merge()
        {
            if (_projects != null) return;
            var all = new List<Row>(Data.rows);
            var cam = Json<Camera>("kamera");
            var islands = new List<Island>(cam.rows);
            var city = new List<District>();
            foreach (var id in Packs)
            {
                string dir = "Sehir/" + id + "/";
                if (!Resources.Load<TextAsset>(Dir + dir + "yerlesim")) break;
                var l = Json<Layout>(dir + "yerlesim");
                var b = Json<Layout>(dir + "katmanlar").rows;
                Array.Sort(b, (x, y) => x.index.CompareTo(y.index));
                city.Add(new District { Id = id, Name = l.name, Sea = l.sea, First = all.Count, Island = islands.Count, Ground = l.@base, Rows = l.rows, Bases = b, Animals = Json<Residents>(dir + "canlilar").rows });
                all.AddRange(l.rows);
                islands.AddRange(Json<Camera>(dir + "kamera").rows);
            }
            cam.rows = islands.ToArray();
            _camera = cam; _city = city.ToArray(); _projects = all.ToArray();
        }

        private static Row[] _extra;
        /// <summary>Projeye bağlı ek parçalar (E–G köprüsü, fok, kaydırak, penguen).</summary>
        public static Row[] Extra => _extra ??= Json<Layout>("katmanlar").rows;
        private static Camera _camera;
        public static Camera Cam { get { Merge(); return _camera; } }
        private static Clouds _clouds;
        /// <summary>Bulut yerleri: adalar ve şehrin bütün semtleri (henüz gelmeyen semt de bulutla örtülür).</summary>
        public static Clouds Sky
        {
            get
            {
                if (_clouds != null) return _clouds;
                var c = Json<Clouds>("bulut_yer");
                if (City.Length > 0)
                {
                    var rows = new List<CloudRow>(c.rows);
                    rows.AddRange(Json<Clouds>("Sehir/bulut_yer").rows);
                    c.rows = rows.ToArray();
                }
                return _clouds = c;
            }
        }

        private static int[] _order, _islandOf;
        /// <summary>Kurulum sırası: proje dizinleri. Ada bitmeden sonraki adanın projesi gelmez.</summary>
        public static int[] Order { get { Sort(); return _order; } }
        /// <summary>Projenin adası (dizine göre).</summary>
        public static int IslandOf(int project) { Sort(); return _islandOf[project]; }

        private static void Sort()
        {
            if (_order != null) return;
            var s = new List<int>();
            var of = new int[Projects.Length];
            for (int k = 0; k < Cam.rows.Length; k++)
                foreach (var id in Cam.rows[k].projects) { int i = Index(id); s.Add(i); of[i] = k; }
            _islandOf = of;
            _order = s.ToArray();
        }

        public static int Index(string id) => Array.FindIndex(Projects, r => r.id == id);

        /// <summary>Sıradaki kurulacak proje; hepsi bittiyse -1.</summary>
        public static int Next(bool[] built)
        {
            foreach (int i in Order) if (!built[i]) return i;
            return -1;
        }

        /// <summary>Üzerinde çalışılan ada (hepsi bittiyse sonuncu).</summary>
        public static int ActiveIsland(bool[] built) { int n = Next(built); return n < 0 ? Cam.rows.Length - 1 : IslandOf(n); }

        public static Texture2D Tex(string file)
        {
            var t = Resources.Load<Texture2D>(Dir + file);
            if (!t) Debug.LogError("[KatKat] Harita görseli yok: " + file);
            return t;
        }

        /// <summary>Hedef kartında ve zafer penceresinde görünen çizim.</summary>
        public static string Icon(int project) => Projects[project].art;
        /// <summary>Haritadaki çizim: samur boş kabuğun önünde canlı oturur.</summary>
        public static string Scene(int project) => Projects[project].art == "samur" ? "kabuk" : Projects[project].art;

        /// <summary>Üzerinde çalışılan yerin tamamlanan / toplam yapısı ("3/11").</summary>
        public static string Count(bool[] built)
        {
            if (Next(built) < 0 && City.Length == Packs.Length) { int all = built.Length - IslandProjects; return all + "/" + all; } // şehir bitti
            int k = ActiveIsland(built), a = k < IslandCount ? 0 : City[k - IslandCount].First, n = k < IslandCount ? IslandProjects : City[k - IslandCount].Rows.Length, d = 0;
            for (int i = a; i < a + n; i++) if (built[i]) d++;
            return d + "/" + n;
        }

        /// <summary>Zafer anında haritayı arka planda yükler: ana sayfaya geçiş takılmasın.</summary>
        public static void Preload(bool[] built)
        {
            if (!Application.isPlaying) return;
            int active = ActiveIsland(built);
            foreach (var d in City)
                if (d.Island <= active) foreach (var set in new[] { d.Ground, d.Rows, d.Bases }) foreach (var r in set) Resources.LoadAsync<Texture2D>(Dir + r.art);
            foreach (var f in new[] { "kiyi", "kiyi_ada", "Sea/Yuzey", "Sea/Resif", "Sea/Kiyik", "arsa", "cekic", "toz", "sihir_yildiz" }) Resources.LoadAsync<Texture2D>(Dir + f);
            foreach (var r in Ground) Resources.LoadAsync<Texture2D>(Dir + r.art);
            Resources.LoadAsync<AudioClip>(RescueArt.Dir + "Sfx/land"); Resources.LoadAsync<AudioClip>(RescueArt.Dir + "Sfx/magic");
        }
    }
}
