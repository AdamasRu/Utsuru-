using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;
using Utsuru.Achievements;
using Utsuru.Authentication;
using Utsuru.Authentication.Configuration;
using Utsuru.Authentication.Models;
using Utsuru.Authentication.Security;
using Utsuru.Authentication.Storage;
using Utsuru.Capture;
using Utsuru.Store;

namespace Utsuru.CloudSync
{
    /// <summary>
    /// Pengelola sinkronisasi data progres game ke Supabase secara opsional / on-demand (Manual Save).
    /// Dipicu secara eksplisit oleh tombol "Save to Cloud" di HomeScreen atau menu permainan.
    /// Menyimpan:
    /// 1. Poin akumulasi ke tabel player_progress
    /// 2. Kosakata & objek yang ditemukan ke player_discovered_vocabularies / objects
    /// 3. File foto Polaroid lokal ke Supabase Storage (Bucket 'photos') & metadata ke player_photos
    /// </summary>
    public class SupabaseCloudSyncManager : MonoBehaviour
    {
        public static SupabaseCloudSyncManager Instance { get; private set; }

        public static SupabaseCloudSyncManager EnsureInstance()
        {
            if (Instance == null)
            {
                var existing = FindFirstObjectByType<SupabaseCloudSyncManager>();
                if (existing != null)
                {
                    Instance = existing;
                }
                else
                {
                    GameObject go = new GameObject("SupabaseCloudSyncManager");
                    Instance = go.AddComponent<SupabaseCloudSyncManager>();
                }
            }
            return Instance;
        }

        [Header("Konfigurasi")]
        [SerializeField] private SupabaseProjectConfig config;

        public bool IsSaving { get; private set; } = false;
        public bool IsLoadingFromCloud { get; private set; } = false;

        private readonly HashSet<string> syncedUserIds = new HashSet<string>(StringComparer.Ordinal);

        [Serializable]
        private class JsonArrayWrapper<T>
        {
            public T[] items;
        }

        [Serializable]
        private class CloudProgressRow
        {
            public int points;
        }

        [Serializable]
        private class CloudVocabRow
        {
            public int vocabulary_id;
        }

        [Serializable]
        private class CloudObjectRow
        {
            public string object_id;
        }

        [Serializable]
        private class CloudPhotoRow
        {
            public string photo_id;
            public int vocabulary_id;
            public string object_id;
            public string object_name;
            public string storage_path;
            public string date_taken;
            public bool is_favorite;
            public bool is_liked;
        }

        [Serializable]
        private class CloudThemeRow
        {
            public string theme_id;
            public bool is_applied;
            public string purchased_at;
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                transform.SetParent(null);
                DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            if (config == null)
            {
                config = Resources.Load<SupabaseProjectConfig>("SupabaseProjectConfig");
            }
        }

        public bool IsUserLoggedIn(out string userId, out string accessToken)
        {
            userId = null;
            accessToken = null;

            var sessionMgr = SessionManager.Instance;
            if (sessionMgr != null && sessionMgr.IsGuest)
            {
                return false;
            }

            // 1. Cek sesi aktif di memori SessionManager
            if (sessionMgr != null && sessionMgr.IsRegistered)
            {
                var session = sessionMgr.ActiveAuthSession;
                if (session != null && !string.IsNullOrEmpty(session.AccessToken) && !string.IsNullOrEmpty(session.UserId))
                {
                    userId = session.UserId;
                    accessToken = session.AccessToken;
                    return true;
                }
            }

            // 2. Fallback: pulihkan dari brankas kredensial terenkripsi di disk jika Remember Me aktif
            try
            {
                var vault = SecureCredentialStorage.LoadCredentials();
                if (vault != null && !string.IsNullOrEmpty(vault.access_token) && !string.IsNullOrEmpty(vault.auth_user_id))
                {
                    userId = vault.auth_user_id;
                    accessToken = vault.access_token;

                    sessionMgr = SessionManager.EnsureInstance();
                    if (sessionMgr != null && sessionMgr.ActiveAuthSession == null && !sessionMgr.IsGuest)
                    {
                        LocalProfileData diskProfile = LocalAccountStorage.LoadProfile();
                        bool matchesDisk = diskProfile != null && string.Equals(diskProfile.auth_user_id, vault.auth_user_id, StringComparison.Ordinal);

                        string resolvedEmail = !string.IsNullOrEmpty(sessionMgr.Email)
                            ? sessionMgr.Email
                            : (matchesDisk ? diskProfile.email : "");
                        string resolvedUsername = !string.IsNullOrEmpty(sessionMgr.Username)
                            ? sessionMgr.Username
                            : (matchesDisk ? diskProfile.username : "");

                        DateTime authenticatedAtUtc = DateTime.MinValue;
                        if (!string.IsNullOrEmpty(vault.saved_at_utc) &&
                            DateTime.TryParse(vault.saved_at_utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsedSavedAt))
                        {
                            authenticatedAtUtc = parsedSavedAt.ToUniversalTime();
                        }

                        var restoredSession = new AuthSession(
                            vault.auth_user_id,
                            resolvedEmail ?? "",
                            resolvedUsername ?? "",
                            vault.access_token,
                            vault.refresh_token,
                            (int)vault.expires_in,
                            vault.token_type,
                            authenticatedAtUtc
                        );

                        sessionMgr.SaveRegisteredSession(restoredSession, true);
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupabaseCloudSync] Exception saat memeriksa vault: {ex.Message}");
            }

            return false;
        }

        private string ResolveAccountUsername()
        {
            if (SessionManager.Instance != null && SessionManager.Instance.IsLoggedIn)
            {
                if (!string.IsNullOrEmpty(SessionManager.Instance.Username))
                    return SessionManager.Instance.Username;
                if (!string.IsNullOrEmpty(SessionManager.Instance.LocalProfileId))
                    return SessionManager.Instance.LocalProfileId;
            }

            LocalProfileData diskProfile = LocalAccountStorage.LoadProfile();
            if (diskProfile != null)
            {
                if (!string.IsNullOrEmpty(diskProfile.username))
                    return diskProfile.username;
                if (!string.IsNullOrEmpty(diskProfile.local_profile_id))
                    return diskProfile.local_profile_id;
            }

            return "player1";
        }

        private string ResolveLegacyLocalProfileId(string userId, string primaryAccountName)
        {
            LocalProfileData diskProfile = LocalAccountStorage.LoadProfile();
            if (diskProfile != null &&
                string.Equals(diskProfile.auth_user_id, userId, StringComparison.Ordinal) &&
                !string.IsNullOrEmpty(diskProfile.local_profile_id) &&
                !string.Equals(diskProfile.local_profile_id, primaryAccountName, StringComparison.Ordinal))
            {
                return diskProfile.local_profile_id;
            }

            return null;
        }

        private IEnumerator EnsureValidAccessTokenRoutine(string currentUserId, string currentToken, Action<bool, string, string> onResolved)
        {
            if (config == null)
            {
                config = Resources.Load<SupabaseProjectConfig>("SupabaseProjectConfig");
            }

            if (config == null || string.IsNullOrEmpty(config.ProjectUrl) || string.IsNullOrEmpty(config.PublishableKey))
            {
                onResolved?.Invoke(false, currentToken, "Supabase configuration is missing.");
                yield break;
            }

            var sessionMgr = SessionManager.Instance;
            AuthSession activeSession = sessionMgr != null ? sessionMgr.ActiveAuthSession : null;
            string refreshToken = activeSession != null ? activeSession.RefreshToken : null;

            if (string.IsNullOrEmpty(refreshToken))
            {
                var vault = SecureCredentialStorage.LoadCredentials();
                if (vault != null && string.Equals(vault.auth_user_id, currentUserId, StringComparison.Ordinal))
                {
                    refreshToken = vault.refresh_token;
                }
            }

            bool needsRefresh = activeSession == null
                || DateTime.UtcNow >= activeSession.ExpiresAtUtc.AddSeconds(-60)
                || IsJwtExpiredOrNearExpiry(currentToken);
            if (!needsRefresh || string.IsNullOrEmpty(refreshToken))
            {
                onResolved?.Invoke(true, currentToken, null);
                yield break;
            }

            string refreshUrl = $"{config.ProjectUrl}/auth/v1/token?grant_type=refresh_token";
            string payload = $"{{\"refresh_token\":\"{EscapeJson(refreshToken)}\"}}";

            using (UnityWebRequest req = new UnityWebRequest(refreshUrl, "POST"))
            {
                byte[] bodyRaw = Encoding.UTF8.GetBytes(payload);
                req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                req.downloadHandler = new DownloadHandlerBuffer();
                ApplyHeaders(req, null);

                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success && req.downloadHandler != null && !string.IsNullOrEmpty(req.downloadHandler.text))
                {
                    try
                    {
                        var refreshed = JsonConvert.DeserializeObject<SupabaseLoginResponse>(req.downloadHandler.text);
                        if (refreshed != null && !string.IsNullOrEmpty(refreshed.AccessToken))
                        {
                            string uid = refreshed.User != null && !string.IsNullOrEmpty(refreshed.User.Id) ? refreshed.User.Id : currentUserId;
                            string email = refreshed.User != null && !string.IsNullOrEmpty(refreshed.User.Email)
                                ? refreshed.User.Email
                                : (sessionMgr != null ? sessionMgr.Email : "");
                            string username = refreshed.User != null ? refreshed.User.GetUsername() : "";
                            if (string.IsNullOrEmpty(username) && sessionMgr != null)
                            {
                                username = sessionMgr.Username;
                            }

                            var updatedSession = new AuthSession(
                                uid,
                                email ?? "",
                                username ?? "",
                                refreshed.AccessToken,
                                !string.IsNullOrEmpty(refreshed.RefreshToken) ? refreshed.RefreshToken : refreshToken,
                                refreshed.ExpiresIn > 0 ? refreshed.ExpiresIn : 3600,
                                !string.IsNullOrEmpty(refreshed.TokenType) ? refreshed.TokenType : "bearer",
                                DateTime.UtcNow
                            );

                            bool rememberMe = LocalAccountStorage.HasRememberedAccount() || SecureCredentialStorage.LoadCredentials() != null;
                            SessionManager.EnsureInstance().SaveRegisteredSession(updatedSession, rememberMe);

                            Debug.Log("[SupabaseCloudSync] Sesi token Supabase berhasil diperbarui.");
                            onResolved?.Invoke(true, updatedSession.AccessToken, null);
                            yield break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[SupabaseCloudSync] Gagal mem-parse hasil refresh token: {ex.Message}");
                    }
                }

                long code = req.responseCode;
                string errBody = req.downloadHandler != null ? req.downloadHandler.text : req.error;
                Debug.LogWarning($"[SupabaseCloudSync] Refresh token gagal (HTTP {code}): {errBody}");

                // Jika masih punya token dan gagalnya bukan 400/401/403 (mis. timeout jaringan sementara), tetap biarkan request mencoba lalu gagal dengan pesan yang tepat
                if (code == 400 || code == 401 || code == 403)
                {
                    onResolved?.Invoke(false, null, "Sesi login kedaluwarsa. Harap login ulang.");
                    yield break;
                }

                onResolved?.Invoke(true, currentToken, null);
            }
        }

        /// <summary>
        /// Mereset penanda sesi sinkronisasi agar login akun baru otomatis menarik progres cloud-nya.
        /// </summary>
        public void ResetSessionSyncFlag()
        {
            syncedUserIds.Clear();
        }

        /// <summary>
        /// Menarik progres terbaru dari Cloud secara otomatis jika user sudah login dan belum disinkronkan pada sesi ini.
        /// </summary>
        public void SyncFromCloudIfLoggedIn(Action<bool, string> onComplete = null, bool force = false)
        {
            if (!IsUserLoggedIn(out string userId, out _))
            {
                onComplete?.Invoke(false, "User belum login.");
                return;
            }

            if (!force && (syncedUserIds.Contains(userId) || IsLoadingFromCloud || IsSaving))
            {
                return;
            }

            LoadAllProgressFromCloud(onComplete);
        }

        /// <summary>
        /// Mengunduh dan menggabungkan progres akun login dari Supabase Cloud ke LocalStorage aktif.
        /// </summary>
        public void LoadAllProgressFromCloud(Action<bool, string> onComplete = null)
        {
            if (IsLoadingFromCloud)
            {
                onComplete?.Invoke(false, "Cloud sync is already in progress.");
                return;
            }

            StartCoroutine(LoadAllProgressRoutine(onComplete));
        }

        private IEnumerator LoadAllProgressRoutine(Action<bool, string> onComplete)
        {
            if (!IsUserLoggedIn(out string userId, out string token))
            {
                onComplete?.Invoke(false, "Not logged in.");
                yield break;
            }

            if (config == null)
            {
                config = Resources.Load<SupabaseProjectConfig>("SupabaseProjectConfig");
            }

            if (config == null || string.IsNullOrEmpty(config.ProjectUrl))
            {
                onComplete?.Invoke(false, "Supabase configuration is missing.");
                yield break;
            }

            IsLoadingFromCloud = true;

            bool tokenValid = false;
            string tokenError = null;
            yield return EnsureValidAccessTokenRoutine(userId, token, (ok, resolvedToken, err) =>
            {
                tokenValid = ok;
                if (!string.IsNullOrEmpty(resolvedToken))
                    token = resolvedToken;
                tokenError = err;
            });

            if (!tokenValid || string.IsNullOrEmpty(token))
            {
                IsLoadingFromCloud = false;
                onComplete?.Invoke(false, tokenError ?? "Sesi login kedaluwarsa. Harap login ulang.");
                yield break;
            }

            string accountName = ResolveAccountUsername();
            IDataStorage storage = new LocalStorage();
            string escapedUserId = UnityWebRequest.EscapeURL(userId);
            bool anyGetFailed = false;

            // 1. Pull player_progress (points)
            string progressJson = null;
            yield return SendCloudGet(
                $"{config.ProjectUrl}/rest/v1/player_progress?user_id=eq.{escapedUserId}&select=points&limit=1",
                token,
                json => progressJson = json,
                () => anyGetFailed = true);

            CloudProgressRow[] progressRows = ParseJsonArray<CloudProgressRow>(progressJson);
            if (progressRows != null && progressRows.Length > 0)
            {
                int cloudPoints = Mathf.Max(0, progressRows[0].points);
                bool hasLocalPoints = LocalStorage.HasLocalFile(accountName, "points");
                storage.TryLoad<PointsData>(accountName, "points", out PointsData localPoints);

                if (!hasLocalPoints || localPoints == null || cloudPoints > localPoints.points)
                {
                    storage.Save(accountName, "points", new PointsData { points = cloudPoints });
                }
            }

            // 2. Pull discovered vocabularies, objects, and polaroid photos
            string vocabJson = null;
            yield return SendCloudGet(
                $"{config.ProjectUrl}/rest/v1/player_discovered_vocabularies?user_id=eq.{escapedUserId}&select=vocabulary_id",
                token,
                json => vocabJson = json,
                () => anyGetFailed = true);

            string objectJson = null;
            yield return SendCloudGet(
                $"{config.ProjectUrl}/rest/v1/player_discovered_objects?user_id=eq.{escapedUserId}&select=object_id",
                token,
                json => objectJson = json,
                () => anyGetFailed = true);

            string photoJson = null;
            yield return SendCloudGet(
                $"{config.ProjectUrl}/rest/v1/player_photos?user_id=eq.{escapedUserId}&select=photo_id,vocabulary_id,object_id,object_name,storage_path,date_taken,is_favorite,is_liked",
                token,
                json => photoJson = json,
                () => anyGetFailed = true);

            CloudVocabRow[] vocabRows = ParseJsonArray<CloudVocabRow>(vocabJson);
            CloudObjectRow[] objectRows = ParseJsonArray<CloudObjectRow>(objectJson);
            CloudPhotoRow[] photoRows = ParseJsonArray<CloudPhotoRow>(photoJson);

            bool hasDictRows = (vocabRows != null && vocabRows.Length > 0)
                || (objectRows != null && objectRows.Length > 0)
                || (photoRows != null && photoRows.Length > 0);

            if (hasDictRows)
            {
                if (!storage.TryLoad<DictionaryData>(accountName, "dictionary", out DictionaryData dictData) || dictData == null)
                {
                    dictData = new DictionaryData();
                }

                if (dictData.discoveredVocabularyIds == null) dictData.discoveredVocabularyIds = new List<int>();
                if (dictData.discoveredObjectIds == null) dictData.discoveredObjectIds = new List<string>();
                if (dictData.albums == null) dictData.albums = new List<AlbumRecord>();
                if (dictData.photos == null) dictData.photos = new List<PhotoRecord>();

                bool dictChanged = false;
                if (dictData.albums.Count == 0)
                {
                    int defaultAlbumId = dictData.nextAlbumId > 0 ? dictData.nextAlbumId : 1;
                    dictData.albums.Add(new AlbumRecord
                    {
                        albumId = defaultAlbumId,
                        albumName = "Album Utama",
                        createdAt = DateTime.UtcNow.ToString("o")
                    });
                    dictData.activeAlbumId = defaultAlbumId;
                    dictData.nextAlbumId = defaultAlbumId + 1;
                    dictChanged = true;
                }
                else if (dictData.activeAlbumId <= 0)
                {
                    dictData.activeAlbumId = dictData.albums[0].albumId;
                    dictChanged = true;
                }

                if (vocabRows != null)
                {
                    var vocabSet = new HashSet<int>(dictData.discoveredVocabularyIds);
                    for (int i = 0; i < vocabRows.Length; i++)
                    {
                        int vid = vocabRows[i].vocabulary_id;
                        if (vid > 0 && vocabSet.Add(vid))
                        {
                            dictData.discoveredVocabularyIds.Add(vid);
                            dictChanged = true;
                        }
                    }
                }

                if (objectRows != null)
                {
                    var objectSet = new HashSet<string>(dictData.discoveredObjectIds, StringComparer.Ordinal);
                    for (int i = 0; i < objectRows.Length; i++)
                    {
                        string oid = objectRows[i].object_id;
                        if (!string.IsNullOrEmpty(oid) && objectSet.Add(oid))
                        {
                            dictData.discoveredObjectIds.Add(oid);
                            dictChanged = true;
                        }
                    }
                }

                if (photoRows != null)
                {
                    var existingPhotosById = new Dictionary<string, PhotoRecord>(StringComparer.Ordinal);
                    for (int i = 0; i < dictData.photos.Count; i++)
                    {
                        var existingPhoto = dictData.photos[i];
                        if (existingPhoto != null && !string.IsNullOrEmpty(existingPhoto.photoId) && !existingPhotosById.ContainsKey(existingPhoto.photoId))
                            existingPhotosById.Add(existingPhoto.photoId, existingPhoto);
                    }

                    string photosFolder = Path.Combine(Application.persistentDataPath, "Photos");
                    for (int i = 0; i < photoRows.Length; i++)
                    {
                        CloudPhotoRow row = photoRows[i];
                        if (row == null || string.IsNullOrEmpty(row.photo_id)) continue;

                        string relPath = $"Photos/{row.photo_id}.png";
                        string localPhotoPath = Path.Combine(Application.persistentDataPath, relPath);

                        if (!File.Exists(localPhotoPath) && !string.IsNullOrEmpty(row.storage_path))
                        {
                            string downloadUrl = $"{config.ProjectUrl}/storage/v1/object/{row.storage_path.TrimStart('/')}";
                            using (UnityWebRequest dlReq = UnityWebRequest.Get(downloadUrl))
                            {
                                dlReq.SetRequestHeader("apikey", config.PublishableKey);
                                if (!string.IsNullOrEmpty(token))
                                    dlReq.SetRequestHeader("Authorization", $"Bearer {token}");
                                yield return dlReq.SendWebRequest();

                                if (dlReq.result == UnityWebRequest.Result.Success &&
                                    dlReq.downloadHandler != null &&
                                    dlReq.downloadHandler.data != null &&
                                    dlReq.downloadHandler.data.Length > 0)
                                {
                                    Directory.CreateDirectory(photosFolder);
                                    File.WriteAllBytes(localPhotoPath, dlReq.downloadHandler.data);
                                }
                            }
                        }

                        if (existingPhotosById.TryGetValue(row.photo_id, out PhotoRecord existingRecord))
                        {
                            if (existingRecord.isFavorite != row.is_favorite || existingRecord.isLiked != row.is_liked)
                            {
                                existingRecord.isFavorite = row.is_favorite;
                                existingRecord.isLiked = row.is_liked;
                                dictChanged = true;
                            }
                        }
                        else
                        {
                            var addedRecord = new PhotoRecord
                            {
                                photoId = row.photo_id,
                                albumId = dictData.activeAlbumId,
                                vocabularyId = row.vocabulary_id,
                                objectId = row.object_id,
                                objectName = row.object_name,
                                imagePath = relPath,
                                dateTaken = !string.IsNullOrEmpty(row.date_taken) ? row.date_taken : DateTime.UtcNow.ToString("o"),
                                isFavorite = row.is_favorite,
                                isLiked = row.is_liked
                            };
                            dictData.photos.Add(addedRecord);
                            existingPhotosById.Add(row.photo_id, addedRecord);
                            dictChanged = true;
                        }
                    }
                }

                if (dictChanged || !LocalStorage.HasLocalFile(accountName, "dictionary"))
                {
                    storage.Save(accountName, "dictionary", dictData);
                }
            }

            // 3. Pull player_themes
            string themesJson = null;
            yield return SendCloudGet(
                $"{config.ProjectUrl}/rest/v1/player_themes?user_id=eq.{escapedUserId}&select=theme_id,is_applied,purchased_at",
                token,
                json => themesJson = json,
                () => anyGetFailed = true);

            CloudThemeRow[] themeRows = ParseJsonArray<CloudThemeRow>(themesJson);
            if (themeRows != null && themeRows.Length > 0)
            {
                bool hasLocalThemes = LocalStorage.HasLocalFile(accountName, StoreThemeManager.SaveKey);
                if (!storage.TryLoad<StoreThemeSaveData>(accountName, StoreThemeManager.SaveKey, out StoreThemeSaveData themeData) || themeData == null)
                {
                    themeData = new StoreThemeSaveData();
                }

                if (themeData.ownedThemeIds == null) themeData.ownedThemeIds = new List<string>();
                if (themeData.purchaseRecords == null) themeData.purchaseRecords = new List<ThemePurchaseRecord>();

                bool themesChanged = false;
                var ownedSet = new HashSet<string>(themeData.ownedThemeIds, StringComparer.OrdinalIgnoreCase);
                if (ownedSet.Add(StoreThemeCatalog.DefaultThemeId))
                {
                    themeData.ownedThemeIds.Insert(0, StoreThemeCatalog.DefaultThemeId);
                    themesChanged = true;
                }

                var recordedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < themeData.purchaseRecords.Count; i++)
                {
                    if (themeData.purchaseRecords[i] != null && !string.IsNullOrEmpty(themeData.purchaseRecords[i].themeId))
                        recordedSet.Add(themeData.purchaseRecords[i].themeId);
                }

                string cloudActiveThemeId = null;
                for (int i = 0; i < themeRows.Length; i++)
                {
                    CloudThemeRow row = themeRows[i];
                    if (row == null || string.IsNullOrEmpty(row.theme_id) || StoreThemeCatalog.GetById(row.theme_id) == null)
                        continue;

                    if (ownedSet.Add(row.theme_id))
                    {
                        themeData.ownedThemeIds.Add(row.theme_id);
                        themesChanged = true;
                    }

                    if (recordedSet.Add(row.theme_id))
                    {
                        themeData.purchaseRecords.Add(new ThemePurchaseRecord
                        {
                            themeId = row.theme_id,
                            purchasedAt = !string.IsNullOrEmpty(row.purchased_at) ? row.purchased_at : DateTime.UtcNow.ToString("o")
                        });
                        themesChanged = true;
                    }

                    if (row.is_applied)
                    {
                        cloudActiveThemeId = row.theme_id;
                    }
                }

                bool localUsingDefault = string.IsNullOrEmpty(themeData.activeThemeId)
                    || string.Equals(themeData.activeThemeId, StoreThemeCatalog.DefaultThemeId, StringComparison.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(cloudActiveThemeId) && (!hasLocalThemes || localUsingDefault))
                {
                    if (!string.Equals(themeData.activeThemeId, cloudActiveThemeId, StringComparison.OrdinalIgnoreCase))
                    {
                        themeData.activeThemeId = cloudActiveThemeId;
                        themesChanged = true;
                    }
                }

                if (themesChanged || !hasLocalThemes)
                {
                    storage.Save(accountName, StoreThemeManager.SaveKey, themeData);
                }
            }

            // 4. Reload live runtime managers so HomeScreen & gameplay scenes reflect merged data immediately
            if (PointRewardSystem.Instance != null)
                PointRewardSystem.Instance.LoadPoints();

            if (DictionaryManager.Instance != null)
                DictionaryManager.Instance.ReloadFromStorage();

            if (StoreThemeManager.Instance != null)
                StoreThemeManager.Instance.ReloadFromStorage();

            if (AchievementManager.Instance != null)
                AchievementManager.Instance.ReloadAndEvaluate();

            IsLoadingFromCloud = false;
            if (anyGetFailed)
            {
                Debug.LogWarning($"[SupabaseCloudSync] Cloud sync selesai sebagian karena ada request GET yang gagal untuk '{accountName}'.");
                onComplete?.Invoke(false, "Gagal menarik sebagian progres dari Cloud.");
                yield break;
            }

            syncedUserIds.Add(userId);
            Debug.Log($"[SupabaseCloudSync] Cloud progress synced for account '{accountName}'.");
            onComplete?.Invoke(true, "Cloud progress restored.");
        }

        private IEnumerator SendCloudGet(string url, string token, Action<string> onSuccess, Action onError = null)
        {
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                ApplyHeaders(req, token);
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success && req.downloadHandler != null)
                {
                    onSuccess?.Invoke(req.downloadHandler.text);
                }
                else
                {
                    string body = req.downloadHandler != null ? req.downloadHandler.text : "";
                    Debug.LogWarning($"[SupabaseCloudSync] Cloud GET failed ({url}) [HTTP {req.responseCode}]: {req.error} | {body}");
                    onError?.Invoke();
                }
            }
        }

        private static T[] ParseJsonArray<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return Array.Empty<T>();

            string trimmed = json.Trim();
            if (!trimmed.StartsWith("["))
                return Array.Empty<T>();

            try
            {
                JsonArrayWrapper<T> wrapper = JsonUtility.FromJson<JsonArrayWrapper<T>>($"{{\"items\":{trimmed}}}");
                return wrapper != null && wrapper.items != null ? wrapper.items : Array.Empty<T>();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupabaseCloudSync] Failed to parse cloud JSON array: {ex.Message}");
                return Array.Empty<T>();
            }
        }

        /// <summary>
        /// Memicu penyimpanan seluruh progres saat ini ke Supabase Cloud (Manual / On-Demand).
        /// </summary>
        public void SaveAllProgressToCloud(Action<bool, string> onComplete)
        {
            if (IsSaving)
            {
                onComplete?.Invoke(false, "Proses penyimpanan cloud sedang berjalan.");
                return;
            }

            StartCoroutine(SaveAllProgressRoutine(onComplete));
        }

        private IEnumerator SaveAllProgressRoutine(Action<bool, string> onComplete)
        {
            if (!IsUserLoggedIn(out string userId, out string token))
            {
                string msg = "Harap login akun terlebih dahulu untuk menyimpan ke Cloud.";
                Debug.LogWarning($"[SupabaseCloudSync] {msg}");
                onComplete?.Invoke(false, msg);
                yield break;
            }

            if (config == null)
            {
                config = Resources.Load<SupabaseProjectConfig>("SupabaseProjectConfig");
            }

            if (config == null || string.IsNullOrEmpty(config.ProjectUrl) || string.IsNullOrEmpty(config.PublishableKey))
            {
                string msg = "Konfigurasi Supabase tidak ditemukan.";
                Debug.LogError($"[SupabaseCloudSync] {msg}");
                onComplete?.Invoke(false, msg);
                yield break;
            }

            IsSaving = true;
            Debug.Log("[SupabaseCloudSync] Memulai penyimpanan progres ke Cloud Supabase...");

            bool tokenValid = false;
            string tokenError = null;
            yield return EnsureValidAccessTokenRoutine(userId, token, (ok, resolvedToken, err) =>
            {
                tokenValid = ok;
                if (!string.IsNullOrEmpty(resolvedToken))
                    token = resolvedToken;
                tokenError = err;
            });

            if (!tokenValid || string.IsNullOrEmpty(token))
            {
                IsSaving = false;
                string msg = tokenError ?? "Sesi login kedaluwarsa. Harap login ulang.";
                Debug.LogWarning($"[SupabaseCloudSync] {msg}");
                onComplete?.Invoke(false, msg);
                yield break;
            }

            IDataStorage storage = new LocalStorage();
            string accountName = ResolveAccountUsername();
            string legacyAccountName = ResolveLegacyLocalProfileId(userId, accountName);
            int failedRequests = 0;

            // 1. Ambil Poin (dari memori PointRewardSystem jika aktif, atau dari disk Save/points.json)
            int pointsToSync = 0;
            bool hasLivePoints = PointRewardSystem.Instance != null;
            if (hasLivePoints)
            {
                pointsToSync = PointRewardSystem.Instance.Points;
            }
            else if (storage.TryLoad<PointsData>(accountName, "points", out PointsData pData) && pData != null)
            {
                pointsToSync = pData.points;
            }

            if (pointsToSync == 0 && !string.IsNullOrEmpty(legacyAccountName) &&
                storage.TryLoad<PointsData>(legacyAccountName, "points", out PointsData legacyPoints) &&
                legacyPoints != null && legacyPoints.points > 0)
            {
                pointsToSync = legacyPoints.points;
                storage.Save(accountName, "points", new PointsData { points = pointsToSync });
            }

            // 2. Ambil Data Kamus & Penemuan Objek
            List<int> vocabIds = null;
            List<string> objIds = null;
            List<PhotoRecord> photos = null;

            if (DictionaryManager.Instance != null)
            {
                if (DictionaryManager.Instance.DiscoveredVocabularyIds != null)
                    vocabIds = new List<int>(DictionaryManager.Instance.DiscoveredVocabularyIds);
                if (DictionaryManager.Instance.DiscoveredObjectIds != null)
                    objIds = new List<string>(DictionaryManager.Instance.DiscoveredObjectIds);
                if (DictionaryManager.Instance.Photos != null)
                    photos = new List<PhotoRecord>(DictionaryManager.Instance.Photos);
            }
            else
            {
                storage.TryLoad<DictionaryData>(accountName, "dictionary", out DictionaryData dData);
                bool primaryDictEmpty = dData == null
                    || ((dData.discoveredVocabularyIds == null || dData.discoveredVocabularyIds.Count == 0)
                        && (dData.discoveredObjectIds == null || dData.discoveredObjectIds.Count == 0)
                        && (dData.photos == null || dData.photos.Count == 0));

                if (primaryDictEmpty && !string.IsNullOrEmpty(legacyAccountName) &&
                    storage.TryLoad<DictionaryData>(legacyAccountName, "dictionary", out DictionaryData legacyDict) &&
                    legacyDict != null &&
                    ((legacyDict.discoveredVocabularyIds != null && legacyDict.discoveredVocabularyIds.Count > 0)
                     || (legacyDict.discoveredObjectIds != null && legacyDict.discoveredObjectIds.Count > 0)
                     || (legacyDict.photos != null && legacyDict.photos.Count > 0)))
                {
                    dData = legacyDict;
                    storage.Save(accountName, "dictionary", dData);
                }

                if (dData != null)
                {
                    vocabIds = dData.discoveredVocabularyIds;
                    objIds = dData.discoveredObjectIds;
                    photos = dData.photos;
                }
            }

            // Kirim poin & ringkasan progres ke Supabase player_progress
            int totalVocabCount = vocabIds != null ? vocabIds.Count : 0;
            int totalPhotoCount = photos != null ? photos.Count : 0;
            yield return UpsertPointsToCloud(userId, token, pointsToSync, totalVocabCount, totalPhotoCount, () => failedRequests++);

            // Kirim kata yang ditemukan
            if (vocabIds != null && vocabIds.Count > 0)
            {
                foreach (int vid in vocabIds)
                {
                    yield return PostDiscovery(userId, token, null, vid, () => failedRequests++);
                }
            }

            // Kirim objek yang ditemukan
            if (objIds != null && objIds.Count > 0)
            {
                foreach (string oid in objIds)
                {
                    yield return PostDiscovery(userId, token, oid, 0, () => failedRequests++);
                }
            }

            // Kirim foto polaroid (upload PNG ke Storage + catat metadata ke database)
            int uploadedPhotos = 0;
            if (photos != null && photos.Count > 0)
            {
                foreach (var photo in photos)
                {
                    bool photoFailed = false;
                    yield return UploadPhotoToStorageAndDatabase(userId, token, photo, () => photoFailed = true);
                    if (photoFailed)
                    {
                        failedRequests++;
                    }
                    else
                    {
                        uploadedPhotos++;
                    }
                }
            }

            // 3. Ambil & Sinkronkan Kepemilikan Tema Kamus + Tema Aktif ke player_themes
            List<string> ownedThemes = null;
            string activeThemeId = StoreThemeCatalog.DefaultThemeId;
            List<ThemePurchaseRecord> themePurchaseRecords = null;

            if (StoreThemeManager.Instance != null)
            {
                ownedThemes = StoreThemeManager.Instance.GetOwnedThemeIdsSnapshot();
                activeThemeId = StoreThemeManager.Instance.ActiveThemeId;
                themePurchaseRecords = StoreThemeManager.Instance.GetPurchaseRecordsSnapshot();
            }
            else
            {
                storage.TryLoad<StoreThemeSaveData>(accountName, StoreThemeManager.SaveKey, out StoreThemeSaveData tData);
                bool primaryThemeOnlyDefault = tData == null || tData.ownedThemeIds == null || tData.ownedThemeIds.Count <= 1;

                if (primaryThemeOnlyDefault && !string.IsNullOrEmpty(legacyAccountName) &&
                    storage.TryLoad<StoreThemeSaveData>(legacyAccountName, StoreThemeManager.SaveKey, out StoreThemeSaveData legacyThemes) &&
                    legacyThemes != null && legacyThemes.ownedThemeIds != null && legacyThemes.ownedThemeIds.Count > 1)
                {
                    tData = legacyThemes;
                    storage.Save(accountName, StoreThemeManager.SaveKey, tData);
                }

                if (tData != null)
                {
                    ownedThemes = tData.ownedThemeIds != null ? new List<string>(tData.ownedThemeIds) : new List<string>();
                    if (!string.IsNullOrEmpty(tData.activeThemeId))
                        activeThemeId = tData.activeThemeId;
                    themePurchaseRecords = tData.purchaseRecords;
                }
                else
                {
                    ownedThemes = new List<string>();
                }
            }

            if (!ownedThemes.Contains(StoreThemeCatalog.DefaultThemeId))
            {
                ownedThemes.Add(StoreThemeCatalog.DefaultThemeId);
            }

            foreach (string themeId in ownedThemes)
            {
                if (string.IsNullOrEmpty(themeId)) continue;
                bool isApplied = string.Equals(themeId, activeThemeId, StringComparison.OrdinalIgnoreCase);
                string purchasedAt = FindThemePurchaseTimestamp(themePurchaseRecords, themeId);
                yield return UpsertThemeToCloud(userId, token, themeId, isApplied, purchasedAt, () => failedRequests++);
            }

            IsSaving = false;
            if (failedRequests > 0)
            {
                Debug.LogWarning($"[SupabaseCloudSync] Save to Cloud selesai dengan {failedRequests} request gagal! (Akun lokal: '{accountName}', Poin: {pointsToSync}, Foto sukses: {uploadedPhotos}/{totalPhotoCount})");
                onComplete?.Invoke(false, $"Gagal menyimpan sebagian/seluruh progres ke Cloud ({failedRequests} error).");
            }
            else
            {
                Debug.Log($"[SupabaseCloudSync] Save to Cloud berhasil diselesaikan! (Akun lokal: '{accountName}', Poin: {pointsToSync}, Foto: {uploadedPhotos}, Tema: {ownedThemes.Count})");
                onComplete?.Invoke(true, "Progres berhasil disimpan ke Cloud!");
            }
        }

        private IEnumerator UpsertPointsToCloud(string userId, string token, int points, int totalWords, int totalPhotos, Action onError = null)
        {
            string url = $"{config.ProjectUrl}/rest/v1/player_progress?on_conflict=user_id";
            string payload = "{"
                + $"\"user_id\":\"{EscapeJson(userId)}\","
                + $"\"points\":{Mathf.Max(0, points)},"
                + $"\"total_words_discovered\":{Mathf.Max(0, totalWords)},"
                + $"\"total_photos_taken\":{Mathf.Max(0, totalPhotos)},"
                + $"\"updated_at\":\"{DateTime.UtcNow:o}\""
                + "}";

            using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
            {
                byte[] bodyRaw = Encoding.UTF8.GetBytes(payload);
                req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                req.downloadHandler = new DownloadHandlerBuffer();
                ApplyHeaders(req, token);
                req.SetRequestHeader("Prefer", "resolution=merge-duplicates");

                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    string errBody = req.downloadHandler != null ? req.downloadHandler.text : "";
                    Debug.LogWarning($"[SupabaseCloudSync] Gagal update poin ke cloud [HTTP {req.responseCode}]: {req.error} | {errBody}");
                    onError?.Invoke();
                }
            }
        }

        private IEnumerator PostDiscovery(string userId, string token, string objectId, int vocabularyId, Action onError = null)
        {
            if (vocabularyId > 0)
            {
                string vocabUrl = $"{config.ProjectUrl}/rest/v1/player_discovered_vocabularies?on_conflict=user_id,vocabulary_id";
                string payload = $"{{\"user_id\":\"{EscapeJson(userId)}\",\"vocabulary_id\":{vocabularyId}}}";

                using (UnityWebRequest req = new UnityWebRequest(vocabUrl, "POST"))
                {
                    byte[] body = Encoding.UTF8.GetBytes(payload);
                    req.uploadHandler = new UploadHandlerRaw(body);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    ApplyHeaders(req, token);
                    req.SetRequestHeader("Prefer", "resolution=ignore-duplicates");
                    yield return req.SendWebRequest();

                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        string errBody = req.downloadHandler != null ? req.downloadHandler.text : "";
                        Debug.LogWarning($"[SupabaseCloudSync] Gagal sync kosakata ({vocabularyId}) [HTTP {req.responseCode}]: {req.error} | {errBody}");
                        onError?.Invoke();
                    }
                }
            }

            if (!string.IsNullOrEmpty(objectId))
            {
                string objUrl = $"{config.ProjectUrl}/rest/v1/player_discovered_objects?on_conflict=user_id,object_id";
                string payload = $"{{\"user_id\":\"{EscapeJson(userId)}\",\"object_id\":\"{EscapeJson(objectId)}\"}}";

                using (UnityWebRequest req = new UnityWebRequest(objUrl, "POST"))
                {
                    byte[] body = Encoding.UTF8.GetBytes(payload);
                    req.uploadHandler = new UploadHandlerRaw(body);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    ApplyHeaders(req, token);
                    req.SetRequestHeader("Prefer", "resolution=ignore-duplicates");
                    yield return req.SendWebRequest();

                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        string errBody = req.downloadHandler != null ? req.downloadHandler.text : "";
                        Debug.LogWarning($"[SupabaseCloudSync] Gagal sync objek ({objectId}) [HTTP {req.responseCode}]: {req.error} | {errBody}");
                        onError?.Invoke();
                    }
                }
            }
        }

        private IEnumerator UploadPhotoToStorageAndDatabase(string userId, string token, PhotoRecord record, Action onError = null)
        {
            if (record == null || string.IsNullOrEmpty(record.photoId)) yield break;

            string localFilePath = Path.Combine(Application.persistentDataPath, record.imagePath ?? "");
            if (!File.Exists(localFilePath))
            {
                Debug.LogWarning($"[SupabaseCloudSync] File foto lokal tidak ditemukan: {localFilePath}");
                onError?.Invoke();
                yield break;
            }

            byte[] imageBytes = File.ReadAllBytes(localFilePath);
            string storageFileName = $"{record.photoId}.png";
            string storagePath = $"{userId}/{storageFileName}";
            string storageUrl = $"{config.ProjectUrl}/storage/v1/object/photos/{storagePath}";

            // 1. Upload file fisik ke Supabase Storage (Bucket 'photos')
            using (UnityWebRequest uploadReq = new UnityWebRequest(storageUrl, "POST"))
            {
                uploadReq.uploadHandler = new UploadHandlerRaw(imageBytes);
                uploadReq.downloadHandler = new DownloadHandlerBuffer();
                ApplyHeaders(uploadReq, token);
                uploadReq.SetRequestHeader("Content-Type", "image/png");
                uploadReq.SetRequestHeader("x-upsert", "true");

                yield return uploadReq.SendWebRequest();

                if (uploadReq.result != UnityWebRequest.Result.Success)
                {
                    string errBody = uploadReq.downloadHandler != null ? uploadReq.downloadHandler.text : "";
                    Debug.LogWarning($"[SupabaseCloudSync] Gagal upload PNG foto '{record.photoId}' ke Storage [HTTP {uploadReq.responseCode}]: {uploadReq.error} | {errBody}");
                    onError?.Invoke();
                    yield break;
                }
            }

            // 2. Catat metadata foto ke tabel player_photos di PostgreSQL
            string dbUrl = $"{config.ProjectUrl}/rest/v1/player_photos?on_conflict=photo_id";
            string safeObjName = EscapeJson(string.IsNullOrEmpty(record.objectName) ? "Unknown Object" : record.objectName);
            string safeDate = EscapeJson(!string.IsNullOrEmpty(record.dateTaken) ? record.dateTaken : DateTime.UtcNow.ToString("o"));
            string vocabJsonVal = record.vocabularyId > 0 ? record.vocabularyId.ToString(CultureInfo.InvariantCulture) : "null";
            string objIdJsonVal = !string.IsNullOrEmpty(record.objectId) ? $"\"{EscapeJson(record.objectId)}\"" : "null";

            string metadataPayload = "{"
                + $"\"photo_id\":\"{EscapeJson(record.photoId)}\","
                + $"\"user_id\":\"{EscapeJson(userId)}\","
                + $"\"vocabulary_id\":{vocabJsonVal},"
                + $"\"object_id\":{objIdJsonVal},"
                + $"\"object_name\":\"{safeObjName}\","
                + $"\"storage_path\":\"photos/{EscapeJson(storagePath)}\","
                + $"\"date_taken\":\"{safeDate}\","
                + $"\"is_favorite\":{(record.isFavorite ? "true" : "false")},"
                + $"\"is_liked\":{(record.isLiked ? "true" : "false")}"
                + "}";

            using (UnityWebRequest dbReq = new UnityWebRequest(dbUrl, "POST"))
            {
                byte[] bodyRaw = Encoding.UTF8.GetBytes(metadataPayload);
                dbReq.uploadHandler = new UploadHandlerRaw(bodyRaw);
                dbReq.downloadHandler = new DownloadHandlerBuffer();
                ApplyHeaders(dbReq, token);
                dbReq.SetRequestHeader("Prefer", "resolution=merge-duplicates");

                yield return dbReq.SendWebRequest();

                if (dbReq.result != UnityWebRequest.Result.Success)
                {
                    string errBody = dbReq.downloadHandler != null ? dbReq.downloadHandler.text : "";
                    Debug.LogWarning($"[SupabaseCloudSync] Gagal simpan metadata foto '{record.photoId}' ke player_photos [HTTP {dbReq.responseCode}]: {dbReq.error} | {errBody}");
                    onError?.Invoke();
                }
            }
        }

        private static string FindThemePurchaseTimestamp(List<ThemePurchaseRecord> records, string themeId)
        {
            if (records != null)
            {
                for (int i = 0; i < records.Count; i++)
                {
                    if (records[i] != null &&
                        string.Equals(records[i].themeId, themeId, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrEmpty(records[i].purchasedAt))
                    {
                        return records[i].purchasedAt;
                    }
                }
            }
            return DateTime.UtcNow.ToString("o");
        }

        private IEnumerator UpsertThemeToCloud(string userId, string token, string themeId, bool isApplied, string purchasedAt, Action onError = null)
        {
            string url = $"{config.ProjectUrl}/rest/v1/player_themes?on_conflict=user_id,theme_id";
            string safeThemeId = EscapeJson(themeId);
            string safeDate = EscapeJson(!string.IsNullOrEmpty(purchasedAt) ? purchasedAt : DateTime.UtcNow.ToString("o"));
            string payload = "{"
                + $"\"user_id\":\"{EscapeJson(userId)}\","
                + $"\"theme_id\":\"{safeThemeId}\","
                + $"\"is_applied\":{(isApplied ? "true" : "false")},"
                + $"\"purchased_at\":\"{safeDate}\""
                + "}";

            using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
            {
                byte[] bodyRaw = Encoding.UTF8.GetBytes(payload);
                req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                req.downloadHandler = new DownloadHandlerBuffer();
                ApplyHeaders(req, token);
                req.SetRequestHeader("Prefer", "resolution=merge-duplicates");

                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    string errBody = req.downloadHandler != null ? req.downloadHandler.text : "";
                    Debug.LogWarning($"[SupabaseCloudSync] Gagal sync tema '{themeId}' ke cloud [HTTP {req.responseCode}]: {req.error} | {errBody}");
                    onError?.Invoke();
                }
            }
        }

        private void ApplyHeaders(UnityWebRequest req, string bearerToken)
        {
            req.SetRequestHeader("apikey", config.PublishableKey);
            if (!string.IsNullOrEmpty(bearerToken))
            {
                req.SetRequestHeader("Authorization", $"Bearer {bearerToken}");
            }
            req.SetRequestHeader("Content-Type", "application/json");
        }

        private static bool IsJwtExpiredOrNearExpiry(string jwt)
        {
            if (string.IsNullOrEmpty(jwt)) return true;

            try
            {
                string[] parts = jwt.Split('.');
                if (parts.Length < 2) return false;

                string padded = parts[1].Replace('-', '+').Replace('_', '/');
                switch (padded.Length % 4)
                {
                    case 2: padded += "=="; break;
                    case 3: padded += "="; break;
                }

                byte[] jsonBytes = Convert.FromBase64String(padded);
                string payloadJson = Encoding.UTF8.GetString(jsonBytes);
                var claims = JsonConvert.DeserializeObject<Dictionary<string, object>>(payloadJson);
                if (claims != null && claims.TryGetValue("exp", out object expObj) && expObj != null &&
                    long.TryParse(expObj.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long expUnix))
                {
                    DateTimeOffset expTime = DateTimeOffset.FromUnixTimeSeconds(expUnix);
                    return DateTimeOffset.UtcNow >= expTime.AddSeconds(-60);
                }
            }
            catch
            {
                // Abaikan error parsing JWT; fallback ke cek ExpiresAtUtc
            }

            return false;
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
