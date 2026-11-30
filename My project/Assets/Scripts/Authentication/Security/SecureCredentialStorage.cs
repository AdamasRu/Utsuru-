using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using Newtonsoft.Json;

namespace Utsuru.Authentication.Security
{
    /// <summary>
    /// Cetakan data token rahasia sebelum dikunci/dienkripsi menggunakan DPAPI.
    /// Hanya berada di RAM sementara saat proses simpan/muat, tidak pernah ditulis polos ke disk.
    /// </summary>
    [Serializable]
    public class VaultCredentialData
    {
        // [JsonProperty("...")] memberi tahu Newtonsoft.Json nama kunci di dalam teks JSON-nya nanti.
        [JsonProperty("auth_user_id")]
        public string auth_user_id;

        [JsonProperty("access_token")]
        public string access_token;

        [JsonProperty("refresh_token")]
        public string refresh_token;

        [JsonProperty("token_type")]
        public string token_type;

        [JsonProperty("expires_in")]
        public long expires_in;

        [JsonProperty("saved_at_utc")]
        public string saved_at_utc;
    }

    /// <summary>
    /// Brankas penyimpanan token terenkripsi memakai Windows DPAPI (Data Protection API).
    /// Token dikunci terpisah dari local_profile.json menggunakan scope akun Windows saat ini (CurrentUser),
    /// sehingga file auth_vault.dat tidak bisa dibuka jika dicopy ke komputer/user Windows lain.
    /// </summary>
    public static class SecureCredentialStorage
    {
        // 'const string' = teks tetap (konstanta) untuk nama folder dan nama file brankas.
        private const string SaveFolderName = "Save";
        private const string VaultFileName = "auth_vault.dat";
        private const string TempVaultFileName = "auth_vault.dat.tmp";

        // Menyimpan alamat folder khusus jika sedang dipakai untuk unit test (default-nya null/kosong).
        private static string customSaveDirectory = null;

        // Pembungkus Debug.Log aman: kalau dipanggil di luar Unity, error-nya ditangkap try-catch kosong supaya tidak crash.
        private static void LogInfo(string msg) { try { Debug.Log(msg); } catch { } }
        private static void LogWarn(string msg) { try { Debug.LogWarning(msg); } catch { } }
        private static void LogErr(string msg) { try { Debug.LogError(msg); } catch { } }

        #region Native Windows DPAPI Interop Fallback for Unity Mono
        // Struktur data bawaan Windows untuk menampung ukuran byte (cbData) dan alamat memori data (pbData).
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DATA_BLOB
        {
            public int cbData;    // Panjang data dalam hitungan byte.
            public IntPtr pbData; // Pointer (alamat) lokasi data di memori RAM.
        }

        // [DllImport("Crypt32.dll")] = meminjam fungsi enkripsi asli milik sistem operasi Windows (bukan kode C# biasa).
        [DllImport("Crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool CryptProtectData(
            ref DATA_BLOB pDataIn,
            string szDataDescr,
            ref DATA_BLOB pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            ref DATA_BLOB pDataOut);

        // Meminjam fungsi dekripsi (buka kunci) asli milik Windows dari Crypt32.dll.
        [DllImport("Crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool CryptUnprotectData(
            ref DATA_BLOB pDataIn,
            StringBuilder ppszDataDescr,
            ref DATA_BLOB pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            ref DATA_BLOB pDataOut);

        // Meminjam fungsi Windows (kernel32.dll) untuk membebaskan memori hasil enkripsi/dekripsi agar RAM tidak bocor.
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        // Flag 0x1 berarti proses enkripsi berjalan senyap tanpa memunculkan popup jendela Windows.
        private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

        // Mengenkripsi deretan byte mentah (byte[] data) memakai CryptProtectData milik Windows.
        private static byte[] ProtectNative(byte[] data)
        {
            // Siapkan 3 kotak data kosong (input, output, dan entropy opsional).
            DATA_BLOB inBlob = new DATA_BLOB();
            DATA_BLOB outBlob = new DATA_BLOB();
            DATA_BLOB entropyBlob = new DATA_BLOB();

            // 1. Pesan ruang memori unmanaged (Marshal.AllocHGlobal) seukuran panjang data, lalu salin isi 'data' ke sana.
            IntPtr inPtr = Marshal.AllocHGlobal(data.Length);
            Marshal.Copy(data, 0, inPtr, data.Length);
            inBlob.cbData = data.Length;
            inBlob.pbData = inPtr;

            try
            {
                // 2. Suruh Windows mengunci inBlob; hasilnya ditaruh Windows ke dalam outBlob.
                if (CryptProtectData(ref inBlob, "UTSURU_AUTH", ref entropyBlob, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref outBlob))
                {
                    // 3. Buat array C# baru (cipher) lalu salin hasil acakan dari outBlob ke cipher, setelah itu bebaskan memori Windows (LocalFree).
                    byte[] cipher = new byte[outBlob.cbData];
                    Marshal.Copy(outBlob.pbData, cipher, 0, outBlob.cbData);
                    LocalFree(outBlob.pbData);
                    return cipher;
                }
                // Jika Windows gagal mengenkripsi, lempar error CryptographicException beserta kode error Windows-nya.
                throw new CryptographicException($"CryptProtectData failed with Win32 error code {Marshal.GetLastWin32Error()}");
            }
            finally
            {
                // 4. Blok 'finally' SELALU dijalankan (baik sukses maupun error) untuk membebaskan memori sementara inPtr agar RAM tidak bocor.
                Marshal.FreeHGlobal(inPtr);
            }
        }

        // Membuka enkripsi deretan byte (byte[] cipher) memakai CryptUnprotectData milik Windows.
        private static byte[] UnprotectNative(byte[] cipher)
        {
            DATA_BLOB inBlob = new DATA_BLOB();
            DATA_BLOB outBlob = new DATA_BLOB();
            DATA_BLOB entropyBlob = new DATA_BLOB();

            // 1. Pesan memori Windows dan salin data teracak (cipher) ke dalamnya.
            IntPtr inPtr = Marshal.AllocHGlobal(cipher.Length);
            Marshal.Copy(cipher, 0, inPtr, cipher.Length);
            inBlob.cbData = cipher.Length;
            inBlob.pbData = inPtr;

            try
            {
                // 2. Suruh Windows mendekripsi data (hanya berhasil jika akun Windows-nya sama dengan yang mengunci).
                if (CryptUnprotectData(ref inBlob, null, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref outBlob))
                {
                    // 3. Salin hasil data asli ke array C# (plain), lalu bebaskan memori output Windows (LocalFree).
                    byte[] plain = new byte[outBlob.cbData];
                    Marshal.Copy(outBlob.pbData, plain, 0, outBlob.cbData);
                    LocalFree(outBlob.pbData);
                    return plain;
                }
                throw new CryptographicException($"CryptUnprotectData failed with Win32 error code {Marshal.GetLastWin32Error()}");
            }
            finally
            {
                // 4. Selalu bebaskan memori input sementara inPtr.
                Marshal.FreeHGlobal(inPtr);
            }
        }
        #endregion

        /// <summary>
        /// Mengatur folder penyimpanan khusus (dipakai untuk pengujian/unit test).
        /// </summary>
        public static void SetCustomSaveDirectory(string path)
        {
            customSaveDirectory = path;
        }

        /// <summary>
        /// Mengambil alamat folder Save tempat auth_vault.dat disimpan.
        /// </summary>
        public static string GetSaveDirectory()
        {
            // Jika folder custom diset (saat testing), langsung pakai folder itu.
            if (!string.IsNullOrEmpty(customSaveDirectory))
            {
                return customSaveDirectory;
            }

            try
            {
                // Path.Combine menggabungkan alamat persistentDataPath Unity + "Save" secara otomatis dengan tanda '/' atau '\' yang benar.
                return Path.Combine(Application.persistentDataPath, SaveFolderName);
            }
            catch
            {
                // Cadangan alamat jika dipanggil di luar Unity (misalnya AppData/LocalLow/DefaultCompany/My project/Save).
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(localAppData + "Low", "DefaultCompany", "My project", SaveFolderName);
            }
        }

        /// <summary>
        /// Menggabungkan alamat folder Save + "auth_vault.dat" menjadi alamat lengkap file brankas.
        /// </summary>
        public static string GetVaultFilePath()
        {
            return Path.Combine(GetSaveDirectory(), VaultFileName);
        }

        /// <summary>
        /// Mengecek apakah file brankas auth_vault.dat sudah ada di disk (true jika ada, false jika belum).
        /// </summary>
        public static bool HasVault()
        {
            return File.Exists(GetVaultFilePath());
        }

        /// <summary>
        /// Pintu publik untuk mengenkripsi array byte polos menggunakan Windows DPAPI (meneruskan ke ProtectNative).
        /// </summary>
        public static byte[] EncryptBytes(byte[] plaintext)
        {
            return ProtectNative(plaintext);
        }

        /// <summary>
        /// Pintu publik untuk mendekripsi array byte teracak menggunakan Windows DPAPI (meneruskan ke UnprotectNative).
        /// </summary>
        public static byte[] DecryptBytes(byte[] ciphertext)
        {
            return UnprotectNative(ciphertext);
        }

        /// <summary>
        /// Mengenkripsi token login dan menyimpannya ke file auth_vault.dat memakai Windows DPAPI.
        /// Mengembalikan true jika berhasil disimpan, false jika gagal.
        /// </summary>
        public static bool SaveCredentials(string authUserId, string accessToken, string refreshToken, string tokenType = "bearer", long expiresIn = 3600)
        {
            // Cek awal: jika accessToken kosong atau null, cetak error dan langsung berhenti (return false).
            if (string.IsNullOrEmpty(accessToken))
            {
                LogErr("[SecureCredentialStorage] Cannot store empty or null access token.");
                return false;
            }

            // Siapkan 3 alamat teks (string):
            // 1. saveDir = alamat folder Save (mengambil dari fungsi GetSaveDirectory di atas).
            // 2. vaultPath = alamat lengkap file akhir "auth_vault.dat" (mengambil dari GetVaultFilePath).
            // 3. tempPath = alamat file sementara "auth_vault.dat.tmp" (menggabungkan saveDir + TempVaultFileName).
            string saveDir = GetSaveDirectory();
            string vaultPath = GetVaultFilePath();
            string tempPath = Path.Combine(saveDir, TempVaultFileName);

            try
            {
                // Jika folder Save belum ada (!Directory.Exists), buat foldernya dulu di hardisk.
                if (!Directory.Exists(saveDir))
                {
                    Directory.CreateDirectory(saveDir);
                }

                // 1. Bungkus semua token ke objek VaultCredentialData.
                VaultCredentialData vaultData = new VaultCredentialData
                {
                    auth_user_id = authUserId,
                    access_token = accessToken,
                    refresh_token = refreshToken,
                    token_type = tokenType,
                    expires_in = expiresIn,
                    saved_at_utc = DateTime.UtcNow.ToString("o") // Catat jam simpan dalam format UTC standar.
                };

                // 2. Ubah objek vaultData menjadi teks JSON, lalu ubah teks JSON itu menjadi deretan byte (UTF-8) agar bisa dienkripsi.
                string json = JsonConvert.SerializeObject(vaultData);
                byte[] plaintextBytes = Encoding.UTF8.GetBytes(json);

                // 3. Enkripsi deretan byte tersebut memakai Windows DPAPI menjadi byte teracak (encryptedBytes).
                byte[] encryptedBytes = EncryptBytes(plaintextBytes);

                // 4. Segera isi ulang plaintextBytes di RAM dengan angka 0 (Array.Clear) supaya token polos tidak tertinggal di memori.
                Array.Clear(plaintextBytes, 0, plaintextBytes.Length);

                // 5. Tulis byte terenkripsi ke file sementara (.tmp) dulu, hapus file lama jika ada, lalu ganti nama .tmp jadi auth_vault.dat.
                File.WriteAllBytes(tempPath, encryptedBytes);
                if (File.Exists(vaultPath))
                {
                    File.Delete(vaultPath);
                }
                File.Move(tempPath, vaultPath);

                LogInfo("[SecureCredentialStorage] Credentials successfully encrypted and stored with Windows DPAPI.");
                return true;
            }
            catch (CryptographicException cryptoEx)
            {
                // Jika Windows DPAPI gagal mengenkripsi, catat error, hapus sisa file .tmp, dan kembalikan false.
                LogErr($"[SecureCredentialStorage] DPAPI encryption failed: {cryptoEx.Message}");
                CleanTemp(tempPath);
                return false;
            }
            catch (Exception ex)
            {
                // Jika ada error lain (misal disk penuh / izin ditolak), catat error, bersihkan .tmp, dan kembalikan false.
                LogErr($"[SecureCredentialStorage] Failed to save encrypted vault: {ex.Message}");
                CleanTemp(tempPath);
                return false;
            }
        }

        /// <summary>
        /// Membaca dan mendekripsi token dari file auth_vault.dat.
        /// Mengembalikan null dengan aman jika file tidak ada, rusak, atau berasal dari user Windows lain.
        /// </summary>
        public static VaultCredentialData LoadCredentials()
        {
            // Ambil alamat file auth_vault.dat; jika filenya belum ada (!File.Exists), langsung kembalikan null (kosong).
            string vaultPath = GetVaultFilePath();
            if (!File.Exists(vaultPath))
            {
                return null;
            }

            try
            {
                // 1. Baca semua byte terenkripsi dari auth_vault.dat ke array encryptedBytes.
                byte[] encryptedBytes = File.ReadAllBytes(vaultPath);
                if (encryptedBytes == null || encryptedBytes.Length == 0)
                {
                    LogWarn("[SecureCredentialStorage] Vault file is empty.");
                    return null;
                }

                // 2. Dekripsi kembali menjadi byte JSON asli memakai Windows DPAPI.
                byte[] decryptedBytes = DecryptBytes(encryptedBytes);

                // 3. Ubah byte menjadi teks JSON (Encoding.UTF8.GetString), lalu langsung bersihkan decryptedBytes dari RAM.
                string json = Encoding.UTF8.GetString(decryptedBytes);
                Array.Clear(decryptedBytes, 0, decryptedBytes.Length);

                // 4. Ubah teks JSON menjadi objek VaultCredentialData yang siap dipakai (misalnya oleh Cloud Sync Dev 2).
                VaultCredentialData data = JsonConvert.DeserializeObject<VaultCredentialData>(json);
                return data;
            }
            catch (CryptographicException cryptoEx)
            {
                // Error ini terjadi jika auth_vault.dat dicopy ke laptop/akun Windows lain atau filenya korup.
                LogWarn($"[SecureCredentialStorage] DPAPI decryption failed (vault might belong to another Windows user or be corrupted): {cryptoEx.Message}");
                return null;
            }
            catch (Exception ex)
            {
                LogWarn($"[SecureCredentialStorage] Failed to read or decrypt vault: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Menghapus brankas token dengan aman saat Logout (menimpa isi file dengan angka 0 sebelum dihapus).
        /// </summary>
        public static bool ClearCredentials()
        {
            // Ambil alamat file auth_vault.dat.
            string vaultPath = GetVaultFilePath();
            try
            {
                // Jika filenya ada, timpa isinya dengan 256 byte nol (0) terlebih dahulu agar data lama tidak bisa di-recover, lalu hapus file.
                if (File.Exists(vaultPath))
                {
                    byte[] zeros = new byte[256];
                    File.WriteAllBytes(vaultPath, zeros);
                    File.Delete(vaultPath);
                }

                LogInfo("[SecureCredentialStorage] Encrypted vault wiped and deleted.");
                return true;
            }
            catch (Exception ex)
            {
                LogWarn($"[SecureCredentialStorage] Error clearing vault file: {ex.Message}");
                return false;
            }
        }

        // Menghapus file sementara (.tmp) jika proses simpan gagal di tengah jalan.
        private static void CleanTemp(string path)
        {
            if (File.Exists(path))
            {
                try { File.Delete(path); } catch { }
            }
        }
    }
}
