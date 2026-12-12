using System;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Akan sıvı (2026-12-12, kullanıcı: "su sadece resim olarak var; akış gözle görülmeli; tahtanın altındaki giderden
    /// şelale gibi akıp çıkmalı; akan bölümlerin hepsinde"). Kanal hücrelerinde kaynaktan gidere doğru kayan şeritler
    /// (KatKat/UIFlow), giderin altında şelale + sıçrama + buğu. Su, kum ve lav renkleri. Paket akış dizileri gelince
    /// şeritler doku dizisine geçebilir; biçim ve bağlantı aynı kalır.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private sealed class FlowFx
        {
            public Graphic Img;
            public string Seq;             // FIX16 kare dizisi öneki (ör. "water/waterfall_"); null: gölgelendirici şerit
            public int R = -1, C = -1;     // kanal hücresi (gösterilen miktardan); -1: Level ile
            public Func<float> Level;
            public float A, Hold;
            public bool Outlet;
            public char Mat = 'w';
            public Image Splash, Mist;
        }

        private readonly List<FlowFx> _flows = new List<FlowFx>();
        private float[,] _flowShown;
        private char[,] _flowMat;
        private int _flowCollected = -1;
        private static Shader _flowShader;
        private static readonly Dictionary<string, Material> FlowMats = new Dictionary<string, Material>();

        private void FlowReset() { _flows.Clear(); _flowShown = null; _flowMat = null; _flowCollected = -1; _srcSeen = null; }

        private static Material FlowMat(char m, bool fall)
        {
            string key = m + (fall ? "f" : "s");
            if (FlowMats.TryGetValue(key, out var mat) && mat != null) return mat;
            if (_flowShader == null) _flowShader = Resources.Load<Shader>("Shaders/KatKatFlow");
            if (_flowShader == null) return null;
            mat = new Material(_flowShader) { name = "Flow" + key };
            if (m == 's')
            {
                mat.SetColor("_ColA", new Color(0.86f, 0.62f, 0.26f, 1f)); mat.SetColor("_ColB", new Color(1f, 0.92f, 0.62f, 1f));
                mat.SetFloat("_Grain", 0.8f); mat.SetFloat("_Speed", 1.1f);
            }
            else if (m == 'l')
            {
                mat.SetColor("_ColA", new Color(0.85f, 0.2f, 0.05f, 1f)); mat.SetColor("_ColB", new Color(1f, 0.85f, 0.3f, 1f));
                mat.SetFloat("_Glow", 0.9f); mat.SetFloat("_Speed", 0.8f);
            }
            else
            {
                mat.SetColor("_ColA", new Color(0.09f, 0.52f, 0.86f, 1f)); mat.SetColor("_ColB", new Color(0.82f, 0.97f, 1f, 1f));
                mat.SetFloat("_Speed", 1.7f);
            }
            if (fall) { mat.SetFloat("_TopW", 0.55f); mat.SetFloat("_Foam", 1f); mat.SetFloat("_Tile", 3f); mat.SetFloat("_Speed", mat.GetFloat("_Speed") * 1.5f); }
            return FlowMats[key] = mat;
        }

        /// <summary>Şerit: from → to yönünde akar (yerel −y akış yönü).</summary>
        private FlowFx FlowStrip(Transform parent, Vector2 from, Vector2 to, float width, char m, int siblingAfter = -1)
        {
            var d = to - from;
            float len = d.magnitude;
            if (len < 0.5f || FlowMat(m, false) == null) return null;
            var go = new GameObject("Flow", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            if (siblingAfter >= 0) go.transform.SetSiblingIndex(siblingAfter + 1);
            var img = go.GetComponent<RawImage>();
            img.raycastTarget = false;
            img.material = FlowMat(m, false);
            img.color = new Color(1, 1, 1, 0);
            var mid = (from + to) * 0.5f;
            Place(img.rectTransform, mid.x, mid.y, width, len);
            img.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg + 90f);
            var f = new FlowFx { Img = img, Mat = m };
            _flows.Add(f);
            return f;
        }

        /// <summary>Gider şelalesi: top noktasından aşağı, dipte sıçrama ve buğu.</summary>
        private FlowFx FlowFall(Transform parent, Vector2 top, float width, float length, char m)
        {
            // FIX16 paket dizisi varsa: şelale 8 kare, sıçrama 6 kare, buğu 4 kare (MECHANICS: 75/95/110 ms).
            string kind = FxKind(m);
            if (FxSprite(kind + "/waterfall_00") != null)
            {
                var fi = UiFactory.Image("DrainFall", parent, FxSprite(kind + "/waterfall_00"), new Color(1, 1, 1, 0));
                fi.raycastTarget = false;
                fi.transform.SetAsFirstSibling();
                Place(fi.rectTransform, top.x, top.y - length * 0.5f, width * 1.6f, length);
                var ff = new FlowFx { Img = fi, Mat = m, Outlet = true, Seq = kind };
                ff.Splash = UiFactory.Image("FallSplash", parent, FxSprite(kind + "/splash_00"), new Color(1, 1, 1, 0));
                ff.Splash.raycastTarget = false;
                Place(ff.Splash.rectTransform, top.x, top.y - length + width * 0.2f, width * 2.2f, width * 2.2f);
                ff.Mist = UiFactory.Image("FallMist", parent, FxSprite(kind + "/mist_00"), new Color(1, 1, 1, 0));
                ff.Mist.raycastTarget = false;
                Place(ff.Mist.rectTransform, top.x, top.y - length + width * 0.3f, width * 2.6f, width * 2.6f);
                _flows.Add(ff);
                return ff;
            }
            if (FlowMat(m, true) == null) return null;
            var go = new GameObject("DrainFall", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            go.transform.SetAsFirstSibling();
            var img = go.GetComponent<RawImage>();
            img.raycastTarget = false;
            img.material = FlowMat(m, true);
            img.color = new Color(1, 1, 1, 0);
            Place(img.rectTransform, top.x, top.y - length * 0.5f, width, length);
            var f = new FlowFx { Img = img, Mat = m, Outlet = true };
            var spl = SwipeArt.TemporaryAllowed ? Resources.Load<Texture2D>("SwipeDraft/modular/W01/water/water_splash") : null;
            var splash = spl != null ? Sprite.Create(spl, new Rect(0, 0, spl.width, spl.height), new Vector2(0.5f, 0.5f), 100f) : UiArt.Circle;
            f.Splash = UiFactory.Image("FallSplash", parent, splash, new Color(1, 1, 1, 0));
            f.Splash.raycastTarget = false;
            Place(f.Splash.rectTransform, top.x, top.y - length + width * 0.15f, width * 1.9f, width * 1.9f);
            f.Mist = UiFactory.Image("FallMist", parent, UiArt.Circle, new Color(1, 1, 1, 0));
            f.Mist.raycastTarget = false;
            Place(f.Mist.rectTransform, top.x, top.y - length + width * 0.1f, width * 2.4f, width * 0.7f);
            _flows.Add(f);
            return f;
        }

        /// <summary>Kanal ağı: kaynaktan uzaklığa göre her bağlantının akış yönü; her hücrede merkez↔kenar yarım şeritler.</summary>
        private void BuildFlow()
        {
            if (E == null || !E.HasEnv || _liquid == null) return;
            int R = E.Rows, C = E.Cols;
            _flowShown = new float[R, C];
            _flowMat = new char[R, C];
            var dist = new int[R, C];
            var q = new Queue<SwPos>();
            for (int r = 0; r < R; r++) for (int c = 0; c < C; c++) dist[r, c] = int.MaxValue;
            for (int i = 0; i < E.SourceCount; i++) { var s = E.SourcePos(i); if (s.R >= 0 && s.R < R && s.C >= 0 && s.C < C && E.ChannelAt(s.R, s.C)) { dist[s.R, s.C] = 0; q.Enqueue(s); } }
            var dirs = new[] { (-1, 0), (1, 0), (0, -1), (0, 1) };
            while (q.Count > 0)
            {
                var p = q.Dequeue();
                foreach (var (dr, dc) in dirs)
                {
                    int nr = p.R + dr, nc = p.C + dc;
                    if (nr < 0 || nc < 0 || nr >= R || nc >= C || !E.ChannelAt(nr, nc) || dist[nr, nc] != int.MaxValue) continue;
                    dist[nr, nc] = dist[p.R, p.C] + 1;
                    q.Enqueue(new SwPos(nr, nc));
                }
            }
            float cell = Layout.Cell, half = (cell + SwipeLayout.CellGap) * 0.5f, w = cell * 0.3f;
            for (int r = 0; r < R; r++)
                for (int c = 0; c < C; c++)
                {
                    var liq = _liquid[r, c];
                    if (liq == null) continue;
                    char m = E.MatAt(r, c) == '\0' ? FirstSourceMat() : E.MatAt(r, c);
                    _flowMat[r, c] = m;
                    var parent = liq.transform.parent;
                    int sib = liq.transform.GetSiblingIndex();
                    var p = Local(r, c) + new Vector2(0.5f * _tk, 0f);
                    int dHere = dist[r, c];
                    foreach (var (dr, dc) in dirs)
                    {
                        int nr = r + dr, nc = c + dc;
                        var edge = p + new Vector2(dc, -dr) * half;
                        bool link = nr >= 0 && nc >= 0 && nr < R && nc < C && E.ChannelAt(nr, nc);
                        FlowFx f = null;
                        if (link)
                        {
                            int dn = dist[nr, nc];
                            if (dn > dHere) f = FlowStrip(parent, p, edge, w, m, sib);        // çıkış
                            else if (dn < dHere) f = FlowStrip(parent, edge, p, w, m, sib);   // giriş
                        }
                        else if (dr == -1 && IsSourceCell(r, c)) f = FlowStrip(parent, edge + new Vector2(0, half * 0.4f), p, w, m, sib);
                        else if (dr == 1 && E.OutletAt(r, c)) f = FlowStrip(parent, p, edge, w, m, sib);
                        if (f != null) { f.R = r; f.C = c; }
                    }
                    if (E.OutletAt(r, c))
                    {
                        // Gider tahtanın alt kenarında; şelale çerçevenin altından aşağı dökülür.
                        float top = p.y - half - cell * 0.35f;
                        float bottomLimit = Layout.Bottom.CenterY + Layout.SlotSize * 0.5f + cell * 0.55f - (Layout.Grid.Y + Layout.Grid.H * 0.5f); // _env yerelinde: güç düğmelerinin üstünde biter
                        float len = Mathf.Clamp(top - Mathf.Max(bottomLimit, p.y - cell * 3.2f), cell * 0.5f, cell * 2.6f);
                        var f = FlowFall(_env, new Vector2(p.x, top), cell * 0.62f, len, m);
                        if (f != null) { f.R = r; f.C = c; }
                    }
                }
        }

        private int[] _srcSeen;

        /// <summary>Kaynaktan sıvı çıkınca fışkırma (FIX16 water/source 6 kare × 60 ms).</summary>
        private void FlowSources()
        {
            if (_env == null || E.SourceCount == 0) return;
            if (_srcSeen == null || _srcSeen.Length != E.SourceCount) { _srcSeen = new int[E.SourceCount]; for (int i = 0; i < E.SourceCount; i++) _srcSeen[i] = E.SourceLeft(i); return; }
            for (int i = 0; i < E.SourceCount; i++)
            {
                int left = E.SourceLeft(i);
                if (left < _srcSeen[i] && E.SourceMat(i) == 'w' && FxSprite("water/source_00") != null)
                {
                    var sp = E.SourcePos(i);
                    var p = Local(sp.R, sp.C) + new Vector2(0.5f * _tk, Layout.Cell * 0.35f);
                    Go(FxSeq(_env, "water/source_", 6, 0.06f, p, Layout.Cell * 1.1f));
                }
                _srcSeen[i] = left;
            }
        }

        /// <summary>Toplanan sıvı: damla (FIX16 collect, 0.43 hücre) giderden hedef rozetine uçar, arkasında iz. Sayaç değişmez.</summary>
        private void CollectFly(RectTransform from, char m)
        {
            if (_fx == null || _goalIcons == null) return;
            var want = m == 's' ? SwGoalKind.Sand : SwGoalKind.Water;
            int gi = -1;
            for (int i = 0; i < E.Goals.Count && i < _goalIcons.Length; i++) if (E.Goals[i].Kind == want && _goalIcons[i] != null) { gi = i; break; }
            var spr = FxSprite(FxKind(m) + "/collect");
            if (gi < 0 || spr == null) return;
            var img = UiFactory.Image("CollectFly", _fx, spr, Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            var o = (Vector2)_fx.InverseTransformPoint(from.position);
            Place(img.rectTransform, o.x, o.y, Layout.Cell * 0.43f, Layout.Cell * 0.43f);
            Go(CollectFx(img, o, gi));
        }

        private System.Collections.IEnumerator CollectFx(Image img, Vector2 from, int goal)
        {
            var rt = img.rectTransform;
            var to = (Vector2)_fx.InverseTransformPoint(_goalIcons[goal].position);
            var ctrl = new Vector2(Mathf.Lerp(from.x, to.x, 0.25f) + Layout.Cell * 1.5f, Mathf.Lerp(from.y, to.y, 0.5f));
            var trail = FxSprite(FxKind('w') + "/collect_trail");
            float last = 0f;
            yield return Tween(0.6f, t =>
            {
                if (!rt) return;
                float k = 1f - (1f - t) * (1f - t) * (1f - t); // OutCubic
                var p = (1 - k) * (1 - k) * from + 2 * (1 - k) * k * ctrl + k * k * to;
                rt.anchoredPosition = p;
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.7f, k);
                if (trail != null && t - last > 0.08f) { last = t; Go(FxSeqOne(trail, p, Layout.Cell * 0.5f, 0.25f)); }
            });
            if (rt) UiFactory.Kill(rt.gameObject);
            if (goal < _goalIcons.Length && _goalIcons[goal] != null) Go(Pulse(_goalIcons[goal], 1.15f, 0.1f));
        }

        private char FirstSourceMat() => E.SourceCount > 0 ? E.SourceMat(0) : 'w';

        /// <summary>SetLiquid'den: gösterilen miktar (animasyon adımına göre).</summary>
        private void FlowNote(int r, int c, float k, char m)
        {
            if (_flowShown == null || r < 0 || c < 0 || r >= _flowShown.GetLength(0) || c >= _flowShown.GetLength(1)) return;
            _flowShown[r, c] = k;
            if (m != '\0') _flowMat[r, c] = m;
        }

        private void FlowTick(float dt)
        {
            if (_flows.Count == 0 || E == null) return;
            int col = E.CollectedWater + E.CollectedSand + E.CollectedLava;
            bool kick = _flowCollected >= 0 && col > _flowCollected;
            _flowCollected = col;
            float t = Time.time;
            FlowSources();
            if (kick)
                foreach (var f in _flows)
                    if (f.Outlet && f.Img != null) CollectFly(f.Img.rectTransform, f.Mat);
            foreach (var f in _flows)
            {
                if (f.Img == null) continue;
                float target;
                if (f.Level != null) target = f.Level();
                else if (f.R >= 0 && _flowShown != null) target = _flowShown[f.R, f.C] > 0.001f || OnFlowPath(f.R, f.C) ? 1f : 0f;
                else target = 0f;
                if (f.Outlet)
                {
                    if (kick || target > 0f) f.Hold = 1.6f;
                    f.Hold = Mathf.Max(0f, f.Hold - dt);
                    target = f.Hold > 0f ? 1f : 0f;
                }
                if (f.R >= 0 && _flowMat != null)
                {
                    char m = _flowMat[f.R, f.C];
                    if (m != '\0' && m != f.Mat) { f.Mat = m; if (f.Seq != null) f.Seq = FxKind(m); else f.Img.material = FlowMat(m, f.Outlet); }
                }
                f.A = Mathf.MoveTowards(f.A, target, dt * (target > f.A ? 4f : 1.5f));
                f.Img.color = new Color(1, 1, 1, f.A);
                if (f.Seq != null)
                {
                    float fall = f.Mat == 's' ? 0.095f : f.Mat == 'l' ? 0.11f : 0.075f;
                    ((Image)f.Img).sprite = FxSprite(f.Seq + "/waterfall_0" + (Mathf.FloorToInt(t / fall) % 8));
                    if (f.Splash != null) { f.Splash.sprite = FxSprite(f.Seq + "/splash_0" + (Mathf.FloorToInt(t / 0.055f) % 6)); f.Splash.color = new Color(1, 1, 1, f.A); }
                    if (f.Mist != null) { f.Mist.sprite = FxSprite(f.Seq + "/mist_0" + (Mathf.FloorToInt(t / 0.1f) % 4)); f.Mist.color = new Color(1, 1, 1, f.A * 0.8f); }
                    continue;
                }
                if (f.Outlet)
                {
                    var tint = f.Mat == 's' ? new Color(1f, 0.9f, 0.6f) : f.Mat == 'l' ? new Color(1f, 0.6f, 0.25f) : Color.white;
                    if (f.Splash != null)
                    {
                        float s = 1f + 0.12f * Mathf.Sin(t * 9f);
                        f.Splash.rectTransform.localScale = new Vector3(s, s, 1f);
                        f.Splash.color = new Color(tint.r, tint.g, tint.b, f.A * (0.8f + 0.2f * Mathf.Sin(t * 13f)));
                    }
                    if (f.Mist != null)
                    {
                        float s = 1f + 0.2f * Mathf.Sin(t * 2.3f);
                        f.Mist.rectTransform.localScale = new Vector3(s, 1f + 0.3f * Mathf.Sin(t * 3.1f), 1f);
                        f.Mist.color = new Color(tint.r, tint.g, tint.b, f.A * 0.28f);
                    }
                }
            }
        }
    }
}
