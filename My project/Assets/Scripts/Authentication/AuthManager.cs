using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Utsuru.Authentication.Configuration;
using Utsuru.Authentication.Models;
using Utsuru.Authentication.Networking;

namespace Utsuru.Authentication
{
    /// <summary>
    /// Otak pengelola operasi Autentikasi Supabase di UTSURU.
    /// Mengatur Login, Sign Up, Kirim Ulang Verifikasi Email, dan Reset Password via HTTPS REST API.
    /// Bersifat offline-first (tidak melakukan request otomatis saat game menyala atau polling di latar belakang).
    /// </summary>
    [AddComponentMenu("UTSURU/Authentication/Auth Manager")]
    public class AuthManager : MonoBehaviour
    {
        // Singleton: hanya ada satu AuthManager aktif yang bertahan lintas scene.
        public static AuthManager Instance { get; private set; }

        [Header("Configuration")]
        [Tooltip("ScriptableObject containing the Supabase Project URL and Publishable Key.")]
        [SerializeField] private SupabaseProjectConfig projectConfig;

        [Header("Diagnostics")]
        [Tooltip("Enable sanitized debug logs in console.")]
        [SerializeField] private bool enableDebugLogging = true;

        private SupabaseAuthRestClient restClient;
        private string lastRegisteredEmail = string.Empty;
        private string lastRecoveryEmail = string.Empty;
        private AuthSession currentSession;

        // Pintu baca (read-only properties) memakai tanda "=>" untuk langsung mengembalikan nilai variabel private di atas.
        /// <summary>
        /// Menyimpan alamat email terakhir yang didaftarkan atau dipakai login di sesi ini.
        /// </summary>
        public string LastRegisteredEmail => lastRegisteredEmail;

        /// <summary>
        /// Menyimpan alamat email terakhir yang meminta kode reset password.
        /// </summary>
        public string LastRecoveryEmail => lastRecoveryEmail;

        /// <summary>
        /// Mengambil sesi autentikasi aktif yang berada di RAM saat ini.
        /// </summary>
        public AuthSession CurrentSession => currentSession;

        /// <summary>
        /// Akses global ke sesi aktif di RAM lintas scene.
        /// </summary>
        public static AuthSession ActiveSession { get; private set; }

        /// <summary>
        /// Bernilai true jika currentSession TIDAK kosong (!= null) DAN belum kedaluwarsa (!currentSession.IsExpired).
        /// </summary>
        public bool IsAuthenticated => currentSession != null && !currentSession.IsExpired;

        /// <summary>
        /// Mengosongkan sesi autentikasi aktif yang tersimpan di RAM.
        /// </summary>
        public void ClearSession()
        {
            currentSession = null;
            ActiveSession = null;
            LogDebug("In-memory authentication session cleared.");
        }

        public SupabaseProjectConfig ProjectConfig
        {
            get => projectConfig;
            set
            {
                projectConfig = value;
                restClient = null; // Paksa buat ulang restClient pada panggilan berikutnya
            }
        }

        /// <summary>
        /// Memastikan selalu ada satu objek AuthManager mandiri (di luar Canvas UI) pada scene.
        /// </summary>
        public static AuthManager EnsureInstance()
        {
            if (Instance == null)
            {
                var existing = FindFirstObjectByType<AuthManager>();
                if (existing != null && existing.GetComponent<Canvas>() == null && existing.GetComponentInParent<Canvas>() == null)
                {
                    Instance = existing;
                }
                else
                {
                    // Jika belum ada di scene, buat GameObject baru bernama "AuthManager".
                    GameObject go = new GameObject("AuthManager");
                    Instance = go.AddComponent<AuthManager>();
                }
            }
            return Instance;
        }

        private void Awake()
        {
            if (Instance == null)
            {
                // Pengaman: jika AuthManager terpasang di dalam Canvas, pindahkan ke GameObject mandiri agar DontDestroyOnLoad tidak ikut membawa Canvas.
                if (GetComponent<Canvas>() != null || GetComponentInParent<Canvas>() != null)
                {
                    Debug.LogWarning("[AuthManager] AuthManager should not live on a Canvas; creating a standalone AuthManager object instead.", this);
                    GameObject standalone = new GameObject("AuthManager");
                    AuthManager mgr = standalone.AddComponent<AuthManager>();
                    if (mgr.projectConfig == null && projectConfig != null)
                    {
                        mgr.projectConfig = projectConfig;
                        mgr.EnsureInitialized();
                    }
                    Destroy(this);
                    return;
                }

                Instance = this;
                if (transform.parent != null)
                {
                    transform.SetParent(null);
                }
                DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                if (GetComponent<Canvas>() != null || GetComponentInParent<Canvas>() != null)
                {
                    Destroy(this);
                }
                else
                {
                    Destroy(gameObject);
                }
                return;
            }

            EnsureInitialized();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Memastikan aset konfigurasi SupabaseProjectConfig dan kurir HTTP (restClient) siap digunakan.
        /// </summary>
        public void EnsureInitialized()
        {
            // Jika kurir HTTP sudah siap, langsung keluar.
            if (restClient != null) return;

            // Jika projectConfig belum dipasang di Inspector, muat otomatis dari folder proyek atau Resources (.exe).
            if (projectConfig == null)
            {
                // Jalur khusus saat masih dijalankan di Unity Editor.
#if UNITY_EDITOR
                projectConfig = UnityEditor.AssetDatabase.LoadAssetAtPath<SupabaseProjectConfig>(
                    "Assets/Settings/Authentication/SupabaseProjectConfig.asset");
#endif
                // Jalur utama di build .exe: mengambil aset dari folder Assets/Resources/SupabaseProjectConfig.asset.
                if (projectConfig == null)
                {
                    projectConfig = Resources.Load<SupabaseProjectConfig>("SupabaseProjectConfig");
                }
            }

            // Jika konfigurasi ditemukan, buat kurir HTTP-nya.
            if (projectConfig != null)
            {
                restClient = new SupabaseAuthRestClient(projectConfig, enableDebugLogging);
            }
            else
            {
                Debug.LogWarning("[AuthManager] SupabaseProjectConfig is not assigned. Please assign it in the Inspector.");
            }
        }

        /// <summary>
        /// Melakukan Login akun yang sudah terdaftar menggunakan Supabase Password Grant
        /// (POST /auth/v1/token?grant_type=password).
        /// Wajib sudah verifikasi email; akun yang belum konfirmasi email akan ditolak.
        /// </summary>
        public async Task<AuthResult> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
        {
            // Pastikan projectConfig dan restClient sudah dimuat sebelum dipakai.
            EnsureInitialized();

            // Rapikan spasi di awal/akhir email (.Trim()), dan amankan jika null memakai "?? string.Empty".
            string cleanEmail = (email ?? string.Empty).Trim();
            string rawPassword = password ?? string.Empty;

            // 1. Validasi lokal sebelum membuang kuota internet ke server:
            // Jika email kosong, langsung berhenti dan kembalikan AuthResult.Failure (kode 400).
            if (string.IsNullOrEmpty(cleanEmail))
            {
                return AuthResult.Failure(400, "Please enter your email address.", "empty_email");
            }

            // Jika format email tidak cocok Regex (!IsValidEmail), langsung berhenti.
            if (!IsValidEmail(cleanEmail))
            {
                return AuthResult.Failure(400, "Please enter a valid email address.", "invalid_email_format");
            }

            // Jika password kosong, langsung berhenti.
            if (string.IsNullOrEmpty(rawPassword))
            {
                return AuthResult.Failure(400, "Please enter your password.", "empty_password");
            }

            // Pastikan kurir HTTP (restClient) dan konfigurasi (projectConfig) tidak null.
            if (restClient == null || projectConfig == null)
            {
                return AuthResult.Failure(0, "Authentication client is not initialized. Please verify configuration.", "client_uninitialized");
            }

            // Pastikan URL & Publishable Key di projectConfig sah (bukan kunci secret).
            if (!projectConfig.IsValidConfig(out string configError))
            {
                return AuthResult.Failure(0, $"Configuration error: {configError}", "config_error");
            }

            LogDebug($"Attempting login for email: {cleanEmail}...");

            // Bungkus email & password ke objek LoginRequest agar siap diubah ke JSON.
            var requestPayload = new LoginRequest
            {
                Email = cleanEmail,
                Password = rawPassword
            };

            // 2. Kirim request POST ke "/auth/v1/token?grant_type=password" lewat restClient.
            // "<LoginRequest, SupabaseLoginResponse>" artinya: kirim format LoginRequest, dan ubah balasannya jadi SupabaseLoginResponse.
            // "await" = tunggu balasannya sampai datang tanpa membuat game freeze.
            var response = await restClient.SendPostAsync<LoginRequest, SupabaseLoginResponse>(
                "/auth/v1/token?grant_type=password",
                requestPayload,
                cancellationToken);

            // Jika server membalas sukses (HTTP 2xx) DAN datanya ada (!= null):
            if (response.IsSuccess && response.Data != null)
            {
                var data = response.Data;
                // Pengaman: pastikan objek User dan AccessToken benar-benar ada di balasan server.
                if (data.User == null || string.IsNullOrEmpty(data.AccessToken))
                {
                    LogWarning("Login response succeeded but user payload or access token is missing.");
                    return AuthResult.Failure(response.StatusCode, "Invalid authentication response received from server.", "invalid_payload");
                }

                // Cek wajib: apakah email akun ini sudah diverifikasi oleh user? Jika belum (!data.User.IsEmailConfirmed), tolak login!
                if (!data.User.IsEmailConfirmed)
                {
                    LogWarning($"Login rejected for user UUID {data.User.Id}: email is not confirmed.");
                    return AuthResult.Failure(400, "Please verify your email address before logging in.", "email_not_confirmed");
                }

                // 3. Jika lolos semua pengecekan, buat objek AuthSession baru di RAM berisi token & info user.
                var session = new AuthSession(
                    userId: data.User.Id,
                    email: data.User.Email,
                    username: data.User.GetUsername(),
                    accessToken: data.AccessToken,
                    refreshToken: data.RefreshToken,
                    expiresIn: data.ExpiresIn,
                    tokenType: data.TokenType,
                    authenticatedAt: DateTime.UtcNow
                );

                // Simpan sesi aktif ke variabel AuthManager (currentSession & ActiveSession) dan ingat email terakhir.
                currentSession = session;
                ActiveSession = session;
                lastRegisteredEmail = data.User.Email;

                LogDebug($"Login successful for user UUID {data.User.Id} ({data.User.Email}). Runtime session established in memory.");
                // Kembalikan AuthResult.Success berisi data user dan session aktif.
                return AuthResult.Success(data.User, session, false);
            }

            // 4. Penanganan jika server menolak login:
            string errorCode = response.ErrorCode;
            string rawError = response.ErrorMessage ?? string.Empty;

            // Kasus A: Email belum dikonfirmasi.
            if (errorCode == "email_not_confirmed" || rawError.IndexOf("Email not confirmed", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                LogWarning($"Login rejected: Email not confirmed for {cleanEmail}.");
                return AuthResult.Failure(response.StatusCode, "Please verify your email address before logging in.", "email_not_confirmed");
            }

            // Kasus B: Email/password salah (atau HTTP 400 umum) -> pakai pesan netral agar orang luar tidak bisa menebak email terdaftar.
            if (errorCode == "invalid_credentials" || rawError.IndexOf("Invalid login credentials", StringComparison.OrdinalIgnoreCase) >= 0 || response.StatusCode == 400)
            {
                return AuthResult.Failure(response.StatusCode, "Email or password is incorrect.", "invalid_credentials");
            }

            // Kasus C: Terlalu sering mencoba login (HTTP 429 Too Many Requests).
            if (response.StatusCode == 429 || rawError.IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return AuthResult.Failure(429, "Too many login attempts. Please wait a moment and try again.", "rate_limited");
            }

            // Kasus D: Offline atau timeout (status code 0).
            if (response.StatusCode == 0 || errorCode == "network_error" || errorCode == "timeout")
            {
                return AuthResult.Failure(0, "Unable to connect. Check your internet connection.", "network_error");
            }

            // Kasus E: Error lainnya -> rapikan pesannya lewat CleanErrorMessage.
            string safeError = CleanErrorMessage(rawError, response.StatusCode);
            return AuthResult.Failure(response.StatusCode, safeError, errorCode);
        }

        /// <summary>
        /// Mendaftarkan akun pengguna baru ke Supabase Auth (POST /auth/v1/signup).
        /// Jika username dikosongkan, otomatis diambil dari bagian sebelum '@' pada email.
        /// </summary>
        public async Task<AuthResult> SignUpAsync(string email, string password, string username = null, CancellationToken cancellationToken = default)
        {
            EnsureInitialized();

            // 1. Validasi lokal sebelum mengirim ke internet:
            if (string.IsNullOrWhiteSpace(email) || !IsValidEmail(email.Trim()))
            {
                return AuthResult.Failure(400, "Please enter a valid email address.", "invalid_email");
            }

            string cleanEmail = email.Trim();

            if (string.IsNullOrEmpty(password))
            {
                return AuthResult.Failure(400, "Please enter a password.", "empty_password");
            }

            // Batas minimal panjang password adalah 6 karakter.
            if (password.Length < 6)
            {
                return AuthResult.Failure(400, "Password must be at least 6 characters long.", "password_too_short");
            }

            // Jika username diisi, rapikan spasinya (.Trim());
            // jika kosong, pecah email di tanda '@' (Split('@')) lalu ambil bagian kirinya ([0]) sebagai username default.
            string cleanUsername = !string.IsNullOrWhiteSpace(username)
                ? username.Trim()
                : (cleanEmail.Contains("@") ? cleanEmail.Split('@')[0] : "Player");

            // Jika user memang mengisi username tapi panjangnya kurang dari 3 huruf, tolak.
            if (!string.IsNullOrWhiteSpace(username) && cleanUsername.Length < 3)
            {
                return AuthResult.Failure(400, "Username must be at least 3 characters long.", "username_too_short");
            }

            if (restClient == null || projectConfig == null)
            {
                return AuthResult.Failure(0, "Authentication client is not initialized. Please verify configuration.", "client_uninitialized");
            }

            if (!projectConfig.IsValidConfig(out string configError))
            {
                return AuthResult.Failure(0, $"Configuration error: {configError}", "config_error");
            }

            // 2. Susun alamat endpoint signup; jika EmailRedirectUrl diatur, tempelkan sebagai parameter "?redirect_to=..." yang aman untuk URL (EscapeDataString).
            string endpoint = "/auth/v1/signup";
            if (projectConfig.HasValidRedirectUrl)
            {
                endpoint += $"?redirect_to={Uri.EscapeDataString(projectConfig.EmailRedirectUrl)}";
                LogDebug($"Using custom email confirmation redirect: {projectConfig.EmailRedirectUrl}");
            }
            else
            {
                LogDebug("No custom redirect URL configured. Supabase will use default Site URL.");
            }

            // 3. Bungkus email, password, dan username ke objek SignUpRequest.
            var requestPayload = new SignUpRequest
            {
                Email = cleanEmail,
                Password = password,
                Data = new SignUpData
                {
                    Username = cleanUsername
                }
            };

            LogDebug($"Submitting registration request for user: '{cleanUsername}' ({cleanEmail})...");

            // 4. Kirim request POST ke Supabase dan tunggu hasilnya.
            var response = await restClient.SendPostAsync<SignUpRequest, SignUpResponse>(endpoint, requestPayload, cancellationToken);

            if (response.IsSuccess)
            {
                var signUpData = response.Data;
                var user = signUpData?.ResolvedUser;

                // Deteksi akun ganda: demi keamanan, jika email sudah terdaftar Supabase tetap membalas HTTP 200
                // tetapi daftar Identities-nya kosong (Count == 0). Kondisi ini dianggap gagal mendaftar.
                if (user != null && user.Identities != null && user.Identities.Count == 0)
                {
                    LogWarning("Registration returned user with empty identities (email already registered).");
                    return AuthResult.Failure(400, "An account with this email already exists. Please log in or use forgot password.", "user_already_exists");
                }

                // Simpan email ini supaya bisa dipakai ulang di layar EmailSentPanel (fitur Resend Verification).
                lastRegisteredEmail = cleanEmail;

                bool confirmationRequired = signUpData == null || signUpData.IsConfirmationRequired;

                if (confirmationRequired)
                {
                    LogDebug("Registration successful. Email confirmation is required.");
                    return AuthResult.Success(user, emailConfirmationRequired: true);
                }
                else
                {
                    LogDebug("Registration successful. Account active immediately (no confirmation required).");
                    return AuthResult.Success(user, emailConfirmationRequired: false);
                }
            }

            // 5. Jika server membalas gagal, rapikan pesan errornya lalu kembalikan ke UI.
            string safeError = CleanErrorMessage(response.ErrorMessage, response.StatusCode);
            LogWarning($"Registration failed (HTTP {response.StatusCode}): {safeError}");
            return AuthResult.Failure(response.StatusCode, safeError, response.ErrorCode);
        }

        /// <summary>
        /// Mengirim ulang email verifikasi pendaftaran via Supabase Auth (POST /auth/v1/resend).
        /// </summary>
        public async Task<AuthResult> ResendVerificationEmailAsync(string email = null, CancellationToken cancellationToken = default)
        {
            EnsureInitialized();

            // Pakai email dari parameter; jika kosong, pakai email terakhir yang didaftarkan (lastRegisteredEmail).
            string targetEmail = !string.IsNullOrWhiteSpace(email) ? email.Trim() : lastRegisteredEmail;

            if (string.IsNullOrWhiteSpace(targetEmail) || !IsValidEmail(targetEmail))
            {
                return AuthResult.Failure(400, "No valid email address found to resend verification link.", "invalid_email");
            }

            if (restClient == null || projectConfig == null)
            {
                return AuthResult.Failure(0, "Authentication client is not initialized.", "client_uninitialized");
            }

            // Susun endpoint /auth/v1/resend (+ ?redirect_to=... bila diatur).
            string endpoint = "/auth/v1/resend";
            if (projectConfig.HasValidRedirectUrl)
            {
                endpoint += $"?redirect_to={Uri.EscapeDataString(projectConfig.EmailRedirectUrl)}";
            }

            // Bungkus jenis "signup" dan alamat email target ke ResendVerificationRequest.
            var requestPayload = new ResendVerificationRequest
            {
                Type = "signup",
                Email = targetEmail
            };

            LogDebug("Sending resend verification request...");

            // Kirim POST ke Supabase dan tunggu balasannya.
            var response = await restClient.SendPostAsync(endpoint, requestPayload, cancellationToken);

            // Jika sukses, simpan targetEmail di lastRegisteredEmail dan laporkan AuthResult.Success.
            if (response.IsSuccess)
            {
                lastRegisteredEmail = targetEmail;
                LogDebug("Verification email resent successfully.");
                return AuthResult.Success(null, emailConfirmationRequired: true);
            }

            // Jika gagal, rapikan pesan errornya lalu kembalikan AuthResult.Failure.
            string safeError = CleanErrorMessage(response.ErrorMessage, response.StatusCode);
            LogWarning($"Resend verification failed (HTTP {response.StatusCode}): {safeError}");
            return AuthResult.Failure(response.StatusCode, safeError, response.ErrorCode);
        }

        /// <summary>
        /// Mengirim permintaan kode reset password ke email pemain via Supabase Auth (POST /auth/v1/recover).
        /// </summary>
        public async Task<AuthResult> SendPasswordResetEmailAsync(string email, CancellationToken cancellationToken = default)
        {
            EnsureInitialized();

            if (string.IsNullOrWhiteSpace(email) || !IsValidEmail(email.Trim()))
            {
                return AuthResult.Failure(400, "Please enter a valid email address.", "invalid_email");
            }

            string cleanEmail = email.Trim();

            if (restClient == null || projectConfig == null)
            {
                return AuthResult.Failure(0, "Authentication client is not initialized.", "client_uninitialized");
            }

            string endpoint = "/auth/v1/recover";
            if (projectConfig.HasValidRedirectUrl)
            {
                endpoint += $"?redirect_to={Uri.EscapeDataString(projectConfig.EmailRedirectUrl)}";
            }

            var requestPayload = new PasswordRecoveryRequest
            {
                Email = cleanEmail
            };

            LogDebug($"Sending password recovery request for {cleanEmail}...");

            var response = await restClient.SendPostAsync(endpoint, requestPayload, cancellationToken);

            if (response.IsSuccess)
            {
                // Simpan email ini di lastRecoveryEmail agar tidak perlu mengetik ulang saat mengisi kode OTP.
                lastRecoveryEmail = cleanEmail;
                LogDebug("Password recovery request dispatched successfully.");
                return AuthResult.Success(null, emailConfirmationRequired: false);
            }

            if (response.StatusCode == 429)
            {
                return AuthResult.Failure(429, "Too many recovery attempts. Please wait a moment before trying again.", "rate_limited");
            }

            if (response.StatusCode == 0 || response.ErrorCode == "network_error" || response.ErrorCode == "timeout")
            {
                return AuthResult.Failure(0, "Unable to connect. Check your internet connection.", "network_error");
            }

            string safeError = CleanErrorMessage(response.ErrorMessage, response.StatusCode);
            LogWarning($"Password recovery failed (HTTP {response.StatusCode}): {safeError}");
            return AuthResult.Failure(response.StatusCode, safeError, response.ErrorCode);
        }

        /// <summary>
        /// Proses 2 tahap untuk mengganti password dengan kode OTP:
        /// Tahap 1: Verifikasi kode OTP (POST /auth/v1/verify) untuk mendapatkan token sementara.
        /// Tahap 2: Simpan password baru memakai token sementara tersebut (PUT /auth/v1/user).
        /// </summary>
        public async Task<AuthResult> ResetPasswordWithCodeAsync(string email, string code, string newPassword, CancellationToken cancellationToken = default)
        {
            EnsureInitialized();

            // 1. Validasi email, kode OTP, dan panjang password baru (minimal 6 karakter).
            string targetEmail = !string.IsNullOrWhiteSpace(email) ? email.Trim() : lastRecoveryEmail;
            if (string.IsNullOrWhiteSpace(targetEmail) || !IsValidEmail(targetEmail))
            {
                return AuthResult.Failure(400, "No valid email address found for password reset.", "invalid_email");
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                return AuthResult.Failure(400, "Please enter your reset code.", "empty_code");
            }

            string cleanCode = code.Trim();

            if (string.IsNullOrEmpty(newPassword))
            {
                return AuthResult.Failure(400, "Please enter a new password.", "empty_password");
            }

            if (newPassword.Length < 6)
            {
                return AuthResult.Failure(400, "Password must be at least 6 characters long.", "password_too_short");
            }

            if (restClient == null || projectConfig == null)
            {
                return AuthResult.Failure(0, "Authentication client is not initialized.", "client_uninitialized");
            }

            LogDebug($"Verifying recovery code for {targetEmail}...");

            // Tahap 1: Kirim email + kode OTP ke /auth/v1/verify untuk ditukar menjadi access token sementara.
            var verifyPayload = new VerifyOtpRequest
            {
                Type = "recovery",
                Email = targetEmail,
                Token = cleanCode
            };

            var verifyResponse = await restClient.SendPostAsync<VerifyOtpRequest, SupabaseLoginResponse>(
                "/auth/v1/verify",
                verifyPayload,
                cancellationToken);

            // Jika kode salah/kedaluwarsa atau gagal jaringan, hentikan dan kembalikan error.
            if (!verifyResponse.IsSuccess || verifyResponse.Data == null || string.IsNullOrEmpty(verifyResponse.Data.AccessToken))
            {
                string rawError = verifyResponse.ErrorMessage ?? string.Empty;
                LogWarning($"Verify OTP failed (HTTP {verifyResponse.StatusCode}): {rawError}");

                if (verifyResponse.StatusCode == 429)
                {
                    return AuthResult.Failure(429, "Too many attempts. Please wait a moment and try again.", "rate_limited");
                }

                if (verifyResponse.StatusCode == 0)
                {
                    return AuthResult.Failure(0, "Unable to connect. Check your internet connection.", "network_error");
                }

                return AuthResult.Failure(verifyResponse.StatusCode, "Invalid or expired reset code. Please check your email or request a new code.", "invalid_reset_code");
            }

            string tempAccessToken = verifyResponse.Data.AccessToken;
            LogDebug("Recovery token verified successfully. Updating password...");

            // Tahap 2: Kirim password baru ke PUT /auth/v1/user sambil membawa tempAccessToken sebagai izin Bearer.
            var updatePayload = new UpdateUserPasswordRequest
            {
                Password = newPassword
            };

            var updateResponse = await restClient.SendPutAsync<UpdateUserPasswordRequest, SupabaseUser>(
                "/auth/v1/user",
                updatePayload,
                tempAccessToken,
                cancellationToken);

            if (updateResponse.IsSuccess && updateResponse.Data != null)
            {
                LogDebug("Password updated successfully via Supabase Auth.");
                return AuthResult.Success(updateResponse.Data, emailConfirmationRequired: false);
            }

            string updateError = CleanErrorMessage(updateResponse.ErrorMessage, updateResponse.StatusCode);
            LogWarning($"Password update failed (HTTP {updateResponse.StatusCode}): {updateError}");
            return AuthResult.Failure(updateResponse.StatusCode, updateError, updateResponse.ErrorCode);
        }

        // Mengecek format dasar alamat email (harus ada nama, tanda '@', dan domain bertitik) memakai Regex.
        private static bool IsValidEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return false;
            // Pola @"^[^@\s]+@[^@\s]+\.[^@\s]+$" artinya: [teks tanpa @/spasi] + '@' + [teks] + '.' + [teks].
            return Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$");
        }

        // Menerjemahkan pesan error teknis dari server menjadi pesan yang ramah bagi pemain.
        private static string CleanErrorMessage(string rawMessage, int statusCode)
        {
            // Jika server tidak mengirim pesan teks sama sekali, tampilkan kode HTTP-nya saja.
            if (string.IsNullOrWhiteSpace(rawMessage))
            {
                return $"Request failed (HTTP {statusCode}).";
            }

            // IndexOf(..., OrdinalIgnoreCase) >= 0 artinya: mencari potongan kata tanpa peduli huruf besar/kecil; jika >= 0 berarti KETEMU.
            if (rawMessage.IndexOf("user already registered", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawMessage.IndexOf("user_already_exists", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "An account with this email already exists. Please log in or use forgot password.";
            }

            // HTTP 429 artinya user terlalu sering mengirim request dalam waktu singkat (kena batas rate limit Supabase).
            if (statusCode == 429 || rawMessage.IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawMessage.IndexOf("once every", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Too many requests. Please wait a minute before requesting another verification email.";
            }

            // Jika server menolak karena password kurang dari 6 karakter.
            if (rawMessage.IndexOf("Password should be at least", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Password must be at least 6 characters long.";
            }

            // Jika bukan kasus khusus di atas, kembalikan pesan aslinya.
            return rawMessage;
        }

        private void LogDebug(string message)
        {
            if (enableDebugLogging)
            {
                Debug.Log($"[AuthManager] {message}");
            }
        }

        private void LogWarning(string message)
        {
            Debug.LogWarning($"[AuthManager] {message}");
        }
    }
}
