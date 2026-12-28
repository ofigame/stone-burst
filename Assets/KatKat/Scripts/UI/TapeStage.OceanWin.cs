using System;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// Okyanus bölüm sonu kutlaması (ChatGPT 2026-12-28, OceanWinModal). İlk kazanmada SB Gold ödülü varken açılır; ödülsüz
    /// tekrarlarda eski Saten kazanma penceresi kalır (paket: "ödül olmayan tekrarlarda mevcut ödülsüz akışı koru"). Kurtarılan
    /// canlılar (en çok 3, tekrarlı tür ayrı ayrı) oyunun kendi TapeCritter animasyonlarıyla yuvalarda sevinir. Reklam: ödülü
    /// 3'e katla (temel ödülün iki katı eklenir), ilk 7 bölümde yok; sıradaysa 5 sn geri sayımlı ödüllü geçiş reklamı.
    /// </summary>
    public sealed partial class TapeStage
    {
        /// <summary>Bu kazanmada denetleyicinin verdiği (kaydedilmiş) SB Gold; 0 = ödülsüz tekrar, eski pencere.</summary>
        public int WinGoldBase;

        private OceanWinModal _win;

        private void OceanWin()
        {
            CloseSheet();
            _busy = false;
            var host = UiFactory.Stretch(UiFactory.Rect("OceanWin", _sheet));
            var m = host.gameObject.AddComponent<OceanWinModal>();
            m.Safe = (RectTransform)_col.parent;
            _win = m;
            int total = WinGoldBase;
            bool more = _index < Levels.Count;
            bool Offer() => WinGoldOffer > 0 && Rewarded != null;
            m.Label("title", Loc.Auto("Harika!"));
            m.Label("nextText", Loc.Auto("Sonraki bölüm"));
            m.Label("adText", Loc.Auto("Ödülü 3’e katla"));
            m.Label("map", Loc.Auto("Haritaya dön"));
            m.Label("currency", "SB Gold");
            if (!more) m.HideNext();
            int count = Mathf.Clamp(_lv.Animals.Count, 1, 3);
            m.Show(count, (i, slot) =>
            {
                float s = slot.sizeDelta.x;
                var cr = new TapeCritter(slot, Kind(i), true, 31337 + i);
                cr.Root.anchorMin = cr.Root.anchorMax = new Vector2(0.5f, 0f);
                // Tek canlı yuvası (523) başlığa bindiği için %86; ayaklar yuva altında kalır.
                float k = count == 1 ? 0.86f : 1f;
                cr.Root.localScale = Vector3.one * (s * k / 512f);
                cr.Root.anchoredPosition = new Vector2(0f, s * k * 0.48f);
                cr.Hold("raised", "laugh");
                _free.Add(cr);
                // Sevinç: 2,8 sn arayla yüzgeç sallama (bant kurtarma sevinci), arada gülen bekleme.
                void Cheer()
                {
                    if (!cr.Root || _win != m || !m.Visible) return;
                    cr.Rescue();
                    After(Mathf.Max(0.5f, cr.RescueSec), () => { if (cr.Root) cr.Hold("raised", "laugh"); });
                    After(2.8f, Cheer);
                }
                After(0.25f + 0.12f * i, Cheer);
                return null;
            }, total, Offer(), SatinPanel.ReducedMotion);
            After(1.04f, () => { if (_win == m && m.Visible) Sound?.Invoke("star-gain", 0f, 0.7f); });

            void Grant(string why)
            {
                int g = WinGoldOffer;
                if (g <= 0) return;
                WinGoldOffer = 0;
                GrantGold?.Invoke(g, why);
                total += g;
            }
            bool countdown = WinAutoAd && Offer();
            WinAutoAd = false;
            m.Pressed += id =>
            {
                Sound?.Invoke("ui-button", 0f, 1f);
                Haptic?.Invoke(0);
                countdown = false;
                if (id == "next")
                {
                    Go(_index + 1);
                    if (m && _win == m && m.Visible) m.Resume(total, Offer()); // geçiş iptal edildiyse (kalp kapısı)
                }
                else if (id == "map") Leave();
                else if (id == "ad")
                {
                    if (_adBusy || !Offer()) { m.Resume(total, Offer()); return; }
                    _adBusy = true;
                    Rewarded("tape_win_gold", ok =>
                    {
                        _adBusy = false;
                        if (!m || _win != m) return; // eski ekranın gecikmiş yanıtı
                        if (ok) Grant("tape_win_gold");
                        m.Resume(total, Offer());
                    });
                }
            };
            // Ödüllü geçiş reklamı: düğmeler açıldıktan sonra 5 sn geri sayım ("Ödülü 3'e katla · 5"); Sonraki/Harita vazgeçirir.
            if (countdown)
            {
                int left = AutoAdSeconds;
                string baseText = Loc.Auto("Ödülü 3’e katla");
                void Step()
                {
                    if (!countdown || !m || _win != m || !m.Visible || m.Waiting || _adBusy || !Offer()) { if (m && _win == m) m.Label("adText", baseText); return; }
                    if (left > 0) { m.Label("adText", baseText + " · " + left); left--; After(1f, Step); return; }
                    m.Label("adText", baseText);
                    var run = RewardedInterstitial ?? Rewarded;
                    if (run == null) return;
                    _adBusy = true;
                    run("tape_win_ri", ok =>
                    {
                        _adBusy = false;
                        if (!m || _win != m) return;
                        if (ok) Grant("tape_win_ri");
                        m.Resume(total, Offer());
                    });
                }
                After(2f, Step);
            }
        }

        private void OceanWinTick(float dt)
        {
            if (_win) _win.Tick(dt);
        }

        public bool WinOpenForTest => _win && _win.Visible;
    }
}
