using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Utsuru.Authentication.Models;
using Utsuru.Authentication.Storage;

namespace Utsuru.Authentication
{
    /// <summary>
    /// Mengecek status akun lokal tepat saat game pertama kali dibuka di scene LoginPage (Scene 0).
    /// Jika ditemukan penanda "Remember Me" yang valid di hardisk, script ini langsung melewati
    /// tampilan UI Login dan memindahkan pemain ke scene HomeScreen secara offline (tanpa internet).
    /// </summary>
    // Angka -100 membuat method Awake() di script ini berjalan PALING DULUAN sebelum script UI Login sempat menggambar layar.
    [DefaultExecutionOrder(-100)]
    public class StartupManager : MonoBehaviour
    {
        [Header("Target Scenes")]
        [Tooltip("The home screen scene loaded when an account is remembered.")]
        // [SerializeField] membuat variabel private tetap bisa dilihat dan diubah lewat Unity Inspector.
        [SerializeField] private string homeScreenSceneName = "HomeScreen";

        [Header("UI Prevention")]
        [Tooltip("Optional Canvas or root panels to disable immediately if bypassing login.")]
        // Objek Canvas UI Login yang akan langsung disembunyikan agar layar login tidak berkedip.
        [SerializeField] private GameObject authCanvasRoot;

        // Awake() adalah fungsi bawaan Unity yang otomatis berjalan 1 kali paling awal saat scene dimuat.
        private void Awake()
        {
            // Operator "? :" (ternary) = versi singkat if-else:
            // Jika authCanvasRoot tidak kosong (!= null), pakai authCanvasRoot; kalau kosong, pakai gameObject tempat script ini menempel.
            CheckAndPerformStartupBypass(authCanvasRoot != null ? authCanvasRoot : gameObject, homeScreenSceneName);
        }

        /// <summary>
        /// Pengecekan awal (kata 'static' artinya bisa dipanggil langsung lewat StartupManager.CheckAndPerformStartupBypass tanpa menempelkan script ke objek).
        /// Mengembalikan bool: true jika berhasil skip login ke HomeScreen, false jika harus tampilkan layar Login biasa.
        /// </summary>
        public static bool CheckAndPerformStartupBypass(GameObject canvasToHide = null, string targetSceneName = "HomeScreen")
        {
            // try { ... } catch { ... } = coba jalankan blok ini; kalau ada error saat baca file, tangkap di catch supaya game tidak crash.
            try
            {
                // 1. Tanya ke LocalAccountStorage apakah file local_profile.json ada dan status is_logged_in == true.
                // Tanda "!" artinya TIDAK/BELUM: kalau belum ada akun yang Remember Me, langsung berhenti (return false).
                if (!LocalAccountStorage.HasRememberedAccount())
                {
                    Debug.Log("[StartupManager] No remembered account found on disk. Proceeding with standard login UI.");
                    return false;
                }

                // 2. Baca seluruh isi file local_profile.json ke dalam variabel 'profile'.
                LocalProfileData profile = LocalAccountStorage.LoadProfile();
                // Tanda "||" artinya ATAU, "==" artinya sama dengan, "!profile.is_logged_in" artinya is_logged_in-nya false.
                // Jadi jika profile kosong, ATAU belum login, ATAU auth_user_id kosong -> berhenti (return false).
                if (profile == null || !profile.is_logged_in || string.IsNullOrWhiteSpace(profile.auth_user_id))
                {
                    Debug.Log("[StartupManager] Local profile does not have an active login session.");
                    return false;
                }

                // 3. Akun Remember Me valid ditemukan! Cetak log info ke Console.
                Debug.Log($"[StartupManager] Valid remembered account detected for '{profile.username}' (Auth UUID: {profile.auth_user_id}). Bypassing login UI.");

                // 4. Jika canvasToHide ada (!= null), matikan objeknya (.SetActive(false)) agar layar login tidak berkedip.
                if (canvasToHide != null)
                {
                    canvasToHide.SetActive(false);
                }

                // 5. Pastikan objek SessionManager ada di RAM (EnsureInstance), lalu isi datanya dari file lokal secara OFFLINE.
                SessionManager sessionMgr = SessionManager.EnsureInstance();
                sessionMgr.InitializeFromLocalProfile(profile);
                // Pastikan pengelola Cloud Sync milik Developer 2 juga ikut disiapkan agar nanti di HomeScreen bisa Auto-Pull.
                Utsuru.CloudSync.SupabaseCloudSyncManager.EnsureInstance();

                // 6. Langsung pindah ke scene "HomeScreen" dan kembalikan true (bypass sukses).
                Debug.Log($"[StartupManager] Direct offline navigation to scene '{targetSceneName}'...");
                SceneManager.LoadScene(targetSceneName);
                return true;
            }
            catch (Exception ex)
            {
                // Kalau terjadi error tak terduga, catat error-nya di Console lalu return false (jatuh aman ke layar Login).
                Debug.LogError($"[StartupManager] Error during startup bypass evaluation: {ex.Message}");
                return false;
            }
        }
    }
}
