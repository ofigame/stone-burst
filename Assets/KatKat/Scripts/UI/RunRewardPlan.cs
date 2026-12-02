using System;
using System.Collections.Generic;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-02 şerit koşusu ödül planı (kullanıcının koşu tanımı, madde 7: "Koşuda kazanılan ekstra hamleler ve roketler … önündeki
    /// 7 bulmaca bölümüne dağıtılacak … dengeli şekilde … tek bir bölümde yoğunlaştırılmamalı … kalıcı olarak kaydedilmeli …
    /// aynı ödül birden fazla kez verilmemeli … bölüm başına maksimum ekstra hamle ve roket sayısı konfigürasyon üzerinden").
    /// Dağıtım: her ödül en az yüklü bölüme; eşitlikte aynı türden ödüle en uzak olana, o da eşitse en öndekine
    /// (tek ödül → ilk bölüm; iki roket → 1. ve 7. bölüm). Bölüm kazanılınca o bölümün payı kullanılmış sayılır.
    /// </summary>
    [Serializable]
    public sealed class RunRewardPlan
    {
        public const int Levels = 7;
        /// <summary>Ayar: bir bölüme en çok kaç ek hamle / roket.</summary>
        public static int MaxMovesPerLevel = 2, MaxRocketsPerLevel = 1;

        public int baseIndex;          // köprüden sonraki ilk bölümün 0 tabanlı indeksi
        public int[] moves = new int[Levels];
        public int[] rockets = new int[Levels];
        public bool[] used = new bool[Levels];
        public int stars;              // koşuda toplanan yıldız (bilgi)

        public bool HasAny(int step) => step >= 0 && step < Levels && !used[step] && (moves[step] > 0 || rockets[step] > 0);
        public bool Done { get { for (int i = 0; i < Levels; i++) if (!used[i]) return false; return true; } }

        public static RunRewardPlan Make(int baseIndex, int moveCount, int rocketCount, int stars = 0)
        {
            var p = new RunRewardPlan { baseIndex = baseIndex, stars = stars };
            // Roketler önce (daha değerli, en seyrek yayılsın), sonra hamleler.
            for (int i = 0; i < rocketCount; i++) p.Place(true);
            for (int i = 0; i < moveCount; i++) p.Place(false);
            return p;
        }

        private void Place(bool rocket)
        {
            int best = -1; float bestLoad = float.MaxValue, bestGap = -1f;
            for (int l = 0; l < Levels; l++)
            {
                if (rocket ? rockets[l] >= MaxRocketsPerLevel : moves[l] >= MaxMovesPerLevel) continue;
                float load = moves[l] + rockets[l];
                float gap = 99f;
                for (int o = 0; o < Levels; o++)
                    if (o != l && (rocket ? rockets[o] : moves[o]) > 0) gap = Mathf.Min(gap, Mathf.Abs(o - l));
                if (load < bestLoad - 0.001f || Mathf.Abs(load - bestLoad) < 0.001f && gap > bestGap + 0.001f)
                {
                    best = l; bestLoad = load; bestGap = gap;
                }
            }
            if (best < 0) return; // sınır doldu: fazlası verilmez
            if (rocket) rockets[best]++; else moves[best]++;
        }

        // ---- Kalıcılık (test: ayrı anahtar; ana kayıt dosyasına dokunmaz) -----------------------------

        public const string PrefKey = "katkat.lanerun.plan";

        public void Save()
        {
            PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        public static RunRewardPlan Load()
        {
            var json = PlayerPrefs.GetString(PrefKey, "");
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var p = JsonUtility.FromJson<RunRewardPlan>(json);
                if (p == null || p.moves == null || p.moves.Length != Levels || p.rockets == null || p.rockets.Length != Levels || p.used == null || p.used.Length != Levels) return null;
                return p;
            }
            catch { return null; }
        }

        public static void Clear() { PlayerPrefs.DeleteKey(PrefKey); PlayerPrefs.Save(); }

        /// <summary>Bölüm kazanıldı: payı bir daha verilmez.</summary>
        public void MarkUsed(int step)
        {
            if (step < 0 || step >= Levels) return;
            used[step] = true;
            Save();
        }

        public string Describe(int step)
        {
            if (step < 0 || step >= Levels) return "";
            var parts = new List<string>();
            if (moves[step] > 0) parts.Add(KatKat.UI.Loc.F("run.bonus.moves", moves[step]));
            if (rockets[step] > 0) parts.Add(rockets[step] > 1 ? rockets[step] + " × " + KatKat.UI.Loc.T("run.bonus.rocket") : KatKat.UI.Loc.T("run.bonus.rocket"));
            return string.Join(" · ", parts);
        }
    }
}
