using System.Collections.Generic;
using System.IO;
using System.Text;
using KatKat.Core;
using KatKat.Levels;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-02 yeni 1. bölüm (level_001, danışman belgesi): kayıtlı çözüm ilk iki hamleyle başlar (yönlendirmeli mor 3'lü, oyuncunun
    /// bulduğu 6'lı turkuaz) ve bölümü kazanana kadar çözücüyle tamamlanır; JSON'daki "solution" yeniden yazılır (level_001 ve lab_01).
    /// Komut: Unity -executeMethod KatKat.EditorTools.SolveFirstLevel.RunBatch.
    /// </summary>
    public static class SolveFirstLevel
    {
        public static void RunBatch()
        {
            foreach (var (path, id) in new[] { ("Assets/KatKat/Resources/Levels/level_001.json", "level_001"), ("Assets/KatKat/Resources/Lab/lab_01.json", "lab_01") })
            {
                string text = File.ReadAllText(path);
                var d = LevelParser.Parse(text, id);
                var s = LevelLoader.ToState(d);
                var prefix = new List<Command> { Command.Tap(2, 3), Command.Tap(1, 3) };
                foreach (var c in prefix) if (!RulesEngine.TryApply(s, c).Accepted) throw new System.Exception(id + ": önek hamlesi reddedildi");
                var r = LevelSolver.Solve(s, 2000000);
                if (r.Outcome != SolveOutcome.Solved) throw new System.Exception(id + ": çözülemedi (" + r.Outcome + ")");
                var all = new List<Command>(prefix);
                all.AddRange(r.Solution);
                var sb = new StringBuilder();
                sb.Append("  \"solution\": [\r\n");
                for (int i = 0; i < all.Count; i++)
                {
                    var c = all[i];
                    string step = c.Type == CommandType.Tap ? $"{{ \"type\": \"tap\", \"x\": {c.X}, \"y\": {c.Y} }}"
                        : c.Type == CommandType.UseSpecial ? $"{{ \"type\": \"use\", \"slot\": {c.Row}, \"x\": {c.X}, \"y\": {c.Y} }}"
                        : throw new System.Exception(id + ": desteklenmeyen komut " + c.Type);
                    sb.Append("    ").Append(step).Append(i + 1 < all.Count ? ",\r\n" : "\r\n");
                }
                sb.Append("  ]\r\n}\r\n");
                int at = text.IndexOf("  \"solution\"", System.StringComparison.Ordinal);
                if (at < 0) throw new System.Exception(id + ": solution alanı yok");
                File.WriteAllText(path, text.Substring(0, at) + sb, new UTF8Encoding(false));
                Debug.Log($"[KatKat] {id}: çözüm {all.Count} hamle");
            }
        }
    }
}
