// Mengimpor tipe inti Unity (MonoBehaviour, Sprite, Color).
using UnityEngine;
// Mengimpor komponen UI (Button, Image).
using UnityEngine.UI;
// Mengimpor TextMeshPro untuk merender teks Jepang & Romaji secara tajam.
using TMPro;

/// <summary>
/// Pengendali tampilan satu kartu tombol pilihan jawaban di dalam dialog NPC.
/// Menangani angka nomor pilihan (1, 2, ...), teks Jepang, teks Romaji, latar kartu, dan aksi saat tombol diklik.
/// </summary>
public class ChoiceButtonUI : MonoBehaviour
{
    [Header("Komponen UI")]
    public Button button;                   // Komponen Button Unity yang mendeteksi klik pemain.
    public Image backgroundImage;           // Gambar latar kartu pilihan.
    public Image numberBadgeBackground;     // Lingkaran/kotak latar untuk nomor pilihan.
    public TMP_Text numberBadgeText;        // Teks angka nomor ("1", "2", dst.).
    public TMP_Text japaneseText;           // Teks pilihan jawaban dalam bahasa Jepang.
    public TMP_Text romajiText;             // Teks cara baca Romaji di bawah teks Jepang.

    /// <summary>
    /// Mengisi seluruh isi visual dan fungsi klik tombol pilihan jawaban.
    /// Parameter opsional (= null) artinya caller boleh mengosongkan cardBg atau badgeColor saat memanggil Setup().
    /// </summary>
    public void Setup(int number, string jpText, string romaji, System.Action onClickAction, Sprite cardBg = null, Color? badgeColor = null)
    {
        // Ubah angka int menjadi string lalu tampilkan jika TMP_Text nomor tersedia.
        if (numberBadgeText != null)
            numberBadgeText.text = number.ToString();

        // Pasang teks Jepang dan teks Romaji ke masing-masing komponen label.
        if (japaneseText != null)
            japaneseText.text = jpText;

        if (romajiText != null)
            romajiText.text = romaji;

        // Hanya timpa sprite latar jika di prefab belum ada sprite sama sekali, supaya desain manual di prefab tetap terjaga.
        if (cardBg != null && backgroundImage != null && backgroundImage.sprite == null)
            backgroundImage.sprite = cardBg;

        // 'Color?' (Nullable<Color>) dapat bernilai null; '.HasValue' memeriksa apakah warna dikirim oleh pemanggil.
        if (badgeColor.HasValue && numberBadgeBackground != null && numberBadgeBackground.color == Color.white)
            numberBadgeBackground.color = badgeColor.Value;

        if (button != null)
        {
            // Bersihkan listener lama terlebih dulu agar saat tombol dipakai ulang tidak memicu klik ganda.
            button.onClick.RemoveAllListeners();
            // Daftarkan fungsi lambda '() => onClickAction?.Invoke()' (hanya dipanggil bila onClickAction tidak null).
            button.onClick.AddListener(() => onClickAction?.Invoke());
        }
    }
}
