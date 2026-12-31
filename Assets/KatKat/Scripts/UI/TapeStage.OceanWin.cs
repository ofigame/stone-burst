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

        private MonoBehaviour _winHost;
        private IWinModal _win;

        /// <summary>Okyanus panosu: bu zafer beşli grubun son yeni zaferi (kutlama penceresinde KURTAR).</summary>
        public bool RescueNext;
        /// <summary>Okyanus panosu: zafer sonrası ardışık ilk geçilen bölüm sayısı ve bu zafer ilerletti mi (kutlama penceresindeki küçük pano).</summary>
        public int PanoN = -1;
        public bool PanoNew;
        private OceanPano _mini;
        private RescueWin _miniStars;
        /// <summary>Yakalama: kutlama penceresindeki küçük pano bu N ile yeni zafer gibi kurulur (-1 kapalı).</summary>
        public static int PanoTestN = -1;

        /// <summary>Patron bölümü: bölüm verisinde bayrak yok, paket kuralı her 25. bölüm (2026-12-28).</summary>
        public static bool IsBoss(int level) => level > 0 && level % BossEvery == 0;
        public const int BossEvery = 25;

        private bool WinAlive(IWinModal m) => _winHost && ReferenceEquals(_win, m);

        private void OceanWin()
        {
            CloseSheet();
            _busy = false;
            bool boss = IsBoss(_index);
            var host = UiFactory.Stretch(UiFactory.Rect(boss ? "OceanBoss" : "OceanWin", _sheet));
            IWinModal m;
            if (boss) { var b = host.gameObject.AddComponent<OceanBossModal>(); _winHost = b; m = b; }
            else { var w = host.gameObject.AddComponent<OceanWinModal>(); _winHost = w; m = w; }
            m.Safe = (RectTransform)_col.parent;
            _win = m;
            int total = WinGoldBase;
            bool more = _index < Levels.Count;
            bool Offer() => WinGoldOffer > 0 && Rewarded != null;
            m.Label("title", Loc.Auto(boss ? "Muhteşem!" : "Harika!"));
            if (boss) m.Label("boss", Loc.Auto("Patron Bölümü"));
            // 2026-12-29 ChatGPT: beşli grubun son yeni zaferinde "Sonraki" yerine KURTAR; ana sayfadaki büyük kurtarmaya gider.
            if (PanoTestN >= 0) { PanoN = PanoTestN; PanoNew = true; RescueNext = PanoTestN > 0 && PanoTestN % 5 == 0; }
            bool rescue = RescueNext && more, build = false;
            RescueNext = false;
            // Haritada sıradaki yapının eşiği ve bedeli tamamsa ana düğme KUR; reklam ödülünden sonra yeniden bakılır.
            void NextText() { build = more && BuildReady != null && BuildReady(); m.Label("nextText", Loc.Auto(build ? "KUR" : rescue ? "KURTAR" : "Sonraki bölüm")); }
            NextText();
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
                float k = count == 1 && !boss ? 0.86f : 1f;
                cr.Root.localScale = Vector3.one * (s * k / 512f);
                cr.Root.anchoredPosition = new Vector2(0f, s * k * 0.48f);
                cr.Hold("raised", "laugh");
                _free.Add(cr);
                // Sevinç: 2,8 sn arayla yüzgeç sallama (bant kurtarma sevinci), arada gülen bekleme.
                void Cheer()
                {
                    if (!cr.Root || !WinAlive(m) || !m.Visible) return;
                    cr.Rescue();
                    After(Mathf.Max(0.5f, cr.RescueSec), () => { if (cr.Root) cr.Hold("raised", "laugh"); });
                    After(2.8f, Cheer);
                }
                After(0.25f + 0.12f * i, Cheer);
                return null;
            }, total, Offer(), SatinPanel.ReducedMotion);
            _miniStars = null;
            if (m is OceanWinModal wm)
            {
                if (WinStars > 0 && wm.Card) _miniStars = new RescueWin(wm.Card, new Vector2(261f, -171f), WinStars, WinPiece, WinLevel, SatinPanel.ReducedMotion);
                else MiniPano(wm, rescue);
            }
            else if (m is OceanBossModal bm && WinStars > 0) _miniStars = new RescueWin(bm.MiniHost(), new Vector2(251f, -240f), WinStars, WinPiece, WinLevel, SatinPanel.ReducedMotion);
            if (boss)
            {
                // Paket: kilit 960 ms, açılma 1160 ms, külçe 1540 ms.
                After(0.96f, () => { if (WinAlive(m) && m.Visible) Sound?.Invoke("ui-button", 0f, 0.8f); });
                After(1.54f, () => { if (WinAlive(m) && m.Visible) Sound?.Invoke("star-gain", 0f, 0.8f); });
            }
            else After(1.04f, () => { if (WinAlive(m) && m.Visible) Sound?.Invoke("star-gain", 0f, 0.7f); });

            void Grant(string why)
            {
                int g = WinGoldOffer;
                if (g <= 0) return;
                WinGoldOffer = 0;
                GrantGold?.Invoke(g, why);
                total += g;
                NextText();
            }
            bool countdown = WinAutoAd && Offer();
            WinAutoAd = false;
            m.Pressed += id =>
            {
                Sound?.Invoke("ui-button", 0f, 1f);
                Haptic?.Invoke(0);
                countdown = false;
                if (id == "next" && build) { BuildPressed?.Invoke(); Leave(); return; }
                if (id == "next" && rescue) { Leave(); return; }
                if (id == "next")
                {
                    Go(_index + 1);
                    if (WinAlive(m) && m.Visible) m.Resume(total, Offer()); // geçiş iptal edildiyse (kalp kapısı)
                }
                else if (id == "map") Leave();
                else if (id == "ad")
                {
                    if (_adBusy || !Offer()) { m.Resume(total, Offer()); return; }
                    _adBusy = true;
                    Rewarded("tape_win_gold", ok =>
                    {
                        _adBusy = false;
                        if (!WinAlive(m)) return; // eski ekranın gecikmiş yanıtı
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
                    if (!countdown || !WinAlive(m) || !m.Visible || m.Waiting || _adBusy || !Offer()) { if (WinAlive(m)) m.Label("adText", baseText); return; }
                    if (left > 0) { m.Label("adText", baseText + " · " + left); left--; After(1f, Step); return; }
                    m.Label("adText", baseText);
                    var run = RewardedInterstitial ?? Rewarded;
                    if (run == null) return;
                    _adBusy = true;
                    run("tape_win_ri", ok =>
                    {
                        _adBusy = false;
                        if (!WinAlive(m)) return;
                        if (ok) Grant("tape_win_ri");
                        m.Resume(total, Offer());
                    });
                }
                After(2f, Step);
            }
        }

        private void OceanWinTick(float dt)
        {
            if (_winHost) _win.Tick(dt);
            if (_miniStars != null) { if (_miniStars.Root) _miniStars.Tick(dt); else _miniStars = null; }
            if (_mini != null && _mini.Root) _mini.Tick(dt); else _mini = null;
        }

        /// <summary>
        /// 2026-12-29 ChatGPT kararı: 1–4. yeni zaferde ödül kartının solunda küçük kurtarma panosu (kart yereli 144,41 234×260);
        /// bant kart göründükten sonra (1,2 sn) 450 ms'de çözülür. 5. zaferde kristalli pano parlar, kurtarma ana sayfada (KURTAR).
        /// Tekrar oynanan bölümde pano olduğu gibi, ilerlemez.
        /// </summary>
        private void MiniPano(OceanWinModal wm, bool rescue)
        {
            _mini = null;
            if (PanoN < 0 || !wm.Card) return;
            int n = PanoN;
            var p = new OceanPano(wm.Card);
            _mini = p;
            p.Yerlestir(new Vector2(144f + 117f, 41f + 130f), 234f, 260f);
            p.AzHareket = SatinPanel.ReducedMotion;
            p.Cue = s => Sound?.Invoke("stone-swap", 0f, 0.7f);
            if (PanoNew && n > 0)
            {
                int hedef = 1 + (n - 1) % 5, cycle = (n - 1) / 5;
                p.Canli(SatinPanoHome.CycleKind(cycle));
                if (hedef == 5 || rescue) { p.Goster(4); p.Parla = true; return; }
                p.Goster(hedef - 1);
                After(1.2f, () =>
                {
                    if (_mini != p || !p.Root) return;
                    p.Ilerle(hedef);
                    KatKat.Game.GameAnalytics.Log("panel_step_shown", ("step", hedef), ("cycle", cycle + 1), ("level", n), ("where", "win"));
                });
            }
            else
            {
                int step = n % 5;
                p.Canli(SatinPanoHome.CycleKind(n / 5));
                p.Goster(step);
            }
        }

        public bool WinOpenForTest => _winHost && _win.Visible;
        public void PressWinForTest(string id) { if (_win is OceanWinModal w) w.Choose(id); else if (_win is OceanBossModal b) b.Choose(id); }
    }
}
