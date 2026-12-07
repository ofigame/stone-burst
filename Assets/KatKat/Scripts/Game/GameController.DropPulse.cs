using KatKat.Core;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-06 (kullanıcı: "en iyisi müzik olmasın fakat oyun sona yaklaştığında sakin tempoda ritim efekti olsun. oyuncu da sona
    /// yaklaştığını hissetsin"): blok indirme bölümünde müzik çalmaz; kırma aşamasında oyun sona yaklaşınca (son hamleler, kar buzu
    /// sınıra yakın, akış ya da renk görevi bitmek üzere) sakin ritim döngüsü (V18 end-pulse) usulca girer, en son anda belirginleşir.
    /// Bölüm bitince, menüye dönünce ya da ses kapalıyken susar. Ayrıca 3D kırılışta her taşın çatlama sesi buradan bağlanır.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Ritmin başladığı ve yoğunlaştığı kalan hamle.</summary>
        public const int PulseMovesCalm = 5, PulseMovesIntense = 2;
        /// <summary>Ritmin başladığı ve yoğunlaştığı oran (kar buzu sınıra / görev ve akış bitişe).</summary>
        public const float PulseShareCalm = 0.75f, PulseShareIntense = 0.92f;

        private float _pulseCheckT;

        /// <summary>Bölümün sona yakınlığı: 0 yok, 1 sakin ritim, 2 yoğun ritim.</summary>
        public int DropEndLevel()
        {
            if (!Drop3DActive || _session == null || _dropLost) return 0;
            var s = _session.State;
            if (s.Status != GameStatus.Idle || !s.DropFilled || s.DropTotal <= 0) return 0;
            if (_snakeOn)
            {
                // Yılan aşaması: mama hedefine yakınlık.
                float f = _snakeTarget > 0 ? _snakeEaten / (float)_snakeTarget : 0f;
                return f >= PulseShareIntense ? 2 : f >= PulseShareCalm ? 1 : 0;
            }
            int level = 0;
            // Hamle sınırlı bölüm (akışlı bölümde hamle sınırsız: çok büyük sayı).
            if (s.MovesLeft < 1000)
            {
                if (s.MovesLeft <= PulseMovesIntense) level = 2;
                else if (s.MovesLeft <= PulseMovesCalm) level = 1;
            }
            float share = 0f;
            if (_water != null && _water.Kind == DropFlowKind.Snow && _snowLimit > 0)
                share = Mathf.Max(share, DropSnowFrozen / (float)_snowLimit);
            else if (_water != null && _water.Goal > 0f)
                share = Mathf.Max(share, _water.Drained / _water.Need);
            int need = 0, got = 0;
            foreach (var g in s.Goals) { need += g.Amount; got += Mathf.Min(g.Amount, g.Progress); }
            if (need > 0) share = Mathf.Max(share, got / (float)need);
            if (share >= PulseShareIntense) level = Mathf.Max(level, 2);
            else if (share >= PulseShareCalm) level = Mathf.Max(level, 1);
            return level;
        }

        /// <summary>Her kare (ucuz: saniyede dört kez değerlendirilir).</summary>
        private void DropPulseTick(float dt)
        {
            if (_sound == null) return;
            if (!Drop3DActive || _session == null || (_menu != null && _menu.IsOpen) || CurrentPhase == Phase.Loading) { if (_sound.PulseLevel != 0) _sound.SetPulse(0); return; }
            _pulseCheckT -= dt;
            if (_pulseCheckT > 0f) return;
            _pulseCheckT = 0.25f;
            int lv = DropEndLevel();
            if (lv != _sound.PulseLevel) _sound.SetPulse(lv);
        }

        /// <summary>3D kırılışta taş çatlayınca (StoneBlast) kırılma sesi; aynı anda çok taşta seyreltilir.</summary>
        private void DropHookBreakSound()
        {
            StoneBlast.Cracked = () => { if (Drop3DActive) _sound.PlayBreak(); };
            _sound.PeelMuted = () => Drop3DActive; // blok indirmede genel pop yok; buz çözülmesi PlayStonePop
        }
    }
}
