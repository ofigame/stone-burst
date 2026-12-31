using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// Sıralama avatarı ve bayrağı (yapımcı 2026-12-31). Avatar: oyuncunun geçtiği son bölümde kurtardığı en ileri canlı (oyunda en geç
    /// tanışılan tür); sunucudaki bölüm sayısından bulunur, ek veri istemez. Bayraklar Resources/Flags/XX.bytes (PNG, Noto Emoji; ISO 3166-1).
    /// </summary>
    public static class RankFace
    {
        private static Dictionary<string, int> _first;
        private static readonly Dictionary<string, Texture2D> _flags = new Dictionary<string, Texture2D>();

        public static string Kind(int level)
        {
            var all = TapeStage.Levels;
            if (all == null || all.Count == 0) return "penguin";
            if (_first == null)
            {
                _first = new Dictionary<string, int>();
                foreach (var lv in all) foreach (var k in lv.Kinds) if (!_first.ContainsKey(k)) _first[k] = lv.Id;
            }
            string best = "penguin";
            int at = 0;
            foreach (var k in all[Mathf.Clamp(level, 1, all.Count) - 1].Kinds) if (_first[k] > at) { at = _first[k]; best = k; }
            return best;
        }

        /// <summary>Ülke bayrağı; kod bilinmiyorsa ya da bayrağı yoksa null.</summary>
        public static Texture2D Flag(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            code = code.ToUpperInvariant();
            if (_flags.TryGetValue(code, out var t) && t) return t;
            var b = Resources.Load<TextAsset>("Flags/" + code);
            if (!b) return null;
            t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Flag " + code, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            t.LoadImage(b.bytes, true);
            _flags[code] = t;
            return t;
        }
    }
}
