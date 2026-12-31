#if KATKAT_ONLINE && (UNITY_ANDROID || UNITY_IOS)
using System;
using Firebase.Auth;
using Firebase.Extensions;
using UnityEngine;

namespace KatKat.Game.Online
{
    /// <summary>
    /// Ad yazarak sıralamaya katılma (2026-12-31): Firebase'de oturum yoksa anonim oturum açılır; ad cihazda saklanır. Play Games ya da
    /// Game Center sessiz girişi zaten bir Firebase oturumu açtıysa o kullanılır, ad değiştirilmediyse hizmetin adı görünür.
    /// </summary>
    internal sealed class FirebaseRankIdentity : IRankIdentity
    {
        private const string Key = "katkat.rank.name";
        private readonly IAccountService _account;

        public FirebaseRankIdentity(IAccountService account) => _account = account;

        private static FirebaseUser User => FirebaseAuth.DefaultInstance.CurrentUser;

        public bool Joined => User != null;

        public string Name
        {
            get
            {
                string n = PlayerPrefs.GetString(Key, "");
                if (!string.IsNullOrEmpty(n)) return n;
                if (!string.IsNullOrEmpty(_account.PlayerName)) return _account.PlayerName;
                return User != null ? RestAccountService.GuestName(User.UserId, KatKat.UI.Loc.T("acct.guest")) : "";
            }
        }

        public void Rename(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            PlayerPrefs.SetString(Key, name);
            PlayerPrefs.Save();
        }

        public void Join(string name, Action<bool> done)
        {
            if (User != null) { Rename(name); done?.Invoke(true); return; }
            FirebaseAuth.DefaultInstance.SignInAnonymouslyAsync().ContinueWithOnMainThread(t =>
            {
                bool ok = !t.IsFaulted && !t.IsCanceled && User != null;
                if (ok) Rename(name);
                else Debug.LogWarning("[KatKat] Sıralamaya katılma başarısız: " + t.Exception?.GetBaseException().Message);
                done?.Invoke(ok);
            });
        }

        /// <summary>Hesap silinince ad da silinir.</summary>
        public static void Forget() { PlayerPrefs.DeleteKey(Key); PlayerPrefs.Save(); }
    }
}
#endif
