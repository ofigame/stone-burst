using System;

namespace KatKat.Game.Ads
{
    /// <summary>
    /// Reklam ölçümü izni (kullanıcı, 2026-12-29: "Evet, düzelt"). Google Ads'in level5_win dönüşümü hiç gelmiyordu; Firebase'e
    /// ad_storage / ad_user_data / ad_personalization herkes için "reddedildi" bildiriliyordu. Artık oyuncunun seçimine bağlı:
    /// - UMP "gerekmiyor" (AB/İngiltere/İsviçre dışı): açık.
    /// - Form yanıtlandıysa: IAB TCF kaydındaki amaçlar (Google eşlemesi: depolama = 1, kullanıcı verisi = 1+7,
    ///   kişiselleştirme = 3+4) ve satıcı olarak Google (755) onayı. Kayıt okunamazsa kapalı.
    /// - Bilinmiyor / yanıt bekleniyor: kapalı.
    /// - iOS: ayrıca ATT izni (3 = izin verildi) gerekir; yoksa kapalı (gizlilik politikası §3).
    /// </summary>
    public static class AdConsent
    {
        public enum Form { Unknown, NotRequired, Required, Obtained }

        public readonly struct State : IEquatable<State>
        {
            public readonly bool Storage, UserData, Personalization;
            public State(bool storage, bool userData, bool personalization)
            {
                Storage = storage; UserData = userData; Personalization = personalization;
            }
            public bool Equals(State o) => Storage == o.Storage && UserData == o.UserData && Personalization == o.Personalization;
            public override string ToString() => $"s{(Storage ? 1 : 0)} u{(UserData ? 1 : 0)} p{(Personalization ? 1 : 0)}";
        }

        private const int GoogleVendor = 755;

        /// <summary>Son bilinen izin; başlangıçta hepsi kapalı.</summary>
        public static State Current { get; private set; }

        /// <summary>Analitik hedefi bağlanınca izin değişikliklerini dinler.</summary>
        public static event Action<State> Changed;

        public static void Set(State s)
        {
            if (s.Equals(Current)) return;
            Current = s;
            Changed?.Invoke(s);
        }

        /// <param name="purposes">IABTCF_PurposeConsents ("1" = onay; ilk karakter 1. amaç)</param>
        /// <param name="vendors">IABTCF_VendorConsents (ilk karakter 1. satıcı)</param>
        public static State Decide(Form form, string purposes, string vendors, bool trackingAllowed = true)
        {
            if (!trackingAllowed) return default;
            if (form == Form.NotRequired) return new State(true, true, true);
            if (form != Form.Obtained || !Bit(vendors, GoogleVendor)) return default;
            bool storage = Bit(purposes, 1);
            return new State(storage, storage && Bit(purposes, 7), storage && Bit(purposes, 3) && Bit(purposes, 4));
        }

        private static bool Bit(string s, int n) => s != null && s.Length >= n && s[n - 1] == '1';
    }
}
