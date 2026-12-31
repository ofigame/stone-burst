using KatKat.Meta;
using KatKat.Save;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// Hesap akışları (kullanıcı, 2026-11-08; plan docs/v13/KAYIT_PLANI.md):
    /// - Açılışta sessiz giriş ("game center kayıtları yapalım oyun açıldığında"): Play Games v2 bunu kendisi yapar.
    /// - Ayarlar → "İlerlemeyi kaydet": giriş yoksa önce tek dokunuşla giriş, sonra kayıt dosyası buluta.
    /// - Sıralama → "Sıralama için kayıt ol": hızlı kayıt (form yok, tek dokunuş), sonra sıralama yenilenir.
    /// - Otomatik bulut kaydı ve geri yükleme (kullanıcı, 2026-11-09; kurallar <see cref="CloudSync"/>): girişten sonra
    ///   buluttaki kayıt okunur, ilerideyse yerelin yerine geçer (bölüm oynanırken değil, haritaya dönünce). Ondan sonra
    ///   her bölüm kazanılınca ve uygulama arka plana geçince kayıt buluta gider.
    /// Gerçek hizmet bağlanana kadar <see cref="TestAccountService"/>; bildirimler "(test)" etiketli.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Gerçek hizmet (Play Games) bağlandığında buraya atanır; null: test hesabı.</summary>
        public static IAccountService AccountProvider;
        private IAccountService _account;
        /// <summary>Ad yazarak sıralamaya katılma (gerçek hizmet bağlanınca atanır; null: hesap girişi).</summary>
        public static IRankIdentity RankIdentity;

        /// <summary>Oyuncunun puanı sunucuya yazılabilir mi.</summary>
        private bool RankJoined => RankIdentity != null ? RankIdentity.Joined : Account.State == AccountState.SignedIn;

        public IAccountService Account => _account ??= AccountProvider ?? new TestAccountService();

        /// <summary>Bu oturumda buluttaki kayıt okundu mu (okunmadan buluta yazılmaz).</summary>
        private bool _cloudChecked, _cloudChecking, _cloudDirty;
        private SaveData _cloudPending;
        private float _cloudLastUpload = -999f;

        public bool CloudChecked => _cloudChecked;
        public bool CloudRestorePending => _cloudPending != null;

        private void SetupAccount()
        {
            _menu.SaveProgressPressed = SaveProgressToCloud;
            _menu.PrivacyOptionsVisible = () => global::KatKat.Game.Ads.PrivacyOptions.Required;
            _menu.PrivacyOptionsPressed = global::KatKat.Game.Ads.PrivacyOptions.Show;
            _menu.RankSignInPressed = SignInForRanking;
            _menu.DeleteAccountPressed = DeleteAccount;
            _menu.EditableName = () => EditableName;
            _menu.ChangeNamePressed = ChangePlayerName;
            // Toplu çalıştırmada (testler) sessiz giriş bile yapılmaz: kayıt durumu testleri etkilemesin.
            // AppGallery: hesap hizmeti yok → sessiz giriş (yerel test hesabı) da yapılmaz; kayıt/bulut düğmeleri gizli.
            // Hesabını silen oyuncuda sessiz giriş yapılmaz (yoksa açılışta hesap kendiliğinden yeniden oluşurdu);
            // oyuncu bir hesap düğmesine kendisi basınca yeniden açılır.
            _menu.AccountsEnabled = () => StoreFlavor.AccountsEnabled;
            _menu.CloudSaveEnabled = () => StoreFlavor.CloudSaveEnabled;
            _menu.RankNeedsAttention = () => RankSignInWanted;
            if (!Application.isBatchMode && StoreFlavor.AccountsEnabled && !AccountDeletedByPlayer)
                Account.SignIn(true, ok => { if (ok) { CloudCheck(null); RankAutoSubmit(); } });
        }

        // ---- Sıralama kaydı ve kayıt hatırlatması (kullanıcı 2026-11-18) ---------------------------------------------
        // "Oyuncu dünya sıralamasında diğer kullanıcılara görünmesi için ayarlardan kaydet demesi gerekiyor … Oyuncunun
        // mutlaka kayıt yaptırması hatırlatılsın." Önceden puan yalnız Sıralama ekranı açılınca yazılıyordu.
        private const string RemindShownKey = "katkat.rank.remind.shown", RemindNextKey = "katkat.rank.remind.next";
        private string _rankSubmitted;

        /// <summary>Kayıtsız, hesabını kendisi silmemiş ve sıralamaya girebilecek oyuncu.</summary>
        private bool RankSignInWanted =>
            StoreFlavor.AccountsEnabled && Account.State != AccountState.SigningIn && !RankJoined && !AccountDeletedByPlayer
            && RankScore.Eligible(RescueRankOn ? TapeDoneCount() : _save.Data.completed.Count);

        /// <summary>Girişliyse puanı Sıralama açılmadan yazar (yalnız değiştiyse).</summary>
        private void RankAutoSubmit()
        {
            if (RankResetIfPending(RankAutoSubmit)) return;
            if (!(Provider is ILeaderboardWriter w) || !RankJoined) return;
            var self = SelfEntry();
            if (self.Score <= 0) return;
            string key = self.Score + "/" + self.Level + "/" + self.Stars + "/" + self.Zpe;
            if (key == _rankSubmitted) return;
            w.Submit(self, ok => { if (ok) _rankSubmitted = key; });
        }

        private bool _rankResetting;

        /// <summary>
        /// 2026-12-07 yeni oyun: eski oyundan kalan sıralama kaydı giriş yapılınca sunucudan silinir. Silme sürüyorsa ya da
        /// başladıysa true (çağıran beklemeli); bitince <paramref name="then"/> çağrılır. Silinemezse sonraki girişte denenir.
        /// </summary>
        private bool RankResetIfPending(System.Action then)
        {
            if (!_save.Data.rankResetPending) return false;
            if (_rankResetting) return true;
            if (!(Provider is ILeaderboardEraser e) || !RankJoined) return true;
            _rankResetting = true;
            e.ClearSelf(ok =>
            {
                _rankResetting = false;
                if (!ok) return;
                _save.Data.rankResetPending = false;
                _save.Save();
                _rankSubmitted = null;
                then?.Invoke();
            });
            return true;
        }

        /// <summary>Haritaya dönüşte: takvim geldiyse kayıt hatırlatması (bkz. <see cref="RankReminder"/>).</summary>
        private void MaybeRemindSignIn()
        {
            if (Application.isBatchMode && !RemindInBatchForTest) return;
            if (!RankSignInWanted) return;
            int completed = RescueRankOn ? TapeDoneCount() : _save.Data.completed.Count;
            int shown = PlayerPrefs.GetInt(RemindShownKey, 0);
            if (!RankReminder.Due(completed, PlayerPrefs.GetInt(RemindNextKey, RankReminder.First))) return;
            shown++;
            PlayerPrefs.SetInt(RemindShownKey, shown);
            PlayerPrefs.SetInt(RemindNextKey, RankReminder.Next(shown, completed));
            PlayerPrefs.Save();
            _menu.ShowRankReminder(SignInForRanking, null);
        }

        /// <summary>Test: toplu çalıştırmada da hatırlatma denetlensin.</summary>
        public static bool RemindInBatchForTest;

        /// <summary>Test: hatırlatma takvimini sıfırlar.</summary>
        public static void ClearRemindForTest()
        {
            PlayerPrefs.DeleteKey(RemindShownKey);
            PlayerPrefs.DeleteKey(RemindNextKey);
        }

        /// <summary>Test: haritaya dönüşteki hatırlatma denetimi.</summary>
        public void MaybeRemindSignInForTest() => MaybeRemindSignIn();

        // ---- Hesap silme (Apple 5.1.1(v); kullanıcı 2026-11-13) -----------------------------------------------------
        private const string AccountDeletedKey = "katkat.account.deleted";

        /// <summary>Oyuncu hesabını sildi ve o günden beri bir hesap düğmesine basmadı: sessiz giriş yok.</summary>
        public static bool AccountDeletedByPlayer
        {
            get => PlayerPrefs.GetInt(AccountDeletedKey, 0) == 1;
            private set { if (value) PlayerPrefs.SetInt(AccountDeletedKey, 1); else PlayerPrefs.DeleteKey(AccountDeletedKey); PlayerPrefs.Save(); }
        }

        /// <summary>Ayarlar → Hesabı sil → onay: sunucudaki kayıtlar ve hesap silinir; cihazdaki ilerleme kalır.</summary>
        private void DeleteAccount()
        {
            RivalBeforeAccountDelete(); // 2026-12-03 rakip yarışı bölüm kayıtları da silinir
            Account.DeleteAccount(ok =>
            {
                if (!ok) { _menu.ShowToast(Loc.T("acct.delete.fail")); return; }
                RivalAfterAccountDelete();
                AccountDeletedByPlayer = true;
                _cloudChecked = _cloudChecking = _cloudDirty = false;
                _cloudPending = null;
                _menu.ShowToast(Loc.T("acct.deleted") + TestTag);
            });
        }

        private string TestTag => Account.IsTest ? " (test)" : "";

        /// <summary>"Kayıt yapılamadı" + varsa hizmetin hata kodu (kullanıcı 2026-11-13: Android'de sebebi görebilmek için).</summary>
        private static string SignInFailText =>
            Loc.T("acct.signin.fail") + (string.IsNullOrEmpty(AccountDiagnostics.LastSignInError) ? "" : " (" + AccountDiagnostics.LastSignInError + ")");

        private void SaveProgressToCloud()
        {
            AccountDeletedByPlayer = false; // oyuncu hesabı kendisi istedi
            if (Account.State == AccountState.SignedIn) { CloudCheck(DoCloudSave); return; }
            Account.SignIn(false, ok =>
            {
                if (!ok) { _menu.ShowToast(SignInFailText); return; }
                CloudCheck(DoCloudSave);
            });
        }

        private void DoCloudSave()
        {
            // Kontrol başarısızsa (ağ yok) buluttaki daha ileri bir kaydı ezmemek için yazılmaz.
            if (!_cloudChecked) { _menu.ShowToast(Loc.T("acct.save.fail")); return; }
            if (ApplyCloudRestore()) { ShowLevels(); return; } // bulut ileride: kaydetmek yerine geri yüklendi
            _save.Save();
            string json = JsonUtility.ToJson(_save.Data);
            Account.SaveProgress(json, ok =>
            {
                if (ok) { _cloudDirty = false; _cloudLastUpload = Time.unscaledTime; }
                _menu.ShowToast(ok ? Loc.T("acct.saved") + TestTag : Loc.T("acct.save.fail"));
            });
        }

        private void SignInForRanking()
        {
            AccountDeletedByPlayer = false;
            if (RankIdentity != null)
            {
                _menu.ShowNameEditor(RankIdentity.Name, true, name => JoinRanking(name, null), null);
                return;
            }
            Account.SignIn(false, ok =>
            {
                if (!ok) { _menu.ShowToast(SignInFailText); return; }
                _menu.HideRankAttention();
                // AppGallery (2026-11-19, kullanıcı: "huaweide sıralamaya üye olduğunda ismini kendi versin"): ad hiç
                // seçilmediyse önce ad sorulur; "Sonra" denirse "Oyuncu 1234" ile devam (Ayarlar'dan değiştirilebilir).
                if (Account is IRenamableAccount r && !r.HasChosenName)
                    _menu.ShowNameEditor(Account.PlayerName, true, name => { r.Rename(name); AfterRankSignIn(); }, AfterRankSignIn);
                else AfterRankSignIn();
            });
        }

        /// <summary>Sıralama sayfasının katılma düğmeleri (hizmet açılıştan sonra bağlandığı için sayfa açılırken atanır).</summary>
        private void RankPageActions()
        {
            _menu.RankJoin = RankIdentity != null ? JoinRanking : (System.Action<string, System.Action<bool>>)null;
            _menu.RankNameNow = () => RankIdentity?.Name;
#if UNITY_ANDROID && !KATKAT_VR1PROTO
            _menu.RankConnect = RankIdentity != null && StoreFlavor.CloudSaveEnabled ? ConnectRanking : (System.Action<System.Action<bool>>)null;
#endif
        }

        /// <summary>Ad ile sıralamaya katılır; sayfa açıksa liste yenilenir.</summary>
        private void JoinRanking(string name, System.Action<bool> done)
        {
            AccountDeletedByPlayer = false;
            RankIdentity.Join(name, ok =>
            {
                done?.Invoke(ok);
                if (!ok) { _menu.ShowToast(Application.internetReachability == NetworkReachability.NotReachable ? Loc.Auto("İnternet bağlantısı yok") : Loc.T("acct.signin.fail")); return; }
                _menu.HideRankAttention();
                _menu.ShowToast(Loc.F("acct.signed", name));
                _rankSubmitted = null;
                if (_menu.IsRankShown) ShowRanking(_rankScope); else RankAutoSubmit();
            });
        }

        /// <summary>İkincil yol: Play Games girişi. Deneme APK'sı Google'ın tanımadığı anahtarla imzalı olduğundan orada düğme çıkmaz.</summary>
        private void ConnectRanking(System.Action<bool> done)
        {
            AccountDeletedByPlayer = false;
            Account.SignIn(false, ok =>
            {
                ok &= RankJoined;
                done?.Invoke(ok);
                if (ok) AfterRankSignIn(); else _menu.ShowToast(SignInFailText);
            });
        }

        private void AfterRankSignIn()
        {
            _menu.ShowToast(Loc.F("acct.signed", Account.PlayerName));
            _rankSubmitted = null;
            if (_menu.IsRankShown) ShowRanking(_rankScope);
            else RankAutoSubmit();
            CloudCheck(null);
        }

        /// <summary>Ayarlar → "Sıralamadaki adın" → değiştir: yeni ad hemen sıralama kaydına yazılır.</summary>
        private void ChangePlayerName()
        {
            if (RankIdentity != null)
            {
                if (!RankIdentity.Joined) return;
                _menu.ShowNameEditor(RankIdentity.Name, false, name =>
                {
                    RankIdentity.Rename(name);
                    _rankSubmitted = null;
                    RankAutoSubmit();
                    _menu.ShowToast(Loc.F("acct.name.saved", name));
                    _menu.RefreshSettings();
                }, null);
                return;
            }
            if (!(Account is IRenamableAccount r) || Account.State != AccountState.SignedIn) return;
            _menu.ShowNameEditor(Account.PlayerName, false, name =>
            {
                r.Rename(name);
                _rankSubmitted = null;
                RankAutoSubmit();
                _menu.ShowToast(Loc.F("acct.name.saved", name));
                _menu.RefreshSettings();
            }, null);
        }

        /// <summary>Ayarlar'da ad satırı: adı oyuncunun seçtiği, girişli hesap.</summary>
        private string EditableName => RankIdentity != null ? (RankIdentity.Joined ? RankIdentity.Name : null) : Account is IRenamableAccount && Account.State == AccountState.SignedIn ? Account.PlayerName : null;

        /// <summary>Buluttaki kaydı okur; ilerideyse geri yükler (ya da haritaya dönüşe bırakır). Sonra <paramref name="then"/>.</summary>
        private void CloudCheck(System.Action then)
        {
            if (_cloudChecked) { then?.Invoke(); return; }
            if (_cloudChecking || Account.State != AccountState.SignedIn) return;
            _cloudChecking = true;
            Account.LoadProgress((ok, json) =>
            {
                _cloudChecking = false;
                if (!ok) { then?.Invoke(); return; } // bir sonraki girişte/kayıtta yeniden denenir
                _cloudChecked = true;
                var cloud = CloudSync.Parse(json);
                // 2026-12-07: yeni kurulumda buluttaki eski oyun kaydı sıfırlandıysa bilgi kartı ve sıralama silme burada da.
                if (cloud != null && cloud.rankResetPending && _save.Data.upgradedFrom == 0 && !_save.Data.rankResetPending)
                {
                    _save.Data.upgradedFrom = cloud.upgradedFrom;
                    _save.Data.rankResetPending = true;
                    _save.Data.newGameNotice = true;
                    _save.Save();
                    if (_menu != null && _menu.IsOpen) MaybeShowNewGameNotice();
                }
                if (CloudSync.CloudIsAhead(_save.Data, cloud))
                {
                    _cloudPending = cloud;
                    if (CurrentPhase == Phase.Loading) { ApplyCloudRestore(); ShowLevels(); }
                }
                else _cloudDirty = true; // yerel en az bulut kadar ileride: ilk fırsatta buluta yazılır
                then?.Invoke();
                CloudAutoSave(false);
            });
        }

        private float _cloudRetryAt;

        /// <summary>Haritaya dönüş: açılıştaki okuma başarısız olduysa (ağ yok) en çok dakikada bir yeniden dener.</summary>
        private void CloudRetry()
        {
            if (_cloudChecked || _cloudChecking || Time.unscaledTime < _cloudRetryAt) return;
            if (_account == null || _account.State != AccountState.SignedIn) return;
            _cloudRetryAt = Time.unscaledTime + 60f;
            CloudCheck(null);
        }

        /// <summary>Bekleyen geri yüklemeyi uygular (haritada; bölüm sırasında değil). Uygulandıysa true.</summary>
        private bool ApplyCloudRestore()
        {
            if (_cloudPending == null) return false;
            var d = _cloudPending;
            _cloudPending = null;
            if (!CloudSync.CloudIsAhead(_save.Data, d)) return false;
            _save.Replace(d);
            Haptics.Enabled = _save.Data.vibration;
            CreateDaily(); // günlük hizmet eski meta nesnesini tutuyordu
            _cloudDirty = false;
            _menu.ShowToast(Loc.T("acct.restored"));
            return true;
        }

        /// <summary>Kazanılan bölüm ya da arka plana geçiş: giriş varsa ve kontrol bittiyse kayıt sessizce buluta.</summary>
        private void CloudAutoSave(bool force)
        {
            // Bekleyen geri yükleme varken yazılmaz: geride kalan yerel kayıt buluttakini ezmesin.
            if (!_cloudChecked || !_cloudDirty || _cloudPending != null || Account.State != AccountState.SignedIn) return;
            if (!force && Time.unscaledTime - _cloudLastUpload < CloudSync.MinUploadGap) return;
            _cloudLastUpload = Time.unscaledTime;
            string json = JsonUtility.ToJson(_save.Data);
            _cloudDirty = false;
            Account.SaveProgress(json, ok => { if (!ok) _cloudDirty = true; });
        }

        /// <summary>Bölüm kazanıldı: kayıt değişti, buluta gönderilir.</summary>
        private void CloudOnWon()
        {
            _cloudDirty = true;
            CloudAutoSave(false);
            RankAutoSubmit();
        }

        /// <summary>Test: sahte hesap hizmeti (bulut kaydı denemesi; gerçek PlayerPrefs'e yazılmasın).</summary>
        public void SetAccountForTest(IAccountService account)
        {
            _account = account;
            _cloudChecked = _cloudChecking = _cloudDirty = false;
            _cloudPending = null;
            _cloudLastUpload = -999f;
        }

        /// <summary>Test: Ayarlar'daki silme onayı (hesap silme akışı).</summary>
        public void DeleteAccountForTest() => DeleteAccount();

        /// <summary>Test: silme işaretini temizler (testler birbirini etkilemesin).</summary>
        public static void ClearAccountDeletedForTest() => AccountDeletedByPlayer = false;

        /// <summary>Test: uygulama arka plana geçti.</summary>
        public void PauseForTest() => OnApplicationPause(true);

        /// <summary>Test: hesabı bağlı say ve bulut kontrolünü çalıştır (toplu çalıştırmada sessiz giriş yok).</summary>
        public void CloudSignInForTest(System.Action done) => Account.SignIn(false, ok => { if (ok) CloudCheck(done); else done?.Invoke(); });
    }
}
