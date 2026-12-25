using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-24 (yapımcı: "anasayfanın üst kısmı bizim orjinal tasarım olsun kalp sb gold. logomuz bölge çubuğu sarkan ipli menü"):
    /// bant ana sayfası menünün gerçek harita sayfasında kurulur. Üst kabuk (kalp, SB Gold, logo, bölge plakası, iple sarkan sütunlar,
    /// ayarlar) olduğu gibi kalır; küre harita görünümü, alt sekme çubuğu ve küre düğmeleri gizlenir; yerine Saten Denizler haritası
    /// kabuğun altına yerleşir. Bölge plakası bant bölgesinin adını ve aralığını gösterir.
    /// </summary>
    public partial class MenuView
    {
        /// <summary>Doluysa bölge plakası bunu gösterir (bant ana sayfası).</summary>
        internal string TapeRegionName, TapeRegionChip;

        /// <summary>Bant bölge/paket listesi başlığı ("Deneme Bölümleri" yerine); null: deneme listesi.</summary>
        public string TapeListTitle, TapeListSub;

        /// <summary>Harita sayfası açıksa bant ana sayfası için kabuğun altında tam ekran yer açar; yoksa null.</summary>
        public RectTransform TapeHomeHost(string regionName, string regionChip)
        {
            var m = _map;
            if (_page == null || m == null || m.Viewport == null) return null;
            TapeRegionName = regionName;
            TapeRegionChip = regionChip;
            m.Viewport.gameObject.SetActive(false);
            foreach (var n in new[] { "ReturnToLevel", "PageDown", "Tabs" })
            {
                var t = _page.Find(n);
                if (t == null) continue;
                var cg = t.GetComponent<CanvasGroup>();
                if (!cg) cg = t.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = 0f; cg.interactable = false; cg.blocksRaycasts = false;
            }
            // 2026-12-24 yapımcı: "ip menüleri kaldır" → iple sarkan sütunlar (ZPE, günlük, sıralama, test, yıldız hedefi) gizli.
            var shell = _page.Find("TopShell");
            if (shell != null)
                foreach (Transform c in shell)
                    if (c.name.EndsWith(HangSuffix) || c.name == "StarGoal") c.gameObject.SetActive(false);
            if (m.Card != null) UiFactory.Kill(m.Card.gameObject);
            if (m.CardBack != null) UiFactory.Kill(m.CardBack.gameObject);
            m.Card = null; m.CardBack = null;
            if (m.Head != null) HeaderCard(m.Head, 0, 1, 100, m.StarSum);
            var old = _page.Find("TapeHome") as RectTransform;
            var host = old != null ? old : UiFactory.Stretch(UiFactory.Rect("TapeHome", _page));
            host.SetSiblingIndex(m.Viewport.GetSiblingIndex() + 1);
            return host;
        }

        /// <summary>Kabuğun da üstünde tam ekran katman (akvaryum); sayfa yoksa null.</summary>
        public RectTransform TapeOverlayHost() => _page;

        /// <summary>Bant ana sayfası kapanınca plaka yeniden küre bölgesini gösterir.</summary>
        public void TapeHomeClear() { TapeRegionName = null; TapeRegionChip = null; }
    }
}
