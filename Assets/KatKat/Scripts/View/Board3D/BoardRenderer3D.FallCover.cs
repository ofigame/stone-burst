using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-08 (kullanıcı: "İnen bloklarda taşlardan biri buzlu olsun ... Soru işareti olmayacak buz olacak. İleri bölümlerde kasa
    /// olacak"; "Buzun içindeki taş olduğu yerde hareket etmez donmuş gibi durur"): inen bloktaki buzlu taş düşerken de buz kapağıyla,
    /// kasalı taş kasa kapağıyla görünür; oturunca hücrenin kendi buzu / kasası devralır.
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private static Sprite _previewIce, _previewCrate;

        /// <summary>Sıradaki blok penceresinde buzlu taşın üstüne konan buz kapağı.</summary>
        public static Sprite PreviewIce()
        {
            if (_previewIce != null) return _previewIce;
            var t = IceTexture(1);
            return _previewIce = t != null ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }

        /// <summary>Sıradaki blok penceresinde kasalı taşın yerine kasa.</summary>
        public static Sprite PreviewCrate()
        {
            if (_previewCrate != null) return _previewCrate;
            LoadCrateArt();
            var t = _crateTex != null ? _crateTex[1] : null;
            return _previewCrate = t != null ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }

        public void SetFallCover(StoneView3D st, bool ice, bool crate)
        {
            if (st == null) return;
            var s = S;
            if (ice && st.FallIce == null)
            {
                var q = Quad(st.transform, "FallIce", s.StoneHeight + 0.03f, new Vector3(s.CellSizeX * CapSize, 1f, s.CellSizeZ * CapSize));
                q.sharedMaterial = IceMaterial(1);
                Fade(q, 1f);
                st.FallIce = q;
            }
            // 2026-12-08 (kullanıcı: "bloktayken buz belli olmuyor yerine oturduğunda belli oluyor, bloktayken belli olsun"): düşen
            // buzlu taşa oturmuş buzdaki gibi dört yanı açık kar yatağı da eklenir (yalnız saydam kapak soluk kalıyordu).
            if (ice && st.FallSnow == null)
            {
                var q = Quad(st.transform, "FallSnow", s.StoneHeight * SnowBedHeight + 0.015f, new Vector3(s.CellSizeX * SnowBedSpread, 1f, s.CellSizeZ * SnowBedSpread));
                q.sharedMaterial = SnowMaterial(15, 0, 63);
                Fade(q, 1f);
                st.FallSnow = q;
            }
            if (st.FallIce != null && st.FallIce.enabled != ice) st.FallIce.enabled = ice;
            if (st.FallSnow != null && st.FallSnow.enabled != ice) st.FallSnow.enabled = ice;
            if (crate && st.FallCrate == null)
            {
                LoadCrateArt();
                if (_crateTex != null && _crateTex[1] != null)
                {
                    var size = NaturalGems ? new Vector3(TileBody * s.CellSizeX, 1f, TileBody * s.CellSizeZ) : new Vector3(s.StoneWidth * 1.08f, 1f, s.StoneDepth * 1.08f);
                    var q = Quad(st.transform, "FallCrate", s.StoneHeight + 0.012f, size);
                    q.sharedMaterial = CrateMat(1);
                    Fade(q, 1f);
                    st.FallCrate = q;
                }
            }
            if (st.FallCrate != null && st.FallCrate.enabled != crate) st.FallCrate.enabled = crate;
        }
    }
}
