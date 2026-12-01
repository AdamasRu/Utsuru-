// Mengimpor tipe dasar C# seperti StringComparison.
using System;
// Mengimpor IEnumerator untuk menjalankan Coroutine (animasi fade volume musik bertahap tiap frame).
using System.Collections;
// Mengimpor komponen inti Unity (MonoBehaviour, AudioClip, AudioSource, Time, PlayerPrefs, Mathf).
using UnityEngine;
// Mengimpor SceneManager agar BGMManager otomatis mengganti musik saat berpindah scene.
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Utsuru.Sound
{
    /// <summary>
    /// Mengelola pemutaran BGM (Background Music) secara persisten di seluruh scene:
    /// - BGM_MainMenu diputar di scene menu (LoginPage, HomeScreen).
    /// - BGM_InGame diputar di scene gameplay saat Siang hari.
    /// - BGM Malam (lo-fi) diputar di scene gameplay saat Malam hari.
    /// Transisi antar BGM memakai teknik dual-AudioSource crossfade halus (satu mengecil, satu membesar)
    /// dan volumenya dikalikan dengan Setting Music Volume dari SettingsManager.
    /// </summary>
    // Dijalankan lebih awal (-40) agar BGM siap segera setelah game/scene mulai.
    [DefaultExecutionOrder(-40)]
    public class BGMManager : MonoBehaviour
    {
        // Singleton: akses satu titik lewat BGMManager.Instance dari mana saja.
        public static BGMManager Instance { get; private set; }

        [Header("Audio Clips BGM")]
        [SerializeField] private AudioClip mainMenuBgm;     // Lagu untuk LoginPage & HomeScreen.
        [SerializeField] private AudioClip inGameBgm;       // Lagu gameplay waktu Siang.
        [SerializeField] private AudioClip inGameNightBgm;  // Lagu gameplay waktu Malam.

        [Header("Pengaturan Volume & Crossfade")]
        [Tooltip("Volume maksimum BGM saat slider Music Settings di posisi 100% (dijaga lembut).")]
        [Range(0f, 1f)]
        [SerializeField] private float maxBgmVolume = 0.22f;     // Batas atas volume BGM supaya tidak menenggelamkan SFX/voice.
        [SerializeField] private float crossfadeDuration = 1.0f; // Lama transisi pergantian lagu (detik).

        [Header("Audio Sources (Otomatis dibuat bila kosong)")]
        // Memakai 2 AudioSource (primary & secondary) agar saat lagu lama masih mengecil, lagu baru bisa mulai membesar bersamaan (crossfade).
        [SerializeField] private AudioSource primarySource;
        [SerializeField] private AudioSource secondarySource;

        private AudioSource activeSource;      // Menunjuk AudioSource yang sedang memutar BGM utama saat ini.
        private AudioClip currentTargetClip;   // Menyimpan klip yang sedang diputar / sedang dituju agar tidak me-restart lagu yang sama.
        private float currentActiveFactor = 1f; // Faktor pengali fade (0 sampai 1) selama proses fade berlangsung.
        private bool isNightActive = false;    // Penanda apakah kondisi waktu saat ini sedang Malam atau Siang.
        private Coroutine fadeCoroutine;       // Menyimpan referensi Coroutine yang sedang berjalan supaya bisa dihentikan jika lagu berganti mendadak.

        // Lokasi default prefab Resources dan path audio aset di Editor.
        private const string PrefabResourcePath = "Audio/BGMManager";
        private const string MainMenuClipPath = "Assets/Sounds/BGM_MainMenu.mp3";
        private const string InGameClipPath = "Assets/Sounds/BGM_InGame.mp3";
        private const string InGameNightClipPath = "Assets/Sounds/snoozybeats-warm-breeze-lofi-music-chill-lofi-344259.mp3";

        // Dipanggil otomatis oleh Unity tepat setelah scene pertama dimuat agar musik tetap muncul meski prefab lupa dipasang di scene awal.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitializeAtRuntime()
        {
            if (Instance != null) return;

            var existing = FindFirstObjectByType<BGMManager>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Instance = existing;
                DontDestroyOnLoad(existing.gameObject);
                return;
            }

            GameObject prefab = Resources.Load<GameObject>(PrefabResourcePath);
            if (prefab != null)
            {
                GameObject instanceGo = Instantiate(prefab);
                instanceGo.name = "[Auto_BGMManager]";
                DontDestroyOnLoad(instanceGo);
                return;
            }

            var bgmObj = new GameObject("[Auto_BGMManager]");
            bgmObj.AddComponent<BGMManager>();
            DontDestroyOnLoad(bgmObj);
        }

        private void Awake()
        {
            // Pola Singleton + DontDestroyOnLoad: lagu tidak terputus saat pindah scene Login -> HomeScreen -> Day_Showcase.
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            EnsureSourcesAndClips();
        }

        private void OnEnable()
        {
            // Dengarkan event setiap kali scene baru dimuat.
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            // Putar BGM yang cocok untuk scene aktif pertama kali.
            UpdateBgmForScene(SceneManager.GetActiveScene().name);
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // Otomatis ganti BGM menyesuaikan nama scene yang baru terbuka.
            UpdateBgmForScene(scene.name);
        }

        /// <summary>
        /// Dipanggil oleh DayNightManager saat waktu berubah antara Siang (isNight = false) dan Malam (isNight = true).
        /// </summary>
        public void SetTimeOfDay(bool isNight)
        {
            isNightActive = isNight;
            // Parameter syncFromDayNightManager = false karena nilai isNight baru saja dikirim langsung.
            UpdateBgmForScene(SceneManager.GetActiveScene().name, syncFromDayNightManager: false);
        }

        /// <summary>
        /// Menentukan BGM mana yang harus berbunyi berdasarkan nama scene & kondisi Siang/Malam, lalu memutarnya dengan crossfade.
        /// </summary>
        public void UpdateBgmForScene(string sceneName, bool syncFromDayNightManager = true)
        {
            EnsureSourcesAndClips();

            AudioClip desiredClip;
            if (IsMainMenuScene(sceneName))
            {
                // Jika sedang di LoginPage atau HomeScreen, selalu reset mode malam dan pilih lagu Main Menu.
                isNightActive = false;
                desiredClip = mainMenuBgm;
            }
            else
            {
                // Jika sedang di scene gameplay: periksa apakah hari sedang Malam atau Siang.
                if (syncFromDayNightManager)
                {
                    var dnm = FindFirstObjectByType<DayNightManager>();
                    if (dnm != null)
                    {
                        isNightActive = (dnm.currentState == TimeOfDayState.Night);
                    }
                    else
                    {
                        // Cadangan bila tidak ada DayNightManager: cek kata "Night" (atau "Nigth") di nama scene.
                        isNightActive = !string.IsNullOrEmpty(sceneName) &&
                            (sceneName.IndexOf("Night", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             sceneName.IndexOf("Nigth", StringComparison.OrdinalIgnoreCase) >= 0);
                    }
                }

                // Operator ternary "? :": pilih lagu malam jika isNightActive true dan lagunya ada; jika tidak, pakai lagu siang.
                desiredClip = (isNightActive && inGameNightBgm != null) ? inGameNightBgm : inGameBgm;
            }

            if (desiredClip == null) return;

            // Jika lagu yang seharusnya diputar SAMA dengan lagu yang sedang berbunyi sekarang, cukup segarkan volumenya tanpa mengulang dari awal.
            if (currentTargetClip == desiredClip && activeSource != null && activeSource.isPlaying)
            {
                RefreshVolume();
                return;
            }

            PlayClipWithCrossfade(desiredClip);
        }

        /// <summary>
        /// Memperbarui volume BGM secara real-time saat slider Music Volume diterapkan di SettingsManager.
        /// </summary>
        public void RefreshVolume()
        {
            // Jangan tabrak volume kalau sedang proses fade antar lagu.
            if (fadeCoroutine != null) return;
            if (activeSource != null)
            {
                activeSource.volume = GetTargetVolume() * currentActiveFactor;
            }
        }

        // Memulai transisi crossfade dari lagu yang sedang aktif menuju nextClip.
        private void PlayClipWithCrossfade(AudioClip nextClip)
        {
            currentTargetClip = nextClip;

            // Hentikan animasi fade sebelumnya bila user terlalu cepat ganti scene/waktu.
            if (fadeCoroutine != null)
            {
                StopCoroutine(fadeCoroutine);
                fadeCoroutine = null;
            }

            // Kasus 1: Belum ada lagu yang menyala (baru start game) atau durasi crossfade = 0 -> cukup Fade In satu AudioSource.
            if (activeSource == null || !activeSource.isPlaying || crossfadeDuration <= 0f)
            {
                AudioSource target = activeSource ?? primarySource;
                AudioSource other = target == primarySource ? secondarySource : primarySource;
                if (other != null)
                {
                    other.Stop();
                    other.volume = 0f;
                }

                target.clip = nextClip;
                target.volume = 0f;
                target.Play();
                activeSource = target;
                fadeCoroutine = StartCoroutine(FadeInSingleSourceRoutine(target, Mathf.Min(0.6f, crossfadeDuration)));
                return;
            }

            // Kasus 2: Ada lagu lama sedang main -> AudioSource satunya (incoming) memutar lagu baru sambil silang volume (crossfade).
            AudioSource outgoing = activeSource;
            AudioSource incoming = outgoing == primarySource ? secondarySource : primarySource;

            incoming.clip = nextClip;
            incoming.volume = 0f;
            incoming.Play();
            activeSource = incoming;

            fadeCoroutine = StartCoroutine(CrossfadeRoutine(outgoing, incoming, crossfadeDuration));
        }

        // Coroutine untuk menaikkan volume satu AudioSource dari 0 ke target secara halus.
        private IEnumerator FadeInSingleSourceRoutine(AudioSource target, float duration)
        {
            currentActiveFactor = 0f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                // Memakai Time.unscaledDeltaTime agar transisi audio tetap berjalan mulus walaupun game di-pause (Time.timeScale == 0).
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
                // SmoothStep membuat kurva perubahan lembut di awal dan di akhir.
                currentActiveFactor = Mathf.SmoothStep(0f, 1f, t);
                target.volume = GetTargetVolume() * currentActiveFactor;
                yield return null; // Tunggu 1 frame lalu lanjutkan loop.
            }

            currentActiveFactor = 1f;
            target.volume = GetTargetVolume();
            fadeCoroutine = null;
        }

        // Coroutine untuk menurunkan volume lagu lama (outgoing -> 0) dan menaikkan lagu baru (incoming -> target) secara bersamaan.
        private IEnumerator CrossfadeRoutine(AudioSource outgoing, AudioSource incoming, float duration)
        {
            float outStartVol = outgoing.volume;
            float elapsed = 0f;
            currentActiveFactor = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
                float smooth = Mathf.SmoothStep(0f, 1f, t);
                currentActiveFactor = smooth;

                float targetVol = GetTargetVolume();
                outgoing.volume = Mathf.Lerp(outStartVol, 0f, smooth);
                incoming.volume = targetVol * smooth;
                yield return null;
            }

            // Setelah durasi selesai, matikan lagu lama sepenuhnya dan pastikan lagu baru tepat di volume target.
            outgoing.Stop();
            outgoing.volume = 0f;
            currentActiveFactor = 1f;
            incoming.volume = GetTargetVolume();
            fadeCoroutine = null;
        }

        // Menghitung volume akhir: (slider Setting_MusicVol 0..1) x batas aman maxBgmVolume.
        private float GetTargetVolume()
        {
            float settingMusic = PlayerPrefs.GetFloat("Setting_MusicVol", 100f) / 100f;
            return Mathf.Clamp01(settingMusic) * maxBgmVolume;
        }

        // Mengembalikan true jika nama scene termasuk kelompok menu utama (bukan scene jalan-jalan gameplay).
        private static bool IsMainMenuScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return false;

            return string.Equals(sceneName, "HomeScreen", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(sceneName, "LoginPage", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(sceneName, "MainMenu", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(sceneName, "Title", StringComparison.OrdinalIgnoreCase);
        }

        // Memastikan 2 komponen AudioSource tersedia dan terkonfigurasi untuk looping BGM.
        private void EnsureSourcesAndClips()
        {
            if (primarySource == null)
            {
                AudioSource[] existing = GetComponents<AudioSource>();
                primarySource = existing.Length > 0 ? existing[0] : gameObject.AddComponent<AudioSource>();
            }
            if (secondarySource == null)
            {
                AudioSource[] existing = GetComponents<AudioSource>();
                secondarySource = existing.Length > 1 ? existing[1] : gameObject.AddComponent<AudioSource>();
            }

            ConfigureBgmSource(primarySource);
            ConfigureBgmSource(secondarySource);

#if UNITY_EDITOR
            if (mainMenuBgm == null)
                mainMenuBgm = AssetDatabase.LoadAssetAtPath<AudioClip>(MainMenuClipPath);
            if (inGameBgm == null)
                inGameBgm = AssetDatabase.LoadAssetAtPath<AudioClip>(InGameClipPath);
            if (inGameNightBgm == null)
                inGameNightBgm = AssetDatabase.LoadAssetAtPath<AudioClip>(InGameNightClipPath);
#endif
        }

        // Mengatur properti standar AudioSource untuk BGM: 2D (spatialBlend 0), terus berulang (loop), tetap jalan saat pause.
        private static void ConfigureBgmSource(AudioSource src)
        {
            if (src == null) return;
            src.playOnAwake = false;
            src.loop = true;
            src.ignoreListenerPause = true;
            src.spatialBlend = 0f;
        }

#if UNITY_EDITOR
        // Helper khusus script Editor untuk menyuntikkan klip & AudioSource ke prefab BGMManager.
        public void SetBgmClipsEditor(AudioClip menuClip, AudioClip gameClip, AudioClip nightClip, AudioSource srcA, AudioSource srcB)
        {
            mainMenuBgm = menuClip;
            inGameBgm = gameClip;
            inGameNightBgm = nightClip;
            primarySource = srcA;
            secondarySource = srcB;
        }
#endif
    }
}
