using System;
using System.Collections.Generic;
using KatKat.Meta;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// vr1 P1 prototipi (docs/vr1/claude_code_paketi_v1/belgeler/03_KOLEKSIYON_ODUL.md, 04_ANIMASYON_GORSEL_SES.md).
    /// Yalnız <see cref="Vr1Proto.On"/> iken görünür; kapalıyken oyun önceki gibidir. Kayıt gerçekleri (yıldız, tamamlama,
    /// kazanılan taş) mevcut akışta yazılır; buradaki sunum veri yazmaz (yalnız haritanın "son gördüğü" işaretini).
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Haritadan bu yana kazanılan bölüm sayısı (tekrar galibiyet özeti için; bellekte).</summary>
        private int _winsSinceMap;

        private void SetupVr1()
        {
            Vr1Proto.Sound = n => _sound?.PlayVr1(n);
            RefreshNavStones();
        }

        /// <summary>
        /// Alt menü Taşlar ikonu (kullanıcı, 2026-11-11: "menüdeki taşlar iconu aldığımız son koleksiyon taşı olsun, eğer
        /// koleksiyon taşımız yoksa elmas iconu olsun mevcuttaki"): kazanım sırasındaki son taşın asıl görseli; yoksa null (elmas).
        /// </summary>
        private void RefreshNavStones()
        {
            Vr1Proto.NavStones = null;
            if (_stones == null || _save == null) return;
            var owned = _save.Data.meta.stones;
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                var s = _stones.Find(owned[i]);
                if (s != null) { Vr1Proto.NavStones = StoneSprite(s); return; }
            }
        }

        /// <summary>Taş hedefinin harita kartı verisi (sprite, ışıltı, buz ilerlemesi).</summary>
        private MenuView.StarGoalInfo GoalInfo(StarGoal g)
        {
            var info = new MenuView.StarGoalInfo();
            if (!g.Has || _stones == null) return info;
            var s = _stones.Find(g.StoneId);
            info.Has = true;
            info.Stars = g.Stars;
            info.From = g.From;
            info.To = g.To;
            // Kullanıcı (2026-11-08): kilidi açılmayı bekleyen taş yoğun bulanık (koleksiyondaki kilitli kartla aynı kaynak).
            KatKat.View.ResourceUsage.Note("Collection/stones_blur/" + g.StoneId);
            info.StoneSprite = KatKat.View.Res.Load<Sprite>("Collection/stones_blur/" + g.StoneId) ?? StoneSprite(s);
            info.Glow = GlowColor(s);
            info.Ice = Vr1Proto.On;
            if (info.Ice)
            {
                info.SharpSprite = StoneSprite(s);
                info.P = CollectionProgress.Progress(g);
            }
            return info;
        }

        /// <summary>
        /// Harita açılırken: kayıt farkından dönüş özeti ve taş kartı. Taş bu dönüşte kazanıldıysa kart kazanılan taşı
        /// gösterir, kabuk kırılır, sonra vitrin açılır ve harita sıradaki hedefle yenilenir. Dönen: vitrin ertelendi mi.
        /// </summary>
        private bool PrepareMapGoal()
        {
            RefreshNavStones(); // Taşlar ikonu: son kazanılan taş
            var meta = _save.Data.meta;
            int stars = _save.Data.TotalStars, levels = _save.Data.completed.Count;
            var ret = CollectionProgress.Compare(meta.mapSeenStars, meta.mapSeenLevels, stars, levels, _winsSinceMap);
            if (meta.mapSeenStars != stars || meta.mapSeenLevels != levels)
            {
                meta.mapSeenStars = stars;
                meta.mapSeenLevels = levels;
                _save.Save();
            }
            _winsSinceMap = 0;
            var now = CollectionProgress.NextStarGoal(_stones, meta.stones, stars);
            _menu.Vr1Return = default;
            if (!Vr1Proto.On)
            {
                _menu.NextStarGoal = GoalInfo(now);
                return false;
            }
            var unlocked = new List<string>();
            foreach (var s in _pendingStoneToasts)
                if (s.Category == StoneCategory.StarStone && s.UnlockType == StoneUnlock.StarsTotal) unlocked.Add(s.StoneId);
            var before = CollectionProgress.NextStarGoal(_stones, meta.stones, ret.StarsBefore, unlocked);
            bool unlocking = ret.HasChange && before.Has && unlocked.Contains(before.StoneId);
            var shown = now;
            if (unlocking) { shown = before; shown.Stars = Mathf.Min(stars, before.To); }
            _menu.NextStarGoal = GoalInfo(shown);
            float fromP = before.Has && shown.Has && before.StoneId == shown.StoneId ? CollectionProgress.Progress(before) : 0f;
            float toP = unlocking ? 1f : CollectionProgress.Progress(shown);
            string summary = ret.NewLevels > 0 ? Loc.F("vr1.summary", ret.NewLevels, ret.NetStars)
                : ret.NetStars > 0 ? Loc.F("vr1.summary.stars", ret.NetStars)
                : ret.ReplayOnly ? Loc.T("vr1.replay") : null;
            _menu.Vr1Return = new MenuView.Vr1ReturnInfo
            {
                Has = ret.HasChange || ret.ReplayOnly,
                StarsBefore = ret.StarsBefore,
                StarsAfter = stars,
                NetStars = ret.NetStars,
                NewLevels = ret.NewLevels,
                ReplayOnly = ret.ReplayOnly,
                FromP = ret.HasChange ? fromP : toP,
                ToP = toP,
                Unlocking = unlocking,
                AfterReveal = unlocking ? (Action)(() => FlushStoneToasts(false, ShowLevels)) : null,
                Summary = summary,
            };
            return unlocking;
        }

        private Vr1CenterIce _centerIce;

        /// <summary>Testler: tahtadaki buzlu taş (yoksa null).</summary>
        public Vr1CenterIce CenterIce => _centerIce;

        /// <summary>
        /// Begin'den (tahta kurulduktan sonra): ortası boş tahtada (en az 2×2) sıradaki koleksiyon taşı buz içinde.
        /// Yalnız prototip açık ve normal bölümde; boşluğu olmayan tahtada hiçbir şey eklenmez (yeni delik yok).
        /// </summary>
        private void Vr1CenterIceBegin()
        {
            if (_centerIce != null) { Destroy(_centerIce.gameObject); _centerIce = null; }
            // VR2 (kullanıcı 2026-11-15: "ortası boş olan tahtalara obje koymayalım … boşlukta derinlik olmadığı için garip
            // duruyor"): boşluk yalnız arka planı gösterir; buzlu koleksiyon taşı konmaz (ilerleme sonuç rozetinde kalır).
            if (KatKat.UI.Vr2.Ready) return;
            if (!Vr1Proto.On || _sessionKind != SessionKind.Normal || _stones == null || _session == null) return;
            var hole = KatKat.Levels.BoardHoles.Largest(_session.State.Board);
            if (!hole.Has || hole.Side < Vr1CenterIce.MinSide) return;
            var g = CollectionProgress.NextStarGoal(_stones, _save.Data.meta.stones, _save.Data.TotalStars);
            if (!g.Has) return;
            _centerIce = Vr1CenterIce.Create(_board.transform, hole, StoneSprite(_stones.Find(g.StoneId)), CollectionProgress.Progress(g), Loc.T("vr1.collection.label"));
            _centerIce.Layout(_board);
        }

        /// <summary>
        /// Sonuç kartı rozeti (03 "Merkez boşluğu olmayan tahtalarda … aynı ilerleme haritada ve sonuçta görünür"): prototipte ZPE
        /// metnine sıradaki koleksiyon taşı ilerlemesi eklenir ("Okyanus Taşı 58/60 ★"). Kayıt yazılmış değerlerden.
        /// </summary>
        private string Vr1Badge(string zpe)
        {
            if (!Vr1Proto.On || _stones == null) return zpe;
            var g = CollectionProgress.NextStarGoal(_stones, _save.Data.meta.stones, _save.Data.TotalStars);
            var s = g.Has ? _stones.Find(g.StoneId) : null;
            if (s == null) return zpe;
            string ice = Loc.T(s.NameKey) + " " + g.Stars + "/" + g.To + " ★";
            return string.IsNullOrEmpty(zpe) ? ice : zpe + "  ·  " + ice;
        }

        /// <summary>Bölüm başı (03 "Bölüm başı"): bu denemenin en çok net yeni yıldızı eşiği geçirebiliyorsa 2 sn bilgi.</summary>
        private void Vr1LevelStart()
        {
            if (!Vr1Proto.On || _sessionKind != SessionKind.Normal || _level == null || _stones == null) return;
            var g = CollectionProgress.NextStarGoal(_stones, _save.Data.meta.stones, _save.Data.TotalStars);
            if (!CollectionProgress.CanUnlockThisAttempt(g, _save.Data.StarsFor(_level.Id))) return;
            var s = _stones.Find(g.StoneId);
            if (s != null) _hud.ShowToast(Loc.F("vr1.can.unlock", Loc.T(s.NameKey)), 2f);
        }

        /// <summary>
        /// 2026-12-13 Crystal Satin zafer kartı satırları (maket 03), yalnız gerçek veriden: kazanılan yıldız, sıradaki koleksiyon taşının
        /// yıldız ilerlemesi ve bölüm puanı/ZPE. Lig ve ustalık satırları blok indirmede verisi olmadığı için yok.
        /// </summary>
        private void SatinWinRows()
        {
            var rows = new List<ResultPanel.SatinRow>();
            rows.Add(new ResultPanel.SatinRow("icon_gift", Loc.T("satin.rewards"), Loc.F("satin.stars", EarnedStars)));
            // 2026-12-13 Burst Flow: yerleşim ustalığı puanı.
            if (BurstOn) rows.Add(new ResultPanel.SatinRow("icon_mastery", Loc.T("satin.mastery"), Mathf.Min(_burstPts, BurstMax) + " / " + BurstMax, Mathf.Clamp01(_burstPts / (float)BurstMax)));
            if (_stones != null)
            {
                var g = CollectionProgress.NextStarGoal(_stones, _save.Data.meta.stones, _save.Data.TotalStars);
                var st = g.Has ? _stones.Find(g.StoneId) : null;
                if (st != null)
                {
                    float p = g.To > g.From ? (g.Stars - g.From) / (float)(g.To - g.From) : 1f;
                    rows.Add(new ResultPanel.SatinRow("icon_planet", Loc.T(st.NameKey), g.Stars + "/" + g.To + " ★", p));
                }
            }
            string zpe = ZpeChangeText();
            if (!string.IsNullOrEmpty(zpe)) rows.Add(new ResultPanel.SatinRow("icon_rank_up", Loc.T("satin.score"), zpe));
            ResultPanel.SatinRowsNext = rows;
        }
    }
}
