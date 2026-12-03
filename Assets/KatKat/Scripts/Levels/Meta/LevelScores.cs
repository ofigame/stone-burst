using System;
using System.Collections.Generic;

namespace KatKat.Meta
{
    /// <summary>Bir bölümü kazanan oyuncuların en iyi puanları (sunucudan; oyuncunun kendisi hariç).</summary>
    public sealed class LevelScoreList
    {
        public readonly List<int> Scores = new List<int>();
        public readonly List<string> Names = new List<string>();

        public void Add(int score, string name)
        {
            if (score <= 0) return;
            Scores.Add(score);
            Names.Add(string.IsNullOrEmpty(name) ? "?" : name);
        }

        /// <summary>Tabloya çevirir; adlar puan sırasına göre eşlenir.</summary>
        public RivalBoard ToBoard(string levelId)
        {
            var idx = new List<int>(Scores.Count);
            for (int i = 0; i < Scores.Count; i++) idx.Add(i);
            idx.Sort((a, b) => Scores[b].CompareTo(Scores[a]));
            var sorted = new int[idx.Count];
            var names = new string[idx.Count];
            for (int i = 0; i < idx.Count; i++) { sorted[i] = Scores[idx[i]]; names[i] = Names[idx[i]]; }
            return RivalBoard.FromScores(levelId, sorted, i => i >= 0 && i < names.Length ? names[i] : "?");
        }
    }

    /// <summary>
    /// 2026-12-03 rakip yarışı ana oyunda (kullanıcı: "Rakip yarışını oyunun içine sokalım", veri kararı "Gerçek veri + geçiş").
    /// Firestore <c>levels/{bölümKimliği}/scores/{uid}</c>: name, score (o bölümdeki en iyi kazanma puanı), updated.
    /// Android/iOS SDK ile, AppGallery REST ile. Kurallar <c>firebase/firestore.rules</c>.
    /// </summary>
    public interface ILevelScoreService
    {
        /// <summary>En çok <see cref="Limit"/> kazananın puanı (büyükten küçüğe); bağlı değil ya da hata: null.</summary>
        void Fetch(string levelId, Action<LevelScoreList> done);
        /// <summary>Oyuncunun bu bölümdeki en iyi kazanma puanını yazar.</summary>
        void Submit(string levelId, int score, Action<bool> done);
    }

    public static class LevelScores
    {
        /// <summary>Okunan en çok kayıt (okuma maliyeti sınırı).</summary>
        public const int Limit = 300;
        /// <summary>Sunucu kuralıyla aynı üst sınır.</summary>
        public const int MaxScore = 1000000;
    }
}
