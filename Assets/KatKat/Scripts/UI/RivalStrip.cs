using System;
using System.Collections.Generic;
using System.Globalization;
using KatKat.Meta;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-03 rakip yarışı (Test listesi 13; kullanıcı: "Anlık dinamik olarak anlık ilerlemesi ile sıralamasındaki etkisini
    /// gösterelim. Kendisini ve önünde olan 2 kişiyi gösterelim"). Tahtanın hemen üstünde ince şerit:
    /// solda bölüm ortalaması kapsülü, sağda üç kart (iyiden kötüye): öndeki iki rakip ve oyuncu. Puan çubuğu yükseldikçe sıra
    /// anlık hesaplanır; oyuncu birini geçince geçilen kart sağa kayıp söner, yeni rakip soldan girer, oyuncu kartı zıplar ve
    /// "↑n" yükselir. Ortalama geçilince kapsül yeşile döner. Örnek veride küçük "örnek veri" etiketi.
    /// </summary>
    public sealed class RivalStrip : MonoBehaviour
    {
        public const float Height = 96f;
        private const float AvgW = 176f, CardW = 258f, Gap = 12f, CardH = 84f;
        private static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        private sealed class Card
        {
            public RectTransform Rt;
            public CanvasGroup Group;
            public Text Rank, Name, Score;
            public Image Back;
            public float X, Alpha, TargetX, TargetAlpha = 1f, Pop = 9f;
            public bool Dying;
        }

        private RivalBoard _board;
        private Func<float> _score;
        private RectTransform _rt, _cards;
        private Image _avgBack;
        private Text _avgValue, _avgLabel, _float;
        private float _floatT = 9f, _avgPop = 9f;
        private Card _me;
        private readonly Dictionary<int, Card> _rivals = new Dictionary<int, Card>();
        private int _lastRank = -1;
        private bool _avgReached;
        private Func<float> _top;

        /// <summary>Oyuncu birilerini geçti (geçilen kişi sayısı).</summary>
        public event Action<int> Passed;
        /// <summary>Ortalama ilk kez geçildi ya da geri düştü (yeniden başlatma).</summary>
        public event Action<bool> AverageCrossed;

        public int Rank => _lastRank;
        public bool AverageReached => _avgReached;

        /// <param name="top">Güvenli alan üstünden şeridin üst kenarı (referans px), her kare okunur.</param>
        public static RivalStrip Create(RectTransform parent, RivalBoard board, Func<float> score, Func<float> top)
        {
            var rt = UiFactory.Rect("RivalStrip", parent);
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            // Hedef kipinde (gerçek oyuncu yok) yalnız hedef kapsülü ve oyuncu kartı.
            rt.sizeDelta = new Vector2(board.IsTarget ? AvgW + CardW + Gap : AvgW + 3f * CardW + 3f * Gap, Height);
            var s = rt.gameObject.AddComponent<RivalStrip>();
            s._rt = rt;
            s._board = board;
            s._score = score;
            s._top = top;
            s.Build();
            s.Refresh(true);
            return s;
        }

        private void Build()
        {
            float w = _rt.sizeDelta.x;
            // Ortalama kapsülü.
            _avgBack = Ui3.Surface("Avg", _rt, 36f, Ui3.PurpleDark, 3f, Ui3.Brass);
            _avgBack.raycastTarget = false;
            UiFactory.Place(_avgBack.rectTransform, new Vector2(0f, 0.5f), new Vector2(AvgW * 0.5f, 0f), new Vector2(AvgW, CardH));
            _avgLabel = UiFactory.Text("Label", _avgBack.transform, Loc.T(_board.IsTarget ? "rival.target" : "rival.avg"), 22, new Color(1f, 0.93f, 0.75f));
            _avgLabel.raycastTarget = false;
            UiFactory.Place(_avgLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(AvgW - 20f, 28f));
            _avgLabel.enableAutoSizing = true; _avgLabel.fontSizeMax = 22; _avgLabel.fontSizeMin = 14;
            _avgValue = UiFactory.Text("Value", _avgBack.transform, Num(_board.Average), 34, Color.white);
            _avgValue.raycastTarget = false;
            UiFactory.Place(_avgValue.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(AvgW - 20f, 40f));
            _avgValue.enableAutoSizing = true; _avgValue.fontSizeMax = 34; _avgValue.fontSizeMin = 18;

            _cards = UiFactory.Rect("Cards", _rt);
            _cards.anchorMin = new Vector2(0f, 0f); _cards.anchorMax = new Vector2(1f, 1f);
            _cards.offsetMin = new Vector2(AvgW + Gap, 0f); _cards.offsetMax = Vector2.zero;
            _cards.gameObject.AddComponent<RectMask2D>().padding = new Vector4(0f, -20f, 0f, -40f);

            _me = MakeCard(true);
            _me.Name.text = Loc.T("rival.you");

            _float = UiFactory.Text("Up", _rt, "", 34, new Color(0.55f, 1f, 0.7f));
            _float.raycastTarget = false;
            UiFactory.Place(_float.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(140f, 44f));
            _float.gameObject.SetActive(false);

            if (_board.IsSample)
            {
                var tag = UiFactory.Text("Sample", _rt, Loc.T("rival.sample"), 18, new Color(1f, 1f, 1f, 0.75f));
                tag.raycastTarget = false;
                tag.alignment = TMPro.TextAlignmentOptions.MidlineRight;
                UiFactory.Place(tag.rectTransform, new Vector2(1f, 0f), new Vector2(-150f, -12f), new Vector2(300f, 24f));
                var sh = tag.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.5f);
            }
        }

        private Card MakeCard(bool me)
        {
            var c = new Card();
            c.Rt = UiFactory.Rect(me ? "Me" : "Rival", _cards);
            c.Rt.anchorMin = c.Rt.anchorMax = new Vector2(0f, 0.5f);
            c.Rt.pivot = new Vector2(0.5f, 0.5f);
            c.Rt.sizeDelta = new Vector2(CardW, CardH);
            c.Group = c.Rt.gameObject.AddComponent<CanvasGroup>();
            c.Group.blocksRaycasts = false;
            c.Back = me ? Ui3.Surface("Back", c.Rt, 36f, Ui3.TealTop, Ui3.TealBottom, CardH, 3f, new Color(1f, 0.84f, 0.42f))
                        : Ui3.Surface("Back", c.Rt, 36f, Ui3.IvoryTop, Ui3.IvoryBottom, CardH, 3f, Ui3.Brass);
            c.Back.raycastTarget = false;
            UiFactory.Stretch(c.Back.rectTransform);
            var badge = Ui3.Surface("Badge", c.Rt, 30f, me ? new Color(1f, 0.84f, 0.42f) : Ui3.Purple, 0f);
            badge.raycastTarget = false;
            UiFactory.Place(badge.rectTransform, new Vector2(0f, 0.5f), new Vector2(54f, 0f), new Vector2(92f, 60f));
            c.Rank = UiFactory.Text("Rank", badge.transform, "", 28, me ? Ui3.Ink : Color.white);
            c.Rank.raycastTarget = false;
            UiFactory.Stretch(c.Rank.rectTransform, 6f, 6f, 0f, 2f);
            c.Rank.enableAutoSizing = true; c.Rank.fontSizeMax = 28; c.Rank.fontSizeMin = 14;
            var ink = me ? Ui3.OnTeal : Ui3.Ink;
            c.Name = UiFactory.Text("Name", c.Rt, "", 26, ink);
            c.Name.raycastTarget = false;
            c.Name.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
            UiFactory.Place(c.Name.rectTransform, new Vector2(0f, 0.5f), new Vector2(108f + 72f, 15f), new Vector2(144f, 34f));
            c.Name.enableAutoSizing = true; c.Name.fontSizeMax = 26; c.Name.fontSizeMin = 14;
            c.Score = UiFactory.Text("Score", c.Rt, "", 24, me ? new Color(1f, 0.9f, 0.55f) : Ui3.InkSecondary, TextAnchor.MiddleLeft, FontStyle.Normal);
            c.Score.raycastTarget = false;
            c.Score.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
            UiFactory.Place(c.Score.rectTransform, new Vector2(0f, 0.5f), new Vector2(108f + 72f, -17f), new Vector2(144f, 30f));
            c.Score.enableAutoSizing = true; c.Score.fontSizeMax = 24; c.Score.fontSizeMin = 14;
            if (me) c.Rt.SetAsLastSibling();
            return c;
        }

        private static string Num(int v) => v.ToString("N0", Tr);

        private static float SlotX(float slot) => slot * (CardW + Gap) + CardW * 0.5f;

        /// <summary>Yeniden başlatma: kartlar baştan yerleşir, ortalama işareti söner.</summary>
        public void ResetLive()
        {
            foreach (var c in _rivals.Values) UiFactory.Kill(c.Rt.gameObject);
            _rivals.Clear();
            _lastRank = -1;
            if (_avgReached) { _avgReached = false; AverageCrossed?.Invoke(false); }
            Refresh(true);
        }

        private void Refresh(bool snap)
        {
            int score = Mathf.RoundToInt(_score != null ? _score() : 0f);
            int above = _board.Above(score);
            int rank = above + 1;
            var near = _board.Neighbours(score);
            // Sıralı liste: öndekiler, oyuncu, arkadakiler (iyiden kötüye) → yuva 0..2.
            var order = new List<int>(3);
            foreach (int i in near) if (i < above) order.Add(i);
            order.Add(-1);
            foreach (int i in near) if (i >= above) order.Add(i);
            var keep = new HashSet<int>(near);
            foreach (var kv in _rivals)
            {
                if (keep.Contains(kv.Key) || kv.Value.Dying) continue;
                // Geçilen (artık arkada) kart sağa, öne geçen (yeniden başlatma) sola kayıp söner.
                kv.Value.Dying = true;
                kv.Value.TargetX = SlotX(kv.Key >= above ? 3.2f : -1.2f);
                kv.Value.TargetAlpha = 0f;
            }
            for (int slot = 0; slot < order.Count; slot++)
            {
                int i = order[slot];
                if (i < 0)
                {
                    _me.TargetX = SlotX(slot);
                    if (snap || _lastRank < 0) _me.X = _me.TargetX;
                    continue;
                }
                if (!_rivals.TryGetValue(i, out var c) || c.Dying)
                {
                    if (c != null) { UiFactory.Kill(c.Rt.gameObject); _rivals.Remove(i); }
                    c = MakeCard(false);
                    _me.Rt.SetAsLastSibling();
                    c.Name.text = _board.NameAt(i);
                    c.Score.text = Num(_board.Scores[i]);
                    c.X = snap ? SlotX(slot) : SlotX(i < above ? -1.2f : 3.2f);
                    c.Alpha = snap ? 1f : 0f;
                    _rivals[i] = c;
                }
                c.TargetX = SlotX(slot);
                c.TargetAlpha = 1f;
                c.Rank.text = Num(i < above ? i + 1 : i + 2);
            }
            // Hedef kipinde sıra yok: rozet hedefe yüzde kaç yaklaşıldığını gösterir.
            _me.Rank.text = _board.IsTarget ? Loc.F("rival.pct", Mathf.Min(999, _board.Average > 0 ? score * 100 / _board.Average : 0)) : Num(rank);
            _me.Score.text = Num(score);
            if (!_board.IsTarget && _lastRank > 0 && rank < _lastRank)
            {
                int n = _lastRank - rank;
                _me.Pop = 0f;
                _floatT = 0f;
                _float.text = "↑" + Num(n);
                _float.gameObject.SetActive(true);
                Passed?.Invoke(n);
            }
            _lastRank = rank;
            bool reached = _board.Average > 0 && score >= _board.Average;
            if (reached != _avgReached)
            {
                _avgReached = reached;
                _avgBack.color = reached ? new Color(0.55f, 1.3f, 0.75f) : Color.white;
                if (reached) _avgPop = 0f;
                AverageCrossed?.Invoke(reached);
            }
        }

        private int _seenScore = -1;

        private void Update() => Step(Time.unscaledDeltaTime);

        /// <summary>Bir kare ilerletir (yakalama araçları için açık).</summary>
        public void Step(float dt)
        {
            if (_top != null) _rt.anchoredPosition = new Vector2(0f, -_top());
            int score = Mathf.RoundToInt(_score != null ? _score() : 0f);
            if (score != _seenScore) { _seenScore = score; Refresh(false); }
            float k = 1f - Mathf.Exp(-dt * 9f);
            Animate(_me, k, dt);
            var dead = new List<int>();
            foreach (var kv in _rivals)
            {
                Animate(kv.Value, k, dt);
                if (kv.Value.Dying && kv.Value.Alpha < 0.02f) dead.Add(kv.Key);
            }
            foreach (int i in dead) { UiFactory.Kill(_rivals[i].Rt.gameObject); _rivals.Remove(i); }
            if (_floatT <= 1f)
            {
                _floatT += dt / 1.1f;
                float t = Mathf.Clamp01(_floatT);
                var mp = _me.Rt.anchoredPosition;
                _float.rectTransform.anchoredPosition = new Vector2(AvgW + Gap + mp.x + 40f, 30f + 40f * t);
                _float.alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
                if (_floatT > 1f) _float.gameObject.SetActive(false);
            }
            if (_avgPop <= 1f)
            {
                _avgPop += dt / 0.5f;
                float t = Mathf.Clamp01(_avgPop);
                _avgBack.rectTransform.localScale = Vector3.one * (1f + 0.18f * Mathf.Sin(t * Mathf.PI));
            }
        }

        private static void Animate(Card c, float k, float dt)
        {
            c.X = Mathf.Lerp(c.X, c.TargetX, k);
            c.Alpha = Mathf.MoveTowards(c.Alpha, c.TargetAlpha, dt * 4f);
            c.Rt.anchoredPosition = new Vector2(c.X, 0f);
            c.Group.alpha = c.Alpha;
            float s = 1f;
            if (c.Pop <= 1f)
            {
                c.Pop += dt / 0.45f;
                s = 1f + 0.14f * Mathf.Sin(Mathf.Clamp01(c.Pop) * Mathf.PI);
            }
            c.Rt.localScale = Vector3.one * s;
        }
    }
}
