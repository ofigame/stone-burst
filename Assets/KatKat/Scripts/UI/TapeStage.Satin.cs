using System;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Oyun içi pencereler Saten paketiyle (ChatGPT 2026-12-25, 06_pause / 07_win / 08_moves / 09_time; paneller_tr.md). Tahta, HUD ve
    /// araçlar değişmez. Canlı yuvası (penguin/jump/stand) yerine bölümün gerçek canlısı TapeCritter ile çizilir; süre dolunca
    /// üstüne frost. Sonuç penceresinde dışarı dokunarak çıkılmaz. Pencere TapeStage.Tick ile sürülür.
    /// </summary>
    public sealed partial class TapeStage
    {
        private SatinPanel _satin;

        private SatinPanel SatinModal(string csv, Func<SatinKit.Row, string> text, string critterKind, string pose, string mouth, bool frost = false)
        {
            CloseSheet();
            _busy = false;
            var holder = UiFactory.Rect("Holder", _sheet);
            holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.5f);
            holder.sizeDelta = new Vector2(DW, DH);
            holder.localScale = _col.localScale;
            TapeCritter cr = null;
            _satin = SatinPanel.Build(holder, csv, holder, text, null, (r, card) =>
            {
                if (r.File == "ui/penguin.png" || r.File == "ui/jump.png" || r.File == "ui/stand.png")
                {
                    float cx = r.X + r.Wd / 2f, cy = r.Y + r.Ht / 2f;
                    cr = PanelCritter(card, critterKind, cy, r.Wd * 0.96f, cy + r.Ht * 0.44f);
                    cr.Hold(pose, mouth);
                    return true;
                }
                // Okyanus (2026-12-27): "hero" yuvası (örnek penguen) yerine bölümün gerçek canlısı; şeridin arkasından yükselir.
                if (r.Id == "hero")
                {
                    // Okyanus HD: hero satırı (örnek penguen) panelden ayrı; yerine bölümün gerçek canlısı, ayakları satır altında.
                    float w = r.Wd * 0.9f, foot = r.Y + r.Ht;
                    cr = PanelCritter(card, critterKind, foot - w * 0.5f, w, foot);
                    cr.Hold(pose, mouth);
                    return true;
                }
                if (r.File == "ui/frost.png" && !frost) return true;
                return false;
            });
            _satin.Driven = true;
            // Kazanma: üç parıltı 60 ms arayla 0,8→1 ve sönme.
            int q = 0;
            foreach (var kv in _satin.Items)
            {
                if (!kv.Key.StartsWith("spark_")) continue;
                var rt = kv.Value; var im = rt.GetComponent<Image>(); float d = 0.06f * q++;
                rt.localScale = Vector3.one * 0.8f;
                if (im) im.color = new Color(1f, 1f, 1f, 0f);
                T(0.2f + d, 0.9f, p =>
                {
                    if (!rt) return;
                    rt.localScale = Vector3.one * Mathf.Lerp(0.8f, 1f, GlassArt.EO(Mathf.Clamp01(p * 3f)));
                    if (im) im.color = new Color(1f, 1f, 1f, p < 0.35f ? p / 0.35f : 1f - (p - 0.35f) / 0.65f);
                });
            }
            if (frost && (_satin.Item("ice") ?? _satin.Item("frost_5")) is RectTransform fr)
            {
                var fi = fr.GetComponent<Image>();
                if (fi) { fi.color = new Color(1f, 1f, 1f, 0f); T(0.1f, 0.18f, p => { if (fi) fi.color = new Color(1f, 1f, 1f, p); }); }
            }
            return _satin;
        }

        private void SatinClick(SatinPanel p, string id, string label, Action act) =>
            p.Click(id, () => { Sound?.Invoke("ui-button", 0f, 1f); Haptic?.Invoke(0); act(); }, label);

        private string FirstFree()
        {
            for (int a = 0; a < _st.Rescued.Length; a++) if (!_st.Rescued[a]) return Kind(a);
            return Kind(0);
        }

        private void SatinPause()
        {
            var p = SatinModal("06_pause", r => r.Id == "summary" ? Loc.AutoF("Bölüm {0}", _lv.Id.ToString()) : null, Kind(0), "normal", "calm");
            SatinClick(p, "resume", "primaryText", () => p.Close(CloseSheet));
            SatinClick(p, "restart", "restartText", () => Go(_index));
            SatinClick(p, "home", "homeText", () => Leave());
        }

        private void SatinWin()
        {
            int last = Mathf.Max(0, _lv.Animals.Count - 1);
            bool more = _index < Levels.Count;
            // Okyanus 07: summary = kurtarılan, moves = hamle sayısı (ayrı satır).
            string Saved() => _lv.Animals.Count == 1 ? Loc.AutoF("{0} kurtarıldı", Loc.Auto(KindName(Kind(0)))) : _lv.Animals.Count + " dost kurtarıldı";
            bool ad = WinGoldOffer > 0 && Rewarded != null;
            var p = SatinModal(ad ? "07_win_ad" : "07_win", r => r.Id == "adText" ? Loc.AutoF("Reklam izle: +{0}", WinGoldOffer.ToString()) : r.Id == "animalText" ? Saved() : r.Id == "moves" ? Loc.AutoF("{0} hamle", _st.Used.ToString()) : null, Kind(last), "raised", "laugh");
            void WinGold(string why)
            {
                int g = WinGoldOffer;
                if (g <= 0) return;
                WinGoldOffer = 0;
                GrantGold?.Invoke(g, why);
                foreach (var id in new[] { "ad", "adIcon", "adText", "adGold" }) p.Hide(id);
                p.SetText("moves", Loc.AutoF("+{0} SB Gold", g.ToString()));
            }
            if (ad) SatinClick(p, "ad", "adText", () => { _autoAdStop?.Invoke(); AdOffer(p, "tape_win_gold", "moves", () => WinGold("tape_win_gold")); });
            // 2026-12-28 ödüllü geçiş reklamı: geri sayım, "Geç" ile vazgeçilir (bu turda sıradaysa).
            _autoAdStop = null;
            if (ad && WinAutoAd) AutoAdCountdown(p, "moves", Loc.AutoF("{0} hamle", _st.Used.ToString()), "tape_win_ri", () => WinGold("tape_win_ri"));
            WinAutoAd = false;
            if (more) SatinClick(p, "next", "primaryText", () => Go(_index + 1));
            else { p.Hide("next"); p.Hide("primaryText"); }
            SatinClick(p, "home", "homeText", () => Leave());
        }

        private void SatinLost()
        {
            bool stuck = !(_lv.Limited && _st.Used >= TapeRules.MoveCap(_lv, _st));
            bool ad = _lossPending && CanAdRevive;
            string help = NextHelpText(); // sonraki denemedeki karşılıksız yardım
            var p = SatinModal(ad ? "08_moves_ad" : "08_moves", r => r.Id == "title" ? (stuck ? "Bantlar kilitlendi!" : "Hamlen bitti!") : r.Id == "summary" ? help : null, FirstFree(), "raised", "worry");
            if (ad) SatinClick(p, "ad", "adText", () => AdOffer(p, "tape_moves", "summary", AdRevive));
            SatinClick(p, "retry", "primaryText", () => Go(_index));
            SatinClick(p, "home", "homeText", () => Leave());
        }

        private void SatinFrozen()
        {
            var p = SatinModal("09_time", null, FirstFree(), "raised", "worry", true);
            SatinClick(p, "proceed_9", "proceed_label", () => Go(_index));
            SatinClick(p, "map_11", "map_label", () => Leave());
        }
    }
}
