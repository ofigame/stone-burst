using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art S01 "Kum saati" (2026-12-12; ChatGPT StoneBurst_Modular_10_S01). Tema hourglass:
    /// kum kanalı = paketin kum dokulu düz/köşe/T parçası (W02 maskeli kanal kancalarını paylaşır; çerçeve yok, kum
    /// geldikçe belirginleşir), boğazda çelik tıkaç (hp3..hp1), tahtanın üstünde ve altında altın kapak, iki yanda sütun,
    /// kaynakta dökülen kum (4 kare × 80 ms), çıkışta kum ağzı. Paket FX'leri dama kalıntılı: kullanılmadı.
    /// Görseller SwipeDraft/modular/S01 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string SdDir = "SwipeDraft/modular/S01/";

        private bool ModularSand => E != null && E.Level.Theme == "hourglass" && SwipeArt.TemporaryAllowed;

        private Image _sdFall;
        private float _sdT;

        /// <summary>Boğaz tıkacı: can oranına göre hp3/hp2/hp1.</summary>
        private void SdPlug(RectTransform rt, int hp, int max)
        {
            int idx = Mathf.Clamp(Mathf.CeilToInt(hp * 3f / Mathf.Max(1, max)), 1, 3);
            var img = UiFactory.Image("Plug", rt, WiSprite("plug/hp" + idx), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            float e = _stoneSize * 0.05f;
            UiFactory.Stretch(img.rectTransform, -e, -e, -e, -e);
        }

        /// <summary>Kaynak: kapaktan dökülen kum; çıkış: kum ağzı (tahtanın altında).</summary>
        private void SdMouth(Transform parent, Vector2 p, float cell, bool source)
        {
            if (source)
            {
                _sdFall = UiFactory.Image("SandFall", parent, WiSprite("sand/fall_0"), Color.white);
                _sdFall.raycastTarget = false; _sdFall.preserveAspect = true;
                Place(_sdFall.rectTransform, p.x, p.y + cell * 0.55f, cell * 1.1f, cell * 1.1f);
                return;
            }
            var img = UiFactory.Image("Outlet", parent, WiSprite("outlet/mouth"), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            Place(img.rectTransform, p.x, p.y - cell * 0.85f, cell * 2.2f, cell * 1.1f);
        }

        /// <summary>Kum saati kapakları (üst/alt) ve yan sütunlar: tahtanın dışında, çerçevenin üstünde.</summary>
        private void BuildHourglass()
        {
            _sdT = 0f;
            if (!ModularSand) return;
            var g = Layout.Grid;
            float P = Layout.Cell + SwipeLayout.CellGap;
            var root = UiFactory.Rect("Hourglass", _root);
            UiFactory.Stretch(root);
            Image Part(string sprite, float cx, float cy, float w, float h)
            {
                var img = UiFactory.Image(System.IO.Path.GetFileName(sprite), root, WiSprite(sprite), Color.white);
                img.raycastTarget = false; img.preserveAspect = true;
                Place(img.rectTransform, cx, cy, w, h);
                return img;
            }
            Part("hourglass/left", g.X - P * 0.62f, g.CenterY, P * 1.0f, g.H + P * 0.9f);
            Part("hourglass/right", g.X + g.W + P * 0.62f, g.CenterY, P * 1.0f, g.H + P * 0.9f);
            Part("hourglass/top", g.CenterX, g.YMax + P * 0.62f, g.W + P * 1.9f, P * 1.0f);
            Part("hourglass/bottom", g.CenterX, g.Y - P * 0.62f, g.W + P * 1.9f, P * 1.0f);
        }

        private void SdTick(float dt)
        {
            if (!ModularSand || !_sdFall) return;
            _sdT += dt;
            _sdFall.sprite = WiSprite("sand/fall_" + (Mathf.FloorToInt(_sdT / 0.08f) % 4));
        }
    }
}
