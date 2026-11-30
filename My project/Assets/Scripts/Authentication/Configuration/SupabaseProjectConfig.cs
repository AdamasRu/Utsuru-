using System;
using UnityEngine;

namespace Utsuru.Authentication.Configuration
{
    /// <summary>
    /// ScriptableObject = file aset data di Unity (bukan script yang ditempel ke objek scene).
    /// Fungsinya menyimpan pengaturan proyek Supabase yang aman untuk aplikasi client (.exe):
    /// hanya menyimpan Project URL dan Publishable Key (kunci publik).
    /// DILARANG menyimpan service_role key atau secret key di sini karena bisa dibongkar dari file .exe.
    /// </summary>
    // [CreateAssetMenu] memunculkan menu klik-kanan Create -> UTSURU -> Authentication -> Supabase Project Config di Unity.
    [CreateAssetMenu(fileName = "SupabaseProjectConfig", menuName = "UTSURU/Authentication/Supabase Project Config")]
    public class SupabaseProjectConfig : ScriptableObject
    {
        [Header("Supabase Project Configuration")]
        [Tooltip("The HTTPS URL of your Supabase project (e.g., https://your-project-ref.supabase.co).")]
        // Kotak penyimpanan ASLI (private, huruf kecil 'p'). Diisi lewat Inspector file SupabaseProjectConfig.asset.
        [SerializeField] private string projectUrl = "";

        [Tooltip("The modern publishable key starting with 'sb_publishable_'. Do NOT use secret or service_role keys.")]
        // Kotak penyimpanan ASLI (private, huruf kecil 'p') untuk kunci publik Supabase (wajib awalan 'sb_publishable_').
        [SerializeField] private string publishableKey = "";

        [Header("Optional Auth Redirect Configuration")]
        [Tooltip("Optional redirect URL passed to Supabase during signup and verification (redirect_to). Leave empty during development to let Supabase use its configured Site URL.")]
        // Kotak penyimpanan ASLI (private, huruf kecil 'e') untuk alamat tujuan setelah user klik link verifikasi email.
        [SerializeField] private string emailRedirectUrl = "";

        // --- PINTU BACA (PUBLIC PROPERTIES) UNTUK SCRIPT LAIN ---
        // Kenapa ada ProjectUrl (P besar) padahal sudah ada projectUrl (p kecil)?
        // Karena projectUrl itu private (terkunci). Script lain membaca lewat ProjectUrl (P besar) yang sudah dibersihkan.
        // Tanda "=>" di bawah ini adalah singkatan dari: { return ...; } ("kalau dibaca, langsung kembalikan nilai kanannya").

        /// <summary>
        /// Pintu baca alamat URL Supabase.
        /// Tanda "=>" artinya: setiap kali script lain memanggil .ProjectUrl, otomatis jalankan fungsi pembersih SanitizeUrl(projectUrl) lalu kembalikan hasilnya.
        /// </summary>
        public string ProjectUrl => SanitizeUrl(projectUrl);

        /// <summary>
        /// Pintu baca Publishable Key.
        /// Tanda "?." artinya: kalau publishableKey TIDAK kosong (null), jalankan .Trim() (buang spasi di awal/akhir).
        /// Tanda "??" artinya: kalau ternyata kosong (null), kembalikan teks kosong ("") supaya program tidak error.
        /// </summary>
        public string PublishableKey => publishableKey?.Trim() ?? string.Empty;

        /// <summary>
        /// Pintu baca Email Redirect URL.
        /// Sama seperti di atas: buang spasi dengan ?.Trim(), dan jika kosong kembalikan teks kosong (?? string.Empty).
        /// </summary>
        public string EmailRedirectUrl => emailRedirectUrl?.Trim() ?? string.Empty;

        /// <summary>
        /// Mengecek apakah Email Redirect URL ada isinya DAN format alamat webnya valid.
        /// Tanda "!" = TIDAK. Jadi "!string.IsNullOrWhiteSpace(...)" = "teksnya TIDAK kosong/spasi saja".
        /// Tanda "&&" = DAN (kedua syarat harus benar).
        /// "out _" artinya: fungsi TryCreate menghasilkan info tambahan, tapi kita buang/abaikan saja dengan garis bawah "_".
        /// </summary>
        public bool HasValidRedirectUrl =>
            !string.IsNullOrWhiteSpace(emailRedirectUrl) &&
            Uri.TryCreate(emailRedirectUrl.Trim(), UriKind.Absolute, out _);

        /// <summary>
        /// Satpam pemeriksa: mengecek apakah isi URL dan API key Supabase sudah benar dan aman sebelum dipakai.
        /// Mengembalikan bool (true = aman/valid, false = ada yang salah).
        /// Kata kunci "out string errorMessage" artinya: selain mengembalikan true/false, fungsi ini juga menitipkan teks alasan error ke variabel errorMessage.
        /// </summary>
        public bool IsValidConfig(out string errorMessage)
        {
            // Awalnya anggap belum ada error (null = kosong).
            errorMessage = null;

            // 1. Cek apakah kotak projectUrl masih kosong atau cuma spasi.
            if (string.IsNullOrWhiteSpace(projectUrl))
            {
                errorMessage = "Project URL is empty. Please enter your Supabase project URL.";
                return false; // Berhenti di sini dan lapor gagal (false).
            }

            // Bersihkan URL dulu pakai fungsi SanitizeUrl di bawah.
            string cleanUrl = SanitizeUrl(projectUrl);
            // Uri.TryCreate mencoba mengubah teks jadi objek alamat web (uriResult).
            // "||" artinya ATAU: kalau gagal jadi alamat web, ATAU protokolnya bukan HTTPS (Uri.UriSchemeHttps), maka tolak!
            if (!Uri.TryCreate(cleanUrl, UriKind.Absolute, out Uri uriResult) || uriResult.Scheme != Uri.UriSchemeHttps)
            {
                errorMessage = "Project URL must be a valid absolute HTTPS URL (e.g., https://your-ref.supabase.co).";
                return false;
            }

            // Cek nama domain (Host): kalau bukan supabase.co, bukan supabase.in, dan tidak mengandung kata "supabase", tolak!
            if (!uriResult.Host.EndsWith("supabase.co", StringComparison.OrdinalIgnoreCase) &&
                !uriResult.Host.EndsWith("supabase.in", StringComparison.OrdinalIgnoreCase) &&
                !uriResult.Host.Contains("supabase"))
            {
                errorMessage = "Project URL host does not appear to be a valid Supabase project domain.";
                return false;
            }

            // 2. Cek apakah kotak publishableKey masih kosong.
            if (string.IsNullOrWhiteSpace(publishableKey))
            {
                errorMessage = "Publishable Key is empty. Please enter your Supabase Publishable Key.";
                return false;
            }

            // Buang spasi berlebih di kiri/kanan key.
            string cleanKey = publishableKey.Trim();

            // 3. PENJAGA KEAMANAN PENTING:
            // Jika key diawali "sb_secret_" ATAU mengandung kata "service_role" (IndexOf >= 0 artinya ketemu),
            // langsung TOLAK karena kunci rahasia server tidak boleh masuk ke build game (.exe)!
            if (cleanKey.StartsWith("sb_secret_", StringComparison.OrdinalIgnoreCase) ||
                cleanKey.IndexOf("service_role", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                errorMessage = "REJECTED: Secret or service_role key detected. Only publishable keys (sb_publishable_...) are allowed in client applications.";
                return false;
            }

            // 4. Pastikan format key wajib diawali "sb_publishable_" (aturan kunci publik Supabase modern).
            if (!cleanKey.StartsWith("sb_publishable_", StringComparison.Ordinal))
            {
                errorMessage = "Publishable Key format invalid. Expected key starting with 'sb_publishable_'.";
                return false;
            }

            // Pastikan panjang key minimal 25 karakter (kalau terlalu pendek berarti tidak valid).
            if (cleanKey.Length < 25)
            {
                errorMessage = "Publishable Key appears too short to be a valid key.";
                return false;
            }

            // 5. Jika emailRedirectUrl diisi (tidak kosong), cek apakah format URI-nya valid.
            if (!string.IsNullOrWhiteSpace(emailRedirectUrl))
            {
                string cleanRedirect = emailRedirectUrl.Trim();
                if (!Uri.TryCreate(cleanRedirect, UriKind.Absolute, out _))
                {
                    errorMessage = "Email Redirect URL must be a valid absolute URI (e.g., https://your-game.com/auth or custom scheme like utsuru://auth-callback).";
                    return false;
                }
            }

            // Jika semua pengecekan dari 1 sampai 5 lolos, kembalikan true (konfigurasi aman & siap pakai).
            return true;
        }

        // Fungsi pembantu (private static) pembersih alamat URL:
        // .Trim() = buang spasi di awal & akhir teks.
        // .TrimEnd('/') = buang tanda garis miring '/' di paling ujung URL (misal "https://abc.supabase.co/" jadi "https://abc.supabase.co").
        private static string SanitizeUrl(string rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl)) return string.Empty;
            return rawUrl.Trim().TrimEnd('/');
        }

        // Blok #if UNITY_EDITOR ... #endif artinya kode di dalamnya HANYA aktif di Unity Editor dan otomatis dibuang saat build .exe.
#if UNITY_EDITOR
        // OnValidate() dipanggil otomatis oleh Unity setiap kali kamu mengetik/mengubah nilai di Inspector.
        private void OnValidate()
        {
            // Cek validasi dini hanya jika salah satu field sudah mulai diisi.
            if (!string.IsNullOrEmpty(projectUrl) || !string.IsNullOrEmpty(publishableKey))
            {
                // Panggil IsValidConfig: kalau false (!), tampilkan peringatan kuning (LogWarning) di Console Editor.
                if (!IsValidConfig(out string error))
                {
                    // Tanda $"..." (string interpolation) = menyisipkan isi variabel {name} dan {error} langsung ke dalam teks.
                    Debug.LogWarning($"[SupabaseProjectConfig] Configuration warning in '{name}': {error}", this);
                }
            }
        }
#endif
    }
}
