// Mengimpor System, IEnumerator, List<T>, dan LINQ (OrderBy, Where, Take, FirstOrDefault, All)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
// Mengimpor TextMeshPro untuk teks soal, pilihan jawaban, dan ringkasan skor
using TMPro;
// Mengimpor tipe inti Unity (MonoBehaviour, GameObject, Texture2D, RectTransform, Mathf, Time)
using UnityEngine;
// Mengimpor komponen UI Unity (Button, Image, RawImage, VerticalLayoutGroup, LayoutElement, LayoutRebuilder)
using UnityEngine.UI;
// Mengimpor sistem (DictionaryManager, PointRewardSystem, ObjectInfo, PhotoFileStore)
using Utsuru.Capture;

namespace Utsuru.DictionaryUI
{
    // Kelas pembungkus UI untuk 1 halaman soal kuis (1 halaman = 1 soal dengan 3 pilihan jawaban)
    [System.Serializable]
    public class QuizPageSlotUI
    {
        [Header("Root & Animasi")]
        public GameObject pageRoot;
        public CanvasGroup canvasGroup;
        public RectTransform pageRect;

        [Header("Header")]
        public TextMeshProUGUI questionBadgeText;
        public TextMeshProUGUI promptText;

        [Header("Foto Polaroid")]
        public GameObject photoFrame;
        public RawImage photoImage;

        [Header("3 Pilihan Jawaban")]
        public Button[] choiceButtons = new Button[3];
        public Image[] choiceBackgrounds = new Image[3];
        public Image[] choiceNumberBadges = new Image[3];
        public TextMeshProUGUI[] choiceNumberTexts = new TextMeshProUGUI[3];
        public TextMeshProUGUI[] choiceJapaneseTexts = new TextMeshProUGUI[3];
        public TextMeshProUGUI[] choiceRomajiTexts = new TextMeshProUGUI[3];
        public GameObject[] choiceCheckmarkObjects = new GameObject[3];

        [Header("Footer Terjemahan")]
        public TextMeshProUGUI translationFooterText;

        [HideInInspector] public Vector3 originalScale = Vector3.one;

        // Menyimpan referensi tiap elemen UI di dalam 1 halaman soal agar bisa dianimasikan domino berurutan
        public struct AnimSubItem
        {
            public RectTransform rect;
            public CanvasGroup canvasGroup;
            public Vector3 baseScale;
        }

        private readonly List<AnimSubItem> animSubItems = new List<AnimSubItem>();
        private bool isSubItemsCached = false;

        // Mengumpulkan sub-elemen UI dari atas ke bawah ke animSubItems (dijalankan sekali lalu di-cache)
        public void CacheAnimSubItems()
        {
            if (isSubItemsCached) return;
            animSubItems.Clear();

            // Urutan animasi dari atas ke bawah: HeaderBadge -> PromptText -> PhotoFrame -> Pilihan 1, 2, 3 -> Footer
            if (questionBadgeText != null && questionBadgeText.transform.parent != null)
                AddAnimSubItem(questionBadgeText.transform.parent.gameObject);

            if (promptText != null)
                AddAnimSubItem(promptText.gameObject);

            if (photoFrame != null)
                AddAnimSubItem(photoFrame);

            if (choiceButtons != null)
            {
                for (int i = 0; i < choiceButtons.Length; i++)
                {
                    if (choiceButtons[i] != null)
                        AddAnimSubItem(choiceButtons[i].gameObject);
                }
            }

            isSubItemsCached = true;
        }

        // Menambahkan 1 sub-objek UI ke daftar animSubItems (memastikan ada RectTransform & CanvasGroup)
        private void AddAnimSubItem(GameObject target)
        {
            if (target == null) return;
            var rt = target.GetComponent<RectTransform>();
            if (rt == null) return;

            var cg = target.GetComponent<CanvasGroup>();
            if (cg == null) cg = target.AddComponent<CanvasGroup>();

            animSubItems.Add(new AnimSubItem
            {
                rect = rt,
                canvasGroup = cg,
                baseScale = rt.localScale
            });
        }

        // Mengambil daftar sub-item animasi (otomatis cache dulu jika belum)
        public List<AnimSubItem> GetAnimSubItems()
        {
            if (!isSubItemsCached) CacheAnimSubItems();
            return animSubItems;
        }

        // Mengatur alpha & skala 1 sub-elemen tertentu pada halaman soal
        public void SetSubItemVisualState(int index, float alpha, float scaleMultiplier)
        {
            if (!isSubItemsCached) CacheAnimSubItems();
            if (index < 0 || index >= animSubItems.Count) return;

            var item = animSubItems[index];
            if (item.canvasGroup != null) item.canvasGroup.alpha = alpha;
            if (item.rect != null) item.rect.localScale = item.baseScale * scaleMultiplier;
        }

        // Mengatur alpha & skala seluruh sub-elemen halaman soal sekaligus
        public void SetAllSubItemsVisualState(float alpha, float scaleMultiplier)
        {
            if (!isSubItemsCached) CacheAnimSubItems();
            for (int i = 0; i < animSubItems.Count; i++)
            {
                SetSubItemVisualState(i, alpha, scaleMultiplier);
            }
        }

        // Mengatur alpha & skala container utama halaman soal
        public void SetVisualState(float alpha, float scale)
        {
            if (canvasGroup != null) canvasGroup.alpha = alpha;
            if (pageRect != null) pageRect.localScale = originalScale * scale;
        }

        // Mengembalikan container utama & semua sub-item ke kondisi normal penuh
        public void ResetAllVisuals()
        {
            SetVisualState(1f, 1f);
            SetAllSubItemsVisualState(1f, 1f);
        }
    }

    /// <summary>
    /// Mengelola fitur Kuis Interaktif pada Tab Quiz di dalam buku Dictionary.
    /// Tampilan simetris 2 halaman per spread (Halaman Kiri = Soal Ganjil, Halaman Kanan = Soal Genap).
    /// Mendukung 3 pilihan jawaban per soal, foto polaroid dari foto player, dan animasi domino bertahap antar elemen.
    /// </summary>
    public class DictionaryQuizSpreadUI : MonoBehaviour
    {
        [Header("Referensi Sistem")]
        // Referensi ke pusat data foto/katalog & sistem poin milik Dev 2
        [SerializeField] private DictionaryManager dictionaryManager;
        [SerializeField] private PointRewardSystem pointRewardSystem;
        // Referensi ke induk BookSpread untuk menyinkronkan tombol panah & nomor halaman
        [SerializeField] private DictionaryBookSpreadUI bookSpread;

        [Header("Root Sub-Tampilan")]
        // 3 kondisi layar tab Quiz: soal aktif, terkunci (< 4 foto), dan ringkasan skor akhir
        [SerializeField] private GameObject activeQuizRoot;
        [SerializeField] private GameObject emptyStateRoot;
        [SerializeField] private GameObject resultSummaryRoot;

        [Header("Slot Halaman Kuis (2 Halaman Per Spread)")]
        // Halaman kiri = soal ganjil (1, 3), Halaman kanan = soal genap (2, 4)
        [SerializeField] private QuizPageSlotUI leftPageSlot = new QuizPageSlotUI();
        [SerializeField] private QuizPageSlotUI rightPageSlot = new QuizPageSlotUI();

        [Header("Aset Sprite Kartu Pilihan")]
        // Sprite status kartu pilihan jawaban: normal, benar (hijau), salah (merah)
        [SerializeField] private Sprite cardNormalSprite;
        [SerializeField] private Sprite cardCorrectSprite;
        [SerializeField] private Sprite cardWrongSprite;

        [Header("Hasil Akhir (Result Summary)")]
        [SerializeField] private TextMeshProUGUI resultTitleText;
        [SerializeField] private TextMeshProUGUI resultScoreText;
        [SerializeField] private TextMeshProUGUI resultPercentageText;
        [SerializeField] private TextMeshProUGUI resultPointsRewardText;
        [SerializeField] private Button playAgainButton;

        [Header("Empty / Locked State")]
        [SerializeField] private TextMeshProUGUI emptyProgressText;
        [SerializeField] private Button demoPracticeButton;

        [Header("Pengaturan Animasi Domino Sub-Hierarchy")]
        [Tooltip("Jeda waktu antar objek di dalam sub-hierarchy halaman (detik).")]
        [SerializeField] private float dominoStaggerDelay = 0.045f;
        [Tooltip("Jeda tambahan antara halaman pertama dan halaman kedua (detik).")]
        [SerializeField] private float pageStaggerDelay = 0.06f;
        [Tooltip("Durasi fade-out per objek (detik).")]
        [SerializeField] private float dominoFadeOutDuration = 0.09f;
        [Tooltip("Durasi pop-in per objek (detik).")]
        [SerializeField] private float dominoPopInDuration = 0.22f;

        // Data Kuis Sesi Berjalan
        // Model data internal untuk 1 soal kuis beserta 3 opsi pilihan & status jawabannya
        private class QuizQuestion
        {
            public ObjectInfo targetObject;
            public Texture2D snapshotTexture;
            public List<ObjectInfo> choices = new List<ObjectInfo>();
            public int correctChoiceIndex;
            public bool isAnswered;
            public int selectedChoiceIndex = -1;
            public bool isCorrect;
        }

        // Konstanta inti aturan Quiz: minimal 4 kosakata ditemukan, 4 soal/sesi (2 spread), +10 poin per benar
        private const int MinDiscoveredRequired = 4;
        private const int QuestionsPerSession = 4; // 2 spread: Soal 1-2 & Soal 3-4
        private const int PointsPerCorrectAnswer = 10;

        // Daftar soal pada sesi kuis yang sedang berjalan
        private readonly List<QuizQuestion> currentQuestions = new List<QuizQuestion>();
        // Indeks spread kuis (0 = Soal 1-2, 1 = Soal 3-4)
        private int currentSpreadIndex = 0;
        // Jumlah jawaban benar dalam 1 sesi
        private int correctAnswersCount = 0;
        private bool isDemoPracticeMode = false;
        // Penanda agar navigasi tidak bertabrakan selama animasi domino berjalan
        private bool isPageTurning = false;
        // Mencegah StartOrRefreshQuiz dijalankan ganda di frame yang sama (OnEnable + Refresh)
        private int lastRefreshFrame = -1;
        private Coroutine pageTurnCoroutine;

        // Properti baca-saja untuk status navigasi Quiz
        public int CurrentSpreadIndex => currentSpreadIndex;
        public int TotalSpreads => Mathf.Max(1, Mathf.CeilToInt(currentQuestions.Count / 2f));
        public bool CanGoPrevious => currentSpreadIndex > 0 && !isPageTurning;
        public bool CanGoNext => currentSpreadIndex < TotalSpreads - 1 && !isPageTurning;
        public bool IsPageTurning => isPageTurning;

        // Dipanggil sekali saat objek diinisialisasi
        private void Awake()
        {
            // Cari referensi sistem otomatis jika belum diisi di Inspector
            if (dictionaryManager == null)
                dictionaryManager = FindFirstObjectByType<DictionaryManager>();
            if (pointRewardSystem == null)
                pointRewardSystem = FindFirstObjectByType<PointRewardSystem>();
            if (bookSpread == null)
                bookSpread = GetComponentInParent<DictionaryBookSpreadUI>();

            // Simpan scale asli dan cache sub-elemen animasi
            if (leftPageSlot.pageRect != null) leftPageSlot.originalScale = leftPageSlot.pageRect.localScale;
            if (rightPageSlot.pageRect != null) rightPageSlot.originalScale = rightPageSlot.pageRect.localScale;
            leftPageSlot.CacheAnimSubItems();
            rightPageSlot.CacheAnimSubItems();

            // Hubungkan listener tombol pilihan
            SetupChoiceListeners(leftPageSlot, isLeftPage: true);
            SetupChoiceListeners(rightPageSlot, isLeftPage: false);

            if (playAgainButton != null)
                playAgainButton.onClick.AddListener(StartQuizSession);

            isDemoPracticeMode = false;
            if (demoPracticeButton != null)
                demoPracticeButton.gameObject.SetActive(false);
        }

        // Memasang event onClick ke 3 tombol jawaban pada 1 slot halaman soal
        private void SetupChoiceListeners(QuizPageSlotUI slot, bool isLeftPage)
        {
            if (slot.choiceButtons == null) return;
            for (int i = 0; i < slot.choiceButtons.Length; i++)
            {
                // Salin i ke variabel lokal choiceIndex agar tiap tombol mengirim indeks opsinya masing-masing (0, 1, 2)
                int choiceIndex = i;
                if (slot.choiceButtons[i] != null)
                {
                    slot.choiceButtons[i].onClick.AddListener(() => OnChoiceSelected(isLeftPage, choiceIndex));
                }
            }
        }

        // Dipanggil setiap kali tab Quiz diaktifkan saat Play Mode -> evaluasi syarat & mulai/refresh kuis
        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            StartOrRefreshQuiz();
        }

        // Dipanggil saat tab Quiz dimatikan -> hentikan animasi & reset visual seluruh sub-item
        private void OnDisable()
        {
            if (pageTurnCoroutine != null)
            {
                StopCoroutine(pageTurnCoroutine);
                pageTurnCoroutine = null;
            }
            isPageTurning = false;
            leftPageSlot.ResetAllVisuals();
            rightPageSlot.ResetAllVisuals();
        }

        // Pintu masuk utama Quiz: cek apakah pemain sudah menemukan minimal 4 kosakata atau masih terkunci
        public void StartOrRefreshQuiz()
        {
            // Hindari inisialisasi ganda di frame yang sama (misal OnEnable + Refresh dari DictionaryBookSpreadUI)
            if (Application.isPlaying && lastRefreshFrame == Time.frameCount)
                return;
            lastRefreshFrame = Time.frameCount;

            if (dictionaryManager == null)
                dictionaryManager = FindFirstObjectByType<DictionaryManager>();

            var discovered = GetDiscoveredObjects();

            // Jika kosakata temuan < 4 (dan bukan mode demo), tampilkan layar terkunci (Empty State)
            if (discovered.Count < MinDiscoveredRequired && !isDemoPracticeMode)
            {
                ShowEmptyState(discovered.Count);
            }
            else
            {
                StartQuizSession();
            }
        }

        // Mengumpulkan semua objek katalog yang sudah ditemukan pemain (baik di DiscoveredObjectIds maupun DiscoveredVocabularyIds)
        private List<ObjectInfo> GetDiscoveredObjects()
        {
            var result = new List<ObjectInfo>();
            if (dictionaryManager == null) return result;

            var catalog = dictionaryManager.GetAllCatalogObjects();
            if (catalog == null) return result;

            foreach (var obj in catalog)
            {
                if (obj == null) continue;
                bool isFound = dictionaryManager.IsObjectDiscovered(obj.objectId) ||
                               (obj.vocabulary != null && dictionaryManager.IsVocabularyDiscovered(obj.vocabulary.vocabularyId));
                if (isFound)
                {
                    result.Add(obj);
                }
            }

            return result;
        }

        // Menampilkan halaman terkunci beserta teks progres temuan saat ini ("Discovered: X / 4 Required Vocabulary")
        private void ShowEmptyState(int currentCount)
        {
            ConfigureEmptyStateLayout();

            if (activeQuizRoot != null) activeQuizRoot.SetActive(false);
            if (resultSummaryRoot != null) resultSummaryRoot.SetActive(false);
            if (emptyStateRoot != null) emptyStateRoot.SetActive(true);

            if (emptyProgressText != null)
            {
                emptyProgressText.text = $"Discovered: <b>{currentCount}</b> / {MinDiscoveredRequired} Required Vocabulary";
            }
        }

        // Menyusun tata letak EmptyStateRoot secara terprogram agar kartu di halaman kiri & logo Utsuru di halaman kanan rapi
        private void ConfigureEmptyStateLayout()
        {
            if (emptyStateRoot == null) return;
            if (emptyStateRoot.transform.Find("LeftEmptyPage") != null) return;

            Transform emptyCardTr = emptyStateRoot.transform.Find("EmptyCard");
            if (emptyCardTr == null) return;

            // Pastikan EmptyStateRoot stretch penuh dalam QuizSpreadRoot
            RectTransform emptyRootRt = emptyStateRoot.GetComponent<RectTransform>();
            if (emptyRootRt != null)
            {
                emptyRootRt.anchorMin = Vector2.zero;
                emptyRootRt.anchorMax = Vector2.one;
                emptyRootRt.offsetMin = Vector2.zero;
                emptyRootRt.offsetMax = Vector2.zero;
                emptyRootRt.pivot = new Vector2(0.5f, 0.5f);
            }

            // 1. LeftEmptyPage agar tidak bertabrakan dengan spine/ring tengah buku
            GameObject leftEmptyGo = new GameObject("LeftEmptyPage", typeof(RectTransform));
            leftEmptyGo.layer = emptyStateRoot.layer;
            leftEmptyGo.transform.SetParent(emptyStateRoot.transform, false);
            RectTransform leftRt = leftEmptyGo.GetComponent<RectTransform>();
            leftRt.anchorMin = new Vector2(0f, 0.5f);
            leftRt.anchorMax = new Vector2(0f, 0.5f);
            leftRt.pivot = new Vector2(0f, 0.5f);
            leftRt.sizeDelta = new Vector2(740f, 820f);
            leftRt.anchoredPosition = new Vector2(17f, 0f);
            leftRt.localScale = Vector3.one;

            emptyCardTr.SetParent(leftEmptyGo.transform, false);
            RectTransform cardRt = emptyCardTr.GetComponent<RectTransform>();
            if (cardRt != null)
            {
                cardRt.anchorMin = new Vector2(0.5f, 0.5f);
                cardRt.anchorMax = new Vector2(0.5f, 0.5f);
                cardRt.pivot = new Vector2(0.5f, 0.5f);
                cardRt.sizeDelta = new Vector2(500f, 340f);
                cardRt.anchoredPosition = new Vector2(0f, -10f);
            }

            var vlg = emptyCardTr.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.padding = new RectOffset(36, 36, 36, 36);
                vlg.spacing = 18f;
                vlg.childAlignment = TextAnchor.MiddleCenter;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = false;
                vlg.childForceExpandHeight = false;
            }

            ConfigureEmptyTextElement(
                emptyCardTr.Find("Title"),
                428f,
                48f,
                "Mini Quiz Challenge");
            ConfigureEmptyTextElement(
                emptyCardTr.Find("Description"),
                428f,
                118f,
                "Discover and photograph at least 4 vocabulary objects in town to unlock this interactive quiz!");
            ConfigureEmptyTextElement(
                emptyCardTr.Find("ProgressText"),
                428f,
                56f,
                null);

            Transform demoBtnTr = emptyCardTr.Find("DemoPracticeButton");
            if (demoBtnTr != null)
                demoBtnTr.gameObject.SetActive(false);
            if (demoPracticeButton != null)
                demoPracticeButton.gameObject.SetActive(false);

            if (cardRt != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(cardRt);

            // 2. RightEmptyPage berisi logo Utsuru identik posisi, ukuran, dan opacity dengan ResultSummaryRoot
            Image sourceLogoImg = FindUtsuruLogoImage();
            Sprite logoSprite = sourceLogoImg != null ? sourceLogoImg.sprite : FindFallbackUtsuruLogoSprite();
            if (logoSprite != null)
            {
                GameObject rightEmptyGo = new GameObject("RightEmptyPage", typeof(RectTransform));
                rightEmptyGo.layer = emptyStateRoot.layer;
                rightEmptyGo.transform.SetParent(emptyStateRoot.transform, false);
                RectTransform rightRt = rightEmptyGo.GetComponent<RectTransform>();

                RectTransform sourceParentRt = sourceLogoImg != null ? sourceLogoImg.transform.parent as RectTransform : null;
                if (sourceParentRt != null)
                {
                    rightRt.anchorMin = sourceParentRt.anchorMin;
                    rightRt.anchorMax = sourceParentRt.anchorMax;
                    rightRt.pivot = sourceParentRt.pivot;
                    rightRt.sizeDelta = sourceParentRt.sizeDelta;
                    rightRt.anchoredPosition = sourceParentRt.anchoredPosition;
                    rightRt.localScale = sourceParentRt.localScale;
                }
                else
                {
                    rightRt.anchorMin = new Vector2(0.5f, 0.5f);
                    rightRt.anchorMax = new Vector2(0.5f, 0.5f);
                    rightRt.pivot = new Vector2(0f, 0.5f);
                    rightRt.sizeDelta = new Vector2(740f, 820f);
                    rightRt.anchoredPosition = Vector2.zero;
                    rightRt.localScale = Vector3.one;
                }

                GameObject logoGo = new GameObject("UtsuruLogo", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                logoGo.layer = emptyStateRoot.layer;
                logoGo.transform.SetParent(rightEmptyGo.transform, false);
                RectTransform logoRt = logoGo.GetComponent<RectTransform>();
                RectTransform sourceLogoRt = sourceLogoImg != null ? sourceLogoImg.rectTransform : null;

                if (sourceLogoRt != null)
                {
                    logoRt.anchorMin = sourceLogoRt.anchorMin;
                    logoRt.anchorMax = sourceLogoRt.anchorMax;
                    logoRt.pivot = sourceLogoRt.pivot;
                    logoRt.sizeDelta = sourceLogoRt.sizeDelta;
                    logoRt.anchoredPosition = sourceLogoRt.anchoredPosition;
                    logoRt.localScale = sourceLogoRt.localScale;
                }
                else
                {
                    logoRt.anchorMin = new Vector2(0.5f, 0.5f);
                    logoRt.anchorMax = new Vector2(0.5f, 0.5f);
                    logoRt.pivot = new Vector2(0.5f, 0.5f);
                    logoRt.sizeDelta = new Vector2(480f, 260f);
                    logoRt.anchoredPosition = new Vector2(25.56f, 23.8f);
                    logoRt.localScale = Vector3.one;
                }

                Image logoImg = logoGo.GetComponent<Image>();
                logoImg.sprite = logoSprite;
                logoImg.preserveAspect = sourceLogoImg != null ? sourceLogoImg.preserveAspect : true;
                logoImg.color = sourceLogoImg != null ? sourceLogoImg.color : new Color(1f, 1f, 1f, 0.41960785f);
                logoImg.raycastTarget = false;
            }
        }

        // Helper layouting elemen teks di dalam EmptyCard
        private static void ConfigureEmptyTextElement(Transform child, float maxWidth, float prefHeight, string overrideText)
        {
            if (child == null) return;
            var le = child.GetComponent<LayoutElement>() ?? child.gameObject.AddComponent<LayoutElement>();
            le.minWidth = maxWidth;
            le.preferredWidth = maxWidth;
            le.preferredHeight = prefHeight;
            le.flexibleWidth = 0f;

            var tmp = child.GetComponent<TextMeshProUGUI>();
            if (tmp != null)
            {
                tmp.textWrappingMode = TextWrappingModes.Normal;
                tmp.overflowMode = TextOverflowModes.Overflow;
                if (!string.IsNullOrEmpty(overrideText))
                {
                    tmp.text = overrideText;
                }
            }
        }

        // Mencari komponen Image logo Utsuru dari ResultSummaryRoot untuk disalin tata letaknya ke EmptyState
        private Image FindUtsuruLogoImage()
        {
            if (resultSummaryRoot == null) return null;

            foreach (var img in resultSummaryRoot.GetComponentsInChildren<Image>(true))
            {
                if (img != null && img.sprite != null &&
                    (img.gameObject.name.Contains("Logo") || img.sprite.name.IndexOf("utsuru", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return img;
                }
            }
            return null;
        }

        // Cadangan mencari Sprite logo Utsuru di seluruh resource yang termuat
        private static Sprite FindFallbackUtsuruLogoSprite()
        {
            foreach (var spr in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (spr != null && spr.name.IndexOf("logoutsuru", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return spr;
                }
            }
            return null;
        }

        // Membuat sesi kuis baru: acak soal dari temuan pemain, tambah 2 pengecoh per soal, dan tampilkan spread pertama
        public void StartQuizSession()
        {
            if (dictionaryManager == null)
                dictionaryManager = FindFirstObjectByType<DictionaryManager>();

            // Katalog butuh minimal 3 entri agar bisa membuat 1 benar + 2 pengecoh
            var catalog = dictionaryManager.GetAllCatalogObjects();
            if (catalog == null || catalog.Count < 3)
            {
                Debug.LogWarning("[DictionaryQuizSpreadUI] Katalog kosakata belum cukup untuk membuat kuis.");
                return;
            }

            List<ObjectInfo> pool = isDemoPracticeMode ? catalog.ToList() : GetDiscoveredObjects();
            if (pool.Count < MinDiscoveredRequired && !isDemoPracticeMode)
            {
                ShowEmptyState(pool.Count);
                return;
            }

            // Acak urutan pool temuan lalu ambil maksimal QuestionsPerSession (4 soal, genap 2 per spread)
            currentQuestions.Clear();
            var shuffledPool = pool.OrderBy(_ => UnityEngine.Random.value).ToList();
            int questionCount = Mathf.Min(QuestionsPerSession, (shuffledPool.Count / 2) * 2);
            if (questionCount < 2) questionCount = Mathf.Min(2, shuffledPool.Count);

            for (int q = 0; q < questionCount; q++)
            {
                var target = shuffledPool[q];
                var question = new QuizQuestion
                {
                    targetObject = target,
                    snapshotTexture = LoadPhotoForObject(target.objectId),
                    choices = new List<ObjectInfo>()
                };

                // Pilihan benar
                question.choices.Add(target);

                // Ambil 2 pilihan pengecoh unik dari katalog (total 3 opsi)
                var distractors = catalog
                    .Where(c => c.objectId != target.objectId &&
                                c.vocabulary != null &&
                                c.vocabulary.japaneseWord != target.vocabulary.japaneseWord)
                    .OrderBy(_ => UnityEngine.Random.value)
                    .Take(2)
                    .ToList();

                question.choices.AddRange(distractors);

                // Acak urutan 3 pilihan dan catat indeks jawaban yang benar setelah diacak
                question.choices = question.choices.OrderBy(_ => UnityEngine.Random.value).ToList();
                question.correctChoiceIndex = question.choices.IndexOf(target);

                currentQuestions.Add(question);
            }

            // Reset progres sesi dan tampilkan container kuis aktif
            currentSpreadIndex = 0;
            correctAnswersCount = 0;

            if (emptyStateRoot != null) emptyStateRoot.SetActive(false);
            if (resultSummaryRoot != null) resultSummaryRoot.SetActive(false);
            if (activeQuizRoot != null) activeQuizRoot.SetActive(true);

            if (pageTurnCoroutine != null)
            {
                StopCoroutine(pageTurnCoroutine);
                pageTurnCoroutine = null;
            }
            isPageTurning = false;

            DisplayCurrentSpread();

            // Jalankan animasi pop-in domino pada halaman soal pertama jika aktif di Hierarchy
            if (gameObject.activeInHierarchy)
            {
                pageTurnCoroutine = StartCoroutine(PlaySpreadPopInRoutine(forward: true));
            }
            else
            {
                leftPageSlot.ResetAllVisuals();
                rightPageSlot.ResetAllVisuals();
            }
        }

        // Memuat foto PNG asli milik pemain dari disk berdasarkan objectId soal
        private Texture2D LoadPhotoForObject(string objectId)
        {
            if (dictionaryManager == null || dictionaryManager.Photos == null) return null;
            var photoRecord = dictionaryManager.Photos.FirstOrDefault(p => p.objectId == objectId);
            if (photoRecord != null && !string.IsNullOrEmpty(photoRecord.imagePath))
            {
                return PhotoFileStore.Load(photoRecord.imagePath);
            }
            return null;
        }

        // Menampilkan 2 soal pada spread aktif (Halaman Kiri = indeks genap 0/2, Halaman Kanan = indeks ganjil 1/3)
        public void DisplayCurrentSpread()
        {
            int leftQuestionIdx = currentSpreadIndex * 2;
            int rightQuestionIdx = leftQuestionIdx + 1;

            if (leftQuestionIdx < currentQuestions.Count)
            {
                DisplayQuestionInSlot(leftPageSlot, currentQuestions[leftQuestionIdx], leftQuestionIdx + 1, currentQuestions.Count);
            }
            else
            {
                if (leftPageSlot.pageRoot != null) leftPageSlot.pageRoot.SetActive(false);
            }

            if (rightQuestionIdx < currentQuestions.Count)
            {
                DisplayQuestionInSlot(rightPageSlot, currentQuestions[rightQuestionIdx], rightQuestionIdx + 1, currentQuestions.Count);
            }
            else
            {
                if (rightPageSlot.pageRoot != null) rightPageSlot.pageRoot.SetActive(false);
            }

            UpdateNavigationButtons();
        }

        // Mengisi 1 slot halaman dengan foto, teks nomor soal, serta 3 kartu pilihan jawaban
        private void DisplayQuestionInSlot(QuizPageSlotUI slot, QuizQuestion q, int questionNumber, int totalQuestions)
        {
            if (slot.pageRoot != null) slot.pageRoot.SetActive(true);

            // 1. Header Badge & Prompt
            if (slot.questionBadgeText != null)
                slot.questionBadgeText.text = $"Mini Quiz - Question {questionNumber}/{totalQuestions}";

            if (slot.promptText != null)
                slot.promptText.text = "Which kotoba matches this photo?";

            // 2. Foto Pemain di Frame Polaroid
            if (slot.photoImage != null)
            {
                if (q.snapshotTexture != null)
                {
                    slot.photoImage.texture = q.snapshotTexture;
                    slot.photoImage.color = Color.white;
                    // Gunakan helper crop 4:3 dari DictionaryPolaroidCardUI agar foto tidak gepeng
                    DictionaryPolaroidCardUI.ApplyAspectCropUV(slot.photoImage, q.snapshotTexture);
                    if (slot.photoFrame != null) slot.photoFrame.SetActive(true);
                }
                else
                {
                    slot.photoImage.texture = null;
                    slot.photoImage.color = new Color(0.92f, 0.90f, 0.95f, 0.6f);
                    if (slot.photoFrame != null) slot.photoFrame.SetActive(true);
                }
            }

            // 3. Tiga Pilihan Jawaban
            for (int i = 0; i < 3; i++)
            {
                if (i >= slot.choiceButtons.Length || slot.choiceButtons[i] == null) continue;

                if (i < q.choices.Count)
                {
                    slot.choiceButtons[i].gameObject.SetActive(true);
                    var choiceObj = q.choices[i];
                    var vocab = choiceObj.vocabulary;

                    // Nomor Opsi (1, 2, 3)
                    if (slot.choiceNumberTexts != null && i < slot.choiceNumberTexts.Length && slot.choiceNumberTexts[i] != null)
                    {
                        slot.choiceNumberTexts[i].text = (i + 1).ToString();
                    }

                    // Teks Kanji
                    if (slot.choiceJapaneseTexts != null && i < slot.choiceJapaneseTexts.Length && slot.choiceJapaneseTexts[i] != null)
                    {
                        string kanji = vocab != null && !string.IsNullOrEmpty(vocab.japaneseWord) ? vocab.japaneseWord : choiceObj.objectName;
                        slot.choiceJapaneseTexts[i].text = kanji;
                    }

                    // Teks Romaji
                    if (slot.choiceRomajiTexts != null && i < slot.choiceRomajiTexts.Length && slot.choiceRomajiTexts[i] != null)
                    {
                        string romaji = vocab != null && !string.IsNullOrEmpty(vocab.romaji) ? vocab.romaji : "";
                        slot.choiceRomajiTexts[i].text = romaji;
                    }

                    // Status Jawaban: Sudah dijawab atau belum
                    if (q.isAnswered)
                    {
                        slot.choiceButtons[i].interactable = false;

                        if (i == q.correctChoiceIndex && q.isCorrect)
                        {
                            // Benar
                            SetButtonVisual(slot, i, cardCorrectSprite, showCheckmark: true);
                        }
                        else if (i == q.selectedChoiceIndex && !q.isCorrect)
                        {
                            // Salah
                            SetButtonVisual(slot, i, cardWrongSprite, showCheckmark: false);
                        }
                        else
                        {
                            // Opsi lainnya
                            SetButtonVisual(slot, i, cardNormalSprite, showCheckmark: false);
                        }
                    }
                    else
                    {
                        slot.choiceButtons[i].interactable = true;
                        SetButtonVisual(slot, i, cardNormalSprite, showCheckmark: false);
                    }
                }
                else
                {
                    slot.choiceButtons[i].gameObject.SetActive(false);
                }
            }

            // 4. Footer Terjemahan selalu disembunyikan agar tidak bertabrakan dengan kartu pilihan
            if (slot.translationFooterText != null)
            {
                slot.translationFooterText.text = "";
                slot.translationFooterText.gameObject.SetActive(false);
            }
        }

        // Mengatur sprite latar kartu pilihan (normal/benar/salah) dan ikon centangnya
        private void SetButtonVisual(QuizPageSlotUI slot, int index, Sprite bgSprite, bool showCheckmark)
        {
            if (slot.choiceBackgrounds != null && index < slot.choiceBackgrounds.Length && slot.choiceBackgrounds[index] != null)
            {
                if (bgSprite != null)
                {
                    slot.choiceBackgrounds[index].sprite = bgSprite;
                    slot.choiceBackgrounds[index].type = Image.Type.Sliced;
                }
                slot.choiceBackgrounds[index].color = Color.white;
            }

            if (slot.choiceCheckmarkObjects != null && index < slot.choiceCheckmarkObjects.Length && slot.choiceCheckmarkObjects[index] != null)
            {
                slot.choiceCheckmarkObjects[index].SetActive(showCheckmark);
            }
        }

        // Dipanggil saat pemain mengklik salah satu opsi jawaban (0, 1, atau 2) di halaman kiri atau kanan
        private void OnChoiceSelected(bool isLeftPage, int choiceIndex)
        {
            // Tentukan soal mana yang sedang dijawab (halaman kiri = +0, halaman kanan = +1)
            int questionIdx = currentSpreadIndex * 2 + (isLeftPage ? 0 : 1);
            if (questionIdx >= currentQuestions.Count) return;

            var q = currentQuestions[questionIdx];
            // Cegah menjawab soal yang sama lebih dari satu kali
            if (q.isAnswered) return;

            // Catat jawaban & periksa kecocokan dengan indeks jawaban benar
            q.isAnswered = true;
            q.selectedChoiceIndex = choiceIndex;
            q.isCorrect = (choiceIndex == q.correctChoiceIndex);

            var slot = isLeftPage ? leftPageSlot : rightPageSlot;

            // Kunci semua tombol pada soal ini
            for (int i = 0; i < slot.choiceButtons.Length; i++)
            {
                if (slot.choiceButtons[i] != null) slot.choiceButtons[i].interactable = false;
            }

            if (q.isCorrect)
            {
                // Tambah jumlah benar, ubah tampilan kartu jadi hijau + centang, & setor +10 poin ke Dev 2
                correctAnswersCount++;
                SetButtonVisual(slot, choiceIndex, cardCorrectSprite, showCheckmark: true);

                if (pointRewardSystem != null)
                {
                    pointRewardSystem.EarnPoints(PointsPerCorrectAnswer);
                }
            }
            else
            {
                // Jawaban salah -> ubah tampilan kartu pilihan menjadi sprite salah
                SetButtonVisual(slot, choiceIndex, cardWrongSprite, showCheckmark: false);
            }

            if (slot.translationFooterText != null)
            {
                slot.translationFooterText.text = "";
                slot.translationFooterText.gameObject.SetActive(false);
            }

            UpdateNavigationButtons();
            CheckAllQuestionsCompleted();
        }

        // Mengecek apakah seluruh soal dalam sesi sudah dijawab semua
        private void CheckAllQuestionsCompleted()
        {
            bool allDone = currentQuestions.Count > 0 && currentQuestions.All(q => q.isAnswered);
            if (allDone)
            {
                // Jika sudah menjawab semua soal dan berada di halaman terakhir, tampilkan rangkuman setelah jeda singkat
                if (currentSpreadIndex == TotalSpreads - 1)
                {
                    StartCoroutine(DelayedShowResults());
                }
            }
        }

        // Menunggu 1.8 detik agar pemain sempat melihat feedback jawaban soal terakhir sebelum pindah ke Result Summary
        private IEnumerator DelayedShowResults()
        {
            yield return new WaitForSeconds(1.8f);
            ShowResultsSummary();
        }

        // ==========================================
        // NAVIGASI HALAMAN DENGAN ANIMASI DOMINO ANTAR SUB-ELEMEN
        // ==========================================

        // Pindah ke spread soal sebelumnya (Soal 1-2)
        public void PreviousSpread()
        {
            if (!CanGoPrevious) return;
            if (pageTurnCoroutine != null) StopCoroutine(pageTurnCoroutine);
            pageTurnCoroutine = StartCoroutine(DominoQuizPageTurnRoutine(forward: false));
        }

        // Pindah ke spread soal berikutnya (Soal 3-4), atau langsung tampilkan skor akhir jika semua soal di halaman terakhir sudah terjawab
        public void NextSpread()
        {
            if (!CanGoNext)
            {
                // Jika sudah di spread terakhir dan semua soal selesai, tombol next bisa menampilkan rangkuman
                if (currentSpreadIndex == TotalSpreads - 1 && currentQuestions.All(q => q.isAnswered))
                {
                    ShowResultsSummary();
                }
                return;
            }

            if (pageTurnCoroutine != null) StopCoroutine(pageTurnCoroutine);
            pageTurnCoroutine = StartCoroutine(DominoQuizPageTurnRoutine(forward: true));
        }

        // Coroutine animasi domino hingga level sub-item (Badge -> Prompt -> Photo -> Pilihan 1,2,3) saat pindah spread Quiz
        private IEnumerator DominoQuizPageTurnRoutine(bool forward)
        {
            isPageTurning = true;
            UpdateNavigationButtons();

            QuizPageSlotUI firstSlot = forward ? leftPageSlot : rightPageSlot;
            QuizPageSlotUI secondSlot = forward ? rightPageSlot : leftPageSlot;

            firstSlot.SetVisualState(1f, 1f);
            secondSlot.SetVisualState(1f, 1f);

            int count1 = firstSlot.GetAnimSubItems().Count;
            int count2 = secondSlot.GetAnimSubItems().Count;
            int maxItems = Mathf.Max(count1, count2);

            float totalFadeTime = Mathf.Max(0, maxItems - 1) * dominoStaggerDelay + pageStaggerDelay + dominoFadeOutDuration;
            float elapsed = 0f;

            // 1. Domino Fade-Out antar objek di sub-hierarchy LeftQuizPage & RightQuizPage
            while (elapsed < totalFadeTime)
            {
                elapsed += Time.unscaledDeltaTime;

                UpdateSlotFadeOut(firstSlot, elapsed, 0f);
                UpdateSlotFadeOut(secondSlot, elapsed, pageStaggerDelay);

                yield return null;
            }

            firstSlot.SetAllSubItemsVisualState(0f, 0.85f);
            secondSlot.SetAllSubItemsVisualState(0f, 0.85f);

            // 2. Ganti Data Halaman
            if (forward) currentSpreadIndex++;
            else currentSpreadIndex--;

            DisplayCurrentSpread();

            // 3. Pop-In Bouncy Berurutan antar objek sub-hierarchy
            yield return RunStaggeredPopIn(firstSlot, secondSlot);

            isPageTurning = false;
            pageTurnCoroutine = null;
            UpdateNavigationButtons();
        }

        // Memutar animasi pop-in berurutan saat pertama kali masuk ke sesi kuis
        private IEnumerator PlaySpreadPopInRoutine(bool forward)
        {
            isPageTurning = true;
            UpdateNavigationButtons();

            QuizPageSlotUI firstSlot = forward ? leftPageSlot : rightPageSlot;
            QuizPageSlotUI secondSlot = forward ? rightPageSlot : leftPageSlot;

            firstSlot.SetVisualState(1f, 1f);
            secondSlot.SetVisualState(1f, 1f);

            yield return RunStaggeredPopIn(firstSlot, secondSlot);

            isPageTurning = false;
            pageTurnCoroutine = null;
            UpdateNavigationButtons();
        }

        // Menjalankan pop-in bergiliran antar sub-elemen halaman pertama & kedua
        private IEnumerator RunStaggeredPopIn(QuizPageSlotUI firstSlot, QuizPageSlotUI secondSlot)
        {
            firstSlot.SetAllSubItemsVisualState(0f, 0.85f);
            secondSlot.SetAllSubItemsVisualState(0f, 0.85f);

            int count1 = firstSlot.GetAnimSubItems().Count;
            int count2 = secondSlot.GetAnimSubItems().Count;
            int maxItems = Mathf.Max(count1, count2);

            float totalPopTime = Mathf.Max(0, maxItems - 1) * dominoStaggerDelay + pageStaggerDelay + dominoPopInDuration;
            float elapsed = 0f;

            while (elapsed < totalPopTime)
            {
                elapsed += Time.unscaledDeltaTime;

                UpdateSlotPopIn(firstSlot, elapsed, 0f);
                UpdateSlotPopIn(secondSlot, elapsed, pageStaggerDelay);

                yield return null;
            }

            firstSlot.ResetAllVisuals();
            secondSlot.ResetAllVisuals();
        }

        // Mengupdate fade-out seluruh sub-item pada 1 halaman soal berdasarkan waktu berjalan
        private void UpdateSlotFadeOut(QuizPageSlotUI slot, float elapsed, float slotDelay)
        {
            if (slot.pageRoot == null || !slot.pageRoot.activeSelf) return;
            var items = slot.GetAnimSubItems();

            for (int i = 0; i < items.Count; i++)
            {
                float startTime = slotDelay + i * dominoStaggerDelay;
                float itemElapsed = elapsed - startTime;
                if (itemElapsed < 0f) continue;

                float t = Mathf.Clamp01(itemElapsed / dominoFadeOutDuration);
                float easeIn = t * t;
                float alpha = Mathf.Lerp(1f, 0f, easeIn);
                float scale = Mathf.Lerp(1f, 0.90f, easeIn);
                slot.SetSubItemVisualState(i, alpha, scale);
            }
        }

        // Mengupdate pop-in membal seluruh sub-item pada 1 halaman soal berdasarkan waktu berjalan
        private void UpdateSlotPopIn(QuizPageSlotUI slot, float elapsed, float slotDelay)
        {
            if (slot.pageRoot == null || !slot.pageRoot.activeSelf) return;
            var items = slot.GetAnimSubItems();

            for (int i = 0; i < items.Count; i++)
            {
                float startTime = slotDelay + i * dominoStaggerDelay;
                float itemElapsed = elapsed - startTime;
                if (itemElapsed < 0f) continue;

                float t = Mathf.Clamp01(itemElapsed / dominoPopInDuration);
                float easeOut = 1f - (1f - t) * (1f - t);
                float alpha = Mathf.Clamp01(t * 1.8f);
                float bounce = Mathf.Sin(t * Mathf.PI) * 0.08f;
                float currentScale = Mathf.Lerp(0.85f, 1f, easeOut) + bounce;

                slot.SetSubItemVisualState(i, alpha, currentScale);
            }
        }

        // Melaporkan status panah kiri/kanan Quiz ke induk DictionaryBookSpreadUI
        public void UpdateNavigationButtons()
        {
            if (bookSpread != null)
            {
                bookSpread.UpdateQuizNavigationState(CanGoPrevious, CanGoNext || (currentSpreadIndex == TotalSpreads - 1 && currentQuestions.All(q => q.isAnswered)));
            }
        }

        // Menampilkan layar rangkuman skor akhir, persentase, predikat Jepang, & total poin hadiah
        public void ShowResultsSummary()
        {
            if (activeQuizRoot != null) activeQuizRoot.SetActive(false);
            if (emptyStateRoot != null) emptyStateRoot.SetActive(false);
            if (resultSummaryRoot != null) resultSummaryRoot.SetActive(true);

            // Hitung persentase jawaban benar
            int total = currentQuestions.Count;
            float percent = total > 0 ? ((float)correctAnswersCount / total) * 100f : 0f;

            if (resultScoreText != null)
                resultScoreText.text = $"Score: {correctAnswersCount} / {total}";

            // Warnai angka persentase: hijau (>=75%), oranye (>=50%), merah (<50%)
            if (resultPercentageText != null)
            {
                resultPercentageText.text = $"{Mathf.RoundToInt(percent)}%";
                if (percent >= 75f)
                    resultPercentageText.color = new Color(0.11f, 0.64f, 0.35f, 1f);
                else if (percent >= 50f)
                    resultPercentageText.color = new Color(0.85f, 0.51f, 0.09f, 1f);
                else
                    resultPercentageText.color = new Color(0.79f, 0.32f, 0.24f, 1f);
            }

            // Tampilkan pesan predikat sesuai rentang skor
            if (resultTitleText != null)
            {
                if (percent >= 100f) resultTitleText.text = "Outstanding!\n完璧です！";
                else if (percent >= 80f) resultTitleText.text = "Great Job!\nよくできました！";
                else if (percent >= 60f) resultTitleText.text = "Good Effort!\n頑張りました！";
                else resultTitleText.text = "Keep Practicing!\nもう一度挑戦！";
            }

            // Tampilkan total poin yang sudah dikirimkan selama sesi (jumlah benar x 10)
            if (resultPointsRewardText != null)
            {
                int pointsEarned = correctAnswersCount * PointsPerCorrectAnswer;
                resultPointsRewardText.text = pointsEarned > 0
                    ? $"+{pointsEarned} Points Awarded!"
                    : "0 Points Awarded";
            }

            // Matikan panah halaman kiri & kanan saat berada di layar rangkuman skor
            if (bookSpread != null)
            {
                bookSpread.UpdateQuizNavigationState(false, false);
            }
        }
    }
}
