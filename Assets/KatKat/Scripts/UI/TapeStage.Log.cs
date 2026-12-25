using System;
using System.Globalization;
using System.IO;
using KatKat.Levels;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-23 V3.2 F12: yapımcı testi için yerel oyun kaydı (internet/analitik yok). Her bölüm denemesi bitince
    /// persistentDataPath/bant_test_log.jsonl dosyasına bir satır: karar süresi (oyuncu serbestken) ile animasyon süresi ayrı.
    /// </summary>
    public sealed partial class TapeStage
    {
        private const string LogFile = "bant_test_log.jsonl";
        private float _logThink, _logAnim;
        private int _logHints, _logUndos, _logDenied, _logLevel = -1;
        private bool _logOpen;
        private readonly System.Collections.Generic.List<string> _logActs = new System.Collections.Generic.List<string>();
        private float _lastActAt;

        /// <summary>F43 kayıt: oyuncunun elle yaptığı eylem (bant kimliği, ZIP:, SPOOL:, UNDO).</summary>
        private void LogAct(string a) { _logActs.Add(a); _lastActAt = _now; }

        private void LogStart()
        {
            if (_logOpen) LogEnd("terk");
            _logThink = _logAnim = 0f;
            _logHints = _logUndos = _logDenied = 0;
            _logActs.Clear();
            _lastActAt = _now;
            _logLevel = _lv != null ? _lv.Id : -1;
            _logOpen = _lv != null;
        }

        private void OnDisable() { if (_logOpen) LogEnd("terk"); }

        private void LogTick(float dt)
        {
            if (!_logOpen || SheetOpenForTest) return;
            if (_busy) _logAnim += dt; else _logThink += dt;
        }

        private void LogEnd(string result)
        {
            if (!_logOpen || _lv == null) return;
            _logOpen = false;
            try
            {
                int saved = 0;
                foreach (var r in _st.Rescued) if (r) saved++;
                var ci = CultureInfo.InvariantCulture;
                string line = "{\"zaman\":\"" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", ci) + "\""
                    + ",\"bolum\":" + _logLevel
                    + ",\"sonuc\":\"" + result + "\""
                    + ",\"karar_sn\":" + _logThink.ToString("0.0", ci)
                    + ",\"animasyon_sn\":" + _logAnim.ToString("0.0", ci)
                    + ",\"hamle\":" + _st.Used
                    + ",\"en_kisa\":" + (_lv.Solution != null ? _lv.Solution.Count : -1)
                    + ",\"hak\":" + (_lv.Limited ? _lv.Moves : -1)
                    + ",\"kurtarilan\":" + saved + ",\"canli\":" + _lv.Animals.Count
                    + ",\"ipucu\":" + _logHints + ",\"geri_al\":" + _logUndos + ",\"engellenen\":" + _logDenied
                    + (_lv.Freeze ? ",\"kalan_sure\":" + _timeLeft.ToString("0.0", ci) : "")
                    + ",\"eylemler\":[" + string.Join(",", _logActs.ConvertAll(x => "\"" + x + "\"")) + "]"
                    + "}\n";
                string path = Path.Combine(Application.persistentDataPath, LogFile);
                if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Delete(path);
                File.AppendAllText(path, line);
            }
            catch (Exception e) { Debug.LogWarning("bant test kaydı yazılamadı: " + e.Message); }
        }
    }
}
