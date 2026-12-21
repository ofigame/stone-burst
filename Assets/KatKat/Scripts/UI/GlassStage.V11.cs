using System;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// Cam Atlas V1.1 (ChatGPT QA belgesi docs/varliklar/tasarim_v1/qa/Glass_Atlas_QA_v1_1.md, 2026-12-20 kullanıcı onayı):
    /// bölüm talimatları, L01 hazır iniş çizgileri, nişan önizlemesi, son roket şansı ve Bitir, özel taş etki alanı, zafer akışı
    /// (parça birleşmesi → kart → koleksiyona uçuş), Test altını defteri, kompakt duraklatma ve kayıp kartları.
    /// </summary>
    public sealed partial class GlassStage
    {
        // ---- Talimatlar (P1.3) ------------------------------------------------------------------------------------------------
        private bool _l1Done, _l2Done, _l3Done, _l7Taught, _l7Showing, _l11Done, _l14Shown, _l16Done;
        private int _dry;
        private float _bombAt = -100f, _tipUntil;
        private string _tip, _lessonShown;
        private RectTransform _endBtn;
        private bool _socketLifted;
        private Vector2[] _socketBase;

        private void ResetLessons()
        {
            _l1Done = _l2Done = _l3Done = _l7Taught = _l7Showing = _l11Done = _l14Shown = _l16Done = false;
            _dry = 0;
            _bombAt = -100f;
            _tipUntil = 0f;
            _tip = null;
            _lessonShown = null;
            _targeting = false;
            if (_cue) _cue.text = "";
            if (_cueRight) _cueRight.text = "";
            LiftSocket(false);
        }

        private void Tip(string key, float dur) { _tip = Loc.T(key); _tipUntil = _now + dur; AnLesson(key, "shown"); }

        private bool HasOnBoard(params char[] kinds)
        {
            for (int i = 0; i < N; i++) if (Array.IndexOf(kinds, _st.Board[i]) >= 0) return true;
            return false;
        }

        private bool AnyRow()
        {
            for (int i = 0; i < N; i++) if (_st.Board[i] != '.') return true;
            return false;
        }

        /// <summary>Hamle bitti ama tepside roket var ve hedef kaldı: kayıp açılmaz, tepsi ve satır seçimi açık kalır (P0.3).</summary>
        private bool LastChance => _st != null && TrayOn && !_over && _st.MovesLeft <= 0 && _st.TrayRockets > 0 && GlassRules.Units(_st, _lv) > 0 && AnyRow();

        private string StandingLesson()
        {
            switch (_lv.Id)
            {
                case 1: return !_l1Done ? "sb.lesson.01" : RibbonOn && _st.Slot == 0 ? "sb.lesson.ribbon" : null;
                case 2: return _l2Done || _railDrag ? null : "sb.lesson.02";
                case 3: return _l3Done ? null : "sb.lesson.03";
                case 4: return HasOnBoard('H', 'V') ? "sb.lesson.04" : null;
                case 5: return !HasOnBoard('O') ? null : _now - _bombAt < 1.4f ? "sb.lesson.05" : "sb.lesson.bombTap";
                case 7: return _l7Showing ? "sb.lesson.07" : null;
                case 11: return _l11Done ? null : "sb.lesson.brace";
                case 16: return _l16Done ? null : "sb.lesson.frost";
                default: return null;
            }
        }

        /// <summary>Tepsideki tek yazı yuvası: canlı girdi &gt; çözülme/kart &gt; tek talimat ya da ipucu. 118 ms O girer, 72 ms I çıkar.</summary>
        private void UpdateLesson()
        {
            if (_lv == null || _st == null || _cue == null) return;
            bool modal = _openSheet != null || _over;
            string text = null;
            bool end = !modal && !_busy && !_targeting && LastChance;
            if (!modal)
            {
                if (_targeting) text = Loc.T("sb.tray.rocket.aim");
                else if (_busy || end) text = null;
                else if (_tip != null && _now < _tipUntil) text = _tip;
                else { var k = StandingLesson(); text = k != null ? Loc.T(k) : null; AnLesson(k, "shown"); }
            }
            EnsureEnd();
            if (_endBtn.gameObject.activeSelf != end) _endBtn.gameObject.SetActive(end);
            LiftSocket(LastChance && !modal);
            if (LastChance && !modal && !_over) AnLast("shown");
            var label = TrayOn ? _cueRight : _cue;
            var other = TrayOn ? _cue : _cueRight;
            if (other.text != "") other.text = "";
            text ??= "";
            if (text == _lessonShown) return;
            _lessonShown = text;
            KillTweens("lesson");
            if (text == "")
            {
                float from = label.color.a;
                T(0f, 0.072f, q => label.color = GlassArt.A(GlassArt.Ivory, from * (1f - GlassArt.EI(q))), () => { if (_lessonShown == "") label.text = ""; }, "lesson");
            }
            else
            {
                label.text = text;
                T(0f, 0.118f, q => label.color = GlassArt.A(GlassArt.Ivory, GlassArt.EO(q)), null, "lesson");
            }
        }

        /// <summary>Çözülmüş hamle sonrası talimat olayları.</summary>
        private void OnTurn(GlassAction act, GlassResult res, int chainBefore, bool gained)
        {
            bool won = GlassRules.Units(_st, _lv) == 0;
            if (_lv.Id == 1 && !_l1Done) { _l1Done = true; if (!won && !RibbonOn) Tip("sb.hud.goal.frames", 1.2f); }
            if (_lv.Id == 2 && act.Kind == 'S' && res.Removed > 0) _l2Done = true;
            foreach (var w in res.Waves)
            {
                if (w.CrateHits.Count > 0) _l11Done = true;
                if (w.IceBroken.Count > 0) _l16Done = true;
                // L14: yalnız gerçek kare olayında (yatay roket doğduğunda) "2×2 kare roket yapar".
                if (_lv.Id == 14 && !_l14Shown) foreach (var c in w.Created) if (c.kind == 'H') { _l14Shown = true; Tip("sb.lesson.square", 1.8f); }
            }
            foreach (var w in res.Waves)
            {
                if (w.Frames.Count > 0) _l3Done = true;
                foreach (var c in w.Created)
                    if (c.kind == 'O' && _lv.Id == 5)
                    {
                        _bombAt = _now;
                        for (int i = 0; i < N; i++) if (_st.Board[i] == 'O' && _sv[i] != null) Pop(_sv[i].Body, 1.16f, 0.3f);
                    }
            }
            if (_lv.Id == 7)
            {
                if (!_l7Taught && chainBefore < 2 && _st.TrayChain == 2) { _l7Taught = true; _l7Showing = true; }
                else if (_st.TrayChain != 2 || gained) _l7Showing = false;
            }
            if (_lv.Id == 8 && act.Kind == 'D' && res.Removed == 0 && _dry < 2) { _dry++; Tip("sb.hud.undo.tip", 1.2f); }
            UpdateLesson();
        }

        /// <summary>Tepsinin sağ bölmesinde Bitir (572,1676+e,328,144): fildişi yüzey, yeşim 36/44.</summary>
        private void EnsureEnd()
        {
            if (_endBtn != null) return;
            _endBtn = Box("End", _trayNormal, 572f - 36f, 1676f - 1600f, 328f, 144f);
            var hit = _endBtn.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            var vis = Mid(UiFactory.Rect("Visual", _endBtn), 0f, 0f, 328f, 120f);
            // V1.1.1 P1-04: Bitir roketten daha az dikkat çeker: %12 beyaz dolgu, 3 birim #FFF9EA %60 kenar, #FFF9EA yazı.
            UiFactory.Stretch(GlassArt.Box("Face", vis, GlassArt.A(Color.white, 0.12f), 60f).rectTransform);
            UiFactory.Stretch(GlassArt.Box("Edge", vis, GlassArt.Hex(0xFFF9EA, 0.6f), 60f, 3f).rectTransform);
            var t = GlassArt.Label("L", vis, Loc.T("sb.tray.end"), 36, GlassArt.Hex(0xFFF9EA));
            UiFactory.Stretch(t.rectTransform);
            var press = _endBtn.gameObject.AddComponent<GlassPress>();
            press.Target = vis;
            press.Click = () =>
            {
                if (!LastChance || _busy || _openSheet != null) return;
                Sound?.Invoke("ui-button", 0f, 1f);
                _targeting = false;
                LoseCard(false);
            };
            _endBtn.gameObject.SetActive(false);
        }

        /// <summary>Son şansta ilk dolu yuva 9 birim kalkar (220 ms P); bitince iner.</summary>
        private void LiftSocket(bool up)
        {
            if (_sockets[0] == null) return;
            if (_socketBase == null) _socketBase = new[] { _sockets[0].anchoredPosition, _sockets[1].anchoredPosition };
            if (up == _socketLifted) return;
            _socketLifted = up;
            var s = _sockets[0];
            var b = _socketBase[0];
            float from = s.anchoredPosition.y - b.y, to = up ? 9f : 0f;
            T(0f, 0.22f, q => s.anchoredPosition = b + new Vector2(0f, Mathf.LerpUnclamped(from, to, GlassArt.EP(q))), null, "socket");
            // V1.1.1 P1-04: 4 birim fildişi kenar %85; roket 960 ms S'de 1 → 1.08 → 1, iki kez, 600 ms arayla.
            KillTweens("lastpulse");
            if (_lastRim) Kill(_lastRim);
            s.localScale = Vector3.one;
            if (!up) return;
            _lastRim = GlassArt.Box("LastRim", s, GlassArt.Hex(0xFFF9EA, 0.85f), s.sizeDelta.x * 0.5f, 4f);
            UiFactory.Stretch(_lastRim.rectTransform, -4f, -4f, -4f, -4f);
            for (int k = 0; k < 2; k++)
                T(k * (0.96f + 0.6f), 0.96f, q =>
                {
                    float sc = 1f + 0.08f * Mathf.Sin(GlassArt.ES(q) * Mathf.PI);
                    s.localScale = new Vector3(sc, sc, 1f);
                }, () => s.localScale = Vector3.one, "lastpulse");
        }

        private Image _lastRim;

        /// <summary>Yeni roket: yuva 9 birim kalkıp iner, kenarı 360 ms'de bir kez parlar.</summary>
        private void ChargeSocket(int k)
        {
            if (k < 0 || k > 1) return;
            if (_socketBase == null) _socketBase = new[] { _sockets[0].anchoredPosition, _sockets[1].anchoredPosition };
            var s = _sockets[k];
            var b = _socketBase[k];
            T(0f, 0.22f, q => s.anchoredPosition = b + new Vector2(0f, 9f * GlassArt.EP(q)), () =>
                T(0.25f, 0.18f, q => s.anchoredPosition = b + new Vector2(0f, 9f * (1f - GlassArt.EO(q)))));
            var glint = GlassArt.Pic("Sweep", s, GlassArt.Sheet("FX_GoldGlint"), GlassArt.A(Color.white, 0f));
            Mid(glint.rectTransform, -60f, 30f, 90f, 48f);
            T(0f, 0.36f, q =>
            {
                glint.rectTransform.anchoredPosition = Vector2.Lerp(new Vector2(-60f, 40f), new Vector2(60f, -40f), q);
                glint.color = GlassArt.A(Color.white, Mathf.Sin(q * Mathf.PI));
            }, () => Kill(glint));
            Sound?.Invoke("special-charge", 0f, 0.9f);
            Haptic?.Invoke(1);
        }

        // ---- L01 hazır çizgileri ve nişan önizlemesi (P0.1) ------------------------------------------------------------------
        private bool ReadyOutlines() => _lv != null && _st != null && _lv.Id == 1 && _hist.Count == 0 && !_over && !_railDrag;

        /// <summary>Dokunulmamış L01'de 4. sütunun 2. ve 3. satırına iki boş iniş çizgisi (yeşim %78).</summary>
        private void ShowReady()
        {
            if (!ReadyOutlines()) return;
            int land = GlassRules.DropLanding(_st.Board, 3);
            if (land < 0) return;
            _ghostA.anchoredPosition = CellPos(land);
            _ghostB.anchoredPosition = CellPos(land + W);
            _ghostFaceA.gameObject.SetActive(false);
            _ghostFaceB.gameObject.SetActive(false);
            _ghostA.GetChild(0).GetComponent<Image>().color = GlassArt.A(Color.white, 0.78f);
            _ghostB.GetChild(0).GetComponent<Image>().color = GlassArt.A(Color.white, 0.78f);
            _ghostA.localScale = _ghostB.localScale = Vector3.one;
            _ghostA.gameObject.SetActive(true);
            _ghostB.gameObject.SetActive(true);
        }

        /// <summary>Kabul edilen ilk hamlede 72 ms I ile söner.</summary>
        private void HideReady()
        {
            if (_lv.Id != 1 || !_ghostA.gameObject.activeSelf) return;
            var ia = _ghostA.GetChild(0).GetComponent<Image>();
            var ib = _ghostB.GetChild(0).GetComponent<Image>();
            float a0 = ia.color.a;
            T(0f, 0.072f, q => ia.color = ib.color = GlassArt.A(Color.white, a0 * (1f - GlassArt.EI(q))), () =>
            {
                _ghostA.gameObject.SetActive(false);
                _ghostB.gameObject.SetActive(false);
                ia.color = ib.color = GlassArt.A(Color.white, 0.78f);
            });
        }

        private int _aimCol = -1;
        private long _aimKey = -1;

        /// <summary>Bütün geçici nişan görsellerini hemen kaldırır: bırakma, iptal, odak kaybı, roket nişanı, zafer/kayıp.</summary>
        private void ClearAim()
        {
            ShowAimPreview(-1, -1);
            _blocked.gameObject.SetActive(false);
            if (ReadyOutlines()) { ShowReady(); return; }
            _ghostA.gameObject.SetActive(false);
            _ghostB.gameObject.SetActive(false);
        }

        /// <summary>Tahtadan çıkmış roket başlarını ve ışınları zafer/kayıp kartından önce kaldırır (V1.1.1 P1-02).</summary>
        private void ClearRockets()
        {
            for (int i = _fly.childCount - 1; i >= 0; i--)
                if (_fly.GetChild(i).name == "ShotRocket") Kill(_fly.GetChild(i).gameObject);
            for (int i = _fx.childCount - 1; i >= 0; i--)
                if (_fx.GetChild(i).name == "Beam") Kill(_fx.GetChild(i).gameObject);
        }

        private void OnApplicationFocus(bool focus)
        {
            if (focus || _st == null) return;
            if (_railDrag) { _railDrag = false; SetHandle(_handleCol, true); }
            ClearAim();
            HideZone();
        }
        private readonly List<Image> _marks = new List<Image>();

        /// <summary>Nişan: yuvalara gerçek taş yüzü (0.68p, %48), kola noktalı çizgi, kesin ilk eşleşmelere #FFF2BC çizgi.</summary>
        private void ShowAimPreview(int col, int land)
        {
            if (col < 0 || land < 0 || _st.PairIndex >= _lv.Pairs.Count)
            {
                _aimCol = -1;
                _aimKey = -1;
                _ghostFaceA.gameObject.SetActive(false);
                _ghostFaceB.gameObject.SetActive(false);
                _aimLine.gameObject.SetActive(false);
                ClearMarks();
                return;
            }
            string pr = _lv.Pairs[_st.PairIndex];
            _ghostFaceA.sprite = GlassArt.Stone(pr[0]);
            _ghostFaceB.sprite = GlassArt.Stone(pr[1]);
            foreach (var f in new[] { _ghostFaceA, _ghostFaceB })
            {
                f.rectTransform.sizeDelta = Vector2.one * 0.68f * P;
                f.color = GlassArt.A(Color.white, 0.48f);
                f.gameObject.SetActive(true);
            }
            _ghostA.GetChild(0).GetComponent<Image>().color = GlassArt.A(Color.white, 0.78f);
            _ghostB.GetChild(0).GetComponent<Image>().color = GlassArt.A(Color.white, 0.78f);
            // Noktalı çizgi: kolun altından (y 448) üst yuvanın üst kenarına.
            float top = 448f, bottom = -CellPos(land + W).y - 51f * K;
            _aimLine.gameObject.SetActive(bottom > top + 8f);
            _aimLine.anchoredPosition = new Vector2(ColX(col), -top);
            for (int k = 0; k < _aimLine.childCount; k++) _aimLine.GetChild(k).gameObject.SetActive(k * 18f + 8f <= bottom - top);
            // Anahtar tahta sürümünü de içerir: hamleden sonra aynı sütun eski çizgileri taşımaz (V1.1.1 P0-01).
            long key = col + 10L * (_st.PairIndex + 1000L * (_hist.Count + 1000L * _st.MovesLeft));
            if (key == _aimKey) return;
            _aimKey = key;
            _aimCol = col;
            ClearMarks();
            var s = _st.Clone();
            var res = GlassRules.Advance(s, GlassAction.Drop(col + 1), _lv);
            if (res == null || res.Waves.Count == 0) return;
            foreach (var g in res.Waves[0].Groups)
                foreach (int c in g)
                {
                    // Beyaz karo üstünde okunsun: dışta 3 birim #0F4655, içte 6 birim #FFF2BC ve %22 sıcak dolgu.
                    var outer = GlassArt.Box("Mark", _fx, GlassArt.DeepTeal, 0.2f * P, 3f);
                    var r = outer.rectTransform;
                    r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
                    r.sizeDelta = Vector2.one * (0.96f * P + 6f);
                    r.anchoredPosition = CellPos(c);
                    var fill = GlassArt.Box("Warm", outer.transform, GlassArt.Hex(0xFFF2BC, 0.22f), 0.19f * P);
                    Mid(fill.rectTransform, 0f, 0f, 0.96f * P, 0.96f * P);
                    var inner = GlassArt.Box("Light", outer.transform, GlassArt.Hex(0xFFF2BC), 0.19f * P, 6f);
                    Mid(inner.rectTransform, 0f, 0f, 0.96f * P, 0.96f * P);
                    _marks.Add(outer);
                }
        }

        private void ClearMarks()
        {
            foreach (var m in _marks) if (m) Kill(m);
            _marks.Clear();
        }

        // ---- Özel taş etki alanı (P1.2) --------------------------------------------------------------------------------------
        private readonly List<Image> _zone = new List<Image>();

        /// <summary>Basılan özel taşın satırı, sütunu ya da 3×3 alanı %14 fildişiyle 70 ms içinde gösterilir.</summary>
        private void ShowZone(int cell)
        {
            HideZone();
            foreach (int c in GlassRules.Zone(_st.Board, cell))
            {
                var z = GlassArt.Box("Zone", _fx, GlassArt.A(GlassArt.Ivory, 0f), 0.18f * P);
                var r = z.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
                r.sizeDelta = Vector2.one * 0.96f * P;
                r.anchoredPosition = CellPos(c);
                var edge = GlassArt.Box("Edge", z.transform, GlassArt.A(GlassArt.Ivory, 0.9f), 0.18f * P, 4f);
                UiFactory.Stretch(edge.rectTransform);
                _zone.Add(z);
                T(0f, 0.07f, q => z.color = GlassArt.A(GlassArt.Ivory, 0.14f * q), null, "zone");
            }
        }

        private void HideZone()
        {
            KillTweens("zone");
            foreach (var z in _zone) if (z) Kill(z);
            _zone.Clear();
        }

        // ---- Sonuç (P0.3) ---------------------------------------------------------------------------------------------------
        private void AfterTurn()
        {
            if (GlassRules.Units(_st, _lv) == 0) { WinSequence(); return; }
            if (LastChance) { UpdateLesson(); return; }
            if (_st.MovesLeft <= 0) { LoseCard(false); return; }
            if (_st.TrayRockets <= 0 && GlassRules.Actions(_st, _lv).Count == 0) LoseCard(true);
        }

        // ---- Test altını defteri (P0.4; gerçek cüzdana dokunmaz) -------------------------------------------------------------
        private struct Receipt
        {
            public int Gold;
            public string Tool;
            public bool Chest;
        }

        private static Receipt ReceiptFor(int id) => id switch
        {
            3 => new Receipt { Gold = 12, Chest = true },
            5 => new Receipt { Gold = 7, Tool = "swap", Chest = true },
            7 => new Receipt { Gold = 7, Tool = "bomb", Chest = true },
            10 => new Receipt { Gold = 12, Tool = "plus3", Chest = true },
            20 => new Receipt { Gold = 12, Tool = "swap", Chest = true }, // V1.2: her onuncu +10, Takas/Bomba/+3 döngüsü L20'den
            _ => new Receipt { Gold = 2 },
        };

        public static (int gold, string tool) FirstClearForTest(int id) { var r = ReceiptFor(id); return (r.Gold, r.Tool); }

        private static int BestStars(int id) => PlayerPrefs.GetInt("glass_v1_stars_" + id, 0);

        private int TotalBestStars()
        {
            int n = 0;
            // Eser prestiji kendi bölümünün 10 bölümünden (20 → altın kurşun, 30 → taç).
            int c0 = ChapterOf(_lv != null ? _lv.Id : 1) * ChapterSize;
            for (int i = c0 + 1; i <= c0 + ChapterSize && i <= LevelCount; i++) n += BestStars(i);
            return n;
        }

        public static int TestGold => PlayerPrefs.GetInt("glass_v1_gold", 0);

        // ---- Zafer (P0.4 zaman çizelgesi) -------------------------------------------------------------------------------------
        private Action _continueForTest;

        /// <summary>T0 son düzgün tahta: kayıt önce, sonra 0–120 HUD ve karartma, 120–420 cam parçaları kahramana akar, kart açılır.</summary>
        private void WinSequence()
        {
            _over = true;
            _targeting = false;
            ClearAim();
            ClearRockets();
            KillTweens("fill");
            UpdateLesson();
            var sb = new System.Text.StringBuilder();
            foreach (int f in _lv.Frames) sb.Append(_st.Inks.TryGetValue(f, out var c) ? c : _lv.Palette[0]);
            string ink = sb.ToString();
            bool first = string.IsNullOrEmpty(SavedInk(_lv.Id));
            int ownedBefore = SavedMosaic(ChapterOf(_lv.Id)).Count;
            int stars = EarnedStars();
            _anWinAt = Time.unscaledTime;
            if (_anLastShown) AnLast("rescued");
            // Kayıt hareketlerden önce: cam, en iyi yıldız ve ilk geçiş makbuzu birlikte.
            if (first) SaveInk(_lv.Id, ink);
            PlayerPrefs.SetInt("glass_v1_stars_" + _lv.Id, Mathf.Max(BestStars(_lv.Id), stars));
            var rc = ReceiptFor(_lv.Id);
            if (first)
            {
                PlayerPrefs.SetInt("glass_v1_gold", TestGold + rc.Gold);
                if (rc.Tool != null) PlayerPrefs.SetInt("glass_v1_tool_" + rc.Tool, PlayerPrefs.GetInt("glass_v1_tool_" + rc.Tool, 0) + 1);
            }
            PlayerPrefs.Save();
            AnEnd("win", stars);
            string shown = first ? ink : SavedInk(_lv.Id); // tekrar oynayışta eski renkler korunur
            bool completes = first && ownedBefore == ChapterSize - 1;
            Won?.Invoke(_lv.Id, stars);
            Sound?.Invoke("win-jingle", 0f, 1f);
            Haptic?.Invoke(1);

            // 0–120 ms: HUD hedefleri biter, ilk yıldız 120'de; fazlası 240/360'ta.
            _starsLit = true;
            float f0 = _fill;
            T(0f, 0.12f, q => SetStarFill(Mathf.Lerp(f0, 1f / 3f, GlassArt.EO(q))));
            if (stars >= 2) T(0.12f, 0.12f, q => SetStarFill(Mathf.Lerp(1f / 3f, 2f / 3f, GlassArt.EO(q))));
            if (stars >= 3) T(0.24f, 0.12f, q => SetStarFill(Mathf.Lerp(2f / 3f, 1f, GlassArt.EO(q))));
            var dim = UiFactory.Image("WinDim", _top, null, new Color(0f, 0f, 0f, 0f));
            dim.raycastTarget = false;
            Place(dim.rectTransform, OX + W * P * 0.5f, OY + H * P * 0.5f, W * P + 8f, H * P + 8f);
            dim.transform.SetSiblingIndex(_fly.GetSiblingIndex());
            T(0f, 0.12f, q => dim.color = new Color(0f, 0f, 0f, 0.16f * q));

            // 120–420 ms: görünen renkli camlar gerçek hücrelerinden kahramanın şeritlerine akar (24 ms arayla, hepsi 420'de).
            var hero = new Vector2(540f, -(894f + E * 0.5f));
            for (int k = 0; k < _lv.Frames.Count; k++)
            {
                int cell = _lv.Frames[k];
                char c = k < shown.Length ? shown[k] : _lv.Palette[0];
                var frag = GlassArt.Pic("Frag", _fly, GlassArt.Sheet("Frame_Glass"), GlassArt.GlassTone(c));
                var r = frag.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
                r.sizeDelta = Vector2.one * 0.8f * P;
                r.anchoredPosition = CellPos(cell);
                var from = CellPos(cell);
                float start = 0.12f + k * 0.024f, dur = Mathf.Max(0.1f, 0.42f - start);
                var to = hero + new Vector2((k - (_lv.Frames.Count - 1) * 0.5f) * 30f, 0f);
                T(start, dur, q =>
                {
                    float e = GlassArt.ES(q);
                    r.anchoredPosition = Vector2.Lerp(from, to, e) + new Vector2(0f, 120f * Mathf.Sin(e * Mathf.PI));
                    float s = Mathf.Lerp(1f, 0.5f, e);
                    r.localScale = new Vector3(s, s, 1f);
                }, () => Kill(frag));
            }
            WinCard(stars, shown, first, rc, completes);
        }

        private void WinCard(int stars, string inks, bool first, Receipt rc, bool completes)
        {
            CloseCard();
            var sheet = UiFactory.Stretch(UiFactory.Rect("Win", _sheet));
            _openSheet = sheet;
            AnWinShown(!first ? "replay" : completes ? "chapter" : "normal");
            var scrim = UiFactory.Image("Scrim", sheet, null, GlassArt.A(GlassArt.Text, 0f));
            UiFactory.Stretch(scrim.rectTransform);
            scrim.raycastTarget = true;
            T(0.3f, 0.32f, q => scrim.color = GlassArt.A(GlassArt.Text, 0.44f * GlassArt.EO(q)));
            var stage = Mid(UiFactory.Rect("Stage", sheet), 0f, 0f, 1080f, 1920f);

            // Kâğıt 300–400 ms'de saydamlaşır, 620'ye kadar 0.96 → 1 (eksen kahramanda).
            var card = Box("Card", stage, 72f, 320f, 936f, 1280f);
            card.pivot = new Vector2(0.5f, (1600f - 894f) / 1280f);
            card.anchoredPosition = new Vector2(540f, -894f);
            UiFactory.Stretch(Art("Sheet", card, "Win_Sheet").rectTransform);
            var content = UiFactory.Stretch(UiFactory.Rect("Content", stage));
            var ccg = content.gameObject.AddComponent<CanvasGroup>();
            var cardCg = card.gameObject.AddComponent<CanvasGroup>();
            cardCg.alpha = 0f; ccg.alpha = 0f;
            T(0.3f, 0.1f, q => { cardCg.alpha = q; ccg.alpha = q; });
            T(0.3f, 0.32f, q => { float s = Mathf.Lerp(0.96f, 1f, GlassArt.EO(q)); card.localScale = new Vector3(s, s, 1f); });

            // Başlık ve kapatma kâğıt opaklaştıktan sonra (400–500 ms); kâğıt dışında etiket yok.
            var head = UiFactory.Stretch(UiFactory.Rect("Head", stage));
            var hcg = head.gameObject.AddComponent<CanvasGroup>();
            hcg.alpha = 0f; hcg.interactable = false; hcg.blocksRaycasts = false;
            T(0.4f, 0.1f, q => hcg.alpha = q);
            var title = GlassArt.Label("Title", head, Loc.T("sb.win.title"), 58, GlassArt.Text);
            title.enableAutoSizing = true; title.fontSizeMin = 46; title.fontSizeMax = 58;
            Place(title.rectTransform, 200f + 328f, 412f + 42f, 656f, 84f);
            ArtButton("Close", head, 920f, 408f, 88f, 88f, "Win_Close", () => Exit?.Invoke(), 144f);

            // Yıldızlar: yalnız kazanılanlar 420/540/660'ta 0.70 → 1 (210 ms P) atar; kazanılmayan boş durur.
            float[] sx = { 336f, 540f, 744f }, ss = { 142f, 178f, 142f };
            for (int k = 0; k < 3; k++)
            {
                bool on = k < stars;
                var st = Art("Star" + k, content, on ? "Star_Filled" : "Star_Empty");
                Place(st.rectTransform, sx[k], 628f, ss[k], ss[k]);
                if (!on) continue;
                var srt = st.rectTransform;
                srt.localScale = Vector3.zero;
                int kk = k;
                T(0.42f + k * 0.12f, 0.21f, q => { float s = Mathf.LerpUnclamped(0.7f, 1f, GlassArt.EP(q)); srt.localScale = new Vector3(s, s, 1f); },
                    () => { Sound?.Invoke("star-gain", kk * 2f, 1f); Haptic?.Invoke(0); Sparkle(new Vector2(sx[kk], -628f), 6, content); });
                T(0.42f + k * 0.12f, 0.001f, q => srt.localScale = Vector3.one * 0.7f);
            }

            // Kahraman: yalnız bu bölümün parçası, en uzun kenarı 312, (540,894); arkasında %30 hale.
            var halo = Art("Halo", content, "Win_Halo", GlassArt.A(Color.white, 0.3f));
            Place(halo.rectTransform, 540f, 894f, 408f, 408f);
            var pr = GlassArt.PieceRect(_lv.Piece);
            float fit = 312f / Mathf.Max(pr.width, pr.height);
            var hero = GlassArt.Piece(stage, _lv.Piece, inks);
            var heroSize = new Vector2(pr.width * fit, pr.height * fit);
            Place(hero, 540f, 894f, heroSize.x, heroSize.y);
            var hcg2 = hero.gameObject.AddComponent<CanvasGroup>();
            hcg2.alpha = 0f;
            T(0.34f, 0.08f, q => hcg2.alpha = q, () =>
            {
                T(0f, 0.18f, q => { float s = Mathf.LerpUnclamped(1.04f, 1f, GlassArt.EP(q)); hero.localScale = new Vector3(s, s, 1f); });
                Sparkle(new Vector2(540f, -894f), 8, stage);
                Sound?.Invoke("collection-reveal", 0f, 0.9f);
            });

            // 620–940 ms: sahiplik sayısı ve ilk geçiş makbuzu.
            int owned = SavedMosaic(ChapterOf(_lv.Id)).Count;
            var info = GlassArt.Label("Owned", content, Loc.T("sb.win.piece").Replace("{piece}", owned.ToString()).Replace("{total}", ChapterSize.ToString()), 36, GlassArt.Hex(0x426578));
            info.fontStyle = FontStyles.Normal;
            Place(info.rectTransform, 540f, 1204f + 48f, 792f, 96f);
            var icg = info.gameObject.AddComponent<CanvasGroup>();
            icg.alpha = 0f;
            T(0.62f, 0.16f, q => icg.alpha = q);
            if (first) BuildReceipt(content, rc);

            // Devam: 940'ta görünür, 1050'de kabul edilir. Alt 84 birimlik boşlukta etkileşimli öğe yok.
            bool last = _lv.Id >= LevelCount;
            var cont = ArtButton("Continue", stage, 540f, 1364f + 76f, 792f, 152f, "Win_Continue", null);
            var cl = GlassArt.Label("L", cont.GetChild(0), Loc.T("sb.win.continue"), 42, Color.white);
            UiFactory.Stretch(cl.rectTransform, 0f, 0f, -4f, 4f);
            var bcg = cont.gameObject.AddComponent<CanvasGroup>();
            bcg.alpha = 0f; bcg.interactable = false; bcg.blocksRaycasts = false;
            T(0.94f, 0.1f, q => bcg.alpha = q);
            T(1.05f, 0.001f, null, () => { bcg.interactable = true; bcg.blocksRaycasts = true; hcg.interactable = true; hcg.blocksRaycasts = true; });
            bool flown = false;
            Action go = () =>
            {
                if (flown) return;
                flown = true;
                AnContinue(last ? "test_list" : "collection");
                if (first) AnSeat(_lv.Piece, SavedMosaic(ChapterOf(_lv.Id)).Count, completes);
                bcg.interactable = false; bcg.blocksRaycasts = false; hcg.interactable = false;
                FlyToCollection(sheet, stage, new[] { cardCg, ccg, hcg, bcg }, hero, heroSize, inks, completes, last);
            };
            cont.GetComponent<GlassPress>().Click = () => { Sound?.Invoke("ui-button", 0f, 1f); Haptic?.Invoke(0); go(); };
            _continueForTest = go;
        }

        /// <summary>Ödül satırı: düz (altın 440,1120 + değer) ya da sandıklı (sandık 284, altın 434, araç 732; L03'te araç yok).</summary>
        private void BuildReceipt(RectTransform stage, Receipt rc)
        {
            var row = UiFactory.Stretch(UiFactory.Rect("Receipt", stage));
            var cg = row.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            T(0.62f, 0.12f, q => cg.alpha = q);
            float coinX = rc.Chest ? 434f : 440f, valueX = rc.Chest ? 494f + 90f : 510f + 90f;
            if (rc.Chest)
            {
                var closed = Art("Chest", row, "Reward_Chest");
                Place(closed.rectTransform, 284f, 1168f - 48f, 112f, 96f);
                var open = Art("ChestOpen", row, "Reward_ChestOpen", GlassArt.A(Color.white, 0f));
                Place(open.rectTransform, 284f, 1168f - 63f, 112f, 126f);
                T(0.7f, 0.14f, q => { closed.color = GlassArt.A(Color.white, 1f - q); open.color = GlassArt.A(Color.white, q); },
                    () => Sound?.Invoke("collection-reveal", 3f, 0.7f));
            }
            var coin = Art("Coin", row, "Reward_Gold");
            Place(coin.rectTransform, coinX, 1120f, 80f, 80f);
            var val = GlassArt.Label("Gold", row, "+0", 52, GlassArt.Text);
            Place(val.rectTransform, valueX, 1120f, 180f, 80f);
            int gold = rc.Gold;
            T(0.62f, 0.32f, q => val.text = Loc.T("sb.win.gold").Replace("{gold}", Mathf.RoundToInt(gold * GlassArt.EO(q)).ToString()));
            if (rc.Tool != null)
            {
                string spr = rc.Tool == "swap" ? "Icon_Swap" : rc.Tool == "bomb" ? "Icon_Bomb" : "Icon_ExtraMoves";
                var tool = Art("Tool", row, spr);
                tool.preserveAspect = true;
                Place(tool.rectTransform, 732f, 1120f, 80f, 80f);
                if (spr == "Icon_ExtraMoves")
                {
                    // V1.1.1 P1-03: bilet üstünde +3 (54×38, 32/38, 800, beyaz); envanter adedi +1 ayrı kalır.
                    var plus = GlassArt.Label("Plus", row, Loc.T("sb.tray.moves.plus"), 32, Color.white);
                    plus.fontStyle = FontStyles.Bold;
                    Place(plus.rectTransform, 731f, 1117f, 54f, 38f);
                }
                var tv = GlassArt.Label("ToolN", row, Loc.T("sb.win.tool").Replace("{count}", "1"), 46, GlassArt.Text);
                Place(tv.rectTransform, 782f + 58f, 1120f, 116f, 80f);
            }
        }

        // ---- Koleksiyona uçuş (P0.4) -----------------------------------------------------------------------------------------
        /// <summary>Devam: kahraman ikinci dereceden eğriyle (orta denetim (0,−84)) 360 ms S'de kelebekteki yerine uçar, +360–540
        /// 1.06 → 1 oturur; +640'ta Oyna. Onuncu parça kelebeği tamamlarsa kanatlar bir kez çırpar.</summary>
        private void FlyToCollection(RectTransform sheet, RectTransform winStage, CanvasGroup[] fade, RectTransform hero, Vector2 heroSize, string inks, bool completes, bool last)
        {
            var col = UiFactory.Stretch(UiFactory.Rect("Collection", sheet));
            col.SetSiblingIndex(winStage.GetSiblingIndex());
            var colCg = col.gameObject.AddComponent<CanvasGroup>();
            colCg.alpha = 0f;
            var bg = UiFactory.Image("Bg", col, GlassArt.Gradient(GlassArt.Hex(0xE8F7F3), GlassArt.Hex(0xD3EAE6)), Color.white);
            UiFactory.Stretch(bg.rectTransform);
            bg.raycastTarget = true;
            var cs = Mid(UiFactory.Rect("Stage", col), 0f, 0f, 1080f, 1920f);
            var disc = GlassArt.Pic("Disc", cs, GlassArt.Disc(), GlassArt.A(Color.white, 0.6f));
            Place(disc.rectTransform, 540f, 828f, 560f, 560f);
            var ring = GlassArt.Pic("Ring", cs, GlassArt.DiscRing(0.012f), GlassArt.A(GlassArt.Jade, 0.35f));
            Place(ring.rectTransform, 540f, 828f, 560f, 560f);
            var title = GlassArt.Label("Title", cs, Loc.T("glass.atlas", "Cam Atlas"), 48, GlassArt.Text);
            Place(title.rectTransform, 540f, 470f, 800f, 70f);
            var tcg = title.gameObject.AddComponent<CanvasGroup>();
            tcg.alpha = 0f;

            // Sahip olunan parçalar renkli; eksikler hiç çizilmez (yalnız kurşun çizgiler boş yuvayı gösterir).
            var owned = SavedMosaic(ChapterOf(_lv.Id));
            owned.Remove(_lv.Piece);
            const float bw = 480f;
            float sc = bw / GlassArt.MasterW, bh = GlassArt.MasterH * sc;
            var bf = GlassArt.Butterfly(cs, bw, owned, _lv.Piece, 0f, false);
            Place(bf, 540f, 828f, bw, bh);
            int total = TotalBestStars();
            var lead = Art("Lead", bf, total >= 20 ? GlassArt.GoldSprite : GlassArt.LeadSprite);
            UiFactory.Stretch(lead.rectTransform);
            if (total >= 30)
            {
                var crown = Art("Crown", cs, "Mosaic_Crown");
                Place(crown.rectTransform, 540f, 828f - bh * 0.5f - 70f, 160f, 112f);
            }
            var count = GlassArt.Label("Count", cs, Loc.T("sb.win.piece").Replace("{piece}", SavedMosaic(ChapterOf(_lv.Id)).Count.ToString()).Replace("{total}", ChapterSize.ToString()), 36, GlassArt.Hex(0x426578));
            count.fontStyle = FontStyles.Normal;
            Place(count.rectTransform, 540f, 1160f, 792f, 60f);
            var ncg = count.gameObject.AddComponent<CanvasGroup>();
            ncg.alpha = 0f;

            // Uçuş katmanı en üstte; kahraman aynı tasarım koordinatlarıyla taşınır.
            var flight = Mid(UiFactory.Rect("Flight", sheet), 0f, 0f, 1080f, 1920f);
            flight.SetAsLastSibling();
            hero.SetParent(flight, false);
            var r = GlassArt.PieceRect(_lv.Piece);
            var dest = new Vector2(540f - bw * 0.5f + (r.x + r.width * 0.5f) * sc, -(828f - bh * 0.5f + (r.y + r.height * 0.5f) * sc));
            var destSize = new Vector2(r.width * sc, r.height * sc);
            var from = hero.anchoredPosition;
            var ctrl = (from + dest) * 0.5f + new Vector2(0f, 84f);

            // V1.1.1 P1-05: başlık/ödül/yıldız/düğme 0–100 ms, kart yüzeyi 0–180 ms söner; koleksiyon zemini 100–260,
            // başlık 180–300, sayı 420–580, Oyna 480–640 ms. Uçan parça baştan sona tam opak kalır.
            float a0 = fade[0].alpha;
            T(0f, 0.18f, q => fade[0].alpha = a0 * (1f - q));
            for (int k = 1; k < fade.Length; k++) { var c = fade[k]; float c0 = c.alpha; T(0f, 0.1f, q => c.alpha = c0 * (1f - q)); }
            T(0.1f, 0.16f, q => colCg.alpha = GlassArt.EO(q));
            T(0.18f, 0.12f, q => tcg.alpha = q);
            T(0.42f, 0.16f, q => ncg.alpha = q);
            var trail = GlassArt.Pic("Trail", flight, GlassArt.Sheet("Flight_Trail"), GlassArt.A(Color.white, 0f));
            trail.rectTransform.anchorMin = trail.rectTransform.anchorMax = new Vector2(0f, 1f);
            trail.rectTransform.sizeDelta = new Vector2(240f, 146f);
            trail.transform.SetSiblingIndex(0);
            Sound?.Invoke("piece-fly", 0f, 0.8f);
            T(0f, 0.36f, q =>
            {
                float e = GlassArt.ES(q);
                var a = Vector2.Lerp(from, ctrl, e);
                var b = Vector2.Lerp(ctrl, dest, e);
                hero.anchoredPosition = Vector2.Lerp(a, b, e);
                hero.sizeDelta = Vector2.Lerp(heroSize, destSize, e);
                trail.rectTransform.anchoredPosition = hero.anchoredPosition + new Vector2(0f, 40f);
                trail.color = GlassArt.A(Color.white, q < 0.75f ? 0.7f * q / 0.75f : 0.7f * (1f - (q - 0.75f) / 0.25f));
            }, () =>
            {
                Kill(trail);
                // Oturma: 1.06 → 1 P, 8 kıvılcım, orta titreşim; sonra parça kurşun çizgilerin altına geçer.
                T(0f, 0.18f, q => { float s = Mathf.LerpUnclamped(1.06f, 1f, GlassArt.EP(q)); hero.localScale = new Vector3(s, s, 1f); }, () =>
                {
                    var seated = GlassArt.Piece(bf, _lv.Piece, inks);
                    GlassArt.PlacePiece(seated, _lv.Piece, sc);
                    seated.SetSiblingIndex(lead.transform.GetSiblingIndex());
                    Kill(hero);
                });
                Sparkle(dest, 8, flight);
                Sound?.Invoke("collection-reveal", 0f, 1f);
                Haptic?.Invoke(1);
            });

            // Tamamlanış: kanatlar gövde ekseninde içe kapanıp açılır (360 ms O + 260 ms S).
            // V1.1.1: 540 ms 1.000 → 740 ms 0.950 (S) → 900 ms 1.012 → 1160 ms 1.000 (bezier 0.16,0.80,0.24,1).
            if (completes)
            {
                T(0.54f, 0.2f, q => { float s = Mathf.Lerp(1f, 0.95f, GlassArt.ES(q)); bf.localScale = new Vector3(s, 1f, 1f); });
                T(0.74f, 0.16f, q => { float s = Mathf.Lerp(0.95f, 1.012f, GlassArt.Bezier(0.16f, 0.80f, 0.24f, 1f, q)); bf.localScale = new Vector3(s, 1f, 1f); });
                T(0.9f, 0.26f, q => { float s = Mathf.Lerp(1.012f, 1f, GlassArt.ES(q)); bf.localScale = new Vector3(s, 1f, 1f); },
                    () => { bf.localScale = Vector3.one; Sparkle(new Vector2(540f, -828f), 12, cs); Sound?.Invoke("win-jingle", 2f, 0.8f); });
            }

            // +640 ms: tek eylem — Oyna (L01–09) ya da Deneme listesi (L10). (96,1484+e,888,152)
            var play = ArtButton("Play", cs, 540f, 1484f + 76f + E * 0.5f, 888f, 152f, "Win_Continue", () =>
            {
                if (last) Exit?.Invoke(); else Next?.Invoke(_lv.Id + 1);
            });
            var pl = GlassArt.Label("L", play.GetChild(0), last ? Loc.T("trial.list") : Loc.T("glass.play"), 42, Color.white);
            UiFactory.Stretch(pl.rectTransform, 0f, 0f, -4f, 4f);
            var pcg = play.gameObject.AddComponent<CanvasGroup>();
            pcg.alpha = 0f; pcg.interactable = false; pcg.blocksRaycasts = false;
            T(0.48f, 0.16f, q => pcg.alpha = q);
            T(0.64f, 0.001f, null, () => { pcg.interactable = true; pcg.blocksRaycasts = true; });
        }

        /// <summary>Yakalama: zafer kartında Devam'a basılmış gibi koleksiyona uçar.</summary>
        public void ContinueForTest() => _continueForTest?.Invoke();

        /// <summary>Yakalama: koleksiyondaki Oyna düğmesi.</summary>
        public void NextForTest() { if (_lv.Id < LevelCount) Next?.Invoke(_lv.Id + 1); }

        // ---- Görünüm denetimleri (V1.1.1 ViewChecks) -------------------------------------------------------------------------
        /// <summary>Çerçeve sırasıyla cam dizgesi: '.' kapalı, harf kalıcı cam.</summary>
        public string GlassForTest()
        {
            var sb = new System.Text.StringBuilder();
            foreach (int f in _lv.Frames) sb.Append(_st.Inks.TryGetValue(f, out var c) ? c : '.');
            return sb.ToString();
        }

        /// <summary>Ekranda gerçekten görünen açık pencereler: tam renkli cam, düz kenar ve onay.</summary>
        public List<int> OpenWindowsForTest()
        {
            var r = new List<int>();
            for (int i = 0; i < N; i++)
            {
                var f = _fv[i];
                if (f == null || !f.Open || !f.Under || !f.Under.gameObject.activeInHierarchy) continue;
                if (!f.Strip.gameObject.activeSelf || f.Strip.color.a < 0.99f || f.OpenRim.color.a < 0.99f) continue;
                if (!f.Check.gameObject.activeSelf || f.Closed.gameObject.activeSelf) continue;
                var cg = f.Under.GetComponent<CanvasGroup>();
                if (cg != null && cg.alpha < 0.99f) continue;
                if (_sv[i] != null && _sv[i].Tile && _sv[i].Tile.enabled) continue; // beyaz karo camı örtmemeli
                r.Add(i);
            }
            return r;
        }

        public List<int> ClosedFramesForTest()
        {
            var r = new List<int>();
            for (int i = 0; i < N; i++)
                if (_fv[i] != null && !_fv[i].Open && _fv[i].Closed && _fv[i].Closed.gameObject.activeInHierarchy) r.Add(i);
            return r;
        }

        /// <summary>Görünen eşleşme çizgilerinin hücreleri.</summary>
        public List<int> MarkCellsForTest()
        {
            var r = new List<int>();
            foreach (var m in _marks)
            {
                if (!m || !m.gameObject.activeInHierarchy) continue;
                for (int i = 0; i < N; i++)
                    if ((CellPos(i) - m.rectTransform.anchoredPosition).sqrMagnitude < 1f) { r.Add(i); break; }
            }
            return r;
        }

        /// <summary>Geçici nişan görselleri (taş yüzleri, noktalı çizgi) görünüyor mu?</summary>
        public bool AimVisibleForTest => _ghostFaceA.gameObject.activeSelf || _ghostFaceB.gameObject.activeSelf || _aimLine.gameObject.activeSelf;

        /// <summary>Tutulan imleçle sütun tarama; bırakmadan iptal.</summary>
        public void SweepForTest(int col) => PreviewDropForTest(col);
        public void CancelDragForTest()
        {
            _railDrag = false;
            ClearAim();
            SetHandle(_handleCol, true);
        }

        /// <summary>Yakalama: tepsi yuvasına dokunma (satır seçimine geçer).</summary>
        public void TapSocketForTest(int k) => TrayTap(k);

        // ---- Kompakt kartlar (P1.4) ------------------------------------------------------------------------------------------
        /// <summary>Duraklatma ve kayıp için ortak kart: (108,536,864,848) Win_Sheet; başlık 52/64, bağlam 36/44.</summary>
        private RectTransform CompactCard(string title, string context, out RectTransform stage, out CanvasGroup controls)
        {
            CloseCard();
            var sheet = UiFactory.Stretch(UiFactory.Rect("Card", _sheet));
            _openSheet = sheet;
            var scrim = UiFactory.Image("Scrim", sheet, null, GlassArt.A(GlassArt.Text, 0f));
            UiFactory.Stretch(scrim.rectTransform);
            scrim.raycastTarget = true;
            stage = Mid(UiFactory.Rect("Stage", sheet), 0f, 0f, 1080f, 1920f);
            var card = Box("Card", stage, 108f, 536f, 864f, 848f);
            UiFactory.Stretch(Art("Sheet", card, "Win_Sheet").rectTransform);
            var t = GlassArt.Label("Title", stage, title, 52, GlassArt.Text);
            Place(t.rectTransform, 540f, 598f + 36f, 744f, 72f);
            if (!string.IsNullOrEmpty(context))
            {
                var c = GlassArt.Label("Context", stage, context, 36, GlassArt.Hex(0x426578));
                c.fontStyle = FontStyles.Normal;
                Place(c.rectTransform, 540f, 674f + 36f, 744f, 72f);
            }
            var ctl = UiFactory.Stretch(UiFactory.Rect("Controls", stage));
            controls = ctl.gameObject.AddComponent<CanvasGroup>();
            return sheet;
        }

        /// <summary>Kart düğmesi (x216, genişlik 648, yükseklik 120; dokunma yüzeyi 144). Birincil yeşim, ikincil porselen.</summary>
        private RectTransform CardBtn(RectTransform stage, float topY, string label, bool primary, Action click, bool enabled = true)
        {
            Transform parent = stage.Find("Controls");
            if (parent == null) parent = stage;
            RectTransform root;
            if (primary)
            {
                root = ArtButton("Btn", parent, 540f, topY + 60f, 648f, 120f, "Win_Continue", click, 144f);
                var l = GlassArt.Label("L", root.GetChild(0), label, 42, Color.white);
                UiFactory.Stretch(l.rectTransform, 0f, 0f, -4f, 4f);
            }
            else
            {
                root = At("Btn", parent, 540f, topY + 60f, 648f, 144f);
                var hit = root.gameObject.AddComponent<Image>();
                hit.color = new Color(0, 0, 0, 0);
                var vis = Mid(UiFactory.Rect("Visual", root), 0f, 0f, 648f, 120f);
                UiFactory.Stretch(GlassArt.Box("Face", vis, GlassArt.Hex(0xE8F7F3), 60f).rectTransform);
                UiFactory.Stretch(GlassArt.Box("Edge", vis, GlassArt.Hex(0x87BBB2), 60f, 3f).rectTransform);
                var l = GlassArt.Label("L", vis, label, 36, GlassArt.Jade);
                l.fontStyle = FontStyles.Normal;
                UiFactory.Stretch(l.rectTransform);
                var press = root.gameObject.AddComponent<GlassPress>();
                press.Target = vis;
                press.Click = () => { Sound?.Invoke("ui-button", 0f, 1f); Haptic?.Invoke(0); click(); };
            }
            if (!enabled)
            {
                var cg = root.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = 0.45f; cg.interactable = false; cg.blocksRaycasts = false;
            }
            return root;
        }

        private void OpenPause()
        {
            if (_openSheet != null || _over || _busy) return;
            var sheet = CompactCard(Loc.T("glass.paused"), Title(_lv.Id), out var stage, out _);
            AnSurface("pause", "button");
            CardBtn(stage, 762f, Loc.T("sb.win.continue"), true, ClosePause);
            float y = 906f;
            if (SafeAvailable)
            {
                // P0.1: kalan hamle kalan birimden azsa ücretsiz güvenli dönüş; kart 144 birim uzar.
                var card = stage.Find("Card") as RectTransform;
                if (card) { card.sizeDelta += new Vector2(0f, 144f); card.anchoredPosition -= new Vector2(0f, 72f); }
                CardBtn(stage, y, Loc.T("sb.recovery.safeUndo"), false, () => { CloseCard(); SafeReturn(); });
                y += 144f;
            }
            CardBtn(stage, y, Loc.T("sb.hud.undo"), false, () => { CloseCard(); Undo(); }, _undo.Count > 0);
            CardBtn(stage, y + 144f, Loc.T("glass.restart"), false, Restart);
            CardBtn(stage, y + 288f, Loc.T("trial.list"), false, ExitGame);
            // 230 ms O ile 62 birim yükselir.
            var cg = sheet.gameObject.AddComponent<CanvasGroup>();
            var scrim = sheet.GetChild(0).GetComponent<Image>();
            T(0f, 0.23f, q =>
            {
                float e = GlassArt.EO(q);
                stage.anchoredPosition = new Vector2(0f, -62f * (1f - e));
                cg.alpha = Mathf.Clamp01(q * 2f);
                scrim.color = GlassArt.A(GlassArt.Text, 0.44f * e);
            });
            UpdateLesson();
        }

        private void ClosePause()
        {
            var s = _openSheet;
            if (s == null) return;
            var cg = s.GetComponent<CanvasGroup>();
            T(0f, 0.15f, q => { if (cg) cg.alpha = 1f - GlassArt.EI(q); }, () => { if (_openSheet == s) CloseCard(); UpdateLesson(); });
        }

        /// <summary>Kayıp: 180 ms tahta durur, perde 180–330, kart 180–380 O, düğmeler 380'de açılır. Geçmiş varsa Geri al birincil.</summary>
        private void LoseCard(bool stuck)
        {
            ClearAim();
            ClearRockets();
            Sound?.Invoke("lose-jingle", 0f, 0.8f);
            bool history = _undo.Count > 0;
            if (_anLastShown) AnLast("end");
            _anLossOpen = true;
            AnLoss("shown");
            var sheet = CompactCard(stuck ? Loc.T("lose.stuck.title") : Loc.T("glass.outofmoves"), null, out var stage, out var controls);
            BuildShortfall(stage);
            if (RibbonOn && _safe != null && GlassRules.Units(_st, _lv) > 0)
            {
                // P0.1: kayıpta geri alma yuvası güvenli dönüştür (yeniden başlatmaya zorlanmaz).
                CardBtn(stage, 798f, Loc.T("sb.recovery.safeUndo"), true, SafeReturn);
                CardBtn(stage, 978f, Loc.T("glass.retry"), false, Restart);
                CardBtn(stage, 1158f, Loc.T("trial.list"), false, ExitGame);
            }
            else if (history)
            {
                CardBtn(stage, 798f, Loc.T("sb.hud.undo"), true, () => { CloseCard(); Undo(); });
                CardBtn(stage, 978f, Loc.T("glass.retry"), false, Restart);
                CardBtn(stage, 1158f, Loc.T("trial.list"), false, ExitGame);
            }
            else
            {
                CardBtn(stage, 864f, Loc.T("glass.retry"), true, Restart);
                CardBtn(stage, 1068f, Loc.T("trial.list"), false, ExitGame);
            }
            var scrim = sheet.GetChild(0).GetComponent<Image>();
            var cg = stage.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            controls.interactable = false; controls.blocksRaycasts = false;
            T(0.18f, 0.15f, q => scrim.color = GlassArt.A(GlassArt.Text, 0.44f * q));
            T(0.18f, 0.2f, q =>
            {
                float e = GlassArt.EO(q);
                cg.alpha = e;
                float s = Mathf.Lerp(0.96f, 1f, e);
                stage.localScale = new Vector3(s, s, 1f);
            }, () => { controls.interactable = true; controls.blocksRaycasts = true; });
            UpdateLesson();
        }

        /// <summary>Kalan hedefler: en çok iki grup, 60'lık simge + 44/52 sayı, y710; tek grup x540, iki grup x420/660.</summary>
        private void BuildShortfall(RectTransform stage)
        {
            var groups = new List<(Sprite spr, int n)>();
            int frames = 0;
            for (int i = 0; i < N; i++) if (_st.Frame[i]) frames++;
            if (frames > 0) groups.Add((GlassArt.Sheet("HUD_FrameGoal"), frames));
            if (_lv.Color != '\0' && _st.ColorLeft > 0) groups.Add((GlassArt.Stone(_lv.Color), _st.ColorLeft));
            float[] xs = groups.Count == 1 ? new[] { 540f } : new[] { 420f, 660f };
            for (int k = 0; k < groups.Count && k < 2; k++)
            {
                var ic = GlassArt.Pic("Icon", stage, groups[k].spr, Color.white);
                Place(ic.rectTransform, xs[k] - 40f, 710f, 60f, 60f);
                var n = GlassArt.Label("N", stage, groups[k].n.ToString(), 44, GlassArt.Text);
                Place(n.rectTransform, xs[k] + 40f, 710f, 80f, 52f);
            }
        }

        private void CloseCard()
        {
            if (_openSheet != null) Kill(_openSheet);
            _openSheet = null;
        }
    }
}
