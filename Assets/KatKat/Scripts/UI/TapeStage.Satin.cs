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
            if (frost && _satin.Item("frost_5") is RectTransform fr)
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
            var p = SatinModal("06_pause", r => r.Id == "summary" ? "Bölüm " + _lv.Id : null, Kind(0), "normal", "calm");
            SatinClick(p, "resume_8", "resume_label", () => p.Close(CloseSheet));
            SatinClick(p, "restart_10", "restart_label", () => Go(_index));
            SatinClick(p, "map_12", "map_label", () => Leave());
        }

        private void SatinWin()
        {
            int last = Mathf.Max(0, _lv.Animals.Count - 1);
            bool more = _index < Levels.Count;
            var p = SatinModal("07_win", r => r.Id == "summary" ? RescuedLine() : null, Kind(last), "raised", "laugh");
            if (more) SatinClick(p, "proceed_11", "proceed_label", () => Go(_index + 1));
            else { p.Hide("proceed_11"); p.Hide("proceed_label"); }
            SatinClick(p, "map_13", "map_label", () => Leave());
        }

        private void SatinLost()
        {
            bool stuck = !(_lv.Limited && _st.Used >= TapeRules.MoveCap(_lv, _st));
            var p = SatinModal("08_moves", r => r.Id == "title" ? (stuck ? "Bantlar kilitlendi!" : "Hamlen bitti!") : null, FirstFree(), "raised", "worry");
            SatinClick(p, "proceed_8", "proceed_label", () => Go(_index));
            SatinClick(p, "map_10", "map_label", () => Leave());
        }

        private void SatinFrozen()
        {
            var p = SatinModal("09_time", null, FirstFree(), "raised", "worry", true);
            SatinClick(p, "proceed_9", "proceed_label", () => Go(_index));
            SatinClick(p, "map_11", "map_label", () => Leave());
        }
    }
}
