using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using Utsuru.Authentication.Configuration;

namespace Utsuru.Authentication.Networking
{
    /// <summary>
    /// Model pembungkus balasan dasar dari permintaan HTTP ke Supabase (sukses/gagal, kode HTTP, teks JSON, error).
    /// </summary>
    public class SupabaseRestResponse
    {
        public bool IsSuccess { get; }
        public int StatusCode { get; }
        public string RawJson { get; }
        public string ErrorMessage { get; }
        public string ErrorCode { get; }

        public SupabaseRestResponse(bool isSuccess, int statusCode, string rawJson, string errorMessage, string errorCode = null)
        {
            IsSuccess = isSuccess;
            StatusCode = statusCode;
            RawJson = rawJson;
            ErrorMessage = errorMessage;
            ErrorCode = errorCode;
        }

        public static SupabaseRestResponse Success(int statusCode, string rawJson) =>
            new SupabaseRestResponse(true, statusCode, rawJson, null, null);

        public static SupabaseRestResponse Failure(int statusCode, string errorMessage, string rawJson = null, string errorCode = null) =>
            new SupabaseRestResponse(false, statusCode, rawJson, errorMessage, errorCode);
    }

    /// <summary>
    /// Model pembungkus balasan HTTP bertipe generik (&lt;T&gt;):
    /// ": SupabaseRestResponse" artinya class ini MEWARISI seluruh properti milik SupabaseRestResponse (Inheritance)
    /// sekaligus menambahkan 1 properti baru bernama Data bertipe fleksibel &lt;T&gt;.
    /// </summary>
    /// <typeparam name="T">Tipe class tujuan hasil konversi JSON (misal SupabaseLoginResponse atau SignUpResponse).</typeparam>
    public class SupabaseRestResponse<T> : SupabaseRestResponse
    {
        public T Data { get; }

        // ": base(...)" artinya mengirim nilai isSuccess, statusCode, dll. ke constructor class induk (SupabaseRestResponse).
        public SupabaseRestResponse(bool isSuccess, int statusCode, T data, string rawJson, string errorMessage, string errorCode = null)
            : base(isSuccess, statusCode, rawJson, errorMessage, errorCode)
        {
            Data = data;
        }

        // Tanda "=>" langsung membuat dan mengembalikan objek SupabaseRestResponse<T>.
        public static SupabaseRestResponse<T> Success(int statusCode, T data, string rawJson) =>
            new SupabaseRestResponse<T>(true, statusCode, data, rawJson, null, null);

        // "new static" menggantikan versi Failure milik induk agar mengembalikan tipe SupabaseRestResponse<T> dengan Data = default (null).
        public new static SupabaseRestResponse<T> Failure(int statusCode, string errorMessage, string rawJson = null, string errorCode = null) =>
            new SupabaseRestResponse<T>(false, statusCode, default, rawJson, errorMessage, errorCode);
    }

    /// <summary>
    /// Kurir REST API HTTPS untuk seluruh fitur autentikasi Supabase.
    /// Memakai satu static HttpClient bersama (timeout 20 detik) dan Newtonsoft.Json.
    /// Tidak melakukan polling di latar belakang (offline-first, hanya bekerja saat dipanggil).
    /// </summary>
    public class SupabaseAuthRestClient
    {
        // Memakai satu HttpClient static bersama untuk seluruh request agar tidak kehabisan port jaringan (socket exhaustion).
        private static readonly HttpClient SharedHttpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };

        private readonly SupabaseProjectConfig config;
        private readonly bool enableDebugLogging;

        /// <summary>
        /// Membuat instance SupabaseAuthRestClient dengan konfigurasi proyek Supabase.
        /// </summary>
        /// <param name="config">Aset SupabaseProjectConfig berisi URL dan Publishable Key.</param>
        /// <param name="enableDebugLogging">Menyalakan/mematikan log debug aman di console.</param>
        public SupabaseAuthRestClient(SupabaseProjectConfig config, bool enableDebugLogging = false)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.enableDebugLogging = enableDebugLogging;
        }

        /// <summary>
        /// Mengirim request GET secara asynchronous ke endpoint Supabase (tanpa parse ke model khusus).
        /// </summary>
        /// <param name="endpoint">Path endpoint relatif (contoh: "/auth/v1/settings").</param>
        /// <param name="cancellationToken">Token pembatalan opsional.</param>
        /// <returns>SupabaseRestResponse berisi kode HTTP dan isi respons mentah.</returns>
        public async Task<SupabaseRestResponse> SendGetAsync(string endpoint, CancellationToken cancellationToken = default)
        {
            return await SendRequestInternalAsync<object>(HttpMethod.Get, endpoint, null, false, null, cancellationToken);
        }

        /// <summary>
        /// Mengirim request GET secara asynchronous dan mengubah JSON balasannya menjadi tipe T.
        /// </summary>
        /// <typeparam name="T">Tipe data hasil balasan yang diharapkan.</typeparam>
        /// <param name="endpoint">Path endpoint relatif.</param>
        /// <param name="cancellationToken">Token pembatalan opsional.</param>
        /// <returns>SupabaseRestResponse&lt;T&gt; berisi data hasil parsing JSON.</returns>
        public async Task<SupabaseRestResponse<T>> SendGetAsync<T>(string endpoint, CancellationToken cancellationToken = default)
        {
            var raw = await SendRequestInternalAsync<T>(HttpMethod.Get, endpoint, null, true, null, cancellationToken);
            return raw;
        }

        /// <summary>
        /// Mengirim request POST dengan isi payload JSON secara asynchronous ke endpoint Supabase.
        /// </summary>
        /// <typeparam name="TRequest">Tipe objek payload yang dikirim.</typeparam>
        /// <param name="endpoint">Path endpoint relatif.</param>
        /// <param name="payload">Objek data yang akan diubah menjadi JSON.</param>
        /// <param name="cancellationToken">Token pembatalan opsional.</param>
        /// <returns>SupabaseRestResponse berisi status sukses/gagal dan kode HTTP.</returns>
        public async Task<SupabaseRestResponse> SendPostAsync<TRequest>(string endpoint, TRequest payload, CancellationToken cancellationToken = default)
        {
            return await SendRequestInternalAsync<object>(HttpMethod.Post, endpoint, payload, false, null, cancellationToken);
        }

        /// <summary>
        /// Mengirim request POST berisi payload JSON dan mengubah JSON balasannya menjadi tipe TResponse.
        /// </summary>
        /// <typeparam name="TRequest">Tipe objek payload yang dikirim.</typeparam>
        /// <typeparam name="TResponse">Tipe objek balasan yang diharapkan.</typeparam>
        /// <param name="endpoint">Path endpoint relatif.</param>
        /// <param name="payload">Objek data yang akan diubah menjadi JSON.</param>
        /// <param name="cancellationToken">Token pembatalan opsional.</param>
        /// <returns>SupabaseRestResponse&lt;TResponse&gt; berisi objek hasil konversi JSON.</returns>
        public async Task<SupabaseRestResponse<TResponse>> SendPostAsync<TRequest, TResponse>(string endpoint, TRequest payload, CancellationToken cancellationToken = default)
        {
            return await SendRequestInternalAsync<TResponse>(HttpMethod.Post, endpoint, payload, true, null, cancellationToken);
        }

        /// <summary>
        /// Mengirim request PUT dengan payload JSON + Bearer token otorisasi, lalu mengubah balasannya ke tipe TResponse.
        /// Dipakai untuk memperbarui password user setelah kode OTP diverifikasi (PUT /auth/v1/user).
        /// </summary>
        public async Task<SupabaseRestResponse<TResponse>> SendPutAsync<TRequest, TResponse>(
            string endpoint,
            TRequest payload,
            string bearerToken,
            CancellationToken cancellationToken = default)
        {
            return await SendRequestInternalAsync<TResponse>(HttpMethod.Put, endpoint, payload, true, bearerToken, cancellationToken);
        }

        /// <summary>
        /// Mengirim request PUT dengan payload JSON + Bearer token tanpa mengonversi balasan ke model khusus.
        /// </summary>
        public async Task<SupabaseRestResponse> SendPutAsync<TRequest>(
            string endpoint,
            TRequest payload,
            string bearerToken,
            CancellationToken cancellationToken = default)
        {
            return await SendRequestInternalAsync<object>(HttpMethod.Put, endpoint, payload, false, bearerToken, cancellationToken);
        }

        /// <summary>
        /// Mesin inti pengirim seluruh request HTTP dan penangan error jaringan/JSON.
        /// - "private": hanya boleh dipanggil dari dalam class SupabaseAuthRestClient ini.
        /// - "async Task<SupabaseRestResponse<TResult>>": berjalan asynchronous (tidak bikin game freeze saat menunggu internet), dan nantinya mengembalikan objek SupabaseRestResponse<TResult>.
        /// - "<TResult>": tipe data hasil JSON-nya fleksibel (tergantung siapa yang memanggil, misal SupabaseLoginResponse atau SignUpResponse).
        /// Parameter:
        /// - method: jenis aksi HTTP (GET untuk ambil data, POST untuk kirim data baru, PUT untuk ubah data).
        /// - endpoint: alamat tujuan relatif di Supabase (misal "/auth/v1/signup").
        /// - payload: objek data C# yang mau dikirim sebagai JSON (boleh null kalau GET).
        /// - deserializePayload: true = ubah JSON balasan dari server jadi objek C#; false = abaikan isi JSON-nya.
        /// - bearerToken: token akses sementara/user (dipakai saat PUT /auth/v1/user, selain itu null).
        /// - cancellationToken: alat untuk membatalkan request kalau prosesnya dihentikan dari luar.
        /// </summary>
        private async Task<SupabaseRestResponse<TResult>> SendRequestInternalAsync<TResult>(
            HttpMethod method,
            string endpoint,
            object payload,
            bool deserializePayload,
            string bearerToken,
            CancellationToken cancellationToken)
        {
            // 1. Validasi konfigurasi URL & key Supabase terlebih dahulu sebelum mengirim request ke internet.
            // Buat variabel teks kosong bernama configError untuk menampung pesan error jika validasi gagal.
            string configError = null;
            // Jika aset config kosong (null) ATAU (||) IsValidConfig mengembalikan false (!),
            // maka titipkan alasan error-nya ke variabel "out configError" lalu masuk ke blok { ... }.
            if (config == null || !config.IsValidConfig(out configError))
            {
                // Tanda "??" = pakai configError; kalau ternyata masih null, pakai teks cadangan di sebelah kanan.
                string safeConfigError = configError ?? "SupabaseProjectConfig is missing or invalid.";
                // Tanda $"..." menyisipkan isi variabel {safeConfigError} ke dalam teks log peringatan kuning.
                LogWarning($"Configuration error: {safeConfigError}");
                // Berhenti dan kembalikan hasil Gagal (kode HTTP 0 karena belum sempat kirim ke internet).
                return SupabaseRestResponse<TResult>.Failure(0, safeConfigError);
            }

            // 2. Gabungkan alamat dasar ProjectUrl dengan path endpoint tujuan (misal "/auth/v1/signup").
            string baseUrl = config.ProjectUrl;
            // (endpoint ?? string.Empty) = kalau endpoint null anggap ""; .TrimStart('/') = buang tanda '/' di paling depan agar tidak dobel '//'.
            string cleanEndpoint = (endpoint ?? string.Empty).TrimStart('/');
            // Gabungkan baseUrl + "/" + cleanEndpoint menjadi 1 alamat web utuh.
            string fullUrl = $"{baseUrl}/{cleanEndpoint}";

            // Coba ubah teks fullUrl menjadi objek alamat web (Uri) dan simpan ke variabel "out Uri requestUri".
            // Jika gagal (!Uri.TryCreate), berarti alamat URL-nya tidak sah -> langsung berhenti dan lapor gagal.
            if (!Uri.TryCreate(fullUrl, UriKind.Absolute, out Uri requestUri))
            {
                string invalidUrlError = "Failed to construct valid absolute URI from Project URL and endpoint.";
                LogWarning(invalidUrlError);
                return SupabaseRestResponse<TResult>.Failure(0, invalidUrlError);
            }

            // try { ... } catch { ... } = coba kirim ke internet; kalau timeout/offline/error, tangkap di bawah supaya game tidak crash.
            try
            {
                // 3. Blok "using (...)": buat paket surat HTTP (HttpRequestMessage) dan pastikan memorinya otomatis dibersihkan setelah selesai.
                using (var request = new HttpRequestMessage(method, requestUri))
                {
                    // Pasang Publishable Key di header 'apikey' (wajib untuk semua request ke Supabase).
                    // Jangan pernah menaruh Publishable Key sebagai Bearer token akses user.
                    request.Headers.Add("apikey", config.PublishableKey);
                    // Beritahu server bahwa kita hanya menerima balasan berformat JSON ("application/json").
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                    // Jika membawa token user (misal saat ganti password di PUT /auth/v1/user), pasang header Authorization: Bearer <token>.
                    if (!string.IsNullOrEmpty(bearerToken))
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
                    }

                    // Untuk metode POST atau PUT yang membawa data (payload != null):
                    if (payload != null && (method == HttpMethod.Post || method == HttpMethod.Put))
                    {
                        // Ubah objek C# 'payload' menjadi teks JSON, lalu bungkus sebagai isi (Content) paket HTTP berformat UTF-8.
                        string jsonContent = JsonConvert.SerializeObject(payload);
                        request.Content = new StringContent(jsonContent, Encoding.UTF8, "application/json");
                    }

                    LogDebug($"Sending {method} request to {requestUri.AbsolutePath}");

                    // 4. Kirim request ke internet via SharedHttpClient.
                    // "await" = tunggu balasannya sampai selesai tanpa membuat game macet/freeze.
                    // ".ConfigureAwait(false)" = setelah balasan datang, lanjutkan di background thread (standar aman untuk library HTTP).
                    using (var response = await SharedHttpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false))
                    {
                        // Ambil angka kode status HTTP (misal 200 = OK, 400 = Bad Request, 429 = Too Many Requests).
                        int statusCode = (int)response.StatusCode;
                        // Baca seluruh isi teks balasan dari server Supabase secara asynchronous.
                        string responseBody = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                        LogDebug($"Received response HTTP {statusCode} for {requestUri.AbsolutePath}");

                        // 5a. Jika server membalas sukses (HTTP 200-299):
                        if (response.IsSuccessStatusCode)
                        {
                            // Jika pemanggil meminta hasil konversi JSON ke tipe TResult DAN isi balasannya tidak kosong:
                            if (deserializePayload && !string.IsNullOrWhiteSpace(responseBody))
                            {
                                try
                                {
                                    // Deserialize = ubah teks JSON dari server menjadi objek C# bertipe TResult.
                                    TResult deserialized = JsonConvert.DeserializeObject<TResult>(responseBody);
                                    return SupabaseRestResponse<TResult>.Success(statusCode, deserialized, responseBody);
                                }
                                catch (JsonException jsonEx)
                                {
                                    // Kalau teks JSON dari server ternyata formatnya aneh/gagal dibaca, lapor gagal parsing.
                                    string parseError = "Failed to parse successful JSON response from server.";
                                    LogWarning($"{parseError} Error: {jsonEx.Message}");
                                    return SupabaseRestResponse<TResult>.Failure(statusCode, parseError, responseBody);
                                }
                            }

                            // Jika tidak butuh konversi JSON (misal cuma butuh status sukses), kembalikan Success dengan Data = default (null).
                            return SupabaseRestResponse<TResult>.Success(statusCode, default, responseBody);
                        }

                        // 5b. Jika server membalas gagal (HTTP 4xx/5xx): ekstrak pesan error rapi dari JSON Supabase.
                        // "var (a, b) = ..." menerima 2 nilai sekaligus (Tuple) dari fungsi ExtractSupabaseError.
                        var (parsedErrorMessage, parsedErrorCode) = ExtractSupabaseError(responseBody, statusCode, response.ReasonPhrase);
                        LogWarning($"HTTP {statusCode} on {requestUri.AbsolutePath}: {parsedErrorMessage} (ErrorCode: {parsedErrorCode ?? "none"})");
                        return SupabaseRestResponse<TResult>.Failure(statusCode, parsedErrorMessage, responseBody, parsedErrorCode);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Masuk ke sini jika proses dibatalkan oleh cancellationToken ATAU melewati batas timeout 20 detik.
                if (cancellationToken.IsCancellationRequested)
                {
                    LogWarning($"Request to {requestUri.AbsolutePath} was cancelled.");
                    return SupabaseRestResponse<TResult>.Failure(0, "Request was cancelled.", null, "cancelled");
                }

                LogWarning($"Request to {requestUri.AbsolutePath} timed out.");
                return SupabaseRestResponse<TResult>.Failure(0, "Request timed out. Please check your internet connection.", null, "timeout");
            }
            catch (HttpRequestException httpEx)
            {
                // Masuk ke sini jika pemain sedang offline / Wi-Fi mati / DNS gagal terhubung ke Supabase.
                LogWarning($"Network error connecting to {requestUri.Host}: {httpEx.Message}");
                return SupabaseRestResponse<TResult>.Failure(0, $"Network error: Unable to connect to Supabase server ({requestUri.Host}). Please check your connection.", null, "network_error");
            }
            catch (Exception ex)
            {
                // Penangkap cadangan untuk semua error tak terduga lainnya supaya game tidak crash.
                LogWarning($"Unexpected error during request: {ex.Message}");
                return SupabaseRestResponse<TResult>.Failure(0, $"Unexpected request error: {ex.Message}", null, "unexpected_error");
            }
        }

        /// <summary>
        /// Mengambil pesan error dan kode error yang mudah dibaca dari balasan JSON error Supabase.
        /// Format error Supabase Auth bisa memakai field "msg", "error_description", atau "message".
        /// Tipe kembalian "(string message, string errorCode)" artinya fungsi ini mengembalikan 2 teks sekaligus (Tuple).
        /// </summary>
        private static (string message, string errorCode) ExtractSupabaseError(string responseBody, int statusCode, string fallbackReason)
        {
            // Jika server membalas body kosong, buat pesan default berisi kode HTTP-nya (misal "Server returned HTTP 500").
            if (string.IsNullOrWhiteSpace(responseBody))
            {
                return ($"Server returned HTTP {statusCode} ({fallbackReason ?? "Error"}).", null);
            }

            try
            {
                // Ubah teks JSON error dari Supabase menjadi objek SupabaseErrorPayload.
                var errorObj = JsonConvert.DeserializeObject<SupabaseErrorPayload>(responseBody);
                // Tanda "?." = kalau errorObj ada isinya, panggil GetFormattedMessage() untuk mengambil pesan yang tidak kosong.
                string message = errorObj?.GetFormattedMessage();
                // Tanda "??" = pakai ErrorCode; kalau kosong, pakai Error.
                string code = errorObj?.ErrorCode ?? errorObj?.Error;
                if (!string.IsNullOrWhiteSpace(message))
                {
                    return (message, code);
                }
                return ($"Server returned HTTP {statusCode} ({fallbackReason ?? "Error"}).", code);
            }
            catch
            {
                // Jika respons bukan JSON (misal halaman HTML error dari Cloudflare), abaikan parse dan pakai pesan fallback di bawah.
            }

            return ($"Server returned HTTP {statusCode} ({fallbackReason ?? "Error"}).", null);
        }

        private void LogDebug(string message)
        {
            if (enableDebugLogging)
            {
                Debug.Log($"[SupabaseAuthRestClient] {message}");
            }
        }

        private static void LogWarning(string message)
        {
            Debug.LogWarning($"[SupabaseAuthRestClient] {message}");
        }

        // Cetakan internal untuk menampung berbagai kemungkinan nama field error JSON dari Supabase.
        [JsonObject]
        private class SupabaseErrorPayload
        {
            [JsonProperty("code")]
            public int? Code { get; set; }

            [JsonProperty("error_code")]
            public string ErrorCode { get; set; }

            [JsonProperty("msg")]
            public string Msg { get; set; }

            [JsonProperty("message")]
            public string Message { get; set; }

            [JsonProperty("error")]
            public string Error { get; set; }

            [JsonProperty("error_description")]
            public string ErrorDescription { get; set; }

            // Pilih field pesan error mana saja yang berisi teks (urut dari Msg -> Message -> ErrorDescription -> Error).
            public string GetFormattedMessage()
            {
                if (!string.IsNullOrWhiteSpace(Msg)) return Msg;
                if (!string.IsNullOrWhiteSpace(Message)) return Message;
                if (!string.IsNullOrWhiteSpace(ErrorDescription)) return ErrorDescription;
                if (!string.IsNullOrWhiteSpace(Error)) return Error;
                return null;
            }
        }
    }
}
