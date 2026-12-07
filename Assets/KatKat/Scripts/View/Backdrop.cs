using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// Oyun tahtasının arkasındaki bahçe arka planı. Oran korunarak ekranı doldurur, taşan kısım
    /// ortadan kırpılır (rehber §3). Etkileşim alanı değildir; yalnızca çizilir.
    /// Önünde yarı saydam siyah filtre (kullanıcı 2026-11-18: "arkaplanı daha koyu yapmak için önüne siyah opaklaştırılmış
    /// bir filtre koyalım"): görselle birlikte ölçeklenir, sırası arka plan + 1 (hareket katmanları ve tahta üstünde kalır).
    /// </summary>
    public sealed class Backdrop : MonoBehaviour
    {
        public const int SortingOrder = -100;
        /// <summary>Siyah filtrenin opaklığı (0 = filtre yok).</summary>
        /// <summary>2026-12-07 (kullanıcı: "arkaplana koyu filtre koyalım biraz koyu olsun arkaplanlar. Taş zemin koyu olmasın"):
        /// blok indirmenin stüdyo arka planı üstündeki siyah örtü (taş zemin arayüzde, örtünün dışında).</summary>
        public const float CaveDim = 0.35f;
        public const float DimAlpha = 0.48f; // önce 0,35; kullanıcı 2026-11-18 "biraz daha koyu olsun"
        private SpriteRenderer _sr, _dim;
        private static Sprite _white, _plainRoom, _digSand;

        public static Backdrop Create(Transform parent)
        {
            var go = new GameObject("Backdrop");
            go.transform.SetParent(parent, false);
            var b = go.AddComponent<Backdrop>();
            b._sr = go.AddComponent<SpriteRenderer>();
            b._sr.sortingOrder = SortingOrder;
            var dim = new GameObject("BackdropDim");
            dim.transform.SetParent(go.transform, false);
            b._dim = dim.AddComponent<SpriteRenderer>();
            b._dim.sprite = White();
            b._dim.color = new Color(0f, 0f, 0f, DimAlpha);
            b._dim.sortingOrder = SortingOrder + 1;
            b._dim.enabled = false;
            return b;
        }

        private static Sprite White()
        {
            if (_white != null) return _white;
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "backdrop_dim", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            t.SetPixels32(px); t.Apply(false, true);
            return _white = Sprite.Create(t, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
        }

        public bool HasArt => _sr.sprite != null;

        private Sprite _motionFor;

        /// <summary>
        /// Arka plan hareketi (BgMotion; kullanıcı 2026-11-18): gösterilen doku değişince yeniden kurulur, aynı dokuda korunur.
        /// null → hareket kaldırılır.
        /// </summary>
        public void SetMotion(Sprite shown, BgMotion.Profile? profile)
        {
            var m = GetComponent<BgMotion>();
            if (shown == null || profile == null || _sr.sprite != shown)
            {
                if (m != null) m.Detach();
                _motionFor = null;
                return;
            }
            if (m != null && _motionFor == shown) return;
            BgMotion.Attach(_sr, shown.texture, profile.Value);
            _motionFor = shown;
        }

        public void SetDigSand()
        {
            if (_digSand == null)
            {
                var texture = Resources.Load<Texture2D>("Test/KristalKazisiSand");
                if (texture != null)
                    _digSand = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            }
            SetSprite(_digSand ?? White());
            _dim.enabled = false;
        }

        public void SetPlainRoom()
        {
            if (_plainRoom == null)
            {
                var texture = Resources.Load<Texture2D>("Board3D/KristalTerasRoom");
                if (texture != null)
                    _plainRoom = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            }
            SetSprite(_plainRoom ?? White());
            _dim.enabled = false;
        }

        /// <summary>2026-12-04 blok indirme yeni tasarımı: mor mağara (ham görselin alt parçası), filtresiz, oran korunarak kaplar.
        /// 2026-12-07 (kullanıcı: "taş zemin ve arkaplan geçişli renk olan görseli bulunduğu bölümdeki dünyanın konseptinde renklendir"):
        /// dünyanın rengi (cave_coast mavi, cave_garden yeşil, cave_desert kehribar); yoksa mor.</summary>
        /// <summary>2026-12-07 blok indirme referans görünümü (kullanıcı: "bire bir bunu istiyorum"; arka plan her dünyada mor):
        /// Resources/DropRef/bg, örtüsüz. Yoksa eski mağara.</summary>
        public void SetDropRef()
        {
            var bg = DropTheme.Sprite("bg"); // 2026-12-07: 10 bölümde bir tema
            if (bg == null) { SetCave(); return; }
            SetSprite(bg);
            _dim.enabled = false;
        }

        public void SetCave(string world = null)
        {
            var cave = (world != null ? Resources.Load<Sprite>("DropHud/cave_" + world) : null) ?? Resources.Load<Sprite>("DropHud/cave");
            if (cave == null) return;
            SetSprite(cave);
            _dim.color = new Color(0f, 0f, 0f, CaveDim);
            _dim.enabled = true;
        }

        public void SetSprite(Sprite sprite)
        {
            _sr.sprite = sprite;
            _sr.enabled = sprite != null;
            if (_dim != null)
            {
                _dim.color = new Color(0f, 0f, 0f, DimAlpha);
                _dim.enabled = sprite != null && DimAlpha > 0f;
                if (sprite != null)
                {
                    // Görselin yerel sınırını kapla (biraz taşarak; yakınlaşma/kayma sırasında kenar açılmasın).
                    var b = sprite.bounds;
                    _dim.transform.localPosition = new Vector3(b.center.x, b.center.y, 0f);
                    _dim.transform.localScale = new Vector3(b.size.x * 1.1f, b.size.y * 1.1f, 1f);
                }
            }
        }

        /// <summary>Kameranın ortografik görüş alanını oran koruyarak kaplar.</summary>
        public void Fit(Camera cam)
        {
            if (_sr.sprite == null) return;
            float viewH = cam.orthographicSize * 2f, viewW = viewH * cam.aspect;
            var size = _sr.sprite.bounds.size;
            float s = Mathf.Max(viewW / size.x, viewH / size.y);
            var c = cam.transform.position;
            transform.position = new Vector3(c.x, c.y, 0f);
            transform.localScale = (_sr.sprite == _plainRoom || _sr.sprite == _white) ? new Vector3(viewW / size.x, viewH / size.y, 1f) : new Vector3(s, s, 1f);
        }
    }
}
