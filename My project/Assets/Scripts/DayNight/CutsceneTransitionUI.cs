// Mengimpor Action untuk menerima callback fungsi dari DayNightManager (saat layar tertutup hitam penuh).
using System;
// Mengimpor IEnumerator untuk menjalankan animasi fade hitam bertahap (Coroutine).
using System.Collections;
// Mengimpor tipe inti Unity (MonoBehaviour, CanvasGroup, Time, Mathf).
using UnityEngine;
// Mengimpor komponen UI Unity.
using UnityEngine.UI;
// Mengimpor TextMeshPro untuk menampilkan teks pengantar siang/malam di layar hitam.
using TMPro;

/// <summary>
/// Pengendali layar hitam transisi (cutscene fade) setiap kali waktu berganti antara Siang dan Malam.
/// Berjalan bertahap: Layar menghitam perlahan -> jalankan callback pergantian lampu/skybox/NPC -> tahan sebentar -> buka layar lagi.
/// </summary>
public class CutsceneTransitionUI : MonoBehaviour
{
    [Header("UI Components")]
    [SerializeField] private CanvasGroup canvasGroup;   // Pengatur transparansi (alpha 0..1) seluruh panel hitam & teksnya.
    [SerializeField] private TMP_Text transitionText;   // Label teks tengah (mis. "Malam Tiba..."). Kosongkan jika tidak pakai teks.

    [Header("Text Settings")]
    [Tooltip("Teks yang tampil saat transisi dari Siang ke Malam")]
    [SerializeField] private string toNightText = "Malam Tiba...";      // Teks saat masuk malam.

    [Tooltip("Teks yang tampil saat transisi dari Malam ke Siang")]
    [SerializeField] private string toDayText = "Pagi Telah Tiba!";     // Teks saat masuk siang.

    [Header("Timing Settings")]
    [Tooltip("Kecepatan layar menghitam dan membuka (detik)")]
    [SerializeField] private float fadeDuration = 0.8f;                 // Durasi animasi memudar gelap dan membuka terang.

    [Tooltip("Lama layar tertutup penuh sebelum membuka kembali (detik)")]
    [SerializeField] private float holdDuration = 1.0f;                 // Jeda waktu saat layar hitam penuh agar suasana terasa mulus.

    private void Awake()
    {
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();

        // Pastikan tirai transisi tidak menutupi layar dan tidak memblokir klik saat game baru dimulai.
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false;
        }
    }

    /// <summary>
    /// Coroutine animasi cutscene transisi siang-malam.
    /// Dipanggil oleh DayNightManager sambil menitipkan 'onScreenCovered' untuk dieksekusi di balik layar saat gelap 100%.
    /// </summary>
    public IEnumerator PlayTransitionRoutine(bool targetIsNight, Action onScreenCovered)
    {
        // Pastikan GameObject panel aktif supaya visual fade & teksnya bisa ter-render di layar.
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();

        // 1. Atur tulisan teks sesuai tujuan waktu (Malam atau Siang).
        if (transitionText != null)
        {
            transitionText.text = targetIsNight ? toNightText : toDayText;
            if (!transitionText.gameObject.activeSelf)
                transitionText.gameObject.SetActive(true);
        }

        // Kunci klik mouse sementara selama layar transisi berlangsung.
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = true;
        }

        // 2. FADE IN: Gelapkan layar secara perlahan (alpha 0 -> 1).
        float timer = 0f;
        while (timer < fadeDuration)
        {
            timer += Time.deltaTime;
            if (canvasGroup != null)
                canvasGroup.alpha = fadeDuration > 0f ? Mathf.Clamp01(timer / fadeDuration) : 1f;
            yield return null; // Tunggu 1 frame sebelum lanjut ke iterasi berikutnya.
        }

        if (canvasGroup != null)
            canvasGroup.alpha = 1f;

        // 3. TITIK PUNCAK (Layar tertutup hitam 100%):
        // Eksekusi aksi pergantian lampu, skybox, BGM, dan kocok ulang NPC di balik layar agar pemain tidak melihat perubahan mendadak!
        onScreenCovered?.Invoke();

        // 4. HOLD: Tahan layar gelap selama holdDuration detik.
        yield return new WaitForSeconds(holdDuration);

        // 5. FADE OUT: Buka kembali layar secara perlahan (alpha 1 -> 0).
        timer = 0f;
        while (timer < fadeDuration)
        {
            timer += Time.deltaTime;
            if (canvasGroup != null)
                canvasGroup.alpha = fadeDuration > 0f ? 1f - Mathf.Clamp01(timer / fadeDuration) : 0f;
            yield return null;
        }

        // Bersihkan status panel dan nonaktifkan GameObject setelah transisi beres.
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false;
        }

        gameObject.SetActive(false);
    }
}
