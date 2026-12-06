using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-06 kaydırma aşamasında yeni blok (kullanıcı: "taşları patlattığımızda üstten yeni taş gelmediği için kısır kalıyor dikeyde
    /// azalan taşlar"; "her patlamadan sonra blok insin fakat iniş en başlarda olmamalı ve bir sınırı da olmalı. Bence inmeye başlama anı
    /// en az bir alan tek satıra düşerse"): bir sütunun dolu hücresi (taş ya da kasa) tek satıra (ya da sıfıra) inince iniş açılır; o
    /// andan sonra oyuncunun patlattığı her hamleden sonra, tahta oturunca kapsülden bir blok en alçak sütunların üstüne düşer. Bölümde
    /// en çok <see cref="DropRefillLimit"/> blok; bitince kapsül boş kalır.
    /// <para>Akışlı bölümde (su, kum, çakıl, lav) düşen bloğun taşları girdikleri hücredeki malzemeyi sıçratır (kullanıcı: "blok yerine
    /// oturduğunda o alandaki dolu olan şeyi efektle yerinden sıçratsın"): malzeme tahtadan atılır, tahliye edilmiş sayılır.</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Bölümde inebilecek blok sayısı: tahta genişliği kadar (7–11).</summary>
        public static int DropRefillLimit(int width) => Mathf.Max(1, width);

        /// <summary>Bir sütunun dolu hücresi bu sayıya inince iniş başlar.</summary>
        public const int DropRefillThinRows = 1;

        private bool _refillOn, _refillPending;
        private int _refillLeft;

        public bool DropRefillOn => _refillOn;
        public int DropRefillLeft => _refillLeft;

        private void DropRefillBegin()
        {
            _refillOn = false;
            _refillPending = false;
            _refillLeft = _session != null ? DropRefillLimit(_session.State.Board.Width) : 0;
        }

        /// <summary>Oyuncunun hamlesi patladı: tahta oturunca blok iner (iniş açıksa).</summary>
        private void DropRefillMark()
        {
            if (DropSwapMode) _refillPending = true;
        }

        /// <summary>Bir sütunda dolu hücre (taş ya da kasa) tek satıra indi mi.</summary>
        public static bool DropRefillThin(BoardState b)
        {
            for (int x = 0; x < b.Width; x++)
            {
                int act = 0, full = 0;
                for (int y = 0; y < b.Height; y++)
                {
                    var c = b[x, y];
                    if (!c.Active) continue;
                    act++;
                    if (c.Layers.Count > 0 || DropBlocks.Solid(c)) full++;
                }
                if (act > DropRefillThinRows && full <= DropRefillThinRows) return true;
            }
            return false;
        }

        /// <summary>Tahta oturdu (patlama yok): bekleyen hamle varsa blok bırakır. Bıraktıysa true.</summary>
        private bool DropRefillTick()
        {
            if (!_refillPending) return false;
            _refillPending = false;
            var s = _session.State;
            var b = s.Board;
            if (!_refillOn)
            {
                if (!DropRefillThin(b)) return false;
                _refillOn = true;
                _hud.ShowToast(Loc.T("drop.refill.start"));
            }
            if (_refillLeft <= 0) return false;
            var p = _dropNext ?? DropMake();
            if (p == null) return false;
            // Hücreler (sütun, satır; büyük satır aşağıda). Blok sığmazsa taşları en alçak açık sütun dizisine sıkıştırarak indirir.
            var xs = new List<int>();
            var ys = new List<int>();
            if (DropRefillColumn(b, p))
                for (int i = 0; i < p.Count; i++) { xs.Add(p.Column + p.Dx(i)); ys.Add(p.Dy(i)); }
            else
            {
                int start = -1, len = 0, bestH = int.MaxValue;
                for (int c = 0; c < b.Width; )
                {
                    if (!b[c, 0].Active || DropBlocks.Occupied(b, c, 0, 0)) { c++; continue; }
                    int e = c, h = 0;
                    while (e < b.Width && b[e, 0].Active && !DropBlocks.Occupied(b, e, 0, 0)) { h = Mathf.Max(h, DropRefillHeight(b, e)); e++; }
                    if (h < bestH || h == bestH && e - c > len) { start = c; len = e - c; bestH = h; }
                    c = e;
                }
                if (start < 0) return false;
                int off = Mathf.Max(0, (len - p.Count) / 2);
                for (int i = 0; i < p.Count; i++) { xs.Add(start + Mathf.Min(len - 1, off + i % len)); ys.Add(-(i / len)); }
            }
            _refillLeft--;
            _hud.DropNextEmerge();
            _dropNext = _refillLeft > 0 ? DropMake() : null;
            if (_dropNext != null) { _nextBuilt = NextTotal; _hud.SetDropNext(_dropNext.Cells, _dropNext.Colors, _nextBuilt, _dropNext.MysteryMask); }
            int top = int.MinValue;
            foreach (int y in ys) top = Mathf.Max(top, y);
            for (int i = 0; i < p.Count; i++)
                _loose.Add(new Loose { X = xs[i], Y = ys[i] - top - 1, K = 0, L = 0, V = 1f / DropInterval, C = p.Colors[0][i], Mystery = p.IsMystery(i), Refill = true });
            _sound.Play(Sfx.Peel, 0, 0.6f);
            return true;
        }

        private static int DropRefillHeight(BoardState b, int x)
        {
            int h = 0;
            for (int y = 0; y < b.Height; y++) if (b[x, y].Active && (b[x, y].Layers.Count > 0 || DropBlocks.Solid(b[x, y]))) h++;
            return h;
        }

        /// <summary>Bloğun ineceği sütun: kapladığı sütunların en yükseği en alçak olan yer (eşitse ortaya yakın).</summary>
        private bool DropRefillColumn(BoardState b, DropBlocks.Piece p)
        {
            int w = 0;
            for (int i = 0; i < p.Count; i++) w = Mathf.Max(w, p.Dx(i) + 1);
            int best = -1, bestTop = int.MaxValue;
            float bestMid = float.MaxValue, mid = (b.Width - w) * 0.5f;
            for (int c = 0; c + w <= b.Width; c++)
            {
                int top = 0;
                bool open = true;
                for (int i = 0; i < p.Count && open; i++)
                {
                    int x = c + p.Dx(i);
                    if (!b[x, 0].Active || DropBlocks.Occupied(b, x, 0, 0)) { open = false; break; }
                    int h = 0;
                    for (int y = 0; y < b.Height; y++) if (b[x, y].Active && (b[x, y].Layers.Count > 0 || DropBlocks.Solid(b[x, y]))) h++;
                    top = Mathf.Max(top, h);
                }
                if (!open) continue;
                float d = Mathf.Abs(c - mid);
                if (top < bestTop || top == bestTop && d < bestMid) { best = c; bestTop = top; bestMid = d; }
            }
            if (best < 0) return false;
            p.Column = best;
            return true;
        }

        /// <summary>Yeni bloğun düşen taşları girdikleri hücredeki akışı (su, kum, çakıl, lav) sıçratır.</summary>
        private void DropRefillSplash(BoardState b)
        {
            if (_water == null || _water.Kind == DropFlowKind.Snow) return;
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            foreach (var o in _loose)
            {
                if (!o.Refill) continue;
                for (int k = 0; k < 2; k++)
                {
                    int y = o.Y + k;
                    if (k == 1 && o.P <= 0f) break;
                    if (y < 0 || y >= b.Height) continue;
                    float gone = _water.SplashCell(o.X, y);
                    if (gone < 0.05f) continue;
                    r?.FlowSplash(y, o.X, FlowSplashColor(_water.Kind), Mathf.Clamp01(gone));
                }
            }
        }

        private static Color FlowSplashColor(DropFlowKind k) =>
            k == DropFlowKind.Sand ? new Color(0.95f, 0.8f, 0.52f) :
            k == DropFlowKind.Gravel ? new Color(0.62f, 0.6f, 0.58f) :
            k == DropFlowKind.Lava ? new Color(1f, 0.42f, 0.1f) :
            new Color(0.45f, 0.75f, 1f);
    }
}
