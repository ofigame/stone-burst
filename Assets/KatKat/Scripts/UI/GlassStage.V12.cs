using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-20 Cam Atlas V1.2 (kullanıcı: "11-20'yi yap ve testte sadece bu 20 bölüm olsun"): ChatGPT içerik yol haritasının ilk dilimi.
    /// Tek vuruşluk destek (W, L11) ve hücreye bağlı buz örtüsü (L16). Nötr malzeme: kül ağacı #C7C4BF + #595959 çapraz çıta;
    /// buz örtüsü #F4F4F4 %86 iki karşı köşe başlığı, #555555 kenar, ortası açık. ChatGPT'nin Brace_One / Frost_Caps görselleri
    /// Resources/Glass/Art'a gelince onlar kullanılır; yoksa aynı ölçülerle kodla çizilir.
    /// </summary>
    public sealed partial class GlassStage
    {
        private static readonly Color Ash = GlassArt.Hex(0xC7C4BF), AshSlat = GlassArt.Hex(0x595959);
        // 2026-12-20 kullanıcı: "her şeyi gri oluşturacak. Bunun önüne geçelim": buz doğal rengiyle, mavi-beyaz.
        private static readonly Color FrostCap = GlassArt.Hex(0xE6F6FF, 0.92f), FrostEdge = GlassArt.Hex(0x4E9CCB);

        private static Sprite OptionalArt(string name) => Resources.Load<Texture2D>("Glass/Art/" + name) != null ? GlassArt.Sheet(name) : null;

        /// <summary>2026-12-20 kullanıcı: "bizim zaten kasa ve çelik kasamız var onları kullanalım": W ana oyunun ahşap kasası,
        /// T/D çelik kasası (D ezik: hafif koyu ve eğik).</summary>
        private Image MakeCrate(RectTransform parent, char kind, float size)
        {
            var img = GlassArt.Pic("Crate", parent, GlassArt.Res(kind == 'W' ? "DropHud/Crate/CrateWood" : "DropHud/Crate/CrateSteel"), kind == 'D' ? GlassArt.Hex(0xC9C9C9) : Color.white);
            img.preserveAspect = true;
            Mid(img.rectTransform, 0f, 0f, size, size);
            if (kind == 'D') img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -4f);
            return img;
        }

        /// <summary>Destek: 0.94p kül ağacı plaka, tek geniş çapraz çıta.</summary>
        private Image MakeBrace(RectTransform parent, float size)
        {
            var spr = OptionalArt("Brace_One");
            if (spr != null)
            {
                var img = GlassArt.Pic("Brace", parent, spr, Color.white);
                Mid(img.rectTransform, 0f, 0f, size * 0.96f / 0.94f, size * 0.96f / 0.94f);
                return img;
            }
            var plate = GlassArt.Box("Brace", parent, Ash, 0.15f * size);
            Mid(plate.rectTransform, 0f, 0f, size, size);
            var rim = GlassArt.Box("Rim", plate.transform, GlassArt.Hex(0x8A8781, 0.85f), 0.15f * size, Mathf.Max(2f, size * 0.025f));
            UiFactory.Stretch(rim.rectTransform);
            var sheen = GlassArt.Box("Sheen", plate.transform, GlassArt.A(Color.white, 0.28f), 0.12f * size);
            Mid(sheen.rectTransform, 0f, size * 0.30f, size * 0.80f, size * 0.16f);
            var slat = GlassArt.Box("Slat", plate.transform, AshSlat, 0.05f * size);
            Mid(slat.rectTransform, 0f, 0f, size * 1.0f, size * 0.20f);
            slat.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var slatHi = GlassArt.Box("SlatHi", slat.transform, GlassArt.A(Color.white, 0.18f), 0.03f * size);
            Mid(slatHi.rectTransform, 0f, size * 0.05f, size * 0.92f, size * 0.04f);
            foreach (var d in new[] { new Vector2(-0.33f, 0.33f), new Vector2(0.33f, -0.33f) })
            {
                var pin = GlassArt.Pic("Pin", plate.transform, GlassArt.Disc(), GlassArt.Hex(0x3E3E3E));
                Mid(pin.rectTransform, d.x * size, d.y * size, size * 0.08f, size * 0.08f);
            }
            return plate;
        }

        /// <summary>Buz örtüsü: hücreye bağlı, taş üstünde; iki karşı köşe başlığı ve ince grafit kenar, orta 0.56p açık.</summary>
        private Image MakeFrost(Transform parent, string name, float size)
        {
            // Ana oyunun buzu (blok indirme, tek vuruşluk doku): taşı saran saydam mavi-beyaz buz.
            var spr = ClearIce();
            if (spr != null)
            {
                var ice = UiFactory.Image(name, parent, spr, Color.white);
                ice.raycastTarget = false;
                ice.rectTransform.sizeDelta = new Vector2(size, size);
                return ice;
            }
            var root = UiFactory.Image(name, parent, null, new Color(0f, 0f, 0f, 0f));
            root.raycastTarget = false;
            root.rectTransform.sizeDelta = new Vector2(size, size);
            var edge = GlassArt.Box("Edge", root.transform, GlassArt.A(FrostEdge, 0.55f), 0.16f * size, Mathf.Max(2f, size * 0.02f));
            UiFactory.Stretch(edge.rectTransform);
            var film = GlassArt.Box("Film", root.transform, GlassArt.Hex(0xBFE6FA, 0.22f), 0.16f * size);
            UiFactory.Stretch(film.rectTransform);
            foreach (var d in new[] { new Vector2(-1f, 1f), new Vector2(1f, -1f) })
            {
                var cap = GlassArt.Box("Cap", root.transform, FrostCap, 0.14f * size);
                Mid(cap.rectTransform, d.x * size * 0.31f, d.y * size * 0.31f, size * 0.34f, size * 0.34f);
                var capEdge = GlassArt.Box("CapEdge", cap.transform, GlassArt.A(FrostEdge, 0.8f), 0.14f * size, Mathf.Max(1.5f, size * 0.015f));
                UiFactory.Stretch(capEdge.rectTransform);
                var hi = GlassArt.Box("Hi", cap.transform, GlassArt.A(Color.white, 0.9f), 0.04f * size);
                Mid(hi.rectTransform, -d.x * size * 0.02f, size * 0.09f, size * 0.20f, size * 0.035f);
            }
            return root;
        }

        private static Sprite _clearIce;

        /// <summary>2026-12-21 kullanıcı ("buzlu taş sönük renkte duruyor"): ana oyunun buz dokusu korunur, yalnız ortadaki beyaz sis
        /// filmi %88 inceltilir; kenar bandı, kırağı ve kabarcıklar aynı kalır, taşın rengi parlak görünür.</summary>
        private static Sprite ClearIce()
        {
            if (_clearIce != null) return _clearIce;
            var src = KatKat.Board3D.BoardRenderer3D.PreviewIce();
            if (src == null) return null;
            var tex = src.texture;
            Color32[] px;
            try { px = tex.GetPixels32(); } catch { return _clearIce = src; }
            for (int k = 0; k < px.Length; k++)
            {
                var c = px[k];
                if (c.a == 0 || c.a > 140) continue;
                c.a = (byte)(c.a * 0.12f);
                px[k] = c;
            }
            var t = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, true) { name = "GlassIce", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px);
            t.Apply(true, false);
            return _clearIce = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>Test: ekranda görünen buz örtüsü hücreleri.</summary>
        public System.Collections.Generic.List<int> FrostCellsForTest()
        {
            var r = new System.Collections.Generic.List<int>();
            for (int i = 0; i < N; i++) if (_ice[i] && _ice[i].gameObject.activeInHierarchy) r.Add(i);
            return r;
        }

        /// <summary>Test: ekranda görünen destek hücreleri.</summary>
        public System.Collections.Generic.List<int> BraceCellsForTest()
        {
            var r = new System.Collections.Generic.List<int>();
            for (int i = 0; i < N; i++) if (_sv[i] != null && _sv[i].Kind == 'W' && _sv[i].Rt && _sv[i].Rt.gameObject.activeInHierarchy) r.Add(i);
            return r;
        }

        private Image BraceIcon(RectTransform parent, float size)
        {
            var icon = GlassArt.Pic("Icon", parent, GlassArt.Res("DropHud/Crate/CrateWood"), Color.white);
            icon.preserveAspect = true;
            return icon;
        }

        private Image FrostIcon(RectTransform parent, float size)
        {
            var spr = OptionalArt("HUD_Frost");
            if (spr != null) return GlassArt.Pic("Icon", parent, spr, Color.white);
            var holder = UiFactory.Image("Icon", parent, null, new Color(0f, 0f, 0f, 0f));
            var plate = GlassArt.Box("Plate", holder.transform, GlassArt.Hex(0x2F86B8), 0.2f * size);
            Mid(plate.rectTransform, 0f, 0f, size * 0.86f, size * 0.86f);
            MakeFrost(plate.transform, "Frost", size * 0.78f);
            return holder;
        }
    }
}
