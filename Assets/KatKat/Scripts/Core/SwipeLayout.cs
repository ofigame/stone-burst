using System;

namespace KatKat.Core
{
    /// <summary>Basit dikdörtgen (tuval birimi, sol-alt köken). Core Unity'ye bağlı olmadığı için.</summary>
    public readonly struct LayoutRect
    {
        public readonly float X, Y, W, H;
        public LayoutRect(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        public float XMax => X + W;
        public float YMax => Y + H;
        public float CenterX => X + W * 0.5f;
        public float CenterY => Y + H * 0.5f;
        public bool Contains(LayoutRect o, float eps = 0.01f) =>
            o.X >= X - eps && o.Y >= Y - eps && o.XMax <= XMax + eps && o.YMax <= YMax + eps;
        public override string ToString() => $"({X:0.#},{Y:0.#} {W:0.#}x{H:0.#})";
    }

    /// <summary>
    /// Kaydırma modu oyun ekranı yerleşimi (Master V2 05_UI_ART, 13_SCREENS; DECISIONS D8). Güvenli alan içinde
    /// üst %18 (duraklat, bölüm + yıldızlı ilerleme, hamle; ikinci satırda en çok 4 hedef), tahta %68 (7–9 sütun, kare
    /// hücre, 2–4 px optik boşluk; tablette genişlik sınırlı), alt %14 (4 güçlendirici yuvası). Saf hesap; görünüm
    /// <c>SwipeScreen</c>'de.
    /// </summary>
    public sealed class SwipeLayout
    {
        public const float TopShare = 0.18f;
        public const float BoardShare = 0.68f;
        public const float BottomShare = 0.14f;
        public const int MinCols = 7;
        public const int MaxCols = 14; // Level Art konsept sahneleri en çok 14 sütun (maskeli); normal bölümler ayrıştırıcıda 9 ile sınırlı
        public const int MaxGoals = 4;
        public const int BoosterSlots = 4;
        /// <summary>Sütun genişliği güvenli alan yüksekliğinin en çok bu katı (tablette tahta ve HUD aşırı yayılmaz).</summary>
        public const float ColumnPerHeight = 0.62f;
        /// <summary>Hücreler arası optik boşluk (tuval birimi; 1080 genişlikte ≈ 3 px).</summary>
        public const float CellGap = 3f;
        /// <summary>Çerçevenin tahta dışına taşan kalınlığı, hücre boyunun katı.</summary>
        public const float FrameInsetPerCell = 0.6f; // Batch09 taş-altın çerçeve: köşe kristalleri taşlara binmesin
        public const float SideMargin = 24f;

        public LayoutRect Safe { get; private set; }
        public LayoutRect Column { get; private set; }
        public LayoutRect Top { get; private set; }
        public LayoutRect TopRow { get; private set; }
        public LayoutRect GoalRow { get; private set; }
        public LayoutRect BoardArea { get; private set; }
        public LayoutRect Bottom { get; private set; }
        /// <summary>Hücrelerin kapladığı alan (boşluklar dahil, çerçeve hariç).</summary>
        public LayoutRect Grid { get; private set; }
        /// <summary>Çerçevenin dış sınırı.</summary>
        public LayoutRect Frame { get; private set; }
        public float Cell { get; private set; }
        public int Cols { get; private set; }
        public int Rows { get; private set; }
        public float PauseSize { get; private set; }
        public float SlotSize { get; private set; }

        /// <param name="safe">Güvenli alan (tuval birimi).</param>
        /// <param name="dp">1 dp'nin tuval birimi karşılığı (64 dp duraklat düğmesi için).</param>
        public static SwipeLayout Compute(LayoutRect safe, int cols, int rows, float dp) => Compute(safe, cols, rows, dp, 0f, 0f);

        /// <summary>extraTop/extraBottom: tahtanın üstünde/altında yer isteyen mekanizmalar (hücre adımı cinsinden; modüler W01 depoları ve tahliyeleri). Izgara buna göre küçülür ve kayar.</summary>
        public static SwipeLayout Compute(LayoutRect safe, int cols, int rows, float dp, float extraTop, float extraBottom) => Compute(safe, cols, rows, dp, extraTop, extraBottom, 0f);

        /// <summary>extraSide: tahtanın iki yanında ek pay (hücre adımı; kenar borusu).</summary>
        public static SwipeLayout Compute(LayoutRect safe, int cols, int rows, float dp, float extraTop, float extraBottom, float extraSide)
        {
            if (cols < MinCols || cols > MaxCols) throw new ArgumentOutOfRangeException(nameof(cols), "Tahta en çok 14 sütun olmalı (05_UI_ART, Level Art).");
            if (rows < 1 || rows > 14) throw new ArgumentOutOfRangeException(nameof(rows));
            var l = new SwipeLayout { Safe = safe, Cols = cols, Rows = rows };

            float colW = Math.Min(safe.W, safe.H * ColumnPerHeight);
            l.Column = new LayoutRect(safe.CenterX - colW * 0.5f, safe.Y, colW, safe.H);

            float topH = safe.H * TopShare, boardH = safe.H * BoardShare, botH = safe.H - topH - boardH;
            l.Bottom = new LayoutRect(l.Column.X, safe.Y, colW, botH);
            l.BoardArea = new LayoutRect(l.Column.X, safe.Y + botH, colW, boardH);
            l.Top = new LayoutRect(l.Column.X, safe.Y + botH + boardH, colW, topH);
            float rowH = topH * 0.6f;
            l.TopRow = new LayoutRect(l.Top.X, l.Top.YMax - rowH, colW, rowH);
            l.GoalRow = new LayoutRect(l.Top.X, l.Top.Y, colW, topH - rowH);

            // Hücre: çerçeve kalınlığı da sığacak biçimde; cell = (alan - 2*inset*cell - (n-1)*gap) / n.
            float aw = colW - 2f * SideMargin, ah = boardH - 2f * SideMargin;
            float byW = (aw - (cols - 1 + 2f * extraSide) * CellGap) / (cols + 2f * extraSide + 2f * FrameInsetPerCell);
            float byH = (ah - (rows - 1 + extraTop + extraBottom) * CellGap) / (rows + extraTop + extraBottom + 2f * FrameInsetPerCell);
            float cell = (float)Math.Floor(Math.Min(byW, byH));
            l.Cell = cell;
            float gw = cols * cell + (cols - 1) * CellGap, gh = rows * cell + (rows - 1) * CellGap;
            float shift = (extraTop - extraBottom) * (cell + CellGap) * 0.5f;
            l.Grid = new LayoutRect(l.BoardArea.CenterX - gw * 0.5f, l.BoardArea.CenterY - gh * 0.5f - shift, gw, gh);
            float inset = cell * FrameInsetPerCell;
            l.Frame = new LayoutRect(l.Grid.X - inset, l.Grid.Y - inset, gw + 2f * inset, gh + 2f * inset);

            l.PauseSize = Math.Min(64f * dp, rowH * 0.92f);
            l.SlotSize = Math.Min(botH * 0.78f, (colW - 2f * SideMargin) / BoosterSlots * 0.86f);
            return l;
        }

        /// <summary>Hücre merkezi; satır 0 üstte.</summary>
        public (float x, float y) CellCenter(int col, int row)
        {
            float x = Grid.X + col * (Cell + CellGap) + Cell * 0.5f;
            float y = Grid.YMax - row * (Cell + CellGap) - Cell * 0.5f;
            return (x, y);
        }

        /// <summary>i. güçlendirici yuvasının merkezi (soldan).</summary>
        public (float x, float y) SlotCenter(int i)
        {
            float span = Bottom.W - 2f * SideMargin;
            float step = span / BoosterSlots;
            return (Bottom.X + SideMargin + step * (i + 0.5f), Bottom.CenterY);
        }

        /// <summary>n hedefin i.sinin merkezi (hedef satırında ortalanmış).</summary>
        public (float x, float y) GoalCenter(int i, int n, float width)
        {
            if (n < 1 || n > MaxGoals) throw new ArgumentOutOfRangeException(nameof(n), "En çok 4 hedef (05_UI_ART).");
            float total = n * width;
            return (GoalRow.CenterX - total * 0.5f + width * (i + 0.5f), GoalRow.CenterY);
        }
    }
}
