using System;
using System.Collections.Generic;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>Kurtarma Merkezi arayüzünün ortak görselleri (Resources/Rescue); haritanın verisi <see cref="MapArt"/>.</summary>
    public static class RescueArt
    {
        public const string Dir = "Rescue/";

        [Serializable] public class Item
        {
            public string file, id, text, color, anchor;
            public float x, y, w, h, font_px, land, drop, side, fxX, fxY;
        }
        [Serializable] public class Table { public Item[] rows; }

        private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();
        /// <summary>Rescue klasöründeki dokudan 9 dilimli sprite (kenar: sol, alt, sağ, üst; piksel).</summary>
        public static Sprite Sliced(string path, Vector4 border)
        {
            if (Sprites.TryGetValue(path, out var s) && s) return s;
            var t = Resources.Load<Texture2D>(Dir + path);
            if (!t) { Debug.LogError("[KatKat] Kurtarma Merkezi görseli yok: " + path); return null; }
            return Sprites[path] = Sprite.Create(t, new Rect(0f, 0f, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }
    }
}
