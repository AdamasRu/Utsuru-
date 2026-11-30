// Mengimpor List<T> dan Dictionary<TKey, TValue>
using System.Collections.Generic;
// Mengimpor TextMeshPro untuk nomor halaman, teks empty state, dan badge progres
using TMPro;
// Mengimpor tipe inti Unity (MonoBehaviour, GameObject, Texture2D, Mathf, Time)
using UnityEngine;
// Mengimpor komponen UI Unity (Button)
using UnityEngine.UI;
// Mengimpor sistem (DictionaryManager, PhotoRecord, ObjectInfo, PhotoFileStore)
using Utsuru.Capture;

namespace Utsuru.DictionaryUI
{
    // Daftar 7 mode tab buku Kamus yang tetap (enum = mencegah typo string)
    public enum DictionaryBookMode
    {
        Album,
        Like,
        Favorite,
        Quiz,
        Hiragana,
        Module,
        Theme
    }

    /// <summary>
    /// Mengelola tampilan spread 2 halaman buku Dictionary (kiri & kanan).
    /// Berisi 8 slot Polaroid (4 di kiri, 4 di kanan dengan urutan Z-pattern).
    /// Mendukung klik halaman kiri (mundur), klik halaman kanan (maju), dan filtering.
    /// </summary>
    public class DictionaryBookSpreadUI : MonoBehaviour
    {
        [Header("Referensi Sistem")]
        // Referensi ke pusat data foto & kosakata milik Dev 2 (DictionaryManager)
        [SerializeField] private DictionaryManager dictionaryManager;

        [Header("Grid Slot Polaroid (Total 8 Slot)")]
        [Tooltip("Urutan: [0-3] Halaman Kiri (TL, TR, BL, BR), [4-7] Halaman Kanan (TL, TR, BL, BR)")]
        // 8 slot kartu foto Polaroid di spread 2 halaman (pola Z: kiri 0..3, kanan 4..7)
        [SerializeField] private DictionaryPolaroidCardUI[] polaroidSlots = new DictionaryPolaroidCardUI[8];

        [Header("Area Klik Halaman (Pagination)")]
        // Tombol panah / area klik halaman kiri (mundur) dan halaman kanan (maju)
        [SerializeField] private Button leftPageClickArea;
        [SerializeField] private Button rightPageClickArea;

        [Header("Indikator Halaman (Nomor Halaman)")]
        // Teks penunjuk nomor/label halaman di pojok kiri dan kanan
        [SerializeField] private TextMeshProUGUI leftPageNumberText;
        [SerializeField] private TextMeshProUGUI rightPageNumberText;

        [Header("Indikator Progres Sampul (Objek Ditemukan / Total)")]
        // Teks badge progres penemuan kosakata, misalnya "12 / 72"
        [SerializeField] private TextMeshProUGUI discoveryProgressText;

        [Header("Panels & Placeholder")]
        // Wadah utama tampilan 8 kartu foto (aktif untuk tab Album, Like, dan Favorite)
        [SerializeField] private GameObject photoSpreadRoot;
        // Wadah pesan "Coming Soon" lama (selalu dimatikan di semua mode aktif sekarang)
        [SerializeField] private GameObject placeholderRoot;
        [SerializeField] private TextMeshProUGUI placeholderTitleText;
        [SerializeField] private TextMeshProUGUI placeholderDescText;
        // Wadah pesan kosong khusus saat tab Album / Like / Favorite belum memiliki foto
        [SerializeField] private GameObject emptyStateNotice;
        [SerializeField] private TextMeshProUGUI emptyStateText;

        [Header("Kana Spread (Tab Hiragana / Katakana)")]
        // Wadah & script khusus tab Hiragana/Katakana (DictionaryKanaSpreadUI)
        [SerializeField] private GameObject kanaSpreadRoot;
        [SerializeField] private DictionaryKanaSpreadUI kanaSpreadUI;

        [Header("Module Spread (Tab Module / Course)")]
        // Wadah & script khusus tab Module Irodori (DictionaryModuleSpreadUI)
        [SerializeField] private GameObject moduleSpreadRoot;
        [SerializeField] private DictionaryModuleSpreadUI moduleSpreadUI;

        [Header("Quiz Spread (Tab Quiz Challenge)")]
        // Wadah & script khusus tab Mini Quiz (DictionaryQuizSpreadUI)
        [SerializeField] private GameObject quizSpreadRoot;
        [SerializeField] private DictionaryQuizSpreadUI quizSpreadUI;

        [Header("Theme Spread (Tab Theme)")]
        // Wadah & script khusus tab Theme Preview (DictionaryThemeSpreadUI)
        [SerializeField] private GameObject themeSpreadRoot;
        [SerializeField] private DictionaryThemeSpreadUI themeSpreadUI;

        [Header("Animasi Domino Pergantian Halaman")]
        [Tooltip("Jeda waktu antar pasangan slot domino (detik)")]
        [SerializeField] private float dominoStaggerDelay = 0.045f;
        [Tooltip("Durasi fade out per kartu (detik)")]
        [SerializeField] private float dominoFadeOutDuration = 0.10f;
        [Tooltip("Durasi bouncy pop in per kartu (detik)")]
        [SerializeField] private float dominoPopInDuration = 0.22f;

        // Pasangan slot domino berurutan:
        // Langkah 0: Slot 1 (kiri TL) & Slot 5 (kanan TL)
        // Langkah 1: Slot 2 (kiri TR) & Slot 6 (kanan TR)
        // Langkah 2: Slot 3 (kiri BL) & Slot 7 (kanan BL)
        // Langkah 3: Slot 4 (kiri BR) & Slot 8 (kanan BR)
        // Jagged array (int[][]): jadwal pasangan kartu kiri-kanan yang bergerak serempak saat balik halaman
        private static readonly int[][] DominoPairs = new int[][]
        {
            new int[] { 0, 4 }, // Slot 1 & 5
            new int[] { 1, 5 }, // Slot 2 & 6
            new int[] { 2, 6 }, // Slot 3 & 7
            new int[] { 3, 7 }  // Slot 4 & 8
        };

        // Penanda agar klik panah tidak bertabrakan saat animasi balik halaman sedang berjalan
        private bool isPageTurning = false;
        // Pegangan coroutine animasi balik halaman saat ini
        private Coroutine pageTurnCoroutine;

        // Mode tab yang sedang aktif (bawaan: Album)
        private DictionaryBookMode currentMode = DictionaryBookMode.Album;
        // Indeks spread yang sedang dibuka (0 = hal 1-2, 1 = hal 3-4, dst.)
        private int currentSpreadIndex = 0; // 0 = halaman 1-2, 1 = halaman 3-4, dst.
        // Keranjang sementara berisi daftar foto yang lolos saringan tab Album / Like / Favorite
        private readonly List<PhotoRecord> currentFilteredPhotos = new List<PhotoRecord>();
        // Cache RAM (path -> Texture2D) agar file PNG tidak dibaca ulang dari disk saat membalik halaman
        private readonly Dictionary<string, Texture2D> loadedTextures = new Dictionary<string, Texture2D>();

        // Properti baca-saja agar script luar dapat mengetahui mode & indeks halaman aktif
        public DictionaryBookMode CurrentMode => currentMode;
        public int CurrentSpreadIndex => currentSpreadIndex;

        // Dipanggil sekali paling awal saat objek diinisialisasi
        private void Awake()
        {
            // Cari DictionaryManager otomatis di scene jika belum di-drag di Inspector
            if (dictionaryManager == null)
                dictionaryManager = FindFirstObjectByType<DictionaryManager>();

            // Cari komponen teks progres jika belum terhubung
            ResolveDiscoveryProgressText();

            // Pasang listener klik area kiri -> mundur halaman, area kanan -> maju halaman
            if (leftPageClickArea != null)
                leftPageClickArea.onClick.AddListener(PreviousSpread);

            if (rightPageClickArea != null)
                rightPageClickArea.onClick.AddListener(NextSpread);
        }

        // Dipanggil setiap kali objek buku aktif -> berlangganan event perubahan data Kamus & refresh progres
        private void OnEnable()
        {
            if (dictionaryManager == null)
                dictionaryManager = FindFirstObjectByType<DictionaryManager>();

            if (dictionaryManager != null)
            {
                // Lepas dulu (-=) lalu pasang (+=) agar tidak berlangganan ganda
                dictionaryManager.OnDictionaryChanged -= RefreshDiscoveryProgress;
                dictionaryManager.OnDictionaryChanged += RefreshDiscoveryProgress;
            }

            RefreshDiscoveryProgress();
        }

        // Dipanggil sekali sebelum frame pertama -> pastikan badge progres terbarui
        private void Start()
        {
            RefreshDiscoveryProgress();
        }

        // Dipanggil saat objek mati -> lepas langganan event agar aman dari memory leak
        private void OnDisable()
        {
            if (dictionaryManager != null)
            {
                dictionaryManager.OnDictionaryChanged -= RefreshDiscoveryProgress;
            }
        }

        // Dipanggil saat objek/scene dihancurkan -> lepas event & bersihkan seluruh cache Texture2D dari RAM
        private void OnDestroy()
        {
            if (dictionaryManager != null)
            {
                dictionaryManager.OnDictionaryChanged -= RefreshDiscoveryProgress;
            }
            ClearTextureCache();
        }

        // Dipanggil DictionaryUIController.SelectTab() saat berganti tab bookmark
        public void SetMode(DictionaryBookMode mode)
        {
            // Hentikan animasi balik halaman lama jika pemain cepat pindah tab di tengah animasi
            if (pageTurnCoroutine != null)
            {
                StopCoroutine(pageTurnCoroutine);
                pageTurnCoroutine = null;
            }
            isPageTurning = false;

            // Pastikan seluruh kartu kembali ke alpha = 1 dan scale = 1 (tidak nyangkut kecil/transparan)
            ResetAllSlotsVisual();

            // Simpan mode baru, reset halaman ke paling depan (0), lalu muat ulang tampilan
            currentMode = mode;
            currentSpreadIndex = 0;
            Refresh();
        }

        // Berpindah mundur 1 spread halaman
        public void PreviousSpread()
        {
            if (isPageTurning) return; // Jeda HANYA berlaku selama animasi transisi

            // Mode Quiz & Theme mengatur pagination-nya sendiri -> delegasikan ke script masing-masing
            if (currentMode == DictionaryBookMode.Quiz)
            {
                if (quizSpreadUI != null) quizSpreadUI.PreviousSpread();
                return;
            }

            if (currentMode == DictionaryBookMode.Theme)
            {
                if (themeSpreadUI != null) themeSpreadUI.PreviousSpread();
                return;
            }

            // Hanya boleh mundur jika belum di halaman pertama (index > 0)
            if (currentSpreadIndex > 0)
            {
                // Mode Hiragana cukup kurangi index lalu update visual tabel Kana
                if (currentMode == DictionaryBookMode.Hiragana)
                {
                    currentSpreadIndex--;
                    UpdateKanaSpreadVisual();
                    return;
                }

                // Mode Foto: jalankan animasi domino hanya jika GameObject aktif di Hierarchy (aturan Coroutine Unity)
                if (photoSpreadRoot != null && gameObject.activeInHierarchy)
                {
                    if (pageTurnCoroutine != null) StopCoroutine(pageTurnCoroutine);
                    pageTurnCoroutine = StartCoroutine(DominoPageTurnRoutine(forward: false));
                }
                else
                {
                    // Fallback instan tanpa animasi jika objek sedang non-aktif
                    currentSpreadIndex--;
                    Refresh();
                }
            }
        }

        // Berpindah maju 1 spread halaman
        public void NextSpread()
        {
            if (isPageTurning) return; // Jeda HANYA berlaku selama animasi transisi

            if (currentMode == DictionaryBookMode.Quiz)
            {
                if (quizSpreadUI != null) quizSpreadUI.NextSpread();
                return;
            }

            if (currentMode == DictionaryBookMode.Theme)
            {
                if (themeSpreadUI != null) themeSpreadUI.NextSpread();
                return;
            }

            // Hitung total halaman lalu cek apakah masih ada halaman selanjutnya
            int totalSpreads = GetTotalSpreads();
            if (currentSpreadIndex < totalSpreads - 1)
            {
                if (currentMode == DictionaryBookMode.Hiragana)
                {
                    currentSpreadIndex++;
                    UpdateKanaSpreadVisual();
                    return;
                }

                if (photoSpreadRoot != null && gameObject.activeInHierarchy)
                {
                    if (pageTurnCoroutine != null) StopCoroutine(pageTurnCoroutine);
                    pageTurnCoroutine = StartCoroutine(DominoPageTurnRoutine(forward: true));
                }
                else
                {
                    currentSpreadIndex++;
                    Refresh();
                }
            }
        }

        // Coroutine animasi domino pindah halaman: Fade-Out berombak -> Tukar data halaman -> Pop-In membal berombak
        private System.Collections.IEnumerator DominoPageTurnRoutine(bool forward)
        {
            // Kunci input panah selama animasi berlangsung
            isPageTurning = true;

            // Hitung total durasi sampai pasangan ke-4 selesai fade-out
            float totalFadeTime = (DominoPairs.Length - 1) * dominoStaggerDelay + dominoFadeOutDuration;
            float elapsed = 0f;

            // 1. Domino Fade-Out: Slot 1&5 -> Slot 2&6 -> Slot 3&7 -> Slot 4&8
            while (elapsed < totalFadeTime)
            {
                // Pakai unscaledDeltaTime karena Time.timeScale = 0f saat buku terbuka
                elapsed += Time.unscaledDeltaTime;

                for (int step = 0; step < DominoPairs.Length; step++)
                {
                    float pairStartTime = step * dominoStaggerDelay;
                    float pairElapsed = elapsed - pairStartTime;
                    if (pairElapsed < 0f) continue; // Belum giliran pasangan ini

                    float t = Mathf.Clamp01(pairElapsed / dominoFadeOutDuration);
                    float easeIn = t * t;

                    float alpha = Mathf.Lerp(1f, 0f, easeIn);
                    float scale = Mathf.Lerp(1f, 0.90f, easeIn);

                    foreach (int slotIdx in DominoPairs[step])
                    {
                        if (slotIdx < polaroidSlots.Length && polaroidSlots[slotIdx] != null && polaroidSlots[slotIdx].gameObject.activeSelf)
                        {
                            polaroidSlots[slotIdx].SetVisualState(alpha, scale);
                        }
                    }
                }

                yield return null;
            }

            // Pastikan semua slot 0 alpha sebelum data bertukar
            for (int i = 0; i < polaroidSlots.Length; i++)
            {
                if (polaroidSlots[i] != null)
                {
                    polaroidSlots[i].SetVisualState(0f, 0.85f);
                }
            }

            // 2. Titik Pergantian Data Halaman (saat kartu tersembunyi)
            if (forward) currentSpreadIndex++;
            else currentSpreadIndex--;
            Refresh();

            // Set slot yang baru diisi ke state tersembunyi agar siap menerima domino pop-in
            for (int i = 0; i < polaroidSlots.Length; i++)
            {
                if (polaroidSlots[i] != null && polaroidSlots[i].gameObject.activeSelf)
                {
                    polaroidSlots[i].SetVisualState(0f, 0.85f);
                }
            }

            // 3. Domino Fade-In & Bouncy Spring Pop: Slot 1&5 -> Slot 2&6 -> Slot 3&7 -> Slot 4&8
            float totalPopTime = (DominoPairs.Length - 1) * dominoStaggerDelay + dominoPopInDuration;
            elapsed = 0f;

            while (elapsed < totalPopTime)
            {
                elapsed += Time.unscaledDeltaTime;

                for (int step = 0; step < DominoPairs.Length; step++)
                {
                    float pairStartTime = step * dominoStaggerDelay;
                    float pairElapsed = elapsed - pairStartTime;
                    if (pairElapsed < 0f) continue; // Belum giliran pasangan ini

                    float t = Mathf.Clamp01(pairElapsed / dominoPopInDuration);
                    float easeOut = 1f - (1f - t) * (1f - t);

                    float alpha = Mathf.Clamp01(t * 1.8f);
                    // Efek bouncy spring: membal melebihi ukuran normal (1.06x) lalu settle di 1.0x
                    float bounce = Mathf.Sin(t * Mathf.PI) * 0.08f;
                    float baseScale = Mathf.Lerp(0.85f, 1f, easeOut);
                    float currentScale = baseScale + bounce;

                    foreach (int slotIdx in DominoPairs[step])
                    {
                        if (slotIdx < polaroidSlots.Length && polaroidSlots[slotIdx] != null && polaroidSlots[slotIdx].gameObject.activeSelf)
                        {
                            polaroidSlots[slotIdx].SetVisualState(alpha, currentScale);
                        }
                    }
                }

                yield return null;
            }

            // 4. Finalisasi: Pastikan semua slot kembali 100% normal (alpha 1, scale 1)
            ResetAllSlotsVisual();

            // Buka kunci tombol pindah halaman
            isPageTurning = false;
            pageTurnCoroutine = null;
        }

        // Mengembalikan visual ke-8 slot ke kondisi bawaan (alpha 1, scale 1)
        private void ResetAllSlotsVisual()
        {
            if (polaroidSlots == null) return;
            for (int i = 0; i < polaroidSlots.Length; i++)
            {
                if (polaroidSlots[i] != null)
                {
                    polaroidSlots[i].ResetVisualState();
                }
            }
        }

        // Otak utama router tampilan 2 halaman buku sesuai currentMode
        public void Refresh()
        {
            if (dictionaryManager == null)
                dictionaryManager = FindFirstObjectByType<DictionaryManager>();

            // Selalu sinkronkan badge progres "X / 72" setiap kali buku di-refresh
            RefreshDiscoveryProgress();

            // 1. Tangani mode Hiragana / Katakana (Tabel Native Lengkap Hiragana & Katakana)
            if (currentMode == DictionaryBookMode.Hiragana)
            {
                // Matikan container mode lain + pesan overlay (sapu bersih) agar tidak menumpuk
                if (photoSpreadRoot != null) photoSpreadRoot.SetActive(false);
                if (moduleSpreadRoot != null) moduleSpreadRoot.SetActive(false);
                if (quizSpreadRoot != null) quizSpreadRoot.SetActive(false);
                if (themeSpreadRoot != null) themeSpreadRoot.SetActive(false);
                if (placeholderRoot != null) placeholderRoot.SetActive(false);
                if (emptyStateNotice != null) emptyStateNotice.SetActive(false);
                if (kanaSpreadRoot != null) kanaSpreadRoot.SetActive(true);

                // Kana hanya punya 3 spread (indeks 0, 1, 2)
                if (currentSpreadIndex >= 3) currentSpreadIndex = 2;
                UpdateKanaSpreadVisual();
                return;
            }

            // 2. Tangani mode Module (Course: Daftar Isi Kiri + Scroll Reader Kanan)
            if (currentMode == DictionaryBookMode.Module)
            {
                if (photoSpreadRoot != null) photoSpreadRoot.SetActive(false);
                if (kanaSpreadRoot != null) kanaSpreadRoot.SetActive(false);
                if (quizSpreadRoot != null) quizSpreadRoot.SetActive(false);
                if (themeSpreadRoot != null) themeSpreadRoot.SetActive(false);
                if (placeholderRoot != null) placeholderRoot.SetActive(false);
                if (emptyStateNotice != null) emptyStateNotice.SetActive(false);
                if (moduleSpreadRoot != null) moduleSpreadRoot.SetActive(true);

                // Mode Module hanya 1 spread (navigasi pakai Daftar Isi + scroll), jadi panah halaman dimatikan
                if (leftPageNumberText != null) leftPageNumberText.text = "CONTENTS";
                if (rightPageNumberText != null) rightPageNumberText.text = "MODULE A1";
                if (leftPageClickArea != null) leftPageClickArea.interactable = false;
                if (rightPageClickArea != null) rightPageClickArea.interactable = false;
                return;
            }

            // 3. Tangani mode Quiz (Interactive Quiz Challenge)
            if (currentMode == DictionaryBookMode.Quiz)
            {
                if (photoSpreadRoot != null) photoSpreadRoot.SetActive(false);
                if (kanaSpreadRoot != null) kanaSpreadRoot.SetActive(false);
                if (moduleSpreadRoot != null) moduleSpreadRoot.SetActive(false);
                if (themeSpreadRoot != null) themeSpreadRoot.SetActive(false);
                if (placeholderRoot != null) placeholderRoot.SetActive(false);
                if (emptyStateNotice != null) emptyStateNotice.SetActive(false);

                if (quizSpreadRoot != null)
                {
                    quizSpreadRoot.SetActive(true);
                    if (quizSpreadUI != null) quizSpreadUI.StartOrRefreshQuiz();
                }

                if (leftPageNumberText != null) leftPageNumberText.text = "QUIZ";
                if (rightPageNumberText != null) rightPageNumberText.text = "CHALLENGE";
                // Serahkan pengaturan tombol panah ke quizSpreadUI; jika tidak terpasang, matikan kedua panah
                if (quizSpreadUI != null)
                {
                    quizSpreadUI.UpdateNavigationButtons();
                }
                else
                {
                    if (leftPageClickArea != null) leftPageClickArea.interactable = false;
                    if (rightPageClickArea != null) rightPageClickArea.interactable = false;
                }
                return;
            }

            // 4. Tangani mode Theme (Preview & Apply Tema Buku per Slide)
            if (currentMode == DictionaryBookMode.Theme)
            {
                if (photoSpreadRoot != null) photoSpreadRoot.SetActive(false);
                if (kanaSpreadRoot != null) kanaSpreadRoot.SetActive(false);
                if (moduleSpreadRoot != null) moduleSpreadRoot.SetActive(false);
                if (quizSpreadRoot != null) quizSpreadRoot.SetActive(false);
                if (placeholderRoot != null) placeholderRoot.SetActive(false);
                if (emptyStateNotice != null) emptyStateNotice.SetActive(false);

                if (themeSpreadRoot != null)
                {
                    themeSpreadRoot.SetActive(true);
                    if (themeSpreadUI != null) themeSpreadUI.Refresh();
                }

                // Serahkan pengaturan tombol panah ke themeSpreadUI; jika tidak terpasang, matikan kedua panah
                if (themeSpreadUI != null)
                {
                    themeSpreadUI.UpdateNavigationButtons();
                }
                else
                {
                    if (leftPageClickArea != null) leftPageClickArea.interactable = false;
                    if (rightPageClickArea != null) rightPageClickArea.interactable = false;
                }
                return;
            }

            // 5. Mode Foto (Album, Like, Favorite)
            if (kanaSpreadRoot != null) kanaSpreadRoot.SetActive(false);
            if (moduleSpreadRoot != null) moduleSpreadRoot.SetActive(false);
            if (quizSpreadRoot != null) quizSpreadRoot.SetActive(false);
            if (themeSpreadRoot != null) themeSpreadRoot.SetActive(false);
            if (photoSpreadRoot != null) photoSpreadRoot.SetActive(true);
            if (placeholderRoot != null) placeholderRoot.SetActive(false);

            // Saring dictionaryManager.Photos ke currentFilteredPhotos sesuai tab aktif
            FilterPhotos();

            // Hitung total halaman spread (tiap spread memuat maks 8 foto, minimal 1 spread walau 0 foto)
            int totalPhotos = currentFilteredPhotos.Count;
            int totalSpreads = Mathf.Max(1, Mathf.CeilToInt(totalPhotos / 8f));

            // Pengaman anti "halaman hantu": jika foto di halaman terakhir habis (misal di-unlike), mundurkan currentSpreadIndex
            if (currentSpreadIndex >= totalSpreads)
                currentSpreadIndex = Mathf.Max(0, totalSpreads - 1);

            // Hitung indeks foto pertama pada halaman ini (Spread 0 -> 0, Spread 1 -> 8, Spread 2 -> 16)
            int startIndex = currentSpreadIndex * 8;

            // Periksa jika tidak ada foto sama sekali pada filter ini
            bool isEmpty = totalPhotos == 0;
            if (emptyStateNotice != null)
            {
                emptyStateNotice.SetActive(isEmpty);
                if (isEmpty && emptyStateText != null)
                {
                    if (currentMode == DictionaryBookMode.Like)
                        emptyStateText.text = "No liked photos yet.\nTap the heart icon on any photo in your Album to add it here!";
                    else if (currentMode == DictionaryBookMode.Favorite)
                        emptyStateText.text = "No favorite photos yet.\nTap the star icon on any photo in your Album to add it here!";
                    else
                        emptyStateText.text = "No photos captured yet.\nExplore the town and snap photos of objects to fill your dictionary!";
                }
            }

            // Isi 8 slot polaroid
            for (int i = 0; i < 8; i++)
            {
                int photoIndex = startIndex + i;
                if (i < polaroidSlots.Length && polaroidSlots[i] != null)
                {
                    if (photoIndex < totalPhotos)
                    {
                        // Ambil metadata foto, muat Texture2D (dari cache RAM / disk), lalu cari info kosakata dari database Dev 2
                        var record = currentFilteredPhotos[photoIndex];
                        Texture2D tex = GetOrLoadTexture(record.imagePath);

                        ObjectInfo info = null;
                        if (dictionaryManager != null && dictionaryManager.Database != null)
                        {
                            // Kata kunci 'out' otomatis mengisi variabel info jika objectId ditemukan
                            dictionaryManager.Database.TryGetObject(record.objectId, out info);
                        }

                        // Rakit slot kartu Polaroid dan titipkan callback Like & Favorite
                        polaroidSlots[i].Bind(
                            record, 
                            tex, 
                            info, 
                            i,
                            OnPhotoLikeToggled, 
                            OnPhotoFavoriteToggled
                        );
                    }
                    else
                    {
                        // Jika foto sudah habis sebelum slot ke-8, sembunyikan slot sisa
                        polaroidSlots[i].SetEmpty();
                    }
                }
            }

            // Update nomor halaman (Left: 2 * n + 1, Right: 2 * n + 2)
            int leftPageNum = (currentSpreadIndex * 2) + 1;
            int rightPageNum = (currentSpreadIndex * 2) + 2;

            if (leftPageNumberText != null)
                leftPageNumberText.text = leftPageNum.ToString();

            if (rightPageNumberText != null)
                rightPageNumberText.text = rightPageNum.ToString();

            // Status tombol panah/klik halaman (interactable jika masih ada halaman sebelumnya/selanjutnya)
            if (leftPageClickArea != null)
                leftPageClickArea.interactable = currentSpreadIndex > 0;

            if (rightPageClickArea != null)
                rightPageClickArea.interactable = currentSpreadIndex < (totalSpreads - 1);
        }

        // Menyaring seluruh foto pemain (dictionaryManager.Photos) ke currentFilteredPhotos berdasarkan mode tab
        private void FilterPhotos()
        {
            currentFilteredPhotos.Clear();
            if (dictionaryManager == null || dictionaryManager.Photos == null) return;

            foreach (var photo in dictionaryManager.Photos)
            {
                // Lewati foto yang belum di-Like saat berada di tab Like; lewati yang belum di-Favorite saat di tab Favorite
                if (currentMode == DictionaryBookMode.Like && !photo.isLiked) continue;
                if (currentMode == DictionaryBookMode.Favorite && !photo.isFavorite) continue;
                currentFilteredPhotos.Add(photo);
            }
        }

        // Dipanggil tombol sub-tab di DictionaryKanaSpreadUI untuk langsung melompat ke lembar Kana 0, 1, atau 2
        public void SetKanaSpread(int spreadIndex)
        {
            currentSpreadIndex = Mathf.Clamp(spreadIndex, 0, 2);
            UpdateKanaSpreadVisual();
        }

        // Menghitung total jumlah spread untuk mode yang sedang aktif
        private int GetTotalSpreads()
        {
            if (currentMode == DictionaryBookMode.Hiragana) return 3;
            if (currentMode == DictionaryBookMode.Module || currentMode == DictionaryBookMode.Quiz || currentMode == DictionaryBookMode.Theme) return 1;
            int total = currentFilteredPhotos.Count;
            return Mathf.Max(1, Mathf.CeilToInt(total / 8f));
        }

        // Menyinkronkan tampilan DictionaryKanaSpreadUI, nomor halaman (1-2 / 3-4 / 5-6), dan status panah halaman
        private void UpdateKanaSpreadVisual()
        {
            if (kanaSpreadUI != null)
            {
                kanaSpreadUI.SetSpread(currentSpreadIndex);
            }

            if (leftPageNumberText != null) leftPageNumberText.text = (currentSpreadIndex * 2 + 1).ToString();
            if (rightPageNumberText != null) rightPageNumberText.text = (currentSpreadIndex * 2 + 2).ToString();

            if (leftPageClickArea != null) leftPageClickArea.interactable = currentSpreadIndex > 0;
            if (rightPageClickArea != null) rightPageClickArea.interactable = currentSpreadIndex < 2;
        }

        // Dipanggil DictionaryQuizSpreadUI untuk menyinkronkan panah navigasi & label "QUIZ X"
        public void UpdateQuizNavigationState(bool canPrev, bool canNext)
        {
            if (currentMode != DictionaryBookMode.Quiz) return;
            if (leftPageClickArea != null) leftPageClickArea.interactable = canPrev;
            if (rightPageClickArea != null) rightPageClickArea.interactable = canNext;
            if (quizSpreadUI != null)
            {
                int spread = quizSpreadUI.CurrentSpreadIndex;
                if (leftPageNumberText != null) leftPageNumberText.text = $"QUIZ {spread * 2 + 1}";
                if (rightPageNumberText != null) rightPageNumberText.text = $"QUIZ {spread * 2 + 2}";
            }
        }

        // Dipanggil DictionaryThemeSpreadUI untuk menyinkronkan panah navigasi kiri/kanan pada slide tema
        public void UpdateThemeNavigationState(bool canPrev, bool canNext)
        {
            if (currentMode != DictionaryBookMode.Theme) return;
            if (leftPageClickArea != null) leftPageClickArea.interactable = canPrev;
            if (rightPageClickArea != null) rightPageClickArea.interactable = canNext;
        }

        // Callback dari DictionaryPolaroidCardUI saat ikon hati (Like) diklik pada salah satu kartu
        private void OnPhotoLikeToggled(PhotoRecord record, bool isLiked)
        {
            // Simpan status Like ke data persisten Dev 2
            if (dictionaryManager != null)
            {
                dictionaryManager.SetLike(record.photoId, isLiked);
            }

            // Jika sedang di tab Like dan foto di-unlike, refresh spread agar foto langsung hilang
            if (currentMode == DictionaryBookMode.Like)
            {
                Refresh();
            }
        }

        // Callback dari DictionaryPolaroidCardUI saat ikon bintang (Favorite) diklik pada salah satu kartu
        private void OnPhotoFavoriteToggled(PhotoRecord record, bool isFavorite)
        {
            // Simpan status Favorite ke data persisten Dev 2
            if (dictionaryManager != null)
            {
                dictionaryManager.SetFavorite(record.photoId, isFavorite);
            }

            // Jika sedang di tab Favorite dan foto di-unfavorite, refresh spread agar foto langsung hilang
            if (currentMode == DictionaryBookMode.Favorite)
            {
                Refresh();
            }
        }

        // Method placeholder lama (Coming Soon) sebelum fitur Quiz/Hiragana/Module selesai dibuat
        private void ShowPlaceholderMode(DictionaryBookMode mode)
        {
            if (photoSpreadRoot != null) photoSpreadRoot.SetActive(false);
            if (placeholderRoot != null) placeholderRoot.SetActive(true);
            if (emptyStateNotice != null) emptyStateNotice.SetActive(false);

            if (placeholderTitleText != null)
            {
                if (mode == DictionaryBookMode.Quiz) placeholderTitleText.text = "QUIZ CHALLENGE";
                else if (mode == DictionaryBookMode.Hiragana) placeholderTitleText.text = "HIRAGANA & KATAKANA";
                else if (mode == DictionaryBookMode.Module) placeholderTitleText.text = "LEARNING MODULES";
            }

            if (placeholderDescText != null)
            {
                if (mode == DictionaryBookMode.Quiz) 
                    placeholderDescText.text = "Test your vocabulary retention with quick quizzes!\n(Feature coming soon in future update)";
                else if (mode == DictionaryBookMode.Hiragana) 
                    placeholderDescText.text = "A complete interactive Japanese character chart.\n(Feature coming soon in future update)";
                else if (mode == DictionaryBookMode.Module) 
                    placeholderDescText.text = "Guided learning chapters and grammar points.\n(Feature coming soon in future update)";
            }

            if (leftPageNumberText != null) leftPageNumberText.text = "—";
            if (rightPageNumberText != null) rightPageNumberText.text = "—";
            if (leftPageClickArea != null) leftPageClickArea.interactable = false;
            if (rightPageClickArea != null) rightPageClickArea.interactable = false;
        }

        // Memuat Texture2D foto dari cache RAM (loadedTextures) terlebih dulu; hanya membaca PNG dari disk jika belum pernah dimuat
        private Texture2D GetOrLoadTexture(string relativePath)
        {
            // Pengaman jika path kosong atau null
            if (string.IsNullOrEmpty(relativePath)) return null;
            // Jika sudah ada di cache RAM dan teksturnya masih hidup, langsung kembalikan (cepat, tanpa baca disk)
            if (loadedTextures.TryGetValue(relativePath, out var tex) && tex != null)
            {
                return tex;
            }

            // Belum ada di cache -> baca dari Application.persistentDataPath/{relativePath} lewat PhotoFileStore (Dev 2)
            tex = PhotoFileStore.Load(relativePath);
            if (tex != null)
            {
                // Simpan ke cache RAM menggunakan indexer [] agar aman menimpa kunci lama jika ada
                loadedTextures[relativePath] = tex;
            }
            return tex;
        }

        // Mencari komponen teks badge progres secara otomatis jika belum di-assign di Inspector
        private void ResolveDiscoveryProgressText()
        {
            if (discoveryProgressText != null || transform.parent == null) return;
            Transform badgeText = transform.parent.Find("DiscoveryProgressBadge/ProgressCountText");
            if (badgeText != null)
            {
                discoveryProgressText = badgeText.GetComponent<TextMeshProUGUI>();
            }
        }

        // Menghitung jumlah kosakata unik yang ditemukan vs total katalog (72) dan memperbarui teks badge progres
        public void RefreshDiscoveryProgress()
        {
            ResolveDiscoveryProgressText();
            if (discoveryProgressText == null) return;

            int totalCount = 72;
            int discoveredCount = 0;

            if (dictionaryManager != null)
            {
                // 1. Kumpulkan semua objectId resmi dari katalog ke HashSet (anti-duplikat)
                IReadOnlyList<ObjectInfo> catalog = dictionaryManager.GetAllCatalogObjects();
                HashSet<string> validCatalogIds = null;
                if (catalog != null && catalog.Count > 0)
                {
                    validCatalogIds = new HashSet<string>(System.StringComparer.Ordinal);
                    for (int i = 0; i < catalog.Count; i++)
                    {
                        if (catalog[i] != null && !string.IsNullOrEmpty(catalog[i].objectId))
                        {
                            validCatalogIds.Add(catalog[i].objectId);
                        }
                    }
                    if (validCatalogIds.Count > 0)
                    {
                        totalCount = validCatalogIds.Count;
                    }
                }

                // 2. Gabungkan temuan unik dari DiscoveredObjectIds DAN Photos agar sinkron (HashSet otomatis menolak ID kembar)
                var uniqueDiscovered = new HashSet<string>(System.StringComparer.Ordinal);
                if (dictionaryManager.DiscoveredObjectIds != null)
                {
                    for (int i = 0; i < dictionaryManager.DiscoveredObjectIds.Count; i++)
                    {
                        string id = dictionaryManager.DiscoveredObjectIds[i];
                        // Validasi: ID tidak boleh kosong, DAN (katalog belum siap ATAU ID terdaftar di katalog resmi)
                        if (!string.IsNullOrEmpty(id) && (validCatalogIds == null || validCatalogIds.Contains(id)))
                        {
                            uniqueDiscovered.Add(id);
                        }
                    }
                }
                if (dictionaryManager.Photos != null)
                {
                    for (int i = 0; i < dictionaryManager.Photos.Count; i++)
                    {
                        PhotoRecord p = dictionaryManager.Photos[i];
                        if (p != null && !string.IsNullOrEmpty(p.objectId) && (validCatalogIds == null || validCatalogIds.Contains(p.objectId)))
                        {
                            uniqueDiscovered.Add(p.objectId);
                        }
                    }
                }

                // Jepit hasil agar tidak pernah < 0 atau > totalCount
                discoveredCount = Mathf.Clamp(uniqueDiscovered.Count, 0, totalCount);
            }

            // Format teks dengan Rich Text TMP: emas jika sudah 100% lengkap, krem putih jika masih dalam progres
            if (discoveredCount >= totalCount && totalCount > 0)
            {
                discoveryProgressText.text = $"<color=#FFE07D><b>{discoveredCount}</b></color> <color=#F7D57E><size=80%>/ {totalCount}</size></color>";
            }
            else
            {
                discoveryProgressText.text = $"<color=#FFF8EE><b>{discoveredCount}</b></color> <color=#DFC6AE><size=80%>/ {totalCount}</size></color>";
            }
        }

        // Menghancurkan seluruh Texture2D di cache RAM agar tidak terjadi memory leak saat objek dihancurkan
        private void ClearTextureCache()
        {
            foreach (var kvp in loadedTextures)
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value);
                }
            }
            loadedTextures.Clear();
        }
    }
}
