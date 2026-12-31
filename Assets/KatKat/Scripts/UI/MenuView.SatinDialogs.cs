using System;
using KatKat.Meta;
using TMPro;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// Saten ek ekranları (ChatGPT 2026-12-25, SatinPanels 19–23; docs/varliklar/bant/saten_19_23): sıralama (19) ve giriş durumu (20),
    /// dil seçici (21), hesap silme onayı (22), sıralama adı (23). Bant ana oyununda (<see cref="SatinSettings"/>) eski ahşap/turuncu
    /// pencerelerin yerine geçer; veri ve akışlar aynı (LanguagePicked, DeleteAccountPressed, RankTabPressed, RankSignInPressed).
    /// </summary>
    public sealed partial class MenuView
    {
        private const string PanelDir = SatinPanel.Dir;
        private SatinPanel _satinRank;
        private RescueRankPage _rescueRank;

        private RectTransform DialogHost => _page ? _page : _safe;

        private static void Pressable(SatinPanel p, string id, Action act) => p.Click(id, act, id + "_label");

        // ---- 21 Dil --------------------------------------------------------------------------------------------------
        private void ShowLanguagePickerSatin()
        {
            SatinPanel p = null;
            p = SatinPanel.Build(DialogHost, "21_dil", null, r => r.Id == "title" ? Loc.T("ui.language") : r.Id == "lang_close_label" ? Loc.T("ui.close") : null, null, null, PanelDir);
            foreach (var lang in Loc.Languages)
            {
                var g = lang;
                bool cur = g.Code == Loc.Code;
                var t = p.Txt("lang_" + g.Code + "_label");
                if (t) { t.text = ArabicShaper.ShapeLines(g.NativeName); t.color = cur ? SatinKit.Hex("#532604") : SatinKit.Hex("#DEFAFF"); }
                p.Sprite("lang_" + g.Code, cur ? "ui/amber" : "ui/aqua"); // Okyanus: seçili amber, diğerleri aqua
                Pressable(p, "lang_" + g.Code, () => p.Close(() => { if (g.Code != Loc.Code) LanguagePicked?.Invoke(g.Code); }));
            }
            Pressable(p, "lang_close", () => p.Close());
        }

        // ---- 22 Hesap silme ------------------------------------------------------------------------------------------
        private void ShowDeleteAccountSatin()
        {
            bool busy = false;
            SatinPanel p = null;
            p = SatinPanel.Build(DialogHost, "22_hesap_sil", null, r =>
            {
                switch (r.Id)
                {
                    case "title": return Loc.T("acct.delete.title");
                    case "account_delete_label": return Loc.T("acct.delete.btn");
                    case "account_cancel_label": return Loc.T("acct.delete.cancel");
                    default: return null;
                }
            }, r => r.Id == "message_1" || r.Id == "message_2" || r.Id == "message_3", (r, card) =>
            {
                if (r.Id != "message_0") return false;
                // Açıklama dört satırlık alanda tek metin olarak kaydırılır (dile göre satır sayısı değişir).
                var rr = r.Copy(); rr.Ht = 1237f - r.Y; rr.MaxW = 0f; // HD: message_3 alt kenarına dek
                var t = SatinKit.Text(card, rr, Loc.T("acct.delete.info"));
                t.textWrappingMode = TextWrappingModes.Normal;
                t.enableAutoSizing = true; t.fontSizeMax = r.Font; t.fontSizeMin = r.Font * 0.6f;
                return true;
            }, PanelDir);
            _deleteCard = (RectTransform)p.transform;
            Pressable(p, "account_delete", () =>
            {
                if (busy) return;
                busy = true;
                p.Close(() => { _deleteCard = null; DeleteAccountPressed?.Invoke(); });
            });
            Pressable(p, "account_cancel", () => { if (!busy) p.Close(() => _deleteCard = null); });
        }

        // ---- 23 Sıralama adı -----------------------------------------------------------------------------------------
        private void ShowNameEditorSatin(string current, bool firstTime, Action<string> save, Action later)
        {
            SatinPanel p = null;
            TMP_InputField input = null;
            int min = KatKat.Game.PlayerNameRules.MinLength, max = KatKat.Game.PlayerNameRules.MaxLength;
            string info = Loc.F("acct.name.info", min, max);
            int cut = info.IndexOf(';');
            p = SatinPanel.Build(DialogHost, "23_siralama_adi", null, r =>
            {
                switch (r.Id)
                {
                    case "title": return Loc.T("acct.name.title");
                    case "hint_1": return cut > 0 ? info.Substring(0, cut + 1) : info;
                    case "hint_2": return cut > 0 ? info.Substring(cut + 1).Trim() : "";
                    case "left_placeholder": return Loc.T("acct.name.hint");
                    case "name_save_label": return Loc.T("acct.name.save");
                    case "name_later_label": return Loc.T(firstTime ? "rank.remind.later" : "acct.delete.cancel");
                    default: return null;
                }
            }, null, null, PanelDir);
            _nameCard = (RectTransform)p.transform;
            var hint2 = p.Txt("hint_2");
            string hint2Text = hint2 ? hint2.text : "";
            Color hint2Color = hint2 ? hint2.color : Color.white;

            // Metin kutusu: sb_input zemininin üstüne TMP_InputField; yer tutucu CSV yazısı.
            var box = p.Item("name_input");
            var ph = p.Txt("left_placeholder");
            if (box && ph)
            {
                var img = box.GetComponent<UnityEngine.UI.Image>();
                if (img) img.raycastTarget = true;
                var area = UiFactory.Rect("TextArea", box);
                UiFactory.Stretch(area, 40f, 40f, 10f, 10f);
                area.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
                var tx = SatinKit.MakeText(area, "Text", "", ph.fontSize, SatinKit.Hex("#083A52"), 0.07f, 0f, Color.clear);
                UiFactory.Stretch(tx.rectTransform);
                tx.alignment = TextAlignmentOptions.MidlineLeft;
                tx.enableAutoSizing = false;
                tx.richText = false;
                input = box.gameObject.AddComponent<TMP_InputField>();
                input.textViewport = area;
                input.textComponent = tx;
                input.placeholder = ph;
                input.lineType = TMP_InputField.LineType.SingleLine;
                input.characterLimit = max;
                input.richText = false;
                input.text = firstTime ? "" : (current ?? "");
                            }
            _nameInput = input;
            _nameError = hint2;

            bool Valid() => input != null && KatKat.Game.PlayerNameRules.Problem(KatKat.Game.PlayerNameRules.Clean(input.text)) == null;
            void Face()
            {
                bool ok = Valid();
                p.Sprite("name_save", ok ? "ui/amber" : "ui/sb_off");
                p.Tint("name_save_label", ok ? SatinKit.Hex("#532604") : SatinKit.Hex("#083A52"));
            }
            Face();
            if (input) input.onValueChanged.AddListener(_ =>
            {
                Face();
                if (hint2) { hint2.text = hint2Text; hint2.color = hint2Color; }
            });
            bool busy = false;
            void Submit()
            {
                if (busy || input == null) return;
                string clean = KatKat.Game.PlayerNameRules.Clean(input.text);
                string problem = KatKat.Game.PlayerNameRules.Problem(clean);
                if (problem != null)
                {
                    if (hint2) { Loc.Set(hint2, Loc.F(problem, min)); hint2.color = SatinKit.Hex("#FFBEAD"); }
                    return;
                }
                busy = true;
                p.Close(() => { _nameCard = null; _nameInput = null; _nameError = null; save?.Invoke(clean); });
            }
            if (input) input.onSubmit.AddListener(_ => Submit());
            Pressable(p, "name_save", Submit);
            Pressable(p, "name_later", () => { if (!busy) p.Close(() => { _nameCard = null; _nameInput = null; _nameError = null; later?.Invoke(); }); });
        }

        // ---- 19/20 Sıralama ------------------------------------------------------------------------------------------
        private void ShowRankingSatin(RankScreenModel m, Action back, Action info)
        {
            bool signIn = AccountsOn && NeedsSignIn != null && NeedsSignIn();
            var page = NewPage(null);
            if (KatKat.Game.GameController.RescueHomeOn && KatKat.Game.GameController.TapeIsMain)
            {
                _rescueRank = RescueRankPage.Create(page, m, signIn, new RescueRankPage.Actions
                {
                    Back = () => { _rescueRank = null; back?.Invoke(); }, Tab = s => RankTabPressed?.Invoke(s), Retry = () => RankRetryPressed?.Invoke(),
                    Login = () => RankSignInPressed?.Invoke(), Join = RankJoin, Connect = RankConnect, Name = RankNameNow?.Invoke(),
                });
                return;
            }
            string country = !string.IsNullOrEmpty(m.CountryName) ? m.CountryName : Loc.T("rank.country");
            var res = m.Result;
            var top = res != null && res.Status == LeaderboardStatus.Ready ? res.Top : null;
            var self = res?.Self ?? m.Self;
            string Stats(LeaderboardEntry e) => Loc.AutoF("ZPE {0}", e.Zpe) + "  ·  " + Loc.F("rank.level", e.Level) + "  ·  " + Loc.AutoF("Yıldız {0}", e.Stars);
            string Initial(string n) { n = (n ?? "").Trim(); return n.Length > 0 ? char.ToUpper(n[0], Loc.Culture).ToString() : "?"; }
            string Score(int s) => s > 0 ? s.ToString("N0", Loc.Culture) : "—";
            string Message()
            {
                if (m.Loading) return Loc.T("rank.loading");
                if (res == null) return "";
                switch (res.Status)
                {
                    case LeaderboardStatus.Empty: return Loc.T("rank.empty", "Henüz kimse yok.");
                    case LeaderboardStatus.NoCountry: return Loc.T("rank.nocountry", "Ülke bilinmiyor.");
                    case LeaderboardStatus.NotConnected: return Loc.T("rank.offline", "Sıralama şu an kullanılamıyor.");
                    case LeaderboardStatus.Error: return Loc.T("rank.error", "Sıralama yüklenemedi.");
                    default: return "";
                }
            }
            LeaderboardEntry At(int i) => top != null && i < top.Count ? top[i] : null;
            _satinRank = SatinPanel.Build(page, signIn ? "20_giris" : "19_siralama", null, r =>
            {
                string id = r.Id;
                switch (id)
                {
                    case "heading": return Loc.T("rank.title");
                    case "rank_world_label": return Loc.T("rank.world");
                    case "rank_tr_label": return country;
                    case "rank_login_label": return Loc.T("acct.signin.rank");
                    case "left_top": return Loc.Auto("İLK 10");
                    case "points": return Loc.T("rank.score");
                    case "left_self_header": return Loc.T("rank.your");
                    case "self_rank": return self != null && self.Rank > 0 ? self.Rank.ToString() : "—";
                    case "self_av_initial": return Initial(Loc.T("rank.you"));
                    case "left_self_name": return Loc.T("rank.you");
                    case "left_self_stats": return self != null ? Stats(self) : "";
                    case "self_score": return Score(self?.Score ?? 0);
                    case "self_note": return m.Completed >= m.MinLevels ? (res != null && res.DevSample ? Loc.T("rank.dev") : "") : Loc.F("rank.need", m.Completed, m.MinLevels);
                }
                for (int k = 1; k <= 3; k++)
                {
                    var e = At(k - 1);
                    if (id == "pod_" + k + "_av_initial") return e != null ? Initial(e.Name) : "";
                    if (id == "pod_" + k + "_name") return e?.Name ?? "";
                    if (id == "pod_" + k + "_score") return e != null ? Score(e.Score) : "";
                }
                for (int k = 1; k <= 10; k++)
                {
                    var e = At(k - 1);
                    if (id == "left_row_" + k + "_name") return e != null ? e.Name : k == 1 ? Message() : "";
                    if (id == "left_row_" + k + "_stats") return e != null ? Stats(e) : "";
                    if (id == "row_" + k + "_rank") return e != null ? e.Rank.ToString() : "";
                    if (id == "row_" + k + "_av_initial") return e != null ? Initial(e.Name) : "";
                    if (id == "row_" + k + "_score") return e != null ? Score(e.Score) : "";
                }
                return null;
            }, null, null, PanelDir);
            var p = _satinRank;
            // Boş podyum ve satırlar gizli; uzun adlar tek satırda üç nokta.
            for (int k = 1; k <= 10; k++)
            {
                bool has = At(k - 1) != null;
                if (!has) { p.Hide("row_" + k + "_av"); p.Hide("row_" + k + "_av_initial"); }
                var n = p.Txt("left_row_" + k + "_name");
                if (n) n.overflowMode = TextOverflowModes.Ellipsis;
                if (k <= 3 && !has) foreach (var s in new[] { "", "_av", "_av_initial", "_rank", "_name", "_score" }) p.Hide("pod_" + k + s);
            }
            if (At(0) == null) foreach (var c in new[] { "circle_14", "circle_21", "circle_28" }) p.Hide(c);
            else { if (At(1) == null) p.Hide("circle_14"); if (At(2) == null) p.Hide("circle_21"); }
            bool world = m.Scope == LeaderboardScope.World;
            p.Sprite("rank_world", world ? "ui/amber" : "ui/aqua");
            p.Sprite("rank_tr", world ? "ui/aqua" : "ui/amber");
            p.Tint("rank_world_label", world ? SatinKit.Hex("#532604") : SatinKit.Hex("#FFF8E8"));
            p.Tint("rank_tr_label", world ? SatinKit.Hex("#FFF8E8") : SatinKit.Hex("#532604"));
            p.Click("rank_back", () => { _satinRank = null; back?.Invoke(); }, "back_3");
            p.Click("rank_info", () => info?.Invoke(), "sb_info_5");
            Pressable(p, "rank_world", () => { if (!world) RankTabPressed?.Invoke(LeaderboardScope.World); });
            Pressable(p, "rank_tr", () => { if (world) RankTabPressed?.Invoke(LeaderboardScope.Country); });
            if (signIn)
            {
                bool busy = false;
                Pressable(p, "rank_login", () => { if (busy) return; busy = true; RankSignInPressed?.Invoke(); });
            }
        }
    }
}
