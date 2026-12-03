using System.Collections.Generic;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-03 kayıtlı parkur (teknik belge §22, §26): editörde üretilip doğrulanan parkur verisi (segmentler, öğeler,
    /// alternatif güzergâhlar, tohum ve sürüm). Resources/LaneRun/Courses altında; oyun yalnız doğrulanmış varlığı kullanır.
    /// </summary>
    [CreateAssetMenu(menuName = "KatKat/Koşu parkuru", fileName = "parkur")]
    public sealed class RunCourseAsset : ScriptableObject
    {
        public string CourseName = "Yeşil Tepe";
        public int World, Seed, Version = 1;
        public float Speed = 9.4f;
        public List<RunSeg> Segs = new List<RunSeg>();
        public List<RunItem> Items = new List<RunItem>();
        public List<RunBranch> Branches = new List<RunBranch>();
        public List<RunMark> Marks = new List<RunMark>();
        /// <summary>Editör doğrulamasında hata çıkmadıysa true; özet ve tarih.</summary>
        public bool Validated;
        public string Summary, ValidatedAt;

        public RunCourse ToCourse(bool mirror = false)
        {
            var c = new RunCourse { Name = CourseName, Speed = Speed, Seed = Seed, Version = Version };
            c.Segs.AddRange(Segs);
            c.Items.AddRange(Items);
            foreach (var b in Branches) c.Branches.Add(b.Clone());
            if (Marks != null) c.Marks.AddRange(Marks);
            if (mirror) c.Mirror();
            return c;
        }

        public void From(RunCourse c, int world)
        {
            CourseName = c.Name; World = world; Seed = c.Seed; Version = c.Version; Speed = c.Speed;
            Segs = new List<RunSeg>(c.Segs);
            Items = new List<RunItem>(c.Items);
            Branches = new List<RunBranch>();
            foreach (var b in c.Branches) Branches.Add(b.Clone());
            Marks = new List<RunMark>(c.Marks);
        }

        /// <summary>Gezegen parkuru: doğrulanmış varlık varsa o, yoksa null.</summary>
        public static RunCourseAsset Load(string id)
        {
            var a = Resources.Load<RunCourseAsset>("LaneRun/Courses/" + id);
            return a != null && a.Validated ? a : null;
        }
    }
}
