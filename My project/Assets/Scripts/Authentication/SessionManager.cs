using System;
using UnityEngine;
using Utsuru.Authentication.Models;
using Utsuru.Authentication.Security;
using Utsuru.Authentication.Storage;

namespace Utsuru.Authentication
{
    // 'enum' adalah daftar pilihan tetap agar status login tidak salah ketik (hanya boleh salah satu dari 3 pilihan ini).
    public enum AccountLoginMode
    {
        None,       // Belum login / sudah logout
        Registered, // Login memakai akun terdaftar Supabase
        Guest       // Bermain offline sebagai tamu (Guest)
    }

    /// <summary>
    /// Pengelola utama sesi pemain yang sedang aktif (ibarat "kartu identitas" yang dikalungkan ke pemain selama game berjalan).
    /// Tetap hidup saat pindah-pindah scene (DontDestroyOnLoad) agar modul lain (Kamus, Foto, Poin, Store)
    /// tahu akun mana yang sedang main. Tidak melakukan request internet sama sekali.
    /// </summary>
    public class SessionManager : MonoBehaviour
    {
        // Singleton: "{ get; private set; }" artinya script lain boleh MEMBACA Instance, tapi cuma SessionManager yang boleh MENGUBAH-nya.
        public static SessionManager Instance { get; private set; }

        [Header("Runtime State")]
        // Variabel private (terkunci) supaya tidak bisa diubah sembarangan dari luar script (prinsip OOP: Enkapsulasi).
        [SerializeField] private AccountLoginMode currentLoginMode = AccountLoginMode.None;
        [SerializeField] private string authUserId;
        [SerializeField] private string localProfileId;
        [SerializeField] private string playerEmail;
        [SerializeField] private string playerUsername;

        // Pintu baca (public read-only properties). Tanda "=>" mengembalikan nilai sebelah kanannya saat dibaca script lain.
        public AccountLoginMode CurrentLoginMode => currentLoginMode;
        public bool IsLoggedIn => currentLoginMode != AccountLoginMode.None;      // True jika mode bukan None (artinya Registered atau Guest).
        public bool IsRegistered => currentLoginMode == AccountLoginMode.Registered; // True jika sedang login akun terdaftar.
        public bool IsGuest => currentLoginMode == AccountLoginMode.Guest;           // True jika sedang main mode Guest.

        public string AuthUserId => authUserId;
        public string LocalProfileId => localProfileId;
        public string Email => playerEmail;
        public string Username => playerUsername;

        // Menyimpan objek data profil & sesi token di RAM (hanya bisa dibaca dari luar, diubah dari dalam).
        public LocalProfileData CurrentProfile { get; private set; }
        public AuthSession ActiveAuthSession { get; private set; }

        private void Awake()
        {
            // Pola Singleton: jika belum ada SessionManager utama (Instance == null):
            if (Instance == null)
            {
                Instance = this;                // Jadikan objek ini sebagai Instance utama.
                transform.SetParent(null);      // Lepaskan dari parent agar DontDestroyOnLoad berfungsi benar.
                DontDestroyOnLoad(gameObject);  // Jangan hancurkan objek ini saat pindah scene (LoginPage -> HomeScreen -> Day_Showcase).
            }
            else if (Instance != this)
            {
                // Jika ternyata sudah ada SessionManager lain yang hidup (misal balik ke LoginPage), hancurkan duplikatnya.
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// Memastikan objek SessionManager selalu ada di scene. Jika belum ada, buat GameObject baru otomatis.
        /// </summary>
        public static SessionManager EnsureInstance()
        {
            if (Instance == null)
            {
                // Cari apakah sudah ada SessionManager di scene yang belum terdaftar ke Instance.
                var existing = FindFirstObjectByType<SessionManager>();
                if (existing != null)
                {
                    Instance = existing;
                }
                else
                {
                    // Jika belum ada sama sekali, buat GameObject baru bernama "SessionManager" lalu tempelkan script ini.
                    GameObject go = new GameObject("SessionManager");
                    Instance = go.AddComponent<SessionManager>();
                }
            }
            return Instance;
        }

        /// <summary>
        /// Mengisi identitas pemain di RAM secara murni offline dari file local_profile.json.
        /// Dipanggil oleh StartupManager saat bypass login (tanpa menyentuh internet/Supabase).
        /// </summary>
        public void InitializeFromLocalProfile(LocalProfileData profile)
        {
            // Jika data profil kosong (null), batalkan dan langsung keluar (return).
            if (profile == null)
            {
                Debug.LogWarning("[SessionManager] Cannot initialize from null profile.");
                return;
            }

            // Salin semua data dari file JSON lokal ke variabel runtime milik SessionManager.
            CurrentProfile = profile;
            // Operator "? :" = jika login_mode tertulis "Guest", set ke AccountLoginMode.Guest; selain itu set ke Registered.
            currentLoginMode = profile.login_mode == "Guest" ? AccountLoginMode.Guest : AccountLoginMode.Registered;
            authUserId = profile.auth_user_id;
            localProfileId = profile.local_profile_id;
            playerEmail = profile.email;
            playerUsername = profile.username;

            Debug.Log($"[SessionManager] Initialized local session (Mode: {currentLoginMode}, User: {playerUsername}, ProfileId: {localProfileId})");
        }

        /// <summary>
        /// Menyimpan sesi hasil login dari Supabase ke SessionManager.
        /// Jika rememberMe == true, profil ditulis ke local_profile.json dan token dikunci di auth_vault.dat (DPAPI).
        /// </summary>
        public void SaveRegisteredSession(AuthSession session, bool rememberMe)
        {
            // Pengaman: jika objek session null ATAU UserId-nya kosong, cetak error dan berhenti.
            if (session == null || string.IsNullOrEmpty(session.UserId))
            {
                Debug.LogError("[SessionManager] Cannot save null or invalid authentication session.");
                return;
            }

            // 1. Simpan sesi token ke RAM (ActiveAuthSession) dan isi identitas user.
            ActiveAuthSession = session;
            currentLoginMode = AccountLoginMode.Registered;
            authUserId = session.UserId;
            playerEmail = session.Email;
            playerUsername = session.Username;

            // 2. Tanda "?." artinya: kalau SupabaseCloudSyncManager.Instance ada (tidak null), panggil ResetSessionSyncFlag()
            //    supaya nanti di HomeScreen game menarik ulang progres cloud milik akun yang baru login ini.
            Utsuru.CloudSync.SupabaseCloudSyncManager.Instance?.ResetSessionSyncFlag();

            // 3. Cek file local_profile.json yang lama di hardisk:
            //    Jika user yang login sama persis dengan yang tercatat sebelumnya, pertahankan local_profile_id lamanya agar save lokal tetap nyambung.
            LocalProfileData existing = LocalAccountStorage.LoadProfile();
            if (existing != null && existing.auth_user_id == session.UserId && !string.IsNullOrEmpty(existing.local_profile_id))
            {
                localProfileId = existing.local_profile_id;
            }
            else
            {
                // Jika akun baru pertama kali login di laptop ini, buat kode ID acak unik (GUID).
                localProfileId = Guid.NewGuid().ToString();
            }

            // 4. Bungkus data non-sensitif (tanpa password/token) ke objek LocalProfileData baru.
            LocalProfileData profile = new LocalProfileData
            {
                login_mode = "Registered",
                is_logged_in = rememberMe, // Bernilai true HANYA jika Remember Me dicentang; jika tidak, false.
                auth_user_id = session.UserId,
                local_profile_id = localProfileId,
                email = session.Email,
                username = session.Username,
                last_login_timestamp = DateTime.UtcNow.ToString("o") // Format waktu standar internasional UTC.
            };

            CurrentProfile = profile;

            // 5. Cek apakah pemain mencentang Remember Me:
            if (rememberMe)
            {
                // 5a. Simpan metadata aman (nama, email, status login) ke local_profile.json.
                LocalAccountStorage.SaveProfile(profile);

                // 5b. Simpan token rahasia (AccessToken & RefreshToken) ke brankas terenkripsi Windows DPAPI (auth_vault.dat).
                SecureCredentialStorage.SaveCredentials(
                    session.UserId,
                    session.AccessToken,
                    session.RefreshToken,
                    session.TokenType,
                    session.ExpiresIn
                );

                Debug.Log("[SessionManager] Registered account successfully remembered on disk.");
            }
            else
            {
                // 5c. Jika Remember Me TIDAK dicentang: hapus penanda Remember Me & brankas lama.
                //     Artinya sesi hanya hidup di RAM selama game terbuka; besok harus login ulang.
                LocalAccountStorage.ClearRememberedAccount();
                SecureCredentialStorage.ClearCredentials();
                Debug.Log("[SessionManager] Login completed without persisting credentials (Remember Me unchecked).");
            }
        }

        /// <summary>
        /// Mengatur sesi pemain ke mode Tamu (Guest) offline.
        /// Mempertahankan local_profile_id Guest sebelumnya jika pernah main sebagai Guest.
        /// </summary>
        public void SetGuestSession(string guestName = "Guest")
        {
            // 1. Kosongkan token & email akun terdaftar, lalu set mode ke Guest.
            ActiveAuthSession = null;
            currentLoginMode = AccountLoginMode.Guest;
            authUserId = null;
            playerEmail = null;
            playerUsername = guestName;

            // 2. Jika sebelumnya sudah pernah main sebagai Guest, pakai ulang ID Guest yang sama agar progres Guest tidak hilang.
            LocalProfileData existing = LocalAccountStorage.LoadProfile();
            if (existing != null && existing.login_mode == "Guest" && !string.IsNullOrEmpty(existing.local_profile_id))
            {
                localProfileId = existing.local_profile_id;
            }
            else if (string.IsNullOrEmpty(localProfileId))
            {
                localProfileId = Guid.NewGuid().ToString();
            }

            // 3. Simpan profil Guest ke disk dengan is_logged_in = false supaya saat game dibuka lagi tetap muncul LoginPage.
            LocalProfileData guestProfile = new LocalProfileData
            {
                login_mode = "Guest",
                is_logged_in = false, // Sengaja false agar tidak auto-bypass ke HomeScreen saat game dibuka ulang
                auth_user_id = null,
                local_profile_id = localProfileId,
                email = null,
                username = guestName,
                last_login_timestamp = DateTime.UtcNow.ToString("o")
            };

            CurrentProfile = guestProfile;
            LocalAccountStorage.SaveProfile(guestProfile);

            // 4. Bersihkan brankas DPAPI agar tidak ada sisa token akun terdaftar sebelumnya.
            SecureCredentialStorage.ClearCredentials();

            // 5. Bersihkan sesi di RAM milik AuthManager bila sedang aktif.
            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.ClearSession();
            }

            Debug.Log($"[SessionManager] Guest session initialized (ProfileId: {localProfileId})");
        }

        /// <summary>
        /// Proses Logout resmi: mematikan penanda login, menghapus brankas DPAPI, dan mengosongkan RAM.
        /// TIDAK menghapus file progres game pemain (kamus, foto, poin, achievement, tema).
        /// </summary>
        public void Logout()
        {
            Debug.Log("[SessionManager] Executing explicit logout...");

            // 1. Ubah is_logged_in di local_profile.json menjadi false.
            LocalAccountStorage.ClearRememberedAccount();

            // 2. Timpa isi file dengan byte nol lalu hapus brankas terenkripsi auth_vault.dat.
            SecureCredentialStorage.ClearCredentials();

            // 3. Kosongkan seluruh variabel identitas pemain di RAM.
            ActiveAuthSession = null;
            CurrentProfile = null;
            currentLoginMode = AccountLoginMode.None;
            authUserId = null;
            playerEmail = null;
            playerUsername = null;

            // 4. Sinkronkan pembersihan sesi ke AuthManager dan SupabaseCloudSyncManager.
            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.ClearSession();
            }

            Utsuru.CloudSync.SupabaseCloudSyncManager.Instance?.ResetSessionSyncFlag();

            Debug.Log("[SessionManager] Logout complete. User returned to logged-out state.");
        }
    }
}
