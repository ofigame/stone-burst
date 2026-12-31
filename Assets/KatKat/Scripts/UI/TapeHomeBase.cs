using UnityEngine;

namespace KatKat.UI
{
    /// <summary>Bant ana sayfasının ortak yüzü: Kurtarma Merkezi (RescueHome) ya da yedekteki Kurtarma Panosu (SatinPanoHome).</summary>
    public abstract class TapeHomeBase : MonoBehaviour
    {
        public abstract void Tick(float dt);
        public abstract void SetPosition(float p);
        public abstract void SetAquaGold(int gold);
    }
}
