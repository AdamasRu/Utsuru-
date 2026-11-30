// Mengimpor IEnumerator untuk animasi smooth scroll berbasis Coroutine
using System.Collections;
// Mengimpor TextMeshPro
using TMPro;
// Mengimpor tipe inti Unity (MonoBehaviour, RectTransform, Vector2, Time, Mathf)
using UnityEngine;
// Mengimpor komponen UI Unity (ScrollRect, Button, Image)
using UnityEngine.UI;

namespace Utsuru.DictionaryUI
{
    /// <summary>
    /// Mengelola tampilan Tab Module (Course):
    /// - Halaman Kiri: Daftar Isi (Table of Contents / TOC) 8 Bab
    /// - Halaman Kanan: Scrollable Reader (ScrollRect) yang memuat modul per bab
    /// - Fitur Jump-to-Section (mirip tag <a> di HTML)
    /// </summary>
    public class DictionaryModuleSpreadUI : MonoBehaviour
    {
        [Header("Komponen Navigasi Kanan (Scroll View)")]
        // Komponen ScrollRect yang menampung jendela baca (viewport) di halaman kanan
        [SerializeField] private ScrollRect rightScrollRect;
        // Wadah konten panjang yang digeser naik-turun saat di-scroll
        [SerializeField] private RectTransform scrollContent;
        // Daftar RectTransform awal masing-masing bab di dalam scrollContent (urutan cocok dengan tocButtons)
        [SerializeField] private RectTransform[] chapterSections;

        [Header("Tombol Daftar Isi Kiri (TOC Buttons)")]
        // Tombol-tombol bab pada Daftar Isi di halaman kiri
        [SerializeField] private Button[] tocButtons;
        // Background tiap tombol TOC untuk disorot warnanya saat bab dipilih
        [SerializeField] private Image[] tocButtonBackgrounds;

        [Header("Pengaturan Warna Sorotan TOC")]
        // Warna latar belakang tombol TOC yang sedang aktif vs normal
        [SerializeField] private Color tocSelectedColor = new Color(0.92f, 0.88f, 1f, 1f); // Soft purple highlight
        [SerializeField] private Color tocNormalColor = new Color(1f, 1f, 1f, 0.82f);

        [Header("Pengaturan Animasi Scroll")]
        // Durasi luncuran animasi saat melompat ke bab target (detik)
        [SerializeField] private float smoothScrollDuration = 0.25f;

        // Menyimpan coroutine scroll yang sedang berjalan agar bisa dihentikan jika pemain klik bab lain
        private Coroutine scrollCoroutine;
        // Menyimpan indeks bab terakhir yang dipilih (dipakai lagi saat OnEnable)
        private int currentChapterIndex = 0;

        // Dipanggil sekali saat objek diinisialisasi
        private void Awake()
        {
            if (tocButtons != null)
            {
                for (int i = 0; i < tocButtons.Length; i++)
                {
                    // WAJIB salin i ke variabel lokal idx di dalam loop!
                    // Jika langsung memakai i di lambda, semua tombol akan nyangkut ke nilai i terakhir setelah loop selesai.
                    int idx = i;
                    if (tocButtons[i] != null)
                    {
                        tocButtons[i].onClick.AddListener(() => JumpToChapter(idx));
                    }
                }
            }
        }

        // Dipanggil setiap kali tab Module diaktifkan -> pastikan tombol TOC yang tersorot sesuai bab aktif terakhir
        private void OnEnable()
        {
            HighlightTOC(currentChapterIndex);
        }

        // Melompatkan area baca di halaman kanan tepat ke bab ke-chapterIndex
        public void JumpToChapter(int chapterIndex)
        {
            // Validasi indeks bab serta pastikan ScrollRect dan scrollContent sudah terpasang
            if (chapterSections == null || chapterIndex < 0 || chapterIndex >= chapterSections.Length) return;
            if (rightScrollRect == null || scrollContent == null) return;

            // Catat indeks aktif lalu perbarui sorotan tombol Daftar Isi di halaman kiri
            currentChapterIndex = chapterIndex;
            HighlightTOC(chapterIndex);

            // Ambil RectTransform bab target; keluar jika slotnya kosong
            RectTransform target = chapterSections[chapterIndex];
            if (target == null) return;

            // Target position Y relatif terhadap scrollContent
            // Diberi tanda minus (-) karena bab di bawah punya localPosition.y negatif, sehingga scrollContent harus didorong ke atas (Y positif)
            float targetY = -target.localPosition.y;

            // Hitung tinggi viewport dan batas maksimal scroll bawah agar tidak kelebihan ke ruang kosong
            float viewHeight = rightScrollRect.viewport != null ? rightScrollRect.viewport.rect.height : 780f;
            float maxY = Mathf.Max(0f, scrollContent.rect.height - viewHeight);
            // Jepit posisi target antara 0 (paling atas) hingga maxY (paling bawah)
            targetY = Mathf.Clamp(targetY, 0f, maxY);

            // Hentikan animasi scroll sebelumnya jika masih berjalan
            if (scrollCoroutine != null) StopCoroutine(scrollCoroutine);
            // Hanya jalankan Coroutine jika GameObject sedang aktif di Hierarchy (aturan Unity); jika tidak, set instan
            if (gameObject.activeInHierarchy)
            {
                scrollCoroutine = StartCoroutine(SmoothScrollRoutine(targetY));
            }
            else
            {
                scrollContent.anchoredPosition = new Vector2(scrollContent.anchoredPosition.x, targetY);
            }
        }

        // Coroutine untuk menggeser scrollContent.anchoredPosition.y secara mulus (Ease-Out Cubic)
        private IEnumerator SmoothScrollRoutine(float targetY)
        {
            float startY = scrollContent.anchoredPosition.y;
            float elapsed = 0f;

            while (elapsed < smoothScrollDuration)
            {
                // Memakai unscaledDeltaTime agar tetap berjalan saat Time.timeScale = 0f (Kamus terbuka)
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / smoothScrollDuration);
                // Kurva Ease-Out Cubic: cepat di awal, melambat halus di akhir
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                scrollContent.anchoredPosition = new Vector2(scrollContent.anchoredPosition.x, Mathf.Lerp(startY, targetY, ease));
                yield return null;
            }

            // Pastikan posisi akhir pas di targetY dan kosongkan pegangan coroutine
            scrollContent.anchoredPosition = new Vector2(scrollContent.anchoredPosition.x, targetY);
            scrollCoroutine = null;
        }

        // Menyorot background tombol TOC yang sesuai selectedIndex dan mengembalikan warna tombol lainnya ke normal
        private void HighlightTOC(int selectedIndex)
        {
            if (tocButtonBackgrounds == null) return;
            for (int i = 0; i < tocButtonBackgrounds.Length; i++)
            {
                if (tocButtonBackgrounds[i] != null)
                {
                    tocButtonBackgrounds[i].color = (i == selectedIndex) ? tocSelectedColor : tocNormalColor;
                }
            }
        }
    }
}
