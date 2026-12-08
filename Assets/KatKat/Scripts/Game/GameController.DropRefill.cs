using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-06 kaydırma aşamasında yeni blok. İlk biçim (her patlamadan sonra blok) kullanıcı isteğiyle kaldırıldı: "Tek satıra
    /// gelindiğinde blok iniyor fakat sürekli blok indiği için dibe ulaşamıyorum … Blok indirmeyi iptal edelim. Onun yerine en çok iki
    /// satırda alt taraf kitlenirse blok gelsin. Blok gelmesi patlamalar animasyonlar bittikten sonra gelsin … Blok yavaş gelsin normal
    /// blok inme gibi. Oyuncu istediği yere götürebilsin."
    /// <para>Kural: kaydırmayla grup kurulamıyor, tepside ve tahtada özel taş yok, her sütunda en çok <see cref="DropRefillRows"/> taş kaldı
    /// ve görevler bitmedi; bütün patlama/uçuş/kaydırma görüntüleri bitip tahta <see cref="DropRefillWait"/> sn durgun kalınca kapsülden
    /// normal blok iner (dizme aşamasındaki hızla; oyuncu sağa sola götürür, döndürür, aşağı kaydırıp hızlandırır). Bölümde en çok
    /// <see cref="DropRefillLimit"/> blok; bitince eski kural (kayıp/kazanç).</para>
    /// <para>Akışlı bölümde (su, kum, çakıl, lav) inen taşlar girdikleri hücredeki malzemeyi efektle sıçratır.</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Bölümde tıkanma sonucu inebilecek en çok blok (kullanıcı: "tıkanma sonucu max 3 blok insin").</summary>
        /// 2026-12-08 kullanıcı: "tıkanmada inen blokları iptal edelim" → 0 (tıkanınca blok gelmez, eski kural: kayıp/kazanç).
        public const int DropRefillMax = 0;

        /// <summary>Bölümde inebilecek blok sayısı (genişlikten bağımsız <see cref="DropRefillMax"/>).</summary>
        public static int DropRefillLimit(int width) => DropRefillMax;

        /// <summary>Kilitlenme sayılması için her sütunda kalabilecek en çok taş.</summary>
        public const int DropRefillRows = 2;

        /// <summary>Tahta durgun kaldıktan sonra blok gelmeden önceki bekleme (sn).</summary>
        public const float DropRefillWait = 0.6f;

        private int _refillLeft;
        private float _refillWaitT;
        private bool _refillToast;

        public int DropRefillLeft => _refillLeft;

        /// <summary>Patlatma aşamasında kapsülden inen blok havada mı (girdi kaydırma yerine bloğu yönlendirir).</summary>
        public bool DropRefillFalling => _pieceLeft > 0 && _session != null && _session.State.DropFilled;

        private void DropRefillBegin()
        {
            _refillWaitT = 0f;
            _refillToast = false;
            _refillLeft = _session != null ? DropRefillLimit(_session.State.Board.Width) : 0;
        }

        /// <summary>Her sütunda en çok <see cref="DropRefillRows"/> taş mı kaldı (alt taraf kilitli sayılabilir).</summary>
        public static bool DropRefillLow(BoardState b)
        {
            for (int x = 0; x < b.Width; x++)
            {
                int n = 0;
                for (int y = 0; y < b.Height; y++) if (b[x, y].Active && b[x, y].Layers.Count > 0) n++;
                if (n > DropRefillRows) return false;
            }
            return true;
        }

        /// <summary>
        /// Yargıdan önce: tahta kilitliyse (çağıran: kaydırma yok, tepsi boş) ve blok inebilecekse bekler ya da bloğu bırakır; true dönerse
        /// yargı ertelenir.
        /// </summary>
        private bool DropRefillTry()
        {
            var s = _session.State;
            if (!DropSwapMode || s.MovesLeft <= 0 || _refillLeft <= 0 || !DropRefillLow(s.Board) || DropRefillGoalsDone()) { _refillWaitT = 0f; return false; }
            // Patlamalar, kasa/buz uçuşları, kaydırma ve özel taş kayışı bitmeden blok gelmez.
            bool busy = CurrentPhase != Phase.Idle || _loose.Count > 0 || _crateStrikes > 0 || _iceFlying > 0 || _specialMoving
                || (Board3DBridge.IsOn && (Board3DBridge.Instance.Renderer.SwapAnimating || Board3DBridge.Instance.Renderer.CrateBusy));
            if (busy) { _refillWaitT = 0f; return true; }
            _refillWaitT += Time.deltaTime;
            if (_refillWaitT < DropRefillWait) return true;
            _refillWaitT = 0f;
            return DropRefillSpawn();
        }

        /// <summary>Görevler (ya da akış) zaten tamam mı: öyleyse blok gelmez, yargı kazanç verir.</summary>
        private bool DropRefillGoalsDone()
        {
            var s = _session.State;
            if (_water != null) return _water.Kind == DropFlowKind.Snow ? DropGoalsDone : _water.Done;
            return (s.Goals.Count > 0 ? DropGoalsDone : DropBlocks.StarsFor(DropClearedNow) >= 1) && DropIceLeft == 0;
        }

        /// <summary>Kapsülden normal blok: dizme aşamasındaki gibi tepeden yavaş iner, oyuncu yönlendirir.</summary>
        private bool DropRefillSpawn()
        {
            var s = _session.State;
            var b = s.Board;
            var p = DropMake();
            if (p == null) return false;
            if (!DropBlocks.PlaceCentered(b, p, DropTopRow) && !DropRefillColumn(b, p)) return false;
            _refillLeft--;
            _hud.SetDropNext(p.Cells, p.Colors, NextTotal, p.MysteryMask, p.IceMask, p.CrateMask);
            _hud.DropNextEmerge();
            float v = 1f / DropInterval;
            int n = 0;
            for (int k = 0; k < DropBlocks.Layers; k++)
                for (int i = 0; i < p.Count; i++)
                {
                    _loose.Add(new Loose { X = p.Column + p.Dx(i), Y = DropTopRow + p.Dy(i), K = k, L = k, V = v, C = p.Colors[k][i], Piece = true, Mystery = p.IsMystery(i), Ice = p.IsIce(i), Crate = p.IsCrate(i), Refill = true });
                    n++;
                }
            _pieceLeft = n;
            _dropFast = false;
            s.DropTotal += n; // yüzde: yeni taşlar da temizlenecek taş
            if (!_refillToast) { _refillToast = true; _hud.ShowToast(Loc.T("drop.refill.start"), 3f); }
            // 2026-12-06: blok çıkma sesi yok
            return true;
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
                    if (!b[x, DropTopRow].Active || DropBlocks.Occupied(b, x, DropTopRow, 0)) { open = false; break; }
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
                    if (y < _wOff || y >= b.Height) continue;
                    float gone = _water.SplashCell(o.X, y - _wOff);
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
