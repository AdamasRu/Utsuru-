// Mengimpor System (StringComparison) dan IEnumerator + List<T>
using System;
using System.Collections;
using System.Collections.Generic;
// Mengimpor tipe inti Unity (MonoBehaviour, Sprite, Color, GameObject, RectTransform)
using UnityEngine;
// Mengimpor komponen Image Unity UI
using UnityEngine.UI;
// Mengimpor StoreThemeManager & StoreThemeCatalog 
using Utsuru.Store;

namespace Utsuru.DictionaryUI
{
    /// <summary>
    /// Menghubungkan themeId milik StoreThemeManager dengan Sprite sampul buku Kamus (Book_*.png)
    /// dan menerapkannya ke BookContainer secara instan (DPPL.UTSURU.013).
    /// </summary>
    public class DictionaryThemeApplier : MonoBehaviour
    {
        // Cetakan pasangan data ID Tema ("plain", "sakura", dll.) dengan Sprite gambar sampul bukunya
        [Serializable]
        public class ThemeSpriteBinding
        {
            public string themeId;
            public Sprite bookSprite;
        }

        // Komponen Image milik BookContainer yang menampilkan gambar sampul buku Kamus
        [SerializeField] private Image bookCoverImage;
        // Daftar pemetaan 6 tema ke 6 gambar sampul buku (Book_Plain s.d. Book_Yellow)
        [SerializeField] private List<ThemeSpriteBinding> themeSprites = new List<ThemeSpriteBinding>();

        // Referensi ke StoreThemeManager (Dev 5) yang sedang diikat event-nya
        private StoreThemeManager boundManager;
        // Image overlay sementara di belakang/depan sampul untuk efek crossfade halus antar tema
        private Image crossfadeOverlay;
        // Pegangan coroutine crossfade yang sedang berjalan
        private Coroutine crossfadeCoroutine;

        // Setiap kali objek aktif, ikat ke StoreThemeManager dan langsung terapkan tema aktif pemain
        private void OnEnable()
        {
            BindManager();
            ApplyCurrentTheme();
        }

        // Saat Start, pastikan ikatan dan tampilan tema aktif sudah sinkron
        private void Start()
        {
            BindManager();
            ApplyCurrentTheme();
        }

        // Saat objek non-aktif, hentikan animasi crossfade dan lepas langganan event agar tidak bocor memori
        private void OnDisable()
        {
            StopCrossfade();
            if (boundManager != null)
            {
                boundManager.OnActiveThemeChanged -= HandleActiveThemeChanged;
                boundManager = null;
            }
        }

        // Dipanggil jika referensi coverImage & daftar sprite perlu disuntikkan lewat kode (misal builder/test)
        public void ConfigureReferences(Image coverImage, List<ThemeSpriteBinding> bindings)
        {
            bookCoverImage = coverImage;
            if (bindings != null)
            {
                themeSprites = bindings;
            }
        }

        // Mencari Sprite sampul buku berdasarkan themeId (tanpa membedakan huruf besar/kecil)
        public Sprite GetBookSprite(string themeId)
        {
            if (themeSprites == null) return null;

            // Cari kecocokan persis dengan themeId yang diminta
            for (int i = 0; i < themeSprites.Count; i++)
            {
                if (themeSprites[i] != null &&
                    string.Equals(themeSprites[i].themeId, themeId, StringComparison.OrdinalIgnoreCase) &&
                    themeSprites[i].bookSprite != null)
                {
                    return themeSprites[i].bookSprite;
                }
            }

            // Fallback ke Plain jika ada
            for (int i = 0; i < themeSprites.Count; i++)
            {
                if (themeSprites[i] != null &&
                    string.Equals(themeSprites[i].themeId, StoreThemeCatalog.DefaultThemeId, StringComparison.OrdinalIgnoreCase) &&
                    themeSprites[i].bookSprite != null)
                {
                    return themeSprites[i].bookSprite;
                }
            }

            return null;
        }

        // Membaca ActiveThemeId terbaru dari StoreThemeManager lalu langsung memasang sampulnya ke buku
        public void ApplyCurrentTheme()
        {
            BindManager();
            string activeId = boundManager != null ? boundManager.ActiveThemeId : StoreThemeCatalog.DefaultThemeId;
            ApplyThemeVisual(activeId);
        }

        /// <summary>
        /// Menampilkan preview tema secara sementara pada sampul buku tanpa mengubah tema aktif yang tersimpan.
        /// Panggil ApplyCurrentTheme() untuk mengembalikan ke tema aktif sebenarnya.
        /// </summary>
        public void PreviewTheme(string themeId)
        {
            ApplyThemeVisual(themeId);
        }

        /// <summary>
        /// Melakukan transisi crossfade halus pada sampul buku menuju tema target.
        /// </summary>
        public void CrossfadeToTheme(string themeId, float duration = 0.35f)
        {
            if (bookCoverImage == null) return;

            Sprite targetSprite = GetBookSprite(themeId);
            if (targetSprite == null) return;

            // Jika durasi 0, objek mati, belum ada sprite, atau targetnya sama persis -> ganti langsung tanpa animasi
            if (duration <= 0f || !gameObject.activeInHierarchy || bookCoverImage.sprite == null || bookCoverImage.sprite == targetSprite)
            {
                ApplyThemeVisual(themeId);
                return;
            }

            // Siapkan Image overlay (_ThemeCrossfadeOverlay) untuk memegang gambar sampul lama selama memudar
            EnsureCrossfadeOverlay();
            if (crossfadeOverlay == null)
            {
                ApplyThemeVisual(themeId);
                return;
            }

            // Hentikan crossfade lama jika masih berjalan
            if (crossfadeCoroutine != null)
            {
                StopCoroutine(crossfadeCoroutine);
                crossfadeCoroutine = null;
            }

            // Pasang sprite LAMA ke overlay, lalu ganti bookCoverImage langsung ke sprite BARU di bawahnya
            crossfadeOverlay.sprite = bookCoverImage.sprite;
            crossfadeOverlay.type = bookCoverImage.type;
            crossfadeOverlay.preserveAspect = bookCoverImage.preserveAspect;
            crossfadeOverlay.color = Color.white;
            crossfadeOverlay.gameObject.SetActive(true);

            bookCoverImage.sprite = targetSprite;
            bookCoverImage.color = Color.white;

            // Pudarkan overlay secara bertahap agar sampul baru tampak muncul mulus
            crossfadeCoroutine = StartCoroutine(CrossfadeRoutine(duration));
        }

        // Coroutine untuk memudarkan alpha overlay lama dari 1 -> 0 selama duration detik
        private IEnumerator CrossfadeRoutine(float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                // Gunakan unscaledDeltaTime karena Kamus berjalan saat Time.timeScale = 0f
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // SmoothStep memberi transisi awal-akhir yang lembut
                float alpha = Mathf.SmoothStep(1f, 0f, t);
                if (crossfadeOverlay != null)
                {
                    crossfadeOverlay.color = new Color(1f, 1f, 1f, alpha);
                }
                yield return null;
            }

            if (crossfadeOverlay != null)
            {
                crossfadeOverlay.color = new Color(1f, 1f, 1f, 0f);
                crossfadeOverlay.gameObject.SetActive(false);
            }
            crossfadeCoroutine = null;
        }

        // Mencari atau membuat objek Image anak bernama _ThemeCrossfadeOverlay di atas/bawah bookCoverImage
        private void EnsureCrossfadeOverlay()
        {
            if (crossfadeOverlay != null || bookCoverImage == null) return;

            Transform existing = bookCoverImage.transform.Find("_ThemeCrossfadeOverlay");
            if (existing != null)
            {
                crossfadeOverlay = existing.GetComponent<Image>();
            }

            if (crossfadeOverlay == null)
            {
                // Buat GameObject UI baru dengan RectTransform & Image yang stretch penuh menutupi sampul
                GameObject overlayGo = new GameObject("_ThemeCrossfadeOverlay", typeof(RectTransform), typeof(Image));
                overlayGo.transform.SetParent(bookCoverImage.transform, false);
                // Taruh di urutan anak pertama agar berada di belakang isi halaman buku, tidak menutupi kartu/teks
                overlayGo.transform.SetAsFirstSibling();

                RectTransform rt = overlayGo.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                rt.localScale = Vector3.one;

                crossfadeOverlay = overlayGo.GetComponent<Image>();
                // raycastTarget = false agar overlay tidak memblokir klik mouse pada buku
                crossfadeOverlay.raycastTarget = false;
            }

            crossfadeOverlay.gameObject.SetActive(false);
        }

        // Menghentikan coroutine crossfade dan menyembunyikan overlay-nya
        private void StopCrossfade()
        {
            if (crossfadeCoroutine != null)
            {
                StopCoroutine(crossfadeCoroutine);
                crossfadeCoroutine = null;
            }
            if (crossfadeOverlay != null)
            {
                crossfadeOverlay.gameObject.SetActive(false);
            }
        }

        // Mencari StoreThemeManager milik Dev 5 dan berlangganan event OnActiveThemeChanged
        private void BindManager()
        {
            if (boundManager != null) return;
            boundManager = StoreThemeManager.Instance ?? FindFirstObjectByType<StoreThemeManager>(FindObjectsInactive.Include);
            if (boundManager == null)
            {
                boundManager = StoreThemeManager.EnsureInstance();
            }
            if (boundManager != null)
            {
                // Unsubscribe dulu (-=) sebelum subscribe (+=) untuk mencegah listener dobel
                boundManager.OnActiveThemeChanged -= HandleActiveThemeChanged;
                boundManager.OnActiveThemeChanged += HandleActiveThemeChanged;
            }
        }

        // Callback otomatis saat pemain mengganti tema aktif di Store atau tab Theme
        private void HandleActiveThemeChanged(string themeId)
        {
            ApplyThemeVisual(themeId);
        }

        // Mengganti sprite sampul bookCoverImage secara langsung tanpa animasi crossfade
        private void ApplyThemeVisual(string themeId)
        {
            StopCrossfade();
            if (bookCoverImage == null) return;

            Sprite targetSprite = GetBookSprite(themeId);
            if (targetSprite != null)
            {
                bookCoverImage.sprite = targetSprite;
                bookCoverImage.color = Color.white;
            }
        }
    }
}
