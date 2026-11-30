// Mengimpor Action<T1, T2> untuk callback ke DictionaryBookSpreadUI
using System;
// Mengimpor IEnumerator untuk animasi Flip 3D (Coroutine)
using System.Collections;
// Mengimpor TextMeshPro untuk label kanji, romaji/arti, dan kalimat contoh
using TMPro;
// Mengimpor tipe inti Unity (MonoBehaviour, RectTransform, Quaternion, Color, Mathf)
using UnityEngine;
// Mengimpor komponen UI Unity (Image, RawImage, Button, LayoutRebuilder)
using UnityEngine.UI;
// Mengimpor PhotoRecord & ObjectInfo
using Utsuru.Capture;

namespace Utsuru.DictionaryUI
{
    /// <summary>
    /// Mengelola satu kartu Polaroid di halaman buku Dictionary.
    /// Memiliki sisi depan (foto, kata, like, favorite) dan sisi belakang (contoh kalimat),
    /// serta animasi flip 3D (rotasi sumbu Y) saat kartu diklik.
    /// </summary>
    public class DictionaryPolaroidCardUI : MonoBehaviour
    {
        [Header("Container & Flip")]
        // Wadah utama kartu yang diputar (rotasi sumbu Y) & di-scale saat animasi
        [SerializeField] private RectTransform cardContainer;
        // Mengontrol transparansi (alpha) kartu saat animasi domino pindah halaman
        [SerializeField] private CanvasGroup cardCanvasGroup;
        // Sisi depan (foto + kata) dan sisi belakang (contoh kalimat)
        [SerializeField] private GameObject frontFace;
        [SerializeField] private GameObject backFace;
        // Tombol tak terlihat pada sisi depan & belakang untuk memicu flip saat kartu diklik
        [SerializeField] private Button frontClickButton;
        [SerializeField] private Button backClickButton;
        [SerializeField] private Button cardClickButton; // Fallback jika frontClickButton belum di-assign
        // Durasi total animasi flip 180 derajat (detik)
        [SerializeField] private float flipDuration = 0.22f;

        [Header("Elemen Depan (Front)")]
        // Selotip warna-warni (washi tape) di atas foto
        [SerializeField] private Image tapeImage;
        // Komponen RawImage untuk menampilkan Texture2D hasil foto PNG
        [SerializeField] private RawImage photoImage;
        // Teks kata Jepang + furigana/kana di sisi depan
        [SerializeField] private TextMeshProUGUI kanjiLabel;
        // Teks romaji + arti bahasa Inggris di sisi depan
        [SerializeField] private TextMeshProUGUI meaningLabel;
        // Tombol & ikon status Like (hati) dan Favorite (bintang)
        [SerializeField] private Button likeButton;
        [SerializeField] private Image likeIcon;
        [SerializeField] private Button favoriteButton;
        [SerializeField] private Image favoriteIcon;

        [Header("Sprite State Like & Favorite")]
        // Gambar ikon saat kondisi mati (Off) dan menyala (On)
        [SerializeField] private Sprite likeOffSprite;
        [SerializeField] private Sprite likeOnSprite;
        [SerializeField] private Sprite favoriteOffSprite;
        [SerializeField] private Sprite favoriteOnSprite;

        [Header("Elemen Belakang (Back - Placeholder Kalimat)")]
        [SerializeField] private TextMeshProUGUI backKanjiLabel;
        [SerializeField] private TextMeshProUGUI backSentenceJapanese;
        [SerializeField] private TextMeshProUGUI backSentenceEnglish;

        // Data foto dan kosakata yang sedang ditampilkan pada kartu ini
        private PhotoRecord currentRecord;
        private ObjectInfo currentInfo;
        // Callback (alamat lapor balik) ke DictionaryBookSpreadUI saat Like/Favorite diklik
        private Action<PhotoRecord, bool> onLikeChanged;
        private Action<PhotoRecord, bool> onFavoriteChanged;

        // Status apakah kartu sedang menghadap sisi belakang (true) atau sisi depan (false)
        private bool isFlippedBack = false;
        // Penjaga agar klik ganda tidak memulai animasi flip kedua saat masih berputar
        private bool isFlipping = false;
        // Pegangan coroutine FlipRoutine yang sedang berjalan
        private Coroutine flipCoroutine;

        // Palet 5 warna washi tape yang dipilih bergantian berdasarkan indeks slot
        private static readonly Color[] TapeColors = new Color[]
        {
            new Color(1f, 0.72f, 0.78f, 0.9f), // Pink
            new Color(0.7f, 0.9f, 0.95f, 0.9f), // Cyan
            new Color(1f, 0.92f, 0.65f, 0.9f), // Yellow
            new Color(0.85f, 0.75f, 0.95f, 0.9f), // Lavender
            new Color(0.72f, 0.94f, 0.8f, 0.9f)  // Mint
        };

        // Dipanggil sekali saat objek kartu diinisialisasi
        private void Awake()
        {
            // Pasang listener klik kartu pada sisi depan, sisi belakang, Like, dan Favorite
            var frontBtn = frontClickButton != null ? frontClickButton : cardClickButton;
            if (frontBtn != null)
                frontBtn.onClick.AddListener(OnCardClicked);

            if (backClickButton != null)
                backClickButton.onClick.AddListener(OnCardClicked);

            if (likeButton != null)
                likeButton.onClick.AddListener(OnLikeClicked);

            if (favoriteButton != null)
                favoriteButton.onClick.AddListener(OnFavoriteClicked);

            // Pastikan sisi belakang menghadap ke belakang (180 derajat)
            // sehingga saat container berputar 180 derajat, tulisan belakang terbaca normal (tidak mirror)
            if (backFace != null)
            {
                backFace.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            // Pastikan CanvasGroup tersedia untuk animasi fade domino; tambahkan otomatis jika belum ada
            if (cardCanvasGroup == null)
            {
                if (cardContainer != null)
                    cardCanvasGroup = cardContainer.GetComponent<CanvasGroup>();
                if (cardCanvasGroup == null)
                    cardCanvasGroup = GetComponent<CanvasGroup>();
                if (cardCanvasGroup == null)
                {
                    if (cardContainer != null)
                        cardCanvasGroup = cardContainer.gameObject.AddComponent<CanvasGroup>();
                    else
                        cardCanvasGroup = gameObject.AddComponent<CanvasGroup>();
                }
            }

            // Pastikan kartu selalu mulai menghadap depan dengan visual penuh
            ResetFlip(instant: true);
            ResetVisualState();
        }

        /// <summary>
        /// Mengatur alpha dan scale kartu untuk animasi domino transisi halaman.
        /// </summary>
        public void SetVisualState(float alpha, float scale)
        {
            if (cardCanvasGroup != null)
                cardCanvasGroup.alpha = alpha;
            if (cardContainer != null)
                cardContainer.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>
        /// Mengembalikan visual kartu ke kondisi default (alpha 1.0, scale 1.0).
        /// </summary>
        public void ResetVisualState()
        {
            if (cardCanvasGroup != null)
                cardCanvasGroup.alpha = 1f;
            if (cardContainer != null)
                cardContainer.localScale = Vector3.one;
        }

        /// <summary>
        /// Mengisi slot dengan data foto, thumbnail, dan info kosakata.
        /// </summary>
        public void Bind(
            PhotoRecord record, 
            Texture2D texture, 
            ObjectInfo info, 
            int slotIndex,
            Action<PhotoRecord, bool> onLikeCallback, 
            Action<PhotoRecord, bool> onFavoriteCallback)
        {
            // Simpan referensi data dan callback ke field internal kartu
            currentRecord = record;
            currentInfo = info;
            onLikeChanged = onLikeCallback;
            onFavoriteChanged = onFavoriteCallback;

            // Nyalakan kartu & pastikan selalu dimulai dari sisi depan (tidak sisa terbalik dari halaman sebelumnya)
            gameObject.SetActive(true);
            ResetFlip(instant: true);

            // 1. Variasi warna washi tape berdasarkan indeks slot
            // Operator modulo (%) membuat urutan indeks 0..7 berulang rapi dalam 5 warna TapeColors
            if (tapeImage != null)
            {
                tapeImage.color = TapeColors[slotIndex % TapeColors.Length];
            }

            // 2. Foto Snapshot (Center-crop UV agar rasio foto tidak pernah gepeng)
            if (photoImage != null)
            {
                photoImage.texture = texture;
                photoImage.gameObject.SetActive(texture != null);
                if (texture != null)
                {
                    ApplyAspectCropUV(photoImage, texture);
                }
            }

            // 3. Teks Kosakata Depan (Satu baris tegas Kanji + kana di samping, disusul romaji • arti berwarna biru)
            if (info != null && info.vocabulary != null)
            {
                var v = info.vocabulary;
                if (kanjiLabel != null)
                {
                    kanjiLabel.fontStyle = FontStyles.Normal;
                    kanjiLabel.fontSize = 24f;
                    kanjiLabel.enableAutoSizing = true;
                    kanjiLabel.fontSizeMin = 10.5f;
                    kanjiLabel.fontSizeMax = 24f;
                    kanjiLabel.lineSpacing = 0f;
                    kanjiLabel.textWrappingMode = TextWrappingModes.NoWrap;
                    kanjiLabel.overflowMode = TextOverflowModes.Ellipsis;
                    kanjiLabel.alignment = TextAlignmentOptions.MidlineLeft;
                    kanjiLabel.color = new Color(0.12f, 0.10f, 0.10f, 1f);
                    if (string.IsNullOrEmpty(v.kana))
                    {
                        kanjiLabel.text = $"<b>{v.japaneseWord}</b>";
                    }
                    else
                    {
                        kanjiLabel.text = $"<b>{v.japaneseWord}</b> <size=64%><color=#5B5555>({v.kana})</color></size>";
                    }
                }

                if (meaningLabel != null)
                {
                    meaningLabel.fontStyle = FontStyles.Bold;
                    meaningLabel.fontSize = 14.5f;
                    meaningLabel.enableAutoSizing = true;
                    meaningLabel.fontSizeMin = 9.5f;
                    meaningLabel.fontSizeMax = 14.5f;
                    meaningLabel.lineSpacing = 2f;
                    meaningLabel.textWrappingMode = TextWrappingModes.Normal;
                    meaningLabel.overflowMode = TextOverflowModes.Ellipsis;
                    meaningLabel.alignment = TextAlignmentOptions.TopLeft;
                    meaningLabel.color = new Color(0.118f, 0.388f, 0.914f, 1f);
                    string romajiText = string.IsNullOrEmpty(v.romaji) ? "" : v.romaji.Trim().ToLowerInvariant();
                    string englishText = string.IsNullOrEmpty(v.translation) ? (info.objectName ?? "") : v.translation.Trim();
                    meaningLabel.text = string.IsNullOrEmpty(romajiText)
                        ? englishText
                        : $"{romajiText} \u2022 {englishText}";
                }

                // Sisi Belakang (Contoh Kalimat JP rata kiri atas + Romaji & arti miring di bawahnya)
                if (backKanjiLabel != null)
                {
                    backKanjiLabel.gameObject.SetActive(false);
                }

                if (backFace != null)
                {
                    Transform flipHint = backFace.transform.Find("BackFlipHint");
                    if (flipHint != null) flipHint.gameObject.SetActive(false);
                }

                // Pisahkan string exampleSentence menjadi bagian kalimat Jepang (jpPart) dan terjemahan/romaji (enPart)
                SplitExampleSentence(v.exampleSentence, v.romaji, v.translation, out string jpPart, out string enPart);

                if (backSentenceJapanese != null)
                {
                    backSentenceJapanese.fontStyle = FontStyles.Normal;
                    backSentenceJapanese.fontSize = 18.5f;
                    backSentenceJapanese.enableAutoSizing = true;
                    backSentenceJapanese.fontSizeMin = 12f;
                    backSentenceJapanese.fontSizeMax = 18.5f;
                    backSentenceJapanese.lineSpacing = 6f;
                    backSentenceJapanese.textWrappingMode = TextWrappingModes.Normal;
                    backSentenceJapanese.overflowMode = TextOverflowModes.Ellipsis;
                    backSentenceJapanese.alignment = TextAlignmentOptions.TopLeft;
                    backSentenceJapanese.color = new Color(0.14f, 0.12f, 0.12f, 1f);
                    backSentenceJapanese.text = jpPart;
                }

                if (backSentenceEnglish != null)
                {
                    backSentenceEnglish.fontStyle = FontStyles.Italic;
                    backSentenceEnglish.fontSize = 14.5f;
                    backSentenceEnglish.enableAutoSizing = true;
                    backSentenceEnglish.fontSizeMin = 10f;
                    backSentenceEnglish.fontSizeMax = 14.5f;
                    backSentenceEnglish.lineSpacing = 4f;
                    backSentenceEnglish.textWrappingMode = TextWrappingModes.Normal;
                    backSentenceEnglish.overflowMode = TextOverflowModes.Ellipsis;
                    backSentenceEnglish.alignment = TextAlignmentOptions.TopLeft;
                    backSentenceEnglish.color = new Color(0.36f, 0.34f, 0.33f, 1f);
                    backSentenceEnglish.text = enPart;
                    backSentenceEnglish.gameObject.SetActive(!string.IsNullOrEmpty(enPart));
                }

                // Paksa LayoutGroup menyusun ulang tinggi/posisi teks kalimat secara langsung
                if (backSentenceJapanese != null && backSentenceJapanese.transform.parent is RectTransform sentRt)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(sentRt);
                }
            }
            else
            {
                // Cadangan bila data vocabulary tidak ditemukan di database
                if (kanjiLabel != null)
                {
                    kanjiLabel.color = new Color(0.12f, 0.10f, 0.10f, 1f);
                    kanjiLabel.text = record != null ? $"<b>{record.objectName}</b>" : "—";
                }
                if (meaningLabel != null)
                {
                    meaningLabel.fontStyle = FontStyles.Bold;
                    meaningLabel.color = new Color(0.118f, 0.388f, 0.914f, 1f);
                    meaningLabel.text = "Photo";
                }
                if (backKanjiLabel != null) backKanjiLabel.gameObject.SetActive(false);
            }

            // 4. Update status tombol Like & Favorite
            UpdateLikeVisual(record != null && record.isLiked);
            UpdateFavoriteVisual(record != null && record.isFavorite);
        }

        /// <summary>
        /// Mengosongkan slot jika halaman tidak memiliki cukup foto.
        /// </summary>
        public void SetEmpty()
        {
            currentRecord = null;
            currentInfo = null;
            gameObject.SetActive(false);
        }

        // Dipanggil saat tombol ikon hati (Like) pada kartu diklik
        private void OnLikeClicked()
        {
            if (currentRecord == null) return;
            // Balik nilai boolean saat ini (true <-> false), perbarui ikon, lalu lapor ke DictionaryBookSpreadUI
            bool newLiked = !currentRecord.isLiked;
            currentRecord.isLiked = newLiked;
            UpdateLikeVisual(newLiked);
            onLikeChanged?.Invoke(currentRecord, newLiked);
        }

        // Dipanggil saat tombol ikon bintang (Favorite) pada kartu diklik
        private void OnFavoriteClicked()
        {
            if (currentRecord == null) return;
            // Balik nilai boolean saat ini (true <-> false), perbarui ikon, lalu lapor ke DictionaryBookSpreadUI
            bool newFav = !currentRecord.isFavorite;
            currentRecord.isFavorite = newFav;
            UpdateFavoriteVisual(newFav);
            onFavoriteChanged?.Invoke(currentRecord, newFav);
        }

        // Mengganti sprite ikon hati sesuai status isLiked
        private void UpdateLikeVisual(bool isLiked)
        {
            if (likeIcon != null)
            {
                likeIcon.sprite = isLiked ? likeOnSprite : likeOffSprite;
            }
        }

        // Mengganti sprite ikon bintang sesuai status isFav
        private void UpdateFavoriteVisual(bool isFav)
        {
            if (favoriteIcon != null)
            {
                favoriteIcon.sprite = isFav ? favoriteOnSprite : favoriteOffSprite;
            }
        }

        // Memecah teks exampleSentence (biasanya dipisahkan baris baru '\n') menjadi kalimat Jepang & terjemahan
        private static void SplitExampleSentence(string raw, string romaji, string translation, out string jpPart, out string enPart)
        {
            // Jika contoh kalimat kosong, tampilkan placeholder Jepang & fallback romaji/arti
            if (string.IsNullOrWhiteSpace(raw))
            {
                jpPart = "「例文準備中」";
                string fallbackRomaji = string.IsNullOrWhiteSpace(romaji) ? "" : romaji.Trim().ToLowerInvariant();
                string fallbackMeaning = string.IsNullOrWhiteSpace(translation) ? "" : translation.Trim();
                enPart = (!string.IsNullOrEmpty(fallbackRomaji) && !string.IsNullOrEmpty(fallbackMeaning))
                    ? $"({fallbackRomaji}) — {fallbackMeaning}"
                    : fallbackMeaning;
                return;
            }

            // Samakan format newline Windows (\r\n) ke \n lalu cari baris baru pertama
            string normalized = raw.Replace("\r\n", "\n").Trim();
            int newlineIdx = normalized.IndexOf('\n');
            if (newlineIdx >= 0)
            {
                // Baris pertama = kalimat Jepang, sisa setelah '\n' = terjemahan/romaji
                jpPart = normalized.Substring(0, newlineIdx).Trim();
                enPart = normalized.Substring(newlineIdx + 1).Trim();
                if (string.IsNullOrEmpty(jpPart)) jpPart = "「例文準備中」";
                return;
            }

            // Jika tidak ada baris baru, seluruh raw dianggap kalimat Jepang dan enPart diambil dari romaji + translation
            jpPart = normalized;
            string r = string.IsNullOrWhiteSpace(romaji) ? "" : romaji.Trim().ToLowerInvariant();
            string m = string.IsNullOrWhiteSpace(translation) ? "" : translation.Trim();
            enPart = (!string.IsNullOrEmpty(r) && !string.IsNullOrEmpty(m))
                ? $"({r}) — {m}"
                : m;
        }

        // Mengatur uvRect pada RawImage agar foto di-crop simetris dari tengah (center-crop) tanpa tertarik/gepeng
        // Dipakai juga oleh DictionaryQuizSpreadUI untuk frame foto soal kuis
        public static void ApplyAspectCropUV(RawImage rawImg, Texture tex)
        {
            if (rawImg == null || tex == null || tex.width <= 0 || tex.height <= 0)
            {
                if (rawImg != null) rawImg.uvRect = new Rect(0f, 0f, 1f, 1f);
                return;
            }

            // Bandingkan rasio lebar/tinggi frame UI (targetAspect) dengan rasio gambar foto asli (texAspect)
            Rect r = rawImg.rectTransform.rect;
            float targetAspect = (r.width > 1f && r.height > 1f) ? (r.width / r.height) : (244f / 174f);
            float texAspect = (float)tex.width / tex.height;

            // Jika rasio sudah hampir sama, tampilkan seluruh gambar penuh (0, 0, 1, 1)
            if (Mathf.Approximately(texAspect, targetAspect) || Mathf.Abs(texAspect - targetAspect) < 0.01f)
            {
                rawImg.uvRect = new Rect(0f, 0f, 1f, 1f);
                return;
            }

            // Jika foto lebih lebar dari frame -> potong kiri & kanan secara simetris
            if (texAspect > targetAspect)
            {
                float w = targetAspect / texAspect;
                rawImg.uvRect = new Rect((1f - w) * 0.5f, 0f, w, 1f);
            }
            // Jika foto lebih tinggi dari frame -> potong atas & bawah secara simetris
            else
            {
                float h = texAspect / targetAspect;
                rawImg.uvRect = new Rect(0f, (1f - h) * 0.5f, 1f, h);
            }
        }

        // Dipanggil saat pemain mengklik area kartu Polaroid untuk membalik sisi depan <-> belakang
        private void OnCardClicked()
        {
            // Abaikan klik HANYA selama animasi berputar sedang berlangsung
            if (isFlipping) return;

            if (flipCoroutine != null) StopCoroutine(flipCoroutine);
            flipCoroutine = StartCoroutine(FlipRoutine(!isFlippedBack));
        }

        // Mengembalikan kartu ke sisi depan (rotasi 0 derajat, frontFace aktif, backFace mati)
        public void ResetFlip(bool instant = false)
        {
            if (flipCoroutine != null)
            {
                StopCoroutine(flipCoroutine);
                flipCoroutine = null;
            }

            isFlipping = false;
            isFlippedBack = false;
            if (cardContainer != null)
            {
                cardContainer.localRotation = Quaternion.identity;
                cardContainer.localScale = Vector3.one;
            }

            if (frontFace != null) frontFace.SetActive(true);
            if (backFace != null) backFace.SetActive(false);
        }

        // Coroutine animasi Flip 3D 180 derajat:
        // Tahap 1: Putar ke 90 derajat -> Tahap tengah: Tukar frontFace/backFace -> Tahap 2: Putar ke 180/0 derajat + membal
        private IEnumerator FlipRoutine(bool targetFlipped)
        {
            if (cardContainer == null) yield break;

            isFlipping = true; // Kunci klik HANYA untuk jeda durasi animasi

            float halfDur = flipDuration * 0.5f;
            float elapsed = 0f;

            float startY = isFlippedBack ? 180f : 0f;
            float midY = 90f;
            float endY = targetFlipped ? 180f : 0f;

            // Tahap 1: Putar dari rotasi saat ini ke 90 derajat (kartu sedikit terangkat & mengecil ke 0.92x)
            while (elapsed < halfDur)
            {
                // Pakai unscaledDeltaTime agar tetap mulus saat Time.timeScale = 0f
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / halfDur);
                float ease = t * t;
                float y = Mathf.Lerp(startY, midY, ease);
                cardContainer.localRotation = Quaternion.Euler(0f, y, 0f);

                float scale = Mathf.Lerp(1f, 0.92f, ease);
                cardContainer.localScale = new Vector3(scale, scale, 1f);

                yield return null;
            }

            // Ganti wajah kartu tepat di sudut 90 derajat (saat kartu tipis sejajar kamera, transisinya mulus tak terlihat)
            isFlippedBack = targetFlipped;
            if (frontFace != null) frontFace.SetActive(!isFlippedBack);
            if (backFace != null) backFace.SetActive(isFlippedBack);
            if (isFlippedBack && backSentenceJapanese != null && backSentenceJapanese.transform.parent is RectTransform sentRt)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(sentRt);
            }

            // Tahap 2: Lanjutkan dari 90 derajat ke endY dengan overshoot spring bounce saat mendarat
            elapsed = 0f;
            while (elapsed < halfDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / halfDur);
                float ease = 1f - (1f - t) * (1f - t);
                float y = Mathf.Lerp(midY, endY, ease);
                cardContainer.localRotation = Quaternion.Euler(0f, y, 0f);

                // Spring bounce: mengembang dari 0.92x -> membal empuk 1.05x -> mendarat di 1.0x
                float bounce = Mathf.Sin(t * Mathf.PI) * 0.08f;
                float baseScale = Mathf.Lerp(0.92f, 1f, ease);
                float currentScale = baseScale + bounce;
                cardContainer.localScale = new Vector3(currentScale, currentScale, 1f);

                yield return null;
            }

            // Pastikan posisi akhir pas tepat di endY & skala 1.0, lalu izinkan klik lagi
            cardContainer.localRotation = Quaternion.Euler(0f, endY, 0f);
            cardContainer.localScale = Vector3.one;
            flipCoroutine = null;
            isFlipping = false; // Langsung bisa diklik lagi tanpa jeda!
        }
    }
}
