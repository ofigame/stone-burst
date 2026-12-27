using System;
using KatKat.Levels;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// Araç satın alma (ChatGPT Saten mağaza paketi 2026-12-25, 11–15/18; magaza_tr.md). Stok 0 iken araç renkli kalır, dokununca
    /// satın alma penceresi açılır. Fiyatlar (economy.csv, yayındaki basamaklar): makas 30/75, ekstra 50/130, ısı 60/150.
    /// Yeterli seçenek turkuaz; ilk dokunuş "Onayla", ikinci dokunuş satın alır (diğer seçenek ya da 4 sn onayı iptal eder).
    /// Yetersiz seçenek krem "Mağazaya git"; eksik tutar açıklamada. SB Gold düşülür, stok artar, otomatik kullanım yok.
    /// Pencere açıkken süre durur (SheetOpen), hamle/kalp/deneme etkilenmez. Kural nedeniyle kapalı araç satın almaya yönlendirmez.
    /// </summary>
    public sealed partial class TapeStage
    {
        /// <summary>SB Gold bakiyesi (GameController bağlar).</summary>
        public Func<int> GoldNow;
        /// <summary>Tek işlem: bakiye yeniden denetlenir, düşülür, kaydedilir; false ise hiçbir şey değişmez.</summary>
        public Func<int, string, bool> SpendGold;
        /// <summary>Yetersiz bakiyede mağaza (null: yalnız eksik tutar gösterilir).</summary>
        public Action OpenShop;

        public static readonly (string key, int one, int three)[] ToolPrices = { ("heat", 60, 150), ("scissors", 30, 75), ("extra", 50, 130) };

        private static (int one, int three) PriceOf(string key)
        {
            foreach (var t in ToolPrices) if (t.key == key) return (t.one, t.three);
            return (0, 0);
        }

        private bool HeatRule => _lv != null && !_lv.Freeze && !(_lv.Id == 1 && !_tutorialDone) && !TapeRules.Over(_lv, _st);
        private bool CutRule => _lv != null && !_lv.Freeze && !(_lv.Id == 1 && !_tutorialDone) && !TapeRules.Over(_lv, _st);
        private bool ExtraRule => _lv != null && !TapeRules.Over(_lv, _st) && !(_lv.Id == 1 && !_tutorialDone)
            && (_lv.Freeze ? !_extraUsedFreeze && _timeLeft > 0f : TapeRules.CanExtra(_lv, _st));

        /// <summary>Stok bitti ama kural izin veriyor: satın alma penceresi (true döner).</summary>
        private bool TryOfferBuy(string key)
        {
            if (_busy || SheetOpenForTest || SpendGold == null || GoldNow == null) return false;
            int stock = key == "heat" ? HeatStock : key == "scissors" ? CutStock : ExtraStock;
            bool rule = key == "heat" ? HeatRule : key == "scissors" ? CutRule : ExtraRule;
            if (stock > 0 || !rule) return false;
            ShowBuy(key);
            return true;
        }

        public void ShowBuyForTest(string key) => ShowBuy(key);

        private void ShowBuy(string key)
        {
            CloseSheet();
            KillHand();
            var holder = UiFactory.Rect("Holder", _sheet);
            holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.5f);
            holder.sizeDelta = new Vector2(DW, DH);
            holder.localScale = _col.localScale;
            string csv = key == "heat" ? "11_heat" : key == "scissors" ? "12_scissors" : _lv.Freeze ? "14_time" : "13_extra";
            bool ad = Rewarded != null && AdAllowed != null && AdAllowed("tape_tool");
            if (ad) csv += "_ad";
            var (one, three) = PriceOf(key);
            int gold = GoldNow();
            var p = SatinPanel.Build(holder, csv, holder, r =>
            {
                switch (r.Id)
                {
                    case "balance": return gold.ToString();
                    case "offer_0_price": return one.ToString();
                    case "offer_1_price": return three.ToString();
                    case "offer_1_discount": return (one * 3 - three) + " daha az";
                    default: return null;
                }
            }, null, null, SatinPanel.Dir);
            p.Driven = true;
            _satin = p;
            int pending = -1; float pendAt = 0f;
            void Face()
            {
                int g = GoldNow();
                p.SetText("balance", g.ToString());
                int[] cost = { one, three };
                string miss = null;
                for (int o = 0; o < 2; o++)
                {
                    bool ok = g >= cost[o];
                    p.Sprite("offer_" + o + "_1" + (o == 0 ? "3" : "7"), ok ? "ui/amber" : "ui/disabled");
                    var ink = ok ? SatinKit.Hex("#532604") : SatinKit.Hex("#083A52");
                    p.Tint("left_offer_" + o + "_qty", ink);
                    p.Tint("offer_" + o + "_price", ink);
                    p.SetText("left_offer_" + o + "_qty", pending == o ? "Onayla" : (o == 0 ? "1 adet" : "3 adet"));
                    if (o == 1) { p.Tint("offer_1_discount", ink); p.SetText("offer_1_discount", ok ? (one * 3 - three) + " daha az" : "Mağazaya git"); }
                    if (!ok && miss == null) miss = (o == 0 ? "" : "Üçlü paket için ") + (cost[o] - g) + " SB Gold eksik.";
                }
                p.SetText("hint", g >= three ? "Satın alınan araçlar stoğuna eklenir." : g >= one ? miss : "SB Gold yetersiz. " + (one - g) + " SB Gold eksik.");
                if (g < three) p.Tint("hint", SatinKit.Hex("#FFBEAD"));
                // 0. seçenekte yetersizlik yazısı fiyat solunda (15_low: offer_0_action).
                if (g < one) p.SetText("left_offer_0_qty", "1 · Mağazaya git");
            }
            Face();
            p.OnTick = dt => { if (pending >= 0 && _now - pendAt > 4f) { pending = -1; Face(); } };
            void Pick(int o)
            {
                int cost = o == 0 ? one : three, n = o == 0 ? 1 : 3;
                if (GoldNow() < cost)
                {
                    pending = -1; Face();
                    Sound?.Invoke("tape-deny", 0f, 0.55f);
                    if (OpenShop != null) OpenShop();
                    return;
                }
                if (pending != o) { pending = o; pendAt = _now; Face(); return; }
                pending = -1;
                if (!SpendGold(cost, key + "_" + n)) { Face(); return; }
                if (key == "heat") HeatStock += n; else if (key == "scissors") CutStock += n; else ExtraStock += n;
                Sound?.Invoke("crystal-chime", 0f, 0.6f);
                Haptic?.Invoke(1);
                RefreshTools(); RefreshCut();
                p.Close(CloseSheet);
            }
            SatinClick(p, "offer_0_13", "left_offer_0_qty", () => Pick(0));
            SatinClick(p, "offer_1_17", "left_offer_1_qty", () => Pick(1));
            if (ad) SatinClick(p, "ad_offer", "ad_label", () => AdOffer(p, "tape_tool", "hint", () =>
            {
                if (key == "heat") HeatStock += 1; else if (key == "scissors") CutStock += 1; else ExtraStock += 1;
                Sound?.Invoke("crystal-chime", 0f, 0.6f);
                Haptic?.Invoke(1);
                RefreshTools(); RefreshCut();
                p.Close(CloseSheet);
            }));
            SatinClick(p, "close_button", "close", () => p.Close(CloseSheet));
        }
    }
}
