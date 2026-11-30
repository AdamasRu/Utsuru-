using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Utsuru.Authentication.Models
{
    // File ini berisi cetakan objek (DTO = Data Transfer Object) untuk mengubah data C# <-> teks JSON saat berkomunikasi dengan Supabase.
    // Keterangan sintaks yang berulang di seluruh file ini:
    // - [JsonObject] = menandai class ini sebagai objek JSON.
    // - [JsonProperty("nama_di_json")] = mencocokkan nama properti C# (PascalCase) dengan nama field JSON Supabase (snake_case).
    // - "{ get; set; }" = properti standar yang nilainya boleh dibaca (get) dan diisi (set) secara otomatis.
    // - "NullValueHandling = NullValueHandling.Ignore" = kalau nilainya null (kosong), jangan ikutsertakan ke dalam JSON.

    /// <summary>
    /// Format data yang dikirim saat mendaftar akun baru (POST /auth/v1/signup).
    /// </summary>
    [JsonObject]
    public class SignUpRequest
    {
        [JsonProperty("email")]
        public string Email { get; set; }

        [JsonProperty("password")]
        public string Password { get; set; }

        [JsonProperty("data", NullValueHandling = NullValueHandling.Ignore)]
        public SignUpData Data { get; set; }
    }

    /// <summary>
    /// Metadata tambahan pengguna yang disimpan di dalam user_metadata Supabase (berisi username).
    /// </summary>
    [JsonObject]
    public class SignUpData
    {
        [JsonProperty("username")]
        public string Username { get; set; }
    }

    /// <summary>
    /// Format balasan dari Supabase saat daftar akun baru (POST /auth/v1/signup).
    /// Mewarisi SupabaseUser (: SupabaseUser) agar langsung memiliki properti id, email, dll.
    /// </summary>
    [JsonObject]
    public class SignUpResponse : SupabaseUser
    {
        [JsonProperty("access_token")]
        public string AccessToken { get; set; }

        [JsonProperty("token_type")]
        public string TokenType { get; set; }

        [JsonProperty("expires_in")]
        public int ExpiresIn { get; set; }

        [JsonProperty("refresh_token")]
        public string RefreshToken { get; set; }

        [JsonProperty("user")]
        public SupabaseUser NestedUser { get; set; }

        /// <summary>
        /// Mengambil objek user yang benar, baik yang berada di dalam 'user' maupun langsung di root JSON.
        /// Tanda "=>" artinya: kalau dibaca, langsung kembalikan NestedUser;
        /// Tanda "??" artinya: kalau NestedUser kosong (null), pakai "this" (objek SignUpResponse ini sendiri).
        /// </summary>
        public SupabaseUser ResolvedUser => NestedUser ?? this;

        /// <summary>
        /// Bernilai true jika pemain masih wajib verifikasi email (AccessToken masih kosong).
        /// Tanda "=>" mengembalikan hasil pengecekan string.IsNullOrEmpty(AccessToken).
        /// </summary>
        public bool IsConfirmationRequired => string.IsNullOrEmpty(AccessToken);
    }

    /// <summary>
    /// Format data yang dikirim untuk kirim ulang email verifikasi (POST /auth/v1/resend).
    /// </summary>
    [JsonObject]
    public class ResendVerificationRequest
    {
        [JsonProperty("type")]
        public string Type { get; set; } = "signup";

        [JsonProperty("email")]
        public string Email { get; set; }
    }

    /// <summary>
    /// Format data yang dikirim saat meminta kode reset password (POST /auth/v1/recover).
    /// </summary>
    [JsonObject]
    public class PasswordRecoveryRequest
    {
        [JsonProperty("email")]
        public string Email { get; set; }
    }

    /// <summary>
    /// Format data yang dikirim untuk memverifikasi kode OTP reset password (POST /auth/v1/verify).
    /// </summary>
    [JsonObject]
    public class VerifyOtpRequest
    {
        [JsonProperty("type")]
        public string Type { get; set; } = "recovery";

        [JsonProperty("email")]
        public string Email { get; set; }

        [JsonProperty("token")]
        public string Token { get; set; }
    }

    /// <summary>
    /// Format data yang dikirim saat menyimpan password baru (PUT /auth/v1/user).
    /// </summary>
    [JsonObject]
    public class UpdateUserPasswordRequest
    {
        [JsonProperty("password")]
        public string Password { get; set; }
    }

    /// <summary>
    /// Format data yang dikirim saat login memakai email dan password (POST /auth/v1/token?grant_type=password).
    /// </summary>
    [JsonObject]
    public class LoginRequest
    {
        [JsonProperty("email")]
        public string Email { get; set; }

        [JsonProperty("password")]
        public string Password { get; set; }
    }

    /// <summary>
    /// Format balasan dari Supabase ketika Login (atau Verifikasi OTP) berhasil.
    /// Berisi JWT access_token, refresh_token, masa berlaku token, dan data user.
    /// </summary>
    [JsonObject]
    public class SupabaseLoginResponse
    {
        [JsonProperty("access_token")]
        public string AccessToken { get; set; }

        [JsonProperty("token_type")]
        public string TokenType { get; set; }

        [JsonProperty("expires_in")]
        public int ExpiresIn { get; set; }

        [JsonProperty("expires_at")]
        public long ExpiresAt { get; set; }

        [JsonProperty("refresh_token")]
        public string RefreshToken { get; set; }

        [JsonProperty("user")]
        public SupabaseUser User { get; set; }
    }

    /// <summary>
    /// Representasi data user yang dikembalikan oleh Supabase Auth.
    /// </summary>
    [JsonObject]
    public class SupabaseUser
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("aud")]
        public string Aud { get; set; }

        [JsonProperty("role")]
        public string Role { get; set; }

        [JsonProperty("email")]
        public string Email { get; set; }

        [JsonProperty("email_confirmed_at")]
        public string EmailConfirmedAt { get; set; }

        [JsonProperty("confirmed_at")]
        public string ConfirmedAt { get; set; }

        [JsonProperty("last_sign_in_at")]
        public string LastSignInAt { get; set; }

        [JsonProperty("user_metadata")]
        public Dictionary<string, object> UserMetadata { get; set; }

        [JsonProperty("identities")]
        public List<SupabaseUserIdentity> Identities { get; set; }

        [JsonProperty("created_at")]
        public string CreatedAt { get; set; }

        [JsonProperty("updated_at")]
        public string UpdatedAt { get; set; }

        [JsonProperty("is_anonymous")]
        public bool IsAnonymous { get; set; }

        /// <summary>
        /// Mengambil nama username dari dalam kamus user_metadata jika tersedia.
        /// TryGetValue("username", out object val) = coba cari kunci "username"; kalau ketemu, titip hasilnya ke variabel val.
        /// </summary>
        public string GetUsername()
        {
            if (UserMetadata != null && UserMetadata.TryGetValue("username", out object val) && val != null)
            {
                return val.ToString();
            }
            return string.Empty;
        }

        /// <summary>
        /// Mengecek apakah email akun ini sudah diverifikasi.
        /// Tanda "=>" mengembalikan true jika EmailConfirmedAt TIDAK kosong (!) ATAU (||) ConfirmedAt TIDAK kosong (!).
        /// </summary>
        public bool IsEmailConfirmed => !string.IsNullOrEmpty(EmailConfirmedAt) || !string.IsNullOrEmpty(ConfirmedAt);
    }

    /// <summary>
    /// Data identitas login tertaut milik akun Supabase (dipakai untuk mendeteksi akun ganda saat Sign Up).
    /// </summary>
    [JsonObject]
    public class SupabaseUserIdentity
    {
        [JsonProperty("identity_id")]
        public string IdentityId { get; set; }

        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("user_id")]
        public string UserId { get; set; }

        [JsonProperty("provider")]
        public string Provider { get; set; }

        [JsonProperty("created_at")]
        public string CreatedAt { get; set; }

        [JsonProperty("last_sign_in_at")]
        public string LastSignInAt { get; set; }
    }

    /// <summary>
    /// Model sesi autentikasi aktif yang disimpan di RAM (bersifat read-only setelah dibuat).
    /// Menimpa (override) ToString() agar token rahasia tidak pernah ikut tercetak ke log console.
    /// </summary>
    public class AuthSession
    {
        // Properti cuma punya 'get' (tanpa 'set'): nilainya terkunci aman setelah objek dibuat (Enkapsulasi).
        public string UserId { get; }
        public string Email { get; }
        public string Username { get; }
        public string AccessToken { get; }
        public string RefreshToken { get; }
        public int ExpiresIn { get; }
        public string TokenType { get; }
        public DateTime AuthenticatedAt { get; }

        // Constructor utama: fungsi khusus yang otomatis jalan saat menulis "new AuthSession(...)".
        // Tanda "??" artinya: kalau parameter yang dikirim kosong (null), ganti dengan nilai cadangan di kanannya.
        public AuthSession(string userId, string email, string username, string accessToken, string refreshToken, int expiresIn, string tokenType, DateTime authenticatedAt)
        {
            UserId = userId ?? string.Empty;
            Email = email ?? string.Empty;
            Username = username ?? string.Empty;
            AccessToken = accessToken ?? string.Empty;
            RefreshToken = refreshToken ?? string.Empty;
            ExpiresIn = expiresIn;
            TokenType = tokenType ?? "bearer";
            AuthenticatedAt = authenticatedAt;
        }

        // Constructor overload (Polymorphism): versi tanpa parameter username.
        // ": this(...)" artinya meneruskan langsung ke constructor utama di atas dengan username diisi string kosong.
        public AuthSession(string userId, string email, string accessToken, string refreshToken, int expiresIn, string tokenType, DateTime authenticatedAt)
            : this(userId, email, string.Empty, accessToken, refreshToken, expiresIn, tokenType, authenticatedAt)
        {
        }

        /// <summary>
        /// Mengecek apakah access token di RAM saat ini sudah kedaluwarsa.
        /// Tanda "=>" langsung membandingkan waktu UTC sekarang dengan waktu login + masa berlaku (ExpiresIn detik).
        /// </summary>
        public bool IsExpired => DateTime.UtcNow >= AuthenticatedAt.AddSeconds(ExpiresIn);

        /// <summary>
        /// Menghitung waktu kedaluwarsa token dalam zona waktu UTC (tanda "=>" = langsung kembalikan hasil penjumlahan waktu).
        /// </summary>
        public DateTime ExpiresAtUtc => AuthenticatedAt.AddSeconds(ExpiresIn);

        /// <summary>
        /// Meng-override (menimpa) ToString() bawaan C# (prinsip OOP: Polymorphism)
        /// agar AccessToken dan RefreshToken TIDAK PERNAH bocor ke log bila objek ini dicetak.
        /// </summary>
        public override string ToString()
        {
            return $"[AuthSession: UserId={UserId}, Email={Email}, TokenType={TokenType}, ExpiresIn={ExpiresIn}s, AuthenticatedAt={AuthenticatedAt:o}]";
        }
    }

    /// <summary>
    /// Pembungkus hasil operasi AuthManager (sukses/gagal, pesan error, user, session) yang rapi untuk dipakai oleh lapisan UI.
    /// </summary>
    public class AuthResult
    {
        public bool IsSuccess { get; }
        public int StatusCode { get; }
        public string ErrorMessage { get; }
        public string ErrorCode { get; }
        public SupabaseUser User { get; }
        public AuthSession Session { get; }
        public bool IsEmailConfirmationRequired { get; }
        public bool EmailConfirmationRequired => IsEmailConfirmationRequired;

        public AuthResult(
            bool isSuccess,
            int statusCode,
            string errorMessage,
            string errorCode,
            SupabaseUser user,
            AuthSession session,
            bool isEmailConfirmationRequired = false)
        {
            IsSuccess = isSuccess;
            StatusCode = statusCode;
            ErrorMessage = errorMessage;
            ErrorCode = errorCode;
            User = user;
            Session = session;
            IsEmailConfirmationRequired = isEmailConfirmationRequired;
        }

        // Helper static: tanda "=>" artinya langsung membuat dan mengembalikan objek AuthResult baru.
        // Membuat hasil Sukses tanpa session (misalnya setelah Sign Up atau Reset Password).
        public static AuthResult Success(SupabaseUser user, bool emailConfirmationRequired = true) =>
            new AuthResult(true, 200, null, null, user, null, emailConfirmationRequired);

        // Helper static: membuat hasil Sukses beserta AuthSession aktif (dipakai setelah Login berhasil).
        public static AuthResult Success(SupabaseUser user, AuthSession session, bool emailConfirmationRequired = false) =>
            new AuthResult(true, 200, null, null, user, session, emailConfirmationRequired);

        // Helper static: membuat hasil Gagal beserta kode HTTP dan pesan error yang aman ditampilkan ke pemain.
        public static AuthResult Failure(int statusCode, string errorMessage, string errorCode = null) =>
            new AuthResult(false, statusCode, errorMessage, errorCode, null, null, false);
    }
}
