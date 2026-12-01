// Mengimpor IEnumerator untuk menjalankan animasi fade layar bertahap tiap frame (Coroutine).
using System.Collections;
// Mengimpor tipe inti Unity (MonoBehaviour, GameObject, Canvas, Color, Vector2, Mathf).
using UnityEngine;
// Mengimpor SceneManager untuk memuat scene secara asinkron (LoadSceneAsync).
using UnityEngine.SceneManagement;
// Mengimpor komponen UI (CanvasScaler, GraphicRaycaster, Image).
using UnityEngine.UI;

namespace Utsuru.UI
{
    /// <summary>
    /// Tirai layar penuh (Screen-Space Overlay) yang bertahan lintas scene (DontDestroyOnLoad)
    /// untuk memberi transisi fade halus saat berpindah antara LoginPage, HomeScreen, dan Day_Showcase,
    /// sehingga layar tidak langsung "jepret/patah" saat pindah scene.
    /// </summary>
    public class UISceneFader : MonoBehaviour
    {
        // Singleton: menyimpan satu-satunya UISceneFader yang aktif di game.
        private static UISceneFader instance;

        private CanvasGroup overlayGroup;      // Pengatur transparansi (alpha) seluruh overlay layar.
        private GraphicRaycaster raycaster;    // Pengontrol apakah tirai memblokir klik mouse selama transisi berjalan.
        private bool isTransitioning;          // Penanda agar user tidak bisa memicu 2 kali perpindahan scene sekaligus.

        // Property read-only ('=>'): true jika fader sedang hidup DAN sedang memproses perpindahan scene.
        public static bool IsTransitioning => instance != null && instance.isTransitioning;

        // Dipanggil otomatis sebelum scene pertama dimuat untuk memastikan game tidak macet di Time.timeScale == 0.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResetRuntimeStateBeforeSceneLoad()
        {
            // Pengaman jika ada scene / ProjectSettings yang tersimpan dalam keadaan Time.timeScale = 0 (pause).
            Time.timeScale = 1f;
        }

        /// <summary>
        /// Memastikan Canvas tirai UISceneFader sudah dibuat di memori (jika belum, bangun otomatis lewat kode).
        /// </summary>
        public static UISceneFader EnsureInstance()
        {
            if (instance != null) return instance;

            // Buat GameObject baru sekaligus memasang komponen Canvas, CanvasScaler, GraphicRaycaster, CanvasGroup, dan script ini.
            GameObject go = new GameObject("UISceneFader", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup), typeof(UISceneFader));
            DontDestroyOnLoad(go); // Jangan dihancurkan saat SceneManager memuat scene baru.

            // Letakkan di atas seluruh UI game (sortingOrder = 9999) agar tirai benar-benar menutupi layar penuh.
            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 9999;

            // Atur skala Canvas mengikuti ukuran layar dengan patokan Full HD 1920x1080.
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            // Buat child GameObject berisi Image yang melebar memenuhi seluruh layar (anchor 0,0 s/d 1,1).
            GameObject fill = new GameObject("FadeOverlay", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(go.transform, false);
            RectTransform rt = fill.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;

            // Beri warna gelap hangat (espresso/cokelat tua) agar senada dengan tema visual Utsuru.
            Image img = fill.GetComponent<Image>();
            img.color = new Color(0.11f, 0.08f, 0.07f, 1f);
            img.raycastTarget = true;

            // Ambil referensi komponen dan set kondisi awal menjadi transparan total (alpha = 0) serta tidak memblokir klik.
            instance = go.GetComponent<UISceneFader>();
            instance.overlayGroup = go.GetComponent<CanvasGroup>();
            instance.raycaster = go.GetComponent<GraphicRaycaster>();
            instance.overlayGroup.alpha = 0f;
            instance.overlayGroup.blocksRaycasts = false;
            instance.overlayGroup.interactable = false;
            if (instance.raycaster != null)
            {
                instance.raycaster.enabled = false;
            }

            return instance;
        }

        /// <summary>
        /// Memulai perpindahan ke scene tujuan (sceneName) dengan efek layar menggelap lalu membuka lagi dengan halus.
        /// </summary>
        public static void LoadSceneWithFade(string sceneName, float fadeOutDuration = 0.25f, float fadeInDuration = 0.30f)
        {
            if (string.IsNullOrEmpty(sceneName)) return;
            UISceneFader fader = EnsureInstance();
            // Abaikan panggilan ganda bila transisi sedang berlangsung.
            if (fader.isTransitioning) return;
            fader.StartCoroutine(fader.LoadSceneRoutine(sceneName, fadeOutDuration, fadeInDuration));
        }

        // Urutan lengkap transisi scene: Gelap -> Load Scene Async -> Tunggu 1 frame settle -> Terang kembali.
        private IEnumerator LoadSceneRoutine(string sceneName, float fadeOutDuration, float fadeInDuration)
        {
            isTransitioning = true;
            // Nyalakan blokir klik agar tombol di scene lama tidak bisa diklik dua kali saat layar menggelap.
            overlayGroup.blocksRaycasts = true;
            if (raycaster != null) raycaster.enabled = true;

            // 1. Gelapkan layar secara bertahap (alpha 0 -> 1).
            yield return FadeRoutine(0f, 1f, fadeOutDuration);

            // 2. Pastikan waktu game berjalan normal (1x) lalu muat scene baru di latar belakang secara asinkron.
            Time.timeScale = 1f;
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName);
            if (loadOp != null)
            {
                while (!loadOp.isDone)
                {
                    yield return null;
                }
            }

            Time.timeScale = 1f;

            // 3. Tunggu 1 frame ekstra setelah scene selesai dimuat agar fungsi Start() & tata letak UI scene baru siap sebelum tirai dibuka.
            yield return null;

            // 4. Buka kembali layar secara bertahap (alpha 1 -> 0).
            yield return FadeRoutine(1f, 0f, fadeInDuration);

            // 5. Bersihkan status tirai agar game siap diklik kembali.
            overlayGroup.alpha = 0f;
            overlayGroup.blocksRaycasts = false;
            if (raycaster != null) raycaster.enabled = false;
            isTransitioning = false;
        }

        // Coroutine pembantu yang menggeser alpha CanvasGroup dari fromAlpha ke toAlpha dengan kurva SmoothStep.
        private IEnumerator FadeRoutine(float fromAlpha, float toAlpha, float duration)
        {
            // Jika durasi nyaris 0, langsung lompat ke target alpha tanpa animasi.
            if (duration <= 0.001f)
            {
                overlayGroup.alpha = toAlpha;
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                // Memakai unscaledDeltaTime supaya transisi tidak terhenti jika timeScale sempat bernilai 0.
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // Rumus matematis SmoothStep: memperhalus akselerasi di awal dan perlambatan di akhir transisi.
                float eased = t * t * (3f - 2f * t);
                overlayGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, eased);
                yield return null;
            }

            overlayGroup.alpha = toAlpha;
        }
    }
}
