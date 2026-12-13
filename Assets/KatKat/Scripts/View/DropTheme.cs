using System;
using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// Blok indirme görsel teması (2026-12-07, kullanıcı: "bu temalar 10 bölümde bir değişecek"; "başka temalarda vericem. yine yanlardaki
    /// borderları kaldır mor ile aynı tarz olacak tamamen"). 0. tema mor (Resources/DropRef), diğerleri Resources/DropThemes/&lt;ad&gt;
    /// (tools/drop-theme.js keser; sıra DropThemes/list.txt). Düzen her temada aynı; yalnız görseller ve kodla çizilen zemin/yazı renkleri
    /// değişir. Bir parça temada yoksa mor temadaki kullanılır. Taş görselleri (DropRef/stones) bütün temalarda ortak.
    /// </summary>
    public static class DropTheme
    {
        private const string Base = "DropRef";
        private static string[] _folders;
        private static int _index;
        private static Info _info;

        /// <summary>Tema değişince (HUD görselleri yeniden atanır).</summary>
        public static event Action Changed;

        /// <summary>Temalar: mor + listedekiler.</summary>
        public static string[] Folders
        {
            get
            {
                if (_folders != null) return _folders;
                var list = Resources.Load<TextAsset>("DropThemes/list");
                var names = list != null ? list.text.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
                _folders = new string[names.Length + 1];
                _folders[0] = Base;
                for (int i = 0; i < names.Length; i++) _folders[i + 1] = "DropThemes/" + names[i].Trim();
                return _folders;
            }
        }

        /// <summary>Testlerde/editörde zorla tema (null: bölüme göre).</summary>
        public static int? Override;

        public static int Index => _index;

        /// <summary>2026-12-13 Drop, Match &amp; Move prototipi (kullanıcı: "Yeni üst ve alt ekranı yap, assetleri oyuna tak"): yalnız Test
        /// listesindeki anında eşleşme bölümlerinde (dropInstant) Resources/DropThemes/dmm önce aranır (tools/dmm_tema.ps1 üretir);
        /// eksik parça mor temadan gelir. Ana oyunda null.</summary>
        public static string ProtoFolder { get; private set; }
        public static bool ProtoOn => ProtoFolder != null;

        /// <summary>Tema ya da prototip değiştikçe artar (taş görseli önbellekleri buna göre yenilenir).</summary>
        public static int Version { get; private set; }

        public static void SetProto(string folder)
        {
            if (folder == ProtoFolder) return;
            ProtoFolder = folder;
            _info = null;
            Version++;
            Changed?.Invoke();
        }
        public static string Folder => Folders[Mathf.Clamp(_index, 0, Folders.Length - 1)];

        /// <summary>Bölüm numarasına (1 tabanlı) göre tema: 1–10 mor, 11–20 ikinci tema … sırayla döner.</summary>
        public static void SetLevel(int level)
        {
            int n = Folders.Length;
            int want = Override ?? (Mathf.Max(0, level - 1) / 10) % Mathf.Max(1, n);
            want = Mathf.Clamp(want, 0, n - 1);
            if (want == _index && _info != null) return;
            _index = want;
            _info = null;
            Version++;
            Changed?.Invoke();
        }

        public static Sprite Sprite(string name)
        {
            if (ProtoFolder != null) { var p = Resources.Load<Sprite>(ProtoFolder + "/" + name); if (p != null) return p; }
            var s = _index > 0 ? Resources.Load<Sprite>(Folder + "/" + name) : null;
            return s != null ? s : Resources.Load<Sprite>(Base + "/" + name);
        }

        public static Texture2D Texture(string name)
        {
            if (ProtoFolder != null) { var p = Resources.Load<Texture2D>(ProtoFolder + "/" + name); if (p != null) return p; }
            var t = _index > 0 ? Resources.Load<Texture2D>(Folder + "/" + name) : null;
            return t != null ? t : Resources.Load<Texture2D>(Base + "/" + name);
        }

        /// <summary>Temanın kodla çizilen renkleri ve çerçeve ölçüleri (theme.json; mor temada aşağıdaki varsayılanlar).</summary>
        public static Info Current
        {
            get
            {
                if (_info != null) return _info;
                _info = new Info();
                var json = ProtoFolder != null ? Resources.Load<TextAsset>(ProtoFolder + "/theme") : _index > 0 ? Resources.Load<TextAsset>(Folder + "/theme") : null;
                if (json != null)
                {
                    try { JsonUtility.FromJsonOverwrite(json.text, _info); } catch (Exception e) { Debug.LogWarning("DropTheme: " + e.Message); }
                }
                return _info;
            }
        }

        [Serializable]
        public sealed class FrameInfo
        {
            public float texW = 575f, texH = 787f, inL = 56f, inT = 58f, inR = 59f, inB = 59f;
            public float sliceL = 200f, sliceR = 200f, sliceT = 200f, sliceB = 64f, pxPerCell = 105f;
        }

        [Serializable]
        public sealed class Info
        {
            public string name = "mor";
            public string floorCell = "#9268D6", floorCellTop = "#9A71DE", floorLine = "#7448BC", floorHi = "#AA84EA", floorShadow = "#330A5C";
            public string outline = "#2A084A";
            public FrameInfo frame = new FrameInfo();

            public static Color Parse(string hex, Color fallback) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;
            public Color FloorCell => Parse(floorCell, new Color32(146, 104, 214, 255));
            public Color FloorCellTop => Parse(floorCellTop, new Color32(154, 113, 222, 255));
            public Color FloorLine => Parse(floorLine, new Color32(116, 72, 188, 255));
            public Color FloorHi => Parse(floorHi, new Color32(170, 132, 234, 255));
            public Color FloorShadow => Parse(floorShadow, new Color(0.20f, 0.04f, 0.36f));
            public Color Outline => Parse(outline, new Color32(0x2A, 0x08, 0x4A, 0xFF));
        }
    }
}
