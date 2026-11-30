// Mengimpor namespace dasar C# (System)
using System;
// Mengimpor TextMeshPro untuk mengubah warna teks pada tombol sub-tab Kana
using TMPro;
// Mengimpor tipe inti Unity (MonoBehaviour, GameObject, Color, Mathf)
using UnityEngine;
// Mengimpor komponen UI Unity (Button, Image)
using UnityEngine.UI;

namespace Utsuru.DictionaryUI
{
    /// <summary>
    /// Mengelola tampilan interaktif Tabel Huruf Hiragana & Katakana:
    /// - Lembar 1 (Hal 1-2): Gojūon (46 Karakter Dasar) - Hiragana Kiri, Katakana Kanan
    /// - Lembar 2 (Hal 3-4): Dakuon & Handakuon (25 Karakter Bunyi Sengau)
    /// - Lembar 3 (Hal 5-6): Yōon (Kombinasi Karakter Kecil Kya, Shu, Cho, dll)
    /// </summary>
    public class DictionaryKanaSpreadUI : MonoBehaviour
    {
        [Header("Referensi Root Per Lembar (Opsional)")]
        // Wadah induk tiap lembar tabel Kana (opsional, jika dipakai di Hierarchy)
        [SerializeField] private GameObject gojuonSpreadRoot;
        [SerializeField] private GameObject dakuonSpreadRoot;
        [SerializeField] private GameObject yoonSpreadRoot;

        [Header("Konten Halaman Kiri & Kanan Per Lembar")]
        // Halaman kiri (Hiragana) dan kanan (Katakana) untuk masing-masing dari 3 kategori
        [SerializeField] private GameObject gojuonLeft;
        [SerializeField] private GameObject gojuonRight;
        [SerializeField] private GameObject dakuonLeft;
        [SerializeField] private GameObject dakuonRight;
        [SerializeField] private GameObject yoonLeft;
        [SerializeField] private GameObject yoonRight;

        [Header("Tombol Sub-Kategori")]
        // Array Button[] dipakai karena tombol sub-kategori bisa muncul di lebih dari satu halaman/lembar
        [SerializeField] private Button[] tabGojuonButtons;
        [SerializeField] private Button[] tabDakuonButtons;
        [SerializeField] private Button[] tabYoonButtons;
        // Gambar latar belakang tombol sub-kategori untuk diganti warnanya saat aktif/non-aktif
        [SerializeField] private Image[] tabGojuonBackgrounds;
        [SerializeField] private Image[] tabDakuonBackgrounds;
        [SerializeField] private Image[] tabYoonBackgrounds;

        [Header("Warna Highlight Tab")]
        // Warna latar & teks untuk sub-tab yang sedang dipilih vs yang tidak dipilih
        [SerializeField] private Color tabActiveColor = new Color(0.38f, 0.32f, 0.65f, 1f); // Deep Royal Purple
        [SerializeField] private Color tabInactiveColor = new Color(0.92f, 0.90f, 0.96f, 0.85f);
        [SerializeField] private Color textActiveColor = Color.white;
        [SerializeField] private Color textInactiveColor = new Color(0.35f, 0.30f, 0.48f, 1f);

        [Header("Referensi Parent Controller")]
        // Referensi ke DictionaryBookSpreadUI agar perpindahan spread Kana sinkron dengan nomor halaman & panah navigasi
        [SerializeField] private DictionaryBookSpreadUI bookSpread;

        // Indeks lembar Kana yang sedang aktif (0 = Gojuon, 1 = Dakuon, 2 = Yoon)
        private int currentSpread = 0;

        // Dipanggil sekali saat objek diinisialisasi
        private void Awake()
        {
            // Jika lupa di-assign di Inspector, cari DictionaryBookSpreadUI di GameObject induknya
            if (bookSpread == null)
                bookSpread = GetComponentInParent<DictionaryBookSpreadUI>();

            // Daftarkan listener klik untuk ketiga grup tombol sub-kategori menggunakan 1 helper method
            RegisterTabClicks(tabGojuonButtons, 0);
            RegisterTabClicks(tabDakuonButtons, 1);
            RegisterTabClicks(tabYoonButtons, 2);
        }

        // Helper untuk memasang event onClick ke seluruh tombol dalam satu array agar mengarah ke targetSpread tertentu
        private void RegisterTabClicks(Button[] buttons, int targetSpread)
        {
            // Pengaman jika array tombol kosong
            if (buttons == null) return;
            foreach (var btn in buttons)
            {
                if (btn != null)
                {
                    btn.onClick.AddListener(() =>
                    {
                        // Lapor ke bookSpread dulu supaya currentSpreadIndex, nomor halaman (1-2/3-4/5-6), dan tombol panah ikut sinkron
                        if (bookSpread != null) bookSpread.SetKanaSpread(targetSpread);
                        // Cadangan jika script ini dijalankan terpisah tanpa bookSpread
                        else SetSpread(targetSpread);
                    });
                }
            }
        }

        // Mengganti lembar Kana yang aktif berdasarkan indeks 0 (Gojuon), 1 (Dakuon), atau 2 (Yoon)
        public void SetSpread(int spreadIndex)
        {
            // Jepit indeks agar selalu berada di rentang valid 0..2
            currentSpread = Mathf.Clamp(spreadIndex, 0, 2);

            // Tentukan lembar mana yang harus aktif
            bool isGojuon = (currentSpread == 0);
            bool isDakuon = (currentSpread == 1);
            bool isYoon = (currentSpread == 2);

            // Nyalakan root lembar yang dipilih dan matikan dua lainnya
            if (gojuonSpreadRoot != null) gojuonSpreadRoot.SetActive(isGojuon);
            if (dakuonSpreadRoot != null) dakuonSpreadRoot.SetActive(isDakuon);
            if (yoonSpreadRoot != null) yoonSpreadRoot.SetActive(isYoon);

            // Nyalakan konten halaman kiri (Hiragana) & kanan (Katakana) untuk lembar yang terpilih
            if (gojuonLeft != null) gojuonLeft.SetActive(isGojuon);
            if (gojuonRight != null) gojuonRight.SetActive(isGojuon);
            if (dakuonLeft != null) dakuonLeft.SetActive(isDakuon);
            if (dakuonRight != null) dakuonRight.SetActive(isDakuon);
            if (yoonLeft != null) yoonLeft.SetActive(isYoon);
            if (yoonRight != null) yoonRight.SetActive(isYoon);

            // Perbarui warna latar dan teks pada seluruh tombol sub-tab
            UpdateTabHighlights();
        }

        // Memperbarui warna aktif/non-aktif untuk ketiga grup sub-tab
        private void UpdateTabHighlights()
        {
            SetGroupVisual(tabGojuonBackgrounds, tabGojuonButtons, currentSpread == 0);
            SetGroupVisual(tabDakuonBackgrounds, tabDakuonButtons, currentSpread == 1);
            SetGroupVisual(tabYoonBackgrounds, tabYoonButtons, currentSpread == 2);
        }

        // Mengatur warna background Image dan warna TextMeshProUGUI untuk satu grup sub-tab
        private void SetGroupVisual(Image[] imgs, Button[] btns, bool isActive)
        {
            if (imgs != null)
            {
                foreach (var img in imgs)
                {
                    if (img != null) img.color = isActive ? tabActiveColor : tabInactiveColor;
                }
            }
            if (btns != null)
            {
                foreach (var btn in btns)
                {
                    if (btn != null)
                    {
                        var tmp = btn.GetComponentInChildren<TextMeshProUGUI>();
                        if (tmp != null) tmp.color = isActive ? textActiveColor : textInactiveColor;
                    }
                }
            }
        }
    }
}
