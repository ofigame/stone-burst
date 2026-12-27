using System;
using System.Collections.Generic;
using KatKat.Meta;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Saten ayarlar sayfası (ChatGPT 2026-12-25, 03_settings.csv). Ses, titreşim, azaltılmış hareket, bildirimler bağımsız aç/kapa
    /// (130 ms geçiş); dil, kaydet, sil mevcut akışları çağırır (sil onay penceresini açar). Hesap yoksa kaydet/sil satırı gizlenir;
    /// gizlilik ve ad satırları gerekirse aynı satır biçimiyle eklenir ve satırlar panele sığacak biçimde sıkışır. Altta Harita,
    /// Sıralama, Mağaza (mevcut yönlendirmeler). Eski menü sekmeleri çizilmez.
    /// </summary>
    public sealed partial class MenuView
    {
        /// <summary>Bant ana oyunu: ayarlar Saten sayfasıyla.</summary>
        public bool SatinSettings;

        private void ShowSettingsSatin(bool sound, bool vibration, Action back, Action onLevels)
        {
            var page = NewPage(null);
            bool del = AccountsOn;
            bool save = del && (CloudSaveEnabled == null || CloudSaveEnabled());
            bool privacy = PrivacyOptionsVisible != null && PrivacyOptionsVisible();
            bool nameRow = del && NameRowOn;
            // Satırlar: CSV'deki 7 satır (y başlangıcı ve 179 px adım) + isteğe bağlı gizlilik/ad.
            var order = new List<string> { "audio", "vibrate", "motion", "language", "bell" };
            if (save) order.Add("cloud");
            if (nameRow) order.Add("name");
            if (del) order.Add("bin");
            if (privacy) order.Add("privacy");
            const float Y0 = 352f, Step0 = 165.23f; // Okyanus HD 03_settings (1080×2160)
            float step = order.Count <= 7 ? Step0 : Step0 * 7f / order.Count;
            var csvRows = new Dictionary<string, int> { { "audio", 0 }, { "vibrate", 1 }, { "motion", 2 }, { "language", 3 }, { "bell", 4 }, { "cloud", 5 }, { "bin", 6 } };
            // Her satır grubu CSV'de 7 satırlık blokta (dot, simge, yazı, çizgi, durum/düğme): kimliğe göre satır indisini bul.
            int RowOf(SatinKit.Row r)
            {
                if (r.Y < 340f || r.Y > 1460f) return -1;
                return Mathf.Clamp(Mathf.RoundToInt((r.Y - Y0 + 10f) / Step0), 0, 6);
            }
            string Kind(int row) { foreach (var kv in csvRows) if (kv.Value == row) return kv.Key; return null; }
            float Shift(int row) { var k = Kind(row); int at = k == null ? -1 : order.IndexOf(k); return at < 0 ? float.NaN : Y0 + at * step - (Y0 + row * Step0); }

            var states = new Dictionary<string, bool> { { "audio", sound }, { "vibrate", vibration }, { "motion", Motion.Reduced }, { "bell", NotifyEnabled != null && NotifyEnabled() } };
            var p = SatinPanel.Build(page, "03_settings", null, r =>
            {
                switch (r.Id)
                {
                    case "heading": return Loc.T("ui.settings");
                    case "left_audio": return Loc.T("ui.sound");
                    case "left_vibrate": return Loc.T("ui.vibration");
                    case "left_motion": return Loc.T("ui.motion");
                    case "left_language": return Loc.T("ui.language");
                    case "language_action": return ArabicShaper.ShapeLines(Loc.Current.NativeName) + "  ›";
                    case "left_bell": return Loc.T("ui.notify");
                    case "left_cloud": return Loc.T("acct.save");
                    case "cloud_action": return Loc.T("acct.save.btn");
                    case "left_bin": return Loc.T("acct.delete");
                    case "bin_action": return Loc.T("acct.delete.btn");
                    case "help1": { var n = Loc.T("ui.settingsnote"); int c = NoteCut(n); return n.Substring(0, c).TrimEnd(); }
                    case "help2": { var n = Loc.T("ui.settingsnote"); int c = NoteCut(n); return n.Substring(c).TrimStart(); }
                    case "version": return "Stone Burst " + Application.version + "  ·  OFİGAME";
                    case "nav_0": return Loc.T("ui.map");
                    case "nav_1": return Loc.T("rank.title");
                    case "nav_2": return Loc.T("shop.tab");
                    default: return null;
                }
            }, r =>
            {
                int row = RowOf(r);
                if (row < 0) return false;
                return float.IsNaN(Shift(row)); // gizli satır (hesap yok)
            });
            // Hesap satırı gizlenince alttakiler yukarı: konumları adım farkıyla kaydırılır.
            foreach (var r in p.Rows)
            {
                int row = RowOf(r);
                if (row < 0) continue;
                float d = Shift(row);
                if (float.IsNaN(d) || Mathf.Abs(d) < 0.5f) continue;
                var it = p.Item(r.Id);
                if (it) it.anchoredPosition -= new Vector2(0f, d);
            }

            void Toggle(string key, string id, Action<bool> changed)
            {
                var rt = p.Item(id);
                if (!rt) return;
                var img = rt.GetComponent<Image>();
                void Face() { if (img) img.sprite = SatinKit.S(states[key] ? "ui/on" : "ui/off", SatinPanel.Dir); }
                Face();
                p.Click(id, () =>
                {
                    states[key] = !states[key];
                    Face();
                    if (!SatinPanel.ReducedMotion) { rt.localScale = Vector3.one * 0.94f; }
                    changed(states[key]);
                    if (key == "motion") SatinPanel.ReducedMotion = states[key];
                });
            }
            Toggle("audio", "audio_state_12", v => SoundChanged?.Invoke(v));
            Toggle("vibrate", "vibrate_state_17", v => VibrationChanged?.Invoke(v));
            Toggle("motion", "motion_state_22", v => MotionChanged?.Invoke(v));
            Toggle("bell", "bell_state_33", v => NotifyChanged?.Invoke(v));
            p.Click("language_button_27", ShowLanguagePicker, "language_action");
            if (save) p.Click("cloud_button_38", () => SaveProgressPressed?.Invoke(), "cloud_action");
            if (del) p.Click("bin_button_43", ShowDeleteAccountConfirm, "bin_action");
            p.Click("circle_3", onLevels ?? back);
            p.Click("map_50", onLevels ?? back, "nav_0");
            p.Click("rank_52", () => RankPressed?.Invoke(), "nav_1");
            p.Click("shop_54", () => ShopPressed?.Invoke(), "nav_2");
            // Gizlilik / ad satırı: dil satırının görsellerini örnek alır (yalnız gerektiğinde, ör. AB).
            if (privacy) ExtraRow(p, Y0 + order.IndexOf("privacy") * step, Loc.T("ui.privacy"), Loc.T("ui.privacy.btn"), () => PrivacyOptionsPressed?.Invoke());
            if (nameRow) ExtraRow(p, Y0 + order.IndexOf("name") * step, (EditableName?.Invoke() ?? Loc.T("acct.name")), Loc.T("acct.name.btn"), () => ChangeNamePressed?.Invoke());
            if (!Application.isPlaying) p.Tick(1f);
        }

        private static void ExtraRow(SatinPanel p, float y, string label, string action, Action act)
        {
            // Okyanus HD dil satırının ölçüleri (dot_23, left_language, language_button_27, language_action).
            var dot = new SatinKit.Row { V2 = true, File = "ui/ext_old_dot.png", Id = "x_dot", X = 107f, Y = y - 3f, Wd = 88f, Ht = 81.2f, Px = 0.5f, Py = 0.5f };
            SatinKit.Img(p.Card, dot, null, SatinPanel.Dir);
            SatinKit.Text(p.Card, new SatinKit.Row { V2 = true, Id = "left_x", X = 222f, Y = y + 4.6f, Wd = 490f, Ht = 66.5f, Px = 0.5f, Py = 0.5f, Color = "#FFFFFF", Font = 44f, MaxW = 490f, Left = true }, label);
            var btn = SatinKit.Img(p.Card, new SatinKit.Row { V2 = true, File = "ui/06_pause_restart.png", Id = "x_btn", X = 719f, Y = y - 9.2f, Wd = 244f, Ht = 84.9f, Px = 0.5f, Py = 0.5f }, null, SatinPanel.Dir);
            SatinKit.Text(p.Card, new SatinKit.Row { V2 = true, Id = "x_action", X = 724f, Y = y + 1.8f, Wd = 235f, Ht = 58.2f, Px = 0.5f, Py = 0.5f, Color = "#FFFFFF", Font = 40f, MaxW = 225f }, action);
            p.Items["x_btn" + y] = btn.rectTransform;
            p.Click("x_btn" + y, act);
        }
        /// Ayar notunu iki satıra böler: ortadan sonraki ilk boşluk; boşluksuz dillerde (ja) ortadaki noktalama ya da tam orta.
        static int NoteCut(string n)
        {
            int c = n.IndexOf(' ', n.Length / 2);
            if (c > 0) return c;
            int p = n.IndexOfAny(new[] { '、', '・', '，' }, n.Length / 3);
            return p > 0 && p < n.Length - 1 ? p + 1 : n.Length / 2;
        }
    }
}
