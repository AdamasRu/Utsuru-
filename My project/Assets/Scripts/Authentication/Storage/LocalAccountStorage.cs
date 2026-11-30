using System;
using System.IO;
using UnityEngine;
using Newtonsoft.Json;

namespace Utsuru.Authentication.Storage
{
    /// <summary>
    /// Cetakan data profil akun lokal yang disimpan ke file JSON di disk.
    /// Atribut [Serializable] & [JsonProperty("...")] dipakai agar Newtonsoft.Json tahu nama field saat menulis/membaca JSON.
    /// Sengaja TIDAK menyimpan password maupun token rahasia demi keamanan.
    /// </summary>
    [Serializable]
    public class LocalProfileData
    {
        [JsonProperty("login_mode")]
        public string login_mode = "Registered";

        [JsonProperty("is_logged_in")]
        public bool is_logged_in;

        [JsonProperty("auth_user_id")]
        public string auth_user_id;

        [JsonProperty("local_profile_id")]
        public string local_profile_id;

        [JsonProperty("email")]
        public string email;

        [JsonProperty("username")]
        public string username;

        [JsonProperty("last_login_timestamp")]
        public string last_login_timestamp;
    }

    /// <summary>
    /// Pengelola baca/tulis file catatan profil lokal (local_profile.json) secara aman.
    /// Kata 'static class' artinya seluruh isi file ini bisa dipanggil langsung lewat LocalAccountStorage.NamaFungsi() tanpa ditempel di objek scene.
    /// </summary>
    public static class LocalAccountStorage
    {
        // 'const' = nilai tetap yang tidak bisa berubah selama program berjalan.
        private const string SaveFolderName = "Save";
        private const string ProfileFileName = "local_profile.json";
        private const string TempFileName = "local_profile.json.tmp";
        private const string BackupFileName = "local_profile.json.bak";

        private static string customSaveDirectory = null;

        /// <summary>
        /// Mengatur folder penyimpanan khusus (dipakai untuk pengujian/unit test).
        /// </summary>
        public static void SetCustomSaveDirectory(string path)
        {
            customSaveDirectory = path;
        }

        /// <summary>
        /// Mengambil alamat folder Save tempat local_profile.json disimpan.
        /// </summary>
        public static string GetSaveDirectory()
        {
            // Jika folder custom diset (saat testing), pakai folder itu.
            if (!string.IsNullOrEmpty(customSaveDirectory))
            {
                return customSaveDirectory;
            }

            try
            {
                // Lokasi standar Unity (di Windows: AppData/LocalLow/<Company>/<Product>/Save).
                return Path.Combine(Application.persistentDataPath, SaveFolderName);
            }
            catch
            {
                // Cadangan alamat jika dipanggil di luar lingkungan Unity (misal unit test).
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(localAppData + "Low", "DefaultCompany", "My project", SaveFolderName);
            }
        }

        /// <summary>
        /// Menggabungkan folder Save + nama file menjadi alamat lengkap file local_profile.json.
        /// </summary>
        public static string GetProfileFilePath()
        {
            return Path.Combine(GetSaveDirectory(), ProfileFileName);
        }

        // Pembungkus log aman (try-catch kosong) agar tidak error bila dijalankan di luar Unity.
        private static void LogInfo(string msg) { try { Debug.Log(msg); } catch { } }
        private static void LogWarn(string msg) { try { Debug.LogWarning(msg); } catch { } }
        private static void LogErr(string msg) { try { Debug.LogError(msg); } catch { } }

        /// <summary>
        /// Mengecek apakah ada akun Remember Me yang masih aktif di disk.
        /// Mengembalikan true hanya jika file ada, JSON valid, is_logged_in == true, dan auth_user_id terisi.
        /// </summary>
        public static bool HasRememberedAccount()
        {
            try
            {
                string path = GetProfileFilePath();
                // 1. Cek apakah filenya ada di hardisk. Jika tidak ada (!File.Exists), kembalikan false.
                if (!File.Exists(path)) return false;

                // 2. Baca isi JSON menjadi objek LocalProfileData.
                LocalProfileData profile = LoadProfile();
                if (profile == null) return false;

                // 3. Mengembalikan true HANYA jika is_logged_in == true DAN auth_user_id tidak kosong.
                return profile.is_logged_in && !string.IsNullOrWhiteSpace(profile.auth_user_id);
            }
            catch (Exception ex)
            {
                LogWarn($"[LocalAccountStorage] Error checking remembered account: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Membaca file local_profile.json dari disk lalu mengubah teks JSON-nya menjadi objek C# LocalProfileData.
        /// Jika file utama kosong atau rusak/korup, otomatis mencoba memulihkan dari file backup (.bak).
        /// </summary>
        public static LocalProfileData LoadProfile()
        {
            string path = GetProfileFilePath();
            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                // 1. Baca semua teks isi file JSON.
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json))
                {
                    LogWarn("[LocalAccountStorage] local_profile.json is empty.");
                    // Jika kosong, coba pulihkan dari file cadangan (.bak).
                    return TryLoadBackup();
                }

                // 2. Deserialize = mengubah teks JSON kembali menjadi objek C# LocalProfileData.
                LocalProfileData profile = JsonConvert.DeserializeObject<LocalProfileData>(json);
                if (profile == null)
                {
                    LogWarn("[LocalAccountStorage] Failed to deserialize local_profile.json.");
                    return TryLoadBackup();
                }

                return profile;
            }
            catch (JsonException jsonEx)
            {
                // Jika teks JSON rusak/terpotong, otomatis pulihkan dari file cadangan (.bak).
                LogWarn($"[LocalAccountStorage] Corrupted JSON in local_profile.json: {jsonEx.Message}");
                return TryLoadBackup();
            }
            catch (Exception ex)
            {
                LogErr($"[LocalAccountStorage] Unexpected error reading local_profile.json: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Menyimpan data profil ke local_profile.json memakai metode aman 3 langkah (atomic write):
        /// tulis ke .tmp -> salin file lama jadi .bak -> timpa file target.
        /// Tujuannya agar file asli tidak rusak kalau game mati mendadak di tengah penulisan.
        /// </summary>
        public static bool SaveProfile(LocalProfileData profile)
        {
            if (profile == null)
            {
                LogErr("[LocalAccountStorage] Cannot save null profile.");
                return false;
            }

            // Pastikan setiap profil selalu punya ID unik (Guid.NewGuid() membuat kode acak unik).
            if (string.IsNullOrWhiteSpace(profile.local_profile_id))
            {
                profile.local_profile_id = Guid.NewGuid().ToString();
            }

            // Catat waktu login terakhir dalam format UTC standar ISO-8601 ("o").
            profile.last_login_timestamp = DateTime.UtcNow.ToString("o");

            // Siapkan 4 alamat folder/file yang dibutuhkan untuk proses tulis aman:
            // saveDir = folder Save, targetPath = file asli local_profile.json,
            // tempPath = file sementara (.tmp), backupPath = file cadangan (.bak).
            string saveDir = GetSaveDirectory();
            string targetPath = GetProfileFilePath();
            string tempPath = Path.Combine(saveDir, TempFileName);
            string backupPath = Path.Combine(saveDir, BackupFileName);

            try
            {
                // Buat folder Save bila belum ada.
                if (!Directory.Exists(saveDir))
                {
                    Directory.CreateDirectory(saveDir);
                }

                // Serialize = mengubah objek C# menjadi teks JSON berformat rapi (Formatting.Indented).
                string json = JsonConvert.SerializeObject(profile, Formatting.Indented);

                // Langkah 1: Tulis dulu ke file sementara (.tmp) supaya file asli tidak langsung tertimpa.
                File.WriteAllText(tempPath, json);

                // Langkah 2: Jika file asli sebelumnya sudah ada, salin menjadi cadangan (.bak).
                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Copy(targetPath, backupPath, true);
                    }
                    catch (Exception bakEx)
                    {
                        LogWarn($"[LocalAccountStorage] Failed to create profile backup: {bakEx.Message}");
                    }
                }

                // Langkah 3: Hapus file target lama lalu ganti nama file .tmp menjadi local_profile.json.
                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }
                File.Move(tempPath, targetPath);

                LogInfo("[LocalAccountStorage] local_profile.json saved successfully.");
                return true;
            }
            catch (Exception ex)
            {
                // Jika penulisan gagal di tengah jalan, bersihkan sisa file .tmp.
                LogErr($"[LocalAccountStorage] Failed to atomically save local_profile.json: {ex.Message}");
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch { }
                }
                return false;
            }
        }

        /// <summary>
        /// Mengubah status is_logged_in pada local_profile.json tanpa menghapus riwayat profil atau progres game.
        /// </summary>
        public static bool SetLoggedInState(bool isLoggedIn)
        {
            LocalProfileData profile = LoadProfile();
            if (profile == null) return false;

            profile.is_logged_in = isLoggedIn;
            return SaveProfile(profile);
        }

        /// <summary>
        /// Dipanggil saat Logout: menonaktifkan status login (is_logged_in = false) di disk.
        /// </summary>
        public static bool ClearRememberedAccount()
        {
            return SetLoggedInState(false);
        }

        // Membaca file cadangan local_profile.json.bak jika file utama rusak.
        private static LocalProfileData TryLoadBackup()
        {
            string backupPath = Path.Combine(GetSaveDirectory(), BackupFileName);
            if (!File.Exists(backupPath)) return null;

            try
            {
                string json = File.ReadAllText(backupPath);
                if (string.IsNullOrWhiteSpace(json)) return null;

                LocalProfileData backup = JsonConvert.DeserializeObject<LocalProfileData>(json);
                if (backup != null)
                {
                    Debug.LogWarning("[LocalAccountStorage] Successfully recovered profile from backup file.");
                    return backup;
                }
            }
            catch { }

            return null;
        }
    }
}
