using KatKat.Core;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Level Art maskeli tahta (aşama B, 2026-12-12). 01_UYGULAMA: komşu yoksa kenar, iki dik komşu yoksa dış köşe, iki dik
    /// komşu var çapraz yoksa iç köşe; iç boşluklar doldurulmaz. Çerçeve hücre sınırından dışarı (altın bant ~0,155 hücre),
    /// mor iç bant karoların altında. Aynı çizgideki ardışık kenarlar tek parça: uç kapaklar korunur, orta tuğla tekrarlanır
    /// (uzatma yok). Görseller <see cref="SwipeArt"/> tablosundan (frame.&lt;tema&gt;.*, sonra frame.*); taslaksa TASLAK etiketi.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private static readonly Color WellColor = new Color(0.16f, 0.08f, 0.28f, 0.9f);

        private void BuildMaskBoard()
        {
            var L = Layout;
            var e = E;
            int rows = e.Rows, cols = e.Cols;
            float P = L.Cell + SwipeLayout.CellGap, h = P * 0.5f;
            bool On(int r, int c) => r >= 0 && r < rows && c >= 0 && c < cols && !e.IsVoid(r, c);
            (float x, float y) Ctr(int r, int c) => L.CellCenter(c, r);

            var board = UiFactory.Rect("MaskBoard", _root);
            UiFactory.Stretch(board);
            string mtheme = string.IsNullOrEmpty(e.Level.Theme) ? "forest" : e.Level.Theme;
            // Modüler tema (floor.<tema> var): tek hücrelik iç boşluk (iki yanı ya da altı-üstü dolu) kenarsız koyu oyuk olur;
            // karşılıklı iki kenar merdiven gibi görünüyordu (W01, 2026-12-12).
            bool modular = SwipeArt.Get(out _, $"floor.{mtheme}") != null;
            // Şelale adaları (W02): adalar arası boşluk gökyüzü ve şelale; oyuk yok, her ada kendi çerçevesiyle.
            if (ModularIslands || ModularSand || ModularDam || ModularPortal) modular = false; // kum saati: boğazın yanı arka plan
            bool Pit(int r, int c) => modular && r >= 0 && r < rows && c >= 0 && c < cols && e.IsVoid(r, c)
                && ((On(r, c - 1) && On(r, c + 1)) || (On(r - 1, c) && On(r + 1, c)));
            bool Edge(int r, int c) => !On(r, c) && !Pit(r, c);
            bool OnP(int r, int c) => On(r, c) || Pit(r, c); // kullanıcı 2026-12-12: düz inen kenarda köşe olmasın
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    if (!Pit(r, c)) continue;
                    var (x, y) = Ctr(r, c);
                    var pit = UiFactory.Image($"Pit{r}_{c}", board, UiArt.Box, new Color(0.05f, 0.02f, 0.1f, 0.92f), true);
                    pit.raycastTarget = false;
                    Place(pit.rectTransform, x, y, P + 2f, P + 2f);
                    var lip = UiFactory.Image($"PitShade{r}_{c}", board, UiArt.Box, new Color(0f, 0f, 0f, 0.35f), true);
                    lip.raycastTarget = false;
                    Place(lip.rectTransform, x, y + P * 0.06f, P * 0.86f, P * 0.86f);
                }
            // 1) Oynanabilir hücre zemini (boşlukta yok): blok indirmedeki gibi sade (kullanıcı 2026-12-13: "tahta zemini hep
            // blok indirmedeki gibi sade olacak; konsepte göre yalnız rengi değişebilir"). Koyu tema rengi, ince açık ızgara.
            string ftheme = string.IsNullOrEmpty(e.Level.Theme) ? "forest" : e.Level.Theme;
            var (fdark, fline) = FloorColors(ftheme);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    if (!On(r, c)) continue;
                    var (x, y) = Ctr(r, c);
                    var g = UiFactory.Image($"Grid{r}_{c}", board, null, fline);
                    g.raycastTarget = false;
                    Place(g.rectTransform, x, y, P + 1f, P + 1f);
                    var w = UiFactory.Image($"Well{r}_{c}", board, null, fdark);
                    w.raycastTarget = false;
                    Place(w.rectTransform, x, y, P - 2f, P - 2f);
                }

            string theme = string.IsNullOrEmpty(e.Level.Theme) ? "forest" : e.Level.Theme;
            var edge = SwipeArt.Get(out var eb, $"frame.{theme}.edge", "frame.edge");
            var corner = SwipeArt.Get(out var cb, $"frame.{theme}.corner_outer", "frame.corner_outer");
            var inner = SwipeArt.Get(out _, $"frame.{theme}.corner_inner", "frame.corner_inner"); // eksikse rapora girer; iki kenar üst üste biner

            // 2) Kenarlar: her yön için aynı çizgideki ardışık hücreler tek parça.
            if (edge != null)
            {
                float k = P / Mathf.Max(1f, eb.RefPx);
                float th = edge.rect.height * k;
                var pivot = new Vector2(0.5f, 1f - eb.AnchorY / edge.rect.height);
                void Run(float cx, float cy, float len, float rot)
                {
                    var img = UiFactory.Image("Edge", board, edge, Color.white);
                    img.raycastTarget = false;
                    img.type = Image.Type.Tiled;
                    img.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.0001f, k);
                    var rt = img.rectTransform;
                    rt.anchorMin = rt.anchorMax = Vector2.zero;
                    rt.pivot = pivot;
                    rt.sizeDelta = new Vector2(len, th);
                    rt.anchoredPosition = new Vector2(cx, cy);
                    rt.localRotation = Quaternion.Euler(0f, 0f, rot);
                }
                for (int r = 0; r < rows; r++)
                {
                    for (int side = 0; side < 2; side++) // 0 üst, 1 alt
                    {
                        int dr = side == 0 ? -1 : 1;
                        for (int c = 0; c < cols; c++)
                        {
                            if (!OnP(r, c) || !Edge(r + dr, c)) continue;
                            int c1 = c;
                            while (c1 + 1 < cols && OnP(r, c1 + 1) && Edge(r + dr, c1 + 1)) c1++;
                            var a = Ctr(r, c); var b = Ctr(r, c1);
                            Run((a.x + b.x) * 0.5f, a.y + (side == 0 ? h : -h), (c1 - c + 1) * P, side == 0 ? 0f : 180f);
                            c = c1;
                        }
                    }
                }
                for (int c = 0; c < cols; c++)
                {
                    for (int side = 0; side < 2; side++) // 0 sol, 1 sağ
                    {
                        int dc = side == 0 ? -1 : 1;
                        for (int r = 0; r < rows; r++)
                        {
                            if (!OnP(r, c) || !Edge(r, c + dc)) continue;
                            int r1 = r;
                            while (r1 + 1 < rows && OnP(r1 + 1, c) && Edge(r1 + 1, c + dc)) r1++;
                            var a = Ctr(r, c); var b = Ctr(r1, c);
                            Run(a.x + (side == 0 ? -h : h), (a.y + b.y) * 0.5f, (r1 - r + 1) * P, side == 0 ? 90f : -90f);
                            r = r1;
                        }
                    }
                }
            }

            // 3) Dış köşeler: iki dik komşu boşsa (KD taban parça; KB +90°, GB 180°, GD −90°).
            if (corner != null)
            {
                float k = P / Mathf.Max(1f, cb.RefPx);
                var size = new Vector2(corner.rect.width * k, corner.rect.height * k);
                var pivot = new Vector2(cb.AnchorX / corner.rect.width, 1f - cb.AnchorY / corner.rect.height);
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < cols; c++)
                    {
                        if (!OnP(r, c)) continue;
                        var (x, y) = Ctr(r, c);
                        for (int q = 0; q < 4; q++)
                        {
                            int dr = q < 2 ? -1 : 1;          // 0 KD, 1 KB, 2 GB, 3 GD
                            int dc = q == 0 || q == 3 ? 1 : -1;
                            if (OnP(r + dr, c) || OnP(r, c + dc)) continue;
                            var img = UiFactory.Image("Corner", board, corner, Color.white);
                            img.raycastTarget = false;
                            var rt = img.rectTransform;
                            rt.anchorMin = rt.anchorMax = Vector2.zero;
                            rt.pivot = pivot;
                            rt.sizeDelta = size;
                            rt.anchoredPosition = new Vector2(x + dc * h, y - dr * h);
                            rt.localRotation = Quaternion.Euler(0f, 0f, q == 0 ? 0f : q == 1 ? 90f : q == 2 ? 180f : -90f);
                        }
                    }
            }

            // 4) İç köşeler (01b_v2 inner_corner, 0,4 hücre kare): boş hücrenin iki dik komşusu ve aradaki çapraz doluysa
            // iki kenar boş hücrenin köşesinde üst üste biner; düz parça üstüne kapanır. Taban: GD köşe (D ve G komşu dolu,
            // kenarlar K ve B yönüne uzanır); KD +90°, KB 180°, GB −90°.
            if (inner != null)
            {
                float s = P * 0.4f;
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < cols; c++)
                    {
                        if (On(r, c) || Pit(r, c)) continue;
                        var (x, y) = Ctr(r, c);
                        for (int q = 0; q < 4; q++)
                        {
                            int dr = q == 0 || q == 3 ? 1 : -1;   // 0 GD, 1 KD, 2 KB, 3 GB
                            int dc = q < 2 ? 1 : -1;
                            if (!OnP(r + dr, c) || !OnP(r, c + dc) || !OnP(r + dr, c + dc)) continue;
                            var img = UiFactory.Image("InnerCorner", board, inner, Color.white);
                            img.raycastTarget = false;
                            Place(img.rectTransform, x + dc * (h - s * 0.5f), y - dr * (h - s * 0.5f), s, s);
                            img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, q == 0 ? 0f : q == 1 ? 90f : q == 2 ? 180f : -90f);
                        }
                    }
            }
        }

        /// <summary>Sade zemin rengi (koyu yuva, ızgara çizgisi): blok indirmenin lacivert-mor zemini, temaya göre ton.</summary>
        private static (Color dark, Color line) FloorColors(string theme)
        {
            Color b = theme switch
            {
                "reservoir" or "islands" or "dam" => new Color(0.09f, 0.14f, 0.3f),
                "watermill" => new Color(0.08f, 0.18f, 0.2f),
                "icecave" => new Color(0.1f, 0.17f, 0.32f),
                "volcano" => new Color(0.22f, 0.08f, 0.1f),
                "hourglass" => new Color(0.22f, 0.14f, 0.1f),
                "mine" => new Color(0.16f, 0.12f, 0.12f),
                "powerplant" or "portal" => new Color(0.16f, 0.08f, 0.28f),
                "treasure" => new Color(0.07f, 0.17f, 0.2f),
                "factory" => new Color(0.12f, 0.13f, 0.18f),
                "ruins" => new Color(0.16f, 0.15f, 0.12f),
                "keytower" => new Color(0.12f, 0.1f, 0.26f),
                _ => new Color(0.12f, 0.08f, 0.24f),                  // blok indirme: koyu lacivert-mor
            };
            return (new Color(b.r, b.g, b.b, 0.94f), new Color(b.r * 1.9f + 0.06f, b.g * 1.9f + 0.06f, b.b * 1.9f + 0.08f, 0.94f));
        }

        /// <summary>Taslak görsel kullanılan ekranda görünür TASLAK etiketi (K1).</summary>
        private void AddDraftBadge(LayoutRect safe)
        {
            if (!SwipeArt.UsedDraft) return;
            var bg = UiFactory.Image("DraftBadge", _root, UiArt.Box, new Color(0.95f, 0.62f, 0.1f, 0.92f), true);
            bg.raycastTarget = false;
            // Tahtanın sol üstü: tepsi ve hedef kartıyla çakışmaz (ilk denemede çekiç düğmesini örtüyordu).
            // Konsept sahnesinde tahtanın üstü sahne (hazneler): etiket güçlendirici sırasının hemen üstünde, ortada.
            if (SceneMode) Place(bg.rectTransform, Layout.Column.CenterX, Layout.Bottom.YMax + 34f, 200f, 46f);
            else if (ModularTanks || ModularKeys || ModularBelt || PipeMode) Place(bg.rectTransform, safe.X + 130f, Layout.Bottom.YMax + 30f, 220f, 52f); // depolar ve vanalar tahtanın üstünde
            else Place(bg.rectTransform, Mathf.Max(safe.X + 120f, Layout.Grid.X + 110f), Layout.Grid.YMax + 70f, 220f, 52f);
            var t = UiFactory.Text("DraftLabel", bg.transform, Loc.T("swipe.draft"), 30, Color.white);
            t.raycastTarget = false;
            UiFactory.Stretch(t.rectTransform);
        }
    }
}
