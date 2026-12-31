using System;
using System.Collections.Generic;
using KatKat.Meta;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Bant ana oyunu: Saten pencere paketi (ChatGPT 2026-12-25) — kalp kartı (01 dolu / 02 eksik), bölgeler (04), bölüm listesi (05).
    /// Kalp kuralı ve fiyatlar değişmez: en çok 3, reklam +1, dolum 40, sınırsız 1 sa 90, 3 sa 220. Tam doluyken yalnız sınırsız
    /// teklifler. Satın alma / reklam beklerken ikinci dokunuş yok; başarısızlıkta ödül ve kesinti yok.
    /// </summary>
    public sealed partial class GameController
    {
        private SatinPanel _satinHearts, _satinList;
        private bool _heartsBusy;

        private RectTransform SatinHost()
        {
            var page = _menu != null ? _menu.TapeOverlayHost() : null;
            return page ? page : (RectTransform)_hud.transform;
        }

        private static string Clock(int sec) => (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");

        /// <summary>Bildirim izni sorusu: Okyanus penceresi (08_moves kalıbı, penguenli); metin iki satıra sarılır.</summary>
        private void ShowTapeNotifyAsk(Action yes, Action no)
        {
            TapeCritter pet = null;
            var p = SatinPanel.Build(SatinHost(), "08_moves", null, r =>
                r.Id == "title" ? Loc.T("notify.ask.title") : r.Id == "primaryText" ? Loc.T("notify.ask.yes") : r.Id == "homeText" ? Loc.T("notify.ask.no") : null,
                null, (r, card) =>
                {
                    if (r.Id == "hero")
                    {
                        // Oyundaki canlı penguen; ayakları kurdelenin üstünde.
                        pet = new TapeCritter(card, "penguin", true, 2027);
                        pet.Root.anchorMin = pet.Root.anchorMax = new Vector2(0f, 1f);
                        pet.Root.localScale = Vector3.one * (r.Wd / 512f);
                        pet.Root.anchoredPosition = new Vector2(r.X + r.Wd / 2f, -(r.Y + r.Ht - r.Wd * 0.47f));
                        pet.Hold("raised", "laugh");
                        return true;
                    }
                    if (r.Id != "summary") return false;
                    var rr = r.Copy(); rr.X = 190f; rr.Wd = 700f; rr.Y = 1000f; rr.Ht = 205f; rr.MaxW = 0f;
                    var t = SatinKit.Text(card, rr, Loc.T("notify.ask.body"));
                    t.textWrappingMode = TMPro.TextWrappingModes.Normal;
                    t.enableAutoSizing = true; t.fontSizeMax = 46f; t.fontSizeMin = 28f;
                    return true;
                }, SatinPanel.Dir);
            p.OnTick = dt => { if (pet != null && pet.Root) pet.Tick(dt); };
            bool done = false;
            void Pick(Action act) { if (done) return; done = true; p.Close(); act?.Invoke(); }
            p.Click("retry", () => Pick(yes), "primaryText");
            p.Click("home", () => Pick(no), "homeText");
        }

        private void ShowTapeHearts(Action after)
        {
            if (_satinHearts) { _satinHearts.gameObject.SetActive(false); Destroy(_satinHearts.gameObject); }
            var m = _save.Data.meta;
            long now = HeartNow;
            int n = Hearts.Count(m, now), inf = Hearts.UnlimitedSeconds(m, now);
            bool full = n >= Hearts.Max || inf > 0;
            string Status() => inf > 0 ? "Sınırsız kalp: " + Clock(Hearts.UnlimitedSeconds(m, HeartNow))
                : full ? "Kalplerin dolu!" : "Sonraki kalp: " + Clock(Hearts.SecondsToNext(m, HeartNow));
            // ChatGPT E06 (2026-12-25): 3/3 ve sınırsızda reklam satırı pasif + açıklama, 40 dolum gizli (16); eksikte 17.
            var p = SatinPanel.Build(SatinHost(), full ? "16_hearts_full" : "17_hearts_refill", null, r =>
            {
                switch (r.Id)
                {
                    case "title": return n <= 0 && inf <= 0 ? "Kalplerin bitti" : "Kalpler";
                    case "lives": return inf > 0 ? "∞" : n.ToString();
                    case "status": return Status();
                    case "cap": return inf > 0 ? "Sınırsız kalp süresince reklam gerekmez." : $"{Hearts.Max}/{Hearts.Max}  ·  Kalp eksildiğinde açılır.";
                    case "fill_price": return ShopCatalog.HeartPrice(HeartOffer.Refill).ToString();
                    case "hour_price": return ShopCatalog.HeartPrice(HeartOffer.Unlimited1h).ToString();
                    case "three_price": return ShopCatalog.HeartPrice(HeartOffer.Unlimited3h).ToString();
                    default: return null;
                }
            }, null, null, SatinPanel.Dir);
            _satinHearts = p;
            float acc = 0f;
            p.OnTick = dt => { acc += dt; if (acc >= 0.5f) { acc = 0f; p.SetText("status", Status()); } };
            void Done() { p.Close(); ShowTapeMapRefresh(); after?.Invoke(); }
            p.Click(full ? "close_25" : "close_29", () => p.Close(), "close_label");
            if (!full)
            {
                p.Click("reward_11", () =>
                {
                    if (_heartsBusy || Hearts.Count(_save.Data.meta, HeartNow) >= Hearts.Max) return;
                    _heartsBusy = true;
                    Ads.Show(AdPlacements.ExtraLife, (o, token) =>
                    {
                        _heartsBusy = false;
                        if (o == AdOutcome.Rewarded)
                        {
                            Hearts.Gain(_save.Data.meta, HeartNow, Hearts.AdHearts);
                            _save.Save();
                            _menu.ShowToast(Loc.T("hearts.gotone"), 2f);
                            Done();
                            return;
                        }
                        if (o == AdOutcome.Failed) _menu.ShowToast(Loc.T("ad.nofill"), 2.4f);
                    });
                }, "reward_label");
                p.Click("fill_14", () => SatinBuyHearts(HeartOffer.Refill, Done), "fill_name");
                p.Click("hour_19", () => SatinBuyHearts(HeartOffer.Unlimited1h, Done), "hour_name");
                p.Click("three_24", () => SatinBuyHearts(HeartOffer.Unlimited3h, Done), "three_name");
            }
            else
            {
                p.Click("hour_15", () => SatinBuyHearts(HeartOffer.Unlimited1h, Done), "hour_name");
                p.Click("three_20", () => SatinBuyHearts(HeartOffer.Unlimited3h, Done), "three_name");
            }
            if (!Application.isPlaying) p.Tick(1f);
        }

        private void SatinBuyHearts(HeartOffer o, Action done)
        {
            if (_heartsBusy) return;
            long now = HeartNow;
            if (!Wallet.BuyHearts(Meta, o, now)) { _menu.ShowToast(Loc.T("shop.noingots")); return; }
            _save.Save();
            _sound.Play(Sfx.CoinFinal);
            Haptics.Medium();
            GameAnalytics.Log("hearts_buy", ("offer", ShopCatalog.HeartKey(o)), ("ingots_left", Meta.ingots));
            TopUpTestGold();
            _menu.RefreshIngots();
            _menu.ShowToast(Loc.T(o == HeartOffer.Refill ? "hearts.got" : "hearts.inf.got"), 2f);
            done?.Invoke();
        }

        /// <summary>Kalp/külçe değişince ana sayfanın üst çubuğu.</summary>
        private void ShowTapeMapRefresh()
        {
            if (_tapeMap) ShowTapeMapAt(TapeCurrent());
        }

        // ---- 04 Bölgeler / 05 Bölüm listesi ----------------------------------------------------------------------------------------
        private void SatinListKill()
        {
            if (_satinList) { _satinList.gameObject.SetActive(false); if (Application.isPlaying) Destroy(_satinList.gameObject); else DestroyImmediate(_satinList.gameObject); }
            _satinList = null;
        }

        private int TapeDoneIn(int a, int b)
        {
            int done = 0;
            for (int k = a; k <= b && k <= TapeLevelCount; k++) if (_save.Data.meta.trialDone.Contains(TapeId(k) + "#v1")) done++;
            return done;
        }

        private void ShowTapeRegions()
        {
            SatinListKill();
            TapeMapKill();
            int regions = TapeCount / TapePack;
            // Okyanus HD 04_regions: beş ayrı kart (resim ve boş iz kartta), kilit ve ilerleme ayrı. Kilitli bölge pasif.
            int open = TestUnlockAll ? TapeLevelCount : TapeCurrent();
            bool Active(int i) => i == 0 || open > i * TapePack;
            int Done(int i) => TapeDoneIn(i * TapePack + 1, (i + 1) * TapePack);
            _satinList = SatinPanel.Build(SatinHost(), "04_regions", null, r =>
            {
                if (r.Id == "title") return "Bölgeler";
                int i = r.Id.Length > 1 && char.IsDigit(r.Id[r.Id.Length - 1]) ? r.Id[r.Id.Length - 1] - '0' : -1;
                if (i < 0 || i >= regions) return null;
                if (r.Id.StartsWith("regionName")) return TapePackTitles[i];
                if (r.Id.StartsWith("range")) return $"{i * TapePack + 1}–{(i + 1) * TapePack}";
                if (r.Id.StartsWith("progress")) return $"{Done(i)}/{TapePack}";
                return null;
            }, r => r.Id == "fill0");
            var p = _satinList;
            var fill0 = p.Rows.Find(r => r.Id == "fill0");
            var prog0 = p.Rows.Find(r => r.Id == "progress0");
            for (int i = 0; i < regions && i < 5; i++)
            {
                int pi = i, d = Done(i);
                bool act = Active(i);
                if (i > 0 && !act) continue; // kilit kartta kalır, ilerleme yok
                if (i > 0) p.Hide("lock" + i);
                var lk = p.Rows.Find(r => r.Id == "lock" + i);
                // OceanScreen: kilitli kartlarda iz kilidin sağında (x 531,6; kilit y + 16,9); ilk kartta fill0 konumu.
                float fx = i == 0 ? fill0.X : 531.6f, fy = i == 0 ? fill0.Y : lk.Y + 16.9f, full = i == 0 ? 504.1f : 411.3f, fh = i == 0 ? fill0.Ht : 46.4f;
                if (d > 0)
                {
                    var row = fill0.Copy(); row.Id = "fill" + i; row.X = fx; row.Y = fy; row.Ht = fh;
                    row.Wd = Mathf.Max(10f, full * Mathf.Clamp01(d / (float)TapePack));
                    SatinKit.Img(p.Card, row, null, SatinPanel.Dir);
                }
                if (i > 0)
                {
                    var tr = prog0.Copy(); tr.Id = "progress" + i; tr.Y = lk.Y + 23.2f;
                    var t = SatinKit.Text(p.Card, tr, $"{d}/{TapePack}");
                    p.Texts[tr.Id] = t; p.Items[tr.Id] = (RectTransform)t.transform.parent;
                }
                p.Click("region" + i, () => ShowTapeLevels(pi), "regionName" + i);
            }
            p.Click("back", () => { SatinListKill(); ShowLevels(); });
            if (!Application.isPlaying) p.Tick(1f);
            Telemetry.SetMode("tape", "regions");
        }

        private void ShowTapeLevels(int pack)
        {
            SatinListKill();
            TapeMapKill();
            int first = pack * TapePack + 1, last = Mathf.Min(TapeLevelCount, (pack + 1) * TapePack);
            var p = SatinPanel.Build(SatinHost(), "05_levels", null, r =>
            {
                if (r.Id == "title") return TapePackTitles[pack];
                if (r.Id == "context") return TapePackIntros[pack];
                if (r.Id == "scope") return "Geçtiğin bölümleri yeniden oynayabilirsin.";
                if (r.Id == "gold_value") return Meta.ingots.ToString();
                if (r.Id == "range") return $"{TapePackTitles[pack]} · {first}–{(pack + 1) * TapePack}";
                return null;
            }, r => r.Y >= 690f); // satırlar veriden, kaydırılabilir
            _satinList = p;
            // Satır şablonu (Okyanus HD): ilk bölüm satırı (y 692–866: kart, puan, yazılar, ok), adım 193,85.
            var tpl = p.Rows.FindAll(r => r.Y >= 690f && r.Y < 880f);
            const float Top = 672f, Step = 193.85f;
            var view = UiFactory.Rect("ListView", p.Card);
            SatinKit.Place(view, 0f, Top, SatinKit.W, p.Card.sizeDelta.y - Top, 0f, 1f);
            view.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            var hitBg = UiFactory.Image("Hit", view, null, new Color(1f, 1f, 1f, 0f));
            UiFactory.Stretch(hitBg.rectTransform);
            hitBg.raycastTarget = true;
            var content = UiFactory.Rect("Content", view);
            content.anchorMin = content.anchorMax = new Vector2(0f, 1f); content.pivot = new Vector2(0f, 1f);
            int count = Mathf.Max(0, last - first + 1);
            content.sizeDelta = new Vector2(SatinKit.W, count * Step + 120f);
            var sr = view.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            sr.content = content; sr.horizontal = false; sr.vertical = true; sr.movementType = UnityEngine.UI.ScrollRect.MovementType.Elastic;
            sr.scrollSensitivity = 40f; sr.viewport = view;
            SatinKit.PanelShadow();
            int open = TestUnlockAll ? TapeLevelCount : TapeCurrent(); // ilk bitirilmemiş bölüme dek açık, sonrası kilitli
            for (int i = 0; i < count; i++)
            {
                int k = first + i;
                var lv = TapeStage.Levels[k - 1];
                bool done = _save.Data.meta.trialDone.Contains(TapeId(k) + "#v1");
                bool locked = k > open;
                float dy = i * Step - Top + 24f; // içerik yereli: görünüm üstü = Top
                SatinPanel.Press(content, tpl, dy, r =>
                {
                    if (r.Id.StartsWith("score_")) return done ? "✓" : "–";
                    if (r.Id.StartsWith("left_level_")) return "Bölüm " + k;
                    if (r.Id.StartsWith("left_detail_")) return locked ? "Kilitli" : $"{lv.Tapes.Count} bant · {lv.Animals.Count} canlı" + (lv.Limited ? $" · {lv.Moves} hamle" : "");
                    return null;
                }, locked ? (System.Action)null : () => { SatinListKill(); TapePlay(k); }, locked ? 0.45f : 1f);
            }
            p.Click("back_15", () => ShowTapeRegions(), "left_regions");
            p.Click("back_4", () => ShowTapeRegions());
            p.Click("gear_8", ShowSettings);
            p.Click("gold_6", ShowShop);
            if (!Application.isPlaying) p.Tick(1f);
            Telemetry.SetMode("tape", "levels");
        }

        /// <summary>
        /// Saten Bant Mağazası (ChatGPT 10_store.csv, magaza_tr.md). Araçlar ve kalpler SB Gold ile; ilk dokunuş fiyatın yerine
        /// "Onayla", ikinci dokunuş satın alır (başka seçenek ya da 4 sn onayı iptal eder). Gerçek para kapalıyken
        /// (<see cref="ShopCatalog.IapEnabled"/>) SB Gold paketleri ve Reklamsız "Şu an kullanılamıyor"; hak varsa "Etkin".
        /// Logo orijinal Stone Burst logosu (SatinKit.Logo). Geri: önceki sahne (harita).
        /// </summary>
        private const float StoreGoldY = 340f, StoreToolsY = 768f, StoreIapBottomY = 1850f; // Okyanus HD (1080×2160)

        /// <summary>Gerçek para kapalı (2026-12-25 kullanıcı: "gerçek para ile satın almayı gizle"): SB Gold paketleri, Reklamsız ve
        /// geri yükleme çizilmez.</summary>
        private static bool IapRow(SatinKit.Row r) => !ShopCatalog.IapEnabled && (r.Y >= StoreGoldY && r.Y < StoreToolsY || r.Y >= StoreIapBottomY);

        /// <summary>10_store eski başlık satırları (çubuk, geri, logo, kalp, süre, bakiye): yerine ana sayfa üst çubuğu.</summary>
        private const float StoreHeadH = 140.307f;
        private static bool StoreHeadRow(SatinKit.Row r) => r.Y < StoreHeadH - 1f && r.Anchor != "Fill" && r.Id != "sea";

        private void ShowTapeShop()
        {
            SatinListKill();
            TapeMapKill();
            AquariumKill();
            var m = Meta;
            string pending = null; float pendAt = 0f, clock = 0f;
            var tools = new[] { ("heat", "heat"), ("scissors", "scissors"), ("extra", "extra") };
            var offers = new[] { HeartOffer.Refill, HeartOffer.Unlimited1h, HeartOffer.Unlimited3h };
            string Lives() { long now = HeartNow; return Hearts.UnlimitedSeconds(m, now) > 0 ? "∞" : Hearts.Count(m, now).ToString(); }
            string Timer()
            {
                long now = HeartNow; int inf = Hearts.UnlimitedSeconds(m, now);
                if (inf > 0) return Clock(inf);
                return Hearts.Count(m, now) >= Hearts.Max ? Loc.Auto("Dolu") : Clock(Hearts.SecondsToNext(m, now));
            }
            int Stock(string k) => k == "heat" ? TapeStage.HeatStock : k == "scissors" ? TapeStage.CutStock : TapeStage.ExtraStock;
            (int one, int three) Price(string k) { foreach (var t in TapeStage.ToolPrices) if (t.key == k) return (t.one, t.three); return (0, 0); }
            _satinList = SatinPanel.Build(SatinHost(), "10_store", null, r =>
            {
                switch (r.Id)
                {
                    case "lives": return Lives();
                    case "timer": return Timer();
                    case "balance": return m.ingots.ToString();
                    case "title": return "Bant Mağazası";
                    case "ads_price": return m.noAds ? "Etkin" : ShopCatalog.IapEnabled ? null : "Şu an kullanılamıyor";
                }
                if (r.Id.StartsWith("iap_")) return ShopCatalog.IapEnabled ? null : "Şu an kullanılamıyor";
                for (int i = 0; i < 3; i++)
                {
                    if (r.Id == "left_stock_" + i) return "Stok " + Stock(tools[i].Item1);
                    if (r.Id == tools[i].Item1 + "_one_price") return Price(tools[i].Item1).one.ToString();
                    if (r.Id == tools[i].Item1 + "_three_price") return Price(tools[i].Item1).three.ToString();
                    if (r.Id == "lives_" + i + "_price") return ShopCatalog.HeartPrice(offers[i]).ToString();
                }
                return null;
            }, r => IapRow(r) || StoreHeadRow(r), null, SatinPanel.Dir);
            var p = _satinList;
            // 2026-12-28 kullanıcı: "bant mağazasının üst katmanını düzelt, anasayfanın üst tasarımını uygula": eski başlık çubuğu
            // yerine ana sayfa üst çubuğu (solda geri); içerik çubuğun yüksekliği kadar aşağı iner.
            {
                long now0 = HeartNow;
                bool full0 = Hearts.UnlimitedSeconds(m, now0) <= 0 && Hearts.Count(m, now0) >= Hearts.Max;
                float dy = SatinPanoHome.TopBarH - StoreHeadH;
                foreach (var r in p.Rows)
                    if (r.Y >= StoreHeadH && p.Items.TryGetValue(r.Id, out var rt0) && rt0) rt0.anchoredPosition -= new Vector2(0f, dy);
                var top = SatinPanoHome.TopFor(p.Card, Lives(), full0 ? null : Timer(), m.ingots.ToString(),
                    () => { SatinListKill(); ShowLevels(); }, () => ShowHeartsCard(null), null);
                foreach (var kv in top) if (kv.Key != "bar") p.Items[kv.Key] = kv.Value;
                if (top.TryGetValue("bar", out var bar)) SatinPanel.WideHead((RectTransform)p.transform, p.Stage, bar, SatinPanoHome.TopBarH);
            }
            // Gerçek para kapalıyken SB Gold paketleri gizli: altındaki araçlar ve kalpler boşluğu kapatacak kadar yukarı çıkar.
            if (!ShopCatalog.IapEnabled)
                foreach (var r in p.Rows)
                    if (r.Y >= StoreToolsY && p.Items.TryGetValue(r.Id, out var rt) && rt) rt.anchoredPosition += new Vector2(0f, StoreToolsY - StoreGoldY);
            void Face()
            {
                p.SetText("balance", m.ingots.ToString());
                p.SetText("lives", Lives());
                p.SetText("timer", Timer());
                for (int i = 0; i < 3; i++)
                {
                    string k = tools[i].Item1; var (one, three) = Price(k);
                    p.SetText("left_stock_" + i, Loc.Auto("Stok " + Stock(k)));
                    p.SetText(k + "_one_price", pending == k + "1" ? Loc.Auto("Onayla") : one.ToString());
                    p.SetText(k + "_three_price", pending == k + "3" ? Loc.Auto("Onayla") : three.ToString());
                    bool full = offers[i] == HeartOffer.Refill && Hearts.Count(m, HeartNow) >= Hearts.Max;
                    p.SetText("lives_" + i + "_price", pending == "h" + i ? Loc.Auto("Onayla") : full ? Loc.Auto("Dolu") : ShopCatalog.HeartPrice(offers[i]).ToString());
                }
            }
            Face();
            p.OnTick = dt =>
            {
                if (pending != null && Time.unscaledTime - pendAt > 4f) { pending = null; Face(); }
                clock += dt; if (clock >= 0.5f) { clock = 0f; p.SetText("timer", Timer()); p.SetText("lives", Lives()); }
            };
            bool Arm(string key) { if (pending == key) { pending = null; return true; } pending = key; pendAt = Time.unscaledTime; Face(); return false; }
            void Short(int cost) { pending = null; Face(); _sound.Play(Sfx.Invalid); _menu.ShowToast(Loc.AutoF("{0} SB Gold eksik.", cost - m.ingots), 2f); }
            for (int i = 0; i < 3; i++)
            {
                string k = tools[i].Item1;
                foreach (int n in new[] { 1, 3 })
                {
                    int nn = n;
                    string id = k + (n == 1 ? "_one_" : "_three_") + (k == "heat" ? (n == 1 ? "40" : "43") : k == "scissors" ? (n == 1 ? "50" : "53") : (n == 1 ? "60" : "63"));
                    p.Click(id, () =>
                    {
                        var (one, three) = Price(k); int cost = nn == 1 ? one : three;
                        if (m.ingots < cost) { Short(cost); return; }
                        if (!Arm(k + nn)) return;
                        m.ingots -= cost;
                        if (k == "heat") TapeStage.HeatStock += nn; else if (k == "scissors") TapeStage.CutStock += nn; else TapeStage.ExtraStock += nn;
                        _save.Save();
                        GameAnalytics.Log("tool_buy", ("item", k + "_" + nn), ("cost", cost), ("ingots_left", m.ingots), ("from", "shop"));
                        TopUpTestGold();
                        _sound.Play(Sfx.CoinFinal); Haptics.Light();
                        Face();
                    }, k + (n == 1 ? "_one_price" : "_three_price"));
                }
                int hi = i; string[] lifeIds = { "lives_0_71", "lives_1_78", "lives_2_85" };
                p.Click(lifeIds[i], () =>
                {
                    var o = offers[hi]; int cost = ShopCatalog.HeartPrice(o);
                    if (o == HeartOffer.Refill && Hearts.Count(m, HeartNow) >= Hearts.Max) return;
                    if (m.ingots < cost) { Short(cost); return; }
                    if (!Arm("h" + hi)) return;
                    if (!Wallet.BuyHearts(m, o, HeartNow)) { Face(); return; }
                    _save.Save();
                    GameAnalytics.Log("hearts_buy", ("offer", ShopCatalog.HeartKey(o)), ("ingots_left", m.ingots), ("from", "shop"));
                    TopUpTestGold();
                    _sound.Play(Sfx.CoinFinal); Haptics.Medium();
                    Face();
                }, "lives_" + i + "_price");
            }
            if (ShopCatalog.IapEnabled)
            {
                // TODO gerçek para açılınca: ürün kataloğu, doğrulanmış işlem, geri yükleme (magaza_tr.md "Mağaza bağlantısı").
                foreach (var b in new[] { "buy_0_18", "buy_1_24", "buy_2_30", "teal_94" })
                    p.Click(b, () => _menu.ShowToast(Loc.Auto(m.noAds && b == "teal_94" ? "Etkin" : "Şu an kullanılamıyor"), 2f));
                p.Click("restore", () => _menu.ShowToast(Loc.Auto("Geri yüklenecek satın alım yok."), 2f));
            }
            _music.Enter();
            if (!Application.isPlaying) p.Tick(1f);
            GameAnalytics.Log("shop_open", ("ingots", m.ingots));
        }

        public void ShowTapeRegionsForTest() => ShowTapeRegions();
        public void ShowTapeLevelsForTest(int pack) => ShowTapeLevels(pack);
        public void ShowTapeHeartsForTest() => ShowTapeHearts(null);
    }
}
