using UnityEngine;

namespace KatKat.UI
{
    /// <summary>Kamera hedef duruşu: konum ve bakış noktası (yumuşatma öncesi).</summary>
    public struct RunCamPose
    {
        public Vector3 Pos, Look;
    }

    /// <summary>
    /// 2026-12-03 koşu kamerası (teknik belge §16). Oyun (<see cref="LaneRun"/>) ve doğrulayıcı (<see cref="LaneRunValidate"/>:
    /// "engel gerçekten görünür mü") aynı hesabı kullanır. Arkadan 5,6 m, yukarıdan 3,3 m; ileri görüş hıza göre 8–15 m, üç
    /// noktanın ağırlıklı ortalaması (virajın iç tarafına önceden döner); kamera ile koşucu arasındaki zemine (tepe) gömülmez.
    /// </summary>
    public static class RunCamera
    {
        public const float Back = 5.6f, Up = 3.3f;
        private static readonly float[] AheadK = { 0.55f, 0.8f, 1f }, AheadW = { 0.5f, 0.3f, 0.2f };

        /// <summary>İleri görüş mesafesi (m).</summary>
        public static float Ahead(float speed, float prep) => Mathf.Clamp(speed * 1.05f, 8f, 15f) + prep * 5f;

        /// <param name="x">Yumuşatılmış yanal konum (kamera yarısı kadar izler).</param>
        /// <param name="y">Yumuşatılmış koşucu yüksekliği (dünya).</param>
        /// <param name="pull">Büyük sıçrama uzaklaşması 0–1.</param>
        /// <param name="prep">Rampa hazırlığı 0–1.</param>
        public static RunCamPose Pose(RunTrack tr, float s, float x, float y, float speed, float pull, float prep)
        {
            float back = Back + pull * 2.2f + prep * 1.1f, up = Up + pull * 3.4f + prep * 0.9f;
            float sc = s - back;
            var pos = tr.Point(sc, x * 0.5f, 0f);
            float g = tr.H(sc);
            for (float q = sc + 1f; q < s; q += 1f) g = Mathf.Max(g, tr.H(q));
            pos.y = Mathf.Max(y, g + 0.5f) + up;
            float ahead = Ahead(speed, prep);
            var look = Vector3.zero;
            for (int i = 0; i < AheadK.Length; i++) look += tr.Point(s + ahead * AheadK[i], x * 0.45f, 0f) * AheadW[i];
            look.y = Mathf.Lerp(y, look.y, 0.55f) + 0.9f + pull * 0.6f - prep * 0.4f;
            return new RunCamPose { Pos = pos, Look = look };
        }
    }
}
