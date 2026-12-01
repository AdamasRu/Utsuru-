// Mengimpor Action untuk menerima callback fungsi opsional (seperti beforeReveal).
using System;
// Mengimpor IEnumerator untuk menjalankan animasi perpindahan panel bertahap lewat Coroutine.
using System.Collections;
// Mengimpor IList untuk menerima daftar array/List GameObject panel dengan fleksibel.
using System.Collections.Generic;
// Mengimpor tipe inti Unity (MonoBehaviour, GameObject, Vector2, Vector3, Time, Mathf).
using UnityEngine;
// Mengimpor sistem deteksi pointer UI (hover & tekan mouse) untuk tombol.
using UnityEngine.EventSystems;
// Mengimpor komponen UI (Button, Image, CanvasGroup, RectTransform).
using UnityEngine.UI;

namespace Utsuru.UI
{
    /// <summary>
    /// Kelas pembantu statis (tidak perlu ditempel ke GameObject) untuk menganimasikan perpindahan panel UI
    /// secara halus (fade + geser tipis + scale settle) serta menempelkan efek animasi hover/klik tombol.
    /// </summary>
    public static class UIPanelAnimator
    {
        // 'const' = durasi & jarak animasi standar yang tetap.
        private const float DefaultFadeOutDuration = 0.12f; // Lama panel lama memudar keluar (detik).
        private const float DefaultFadeInDuration = 0.22f;  // Lama panel baru muncul masuk (detik).
        private const float SlideDistance = 28f;            // Jarak geser horizontal lembut (piksel).

        /// <summary>
        /// Mengangkat gambar "Background" bersama ke root Canvas (urutan index 0 / paling belakang)
        /// lalu mematikan child "Background" di tiap panel agar saat panel bergantian (fade out -> fade in),
        /// background pemandangan di belakangnya TIDAK ikut berkedip atau menghilang.
        /// </summary>
        public static void EnsureSharedBackground(Canvas canvas, IList<GameObject> panels)
        {
            if (canvas == null || panels == null || panels.Count == 0) return;

            Transform existingShared = canvas.transform.Find("SharedBackground");
            Image templateImage = null;
            RectTransform templateRt = null;

            // Cari sprite "Background" dari salah satu panel sebagai contoh acuan.
            for (int i = 0; i < panels.Count; i++)
            {
                GameObject p = panels[i];
                if (p == null) continue;
                Transform bg = p.transform.Find("Background");
                if (bg == null) continue;

                if (templateImage == null)
                {
                    Image img = bg.GetComponent<Image>();
                    RectTransform rt = bg.GetComponent<RectTransform>();
                    if (img != null && img.sprite != null && rt != null)
                    {
                        templateImage = img;
                        templateRt = rt;
                    }
                }
            }

            // Jika SharedBackground belum ada di Canvas root, buat dan salin persis ukuran & sprite dari contoh acuan tadi.
            if (existingShared == null && templateImage != null)
            {
                GameObject sharedGo = new GameObject("SharedBackground", typeof(RectTransform), typeof(Image));
                sharedGo.transform.SetParent(canvas.transform, false);
                sharedGo.transform.SetSiblingIndex(0); // Taruh di paling belakang agar tidak menutupi panel apa pun.

                RectTransform sharedRt = sharedGo.GetComponent<RectTransform>();
                sharedRt.anchorMin = templateRt.anchorMin;
                sharedRt.anchorMax = templateRt.anchorMax;
                sharedRt.pivot = templateRt.pivot;
                sharedRt.anchoredPosition = templateRt.anchoredPosition;
                sharedRt.sizeDelta = templateRt.sizeDelta;
                sharedRt.localScale = templateRt.localScale;
                sharedRt.localRotation = templateRt.localRotation;

                Image sharedImg = sharedGo.GetComponent<Image>();
                sharedImg.sprite = templateImage.sprite;
                sharedImg.color = templateImage.color;
                sharedImg.type = templateImage.type;
                sharedImg.preserveAspect = templateImage.preserveAspect;
                sharedImg.raycastTarget = false; // Background tidak boleh memblokir klik tombol di depannya.
            }
            else if (existingShared != null)
            {
                existingShared.SetSiblingIndex(0);
            }

            // Setelah SharedBackground aman di belakang, nonaktifkan Background duplikat pada masing-masing panel.
            if (existingShared != null || templateImage != null)
            {
                for (int i = 0; i < panels.Count; i++)
                {
                    GameObject p = panels[i];
                    if (p == null) continue;
                    Transform bg = p.transform.Find("Background");
                    if (bg != null)
                    {
                        bg.gameObject.SetActive(false);
                    }

                    // UI Panel bawaan Unity memiliki Image putih semi-transparan (alpha ~0.392)
                    // yang dulu tertutup child "Background"; matikan Image tersebut agar tidak memutihkan SharedBackground saat fade.
                    Image rootPanelImg = p.GetComponent<Image>();
                    if (rootPanelImg != null)
                    {
                        rootPanelImg.enabled = false;
                    }
                }
            }
        }

        /// <summary>
        /// Memastikan GameObject panel memiliki komponen CanvasGroup (jika belum punya, tambahkan otomatis).
        /// CanvasGroup dipakai untuk mengubah transparansi (alpha) seluruh isi panel sekaligus dalam 1 properti.
        /// </summary>
        public static CanvasGroup EnsureCanvasGroup(GameObject panel)
        {
            if (panel == null) return null;
            CanvasGroup cg = panel.GetComponent<CanvasGroup>();
            if (cg == null)
            {
                cg = panel.AddComponent<CanvasGroup>();
            }
            return cg;
        }

        /// <summary>
        /// Mengembalikan CanvasGroup dan posisi/skala RectTransform panel ke kondisi normal bersih.
        /// Selalu membiarkan interactable = true agar warna tombol tidak sempat berkedip pudar (DisabledColor).
        /// </summary>
        public static void ResetPanelVisuals(GameObject panel, float alpha = 1f)
        {
            if (panel == null) return;
            CanvasGroup cg = EnsureCanvasGroup(panel);
            cg.alpha = alpha;
            cg.interactable = true;
            cg.blocksRaycasts = alpha > 0.5f;

            RectTransform rt = panel.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.localScale = Vector3.one;
                rt.anchoredPosition = Vector2.zero;
            }
        }

        /// <summary>
        /// Coroutine untuk berpindah secara halus dari fromPanel menuju toPanel,
        /// sambil menutup panel lain di allPanels dan memanggil aksi beforeReveal tepat sebelum panel baru muncul.
        /// </summary>
        public static IEnumerator SwitchPanelRoutine(
            GameObject fromPanel,
            GameObject toPanel,
            IList<GameObject> allPanels,
            int slideDirection = 1,
            Action<GameObject> beforeReveal = null)
        {
            // Sembunyikan panel lain yang tidak terlibat langsung dalam transisi ini.
            if (allPanels != null)
            {
                for (int i = 0; i < allPanels.Count; i++)
                {
                    GameObject p = allPanels[i];
                    if (p != null && p != fromPanel && p != toPanel && p.activeSelf)
                    {
                        ResetPanelVisuals(p, 1f);
                        p.SetActive(false);
                    }
                }
            }

            // 1. Keluarkan panel lama (fade out + geser setengah jarak).
            // Jangan ubah interactable = false agar tombol tetap cerah, cukup matikan blocksRaycasts agar tidak bisa diklik lagi.
            if (fromPanel != null && fromPanel != toPanel && fromPanel.activeSelf)
            {
                CanvasGroup fromCg = EnsureCanvasGroup(fromPanel);
                RectTransform fromRt = fromPanel.GetComponent<RectTransform>();
                fromCg.interactable = true;
                fromCg.blocksRaycasts = false;

                float startAlpha = fromCg.alpha;
                Vector2 startPos = fromRt != null ? fromRt.anchoredPosition : Vector2.zero;
                Vector2 endPos = new Vector2(-SlideDistance * 0.5f * slideDirection, 0f);

                float elapsed = 0f;
                while (elapsed < DefaultFadeOutDuration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / DefaultFadeOutDuration);
                    float eased = t * t; // Kurva percepatan (EaseInQuad) saat keluar.
                    fromCg.alpha = Mathf.Lerp(startAlpha, 0f, eased);
                    if (fromRt != null)
                    {
                        fromRt.anchoredPosition = Vector2.Lerp(startPos, endPos, eased);
                    }
                    yield return null;
                }

                ResetPanelVisuals(fromPanel, 1f);
                fromPanel.SetActive(false);
            }

            if (toPanel == null) yield break;

            // 2. Siapkan panel tujuan sebelum muncul ke layar.
            toPanel.SetActive(true);
            // Tanda "?." (null-conditional): hanya panggil beforeReveal jika caller memberi fungsi callback-nya.
            beforeReveal?.Invoke(toPanel);

            CanvasGroup toCg = EnsureCanvasGroup(toPanel);
            RectTransform toRt = toPanel.GetComponent<RectTransform>();

            toCg.alpha = 0f;
            toCg.interactable = true;
            toCg.blocksRaycasts = true;

            Vector2 enterStartPos = new Vector2(SlideDistance * slideDirection, 0f);
            Vector3 enterStartScale = new Vector3(0.985f, 0.985f, 1f);
            if (toRt != null)
            {
                toRt.anchoredPosition = enterStartPos;
                toRt.localScale = enterStartScale;
            }

            // 3. Masukkan panel baru (fade in + geser ke titik 0 + zoom halus ke skala 1.0).
            float inElapsed = 0f;
            while (inElapsed < DefaultFadeInDuration)
            {
                inElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(inElapsed / DefaultFadeInDuration);
                float eased = 1f - Mathf.Pow(1f - t, 3f); // EaseOutCubic: cepat masuk lalu mendarat sangat lembut.

                toCg.alpha = eased;
                if (toRt != null)
                {
                    toRt.anchoredPosition = Vector2.Lerp(enterStartPos, Vector2.zero, eased);
                    toRt.localScale = Vector3.Lerp(enterStartScale, Vector3.one, eased);
                }
                yield return null;
            }

            ResetPanelVisuals(toPanel, 1f);
        }

        /// <summary>
        /// Coroutine animasi masuk lembut (fade in + scale) tanpa perlu mengeluarkan panel lain terlebih dahulu.
        /// </summary>
        public static IEnumerator PlayPanelEntranceRoutine(GameObject panel, float duration = 0.30f)
        {
            if (panel == null) yield break;

            panel.SetActive(true);
            CanvasGroup cg = EnsureCanvasGroup(panel);
            RectTransform rt = panel.GetComponent<RectTransform>();

            cg.alpha = 0f;
            cg.interactable = true;
            cg.blocksRaycasts = true;

            Vector3 startScale = new Vector3(0.98f, 0.98f, 1f);
            if (rt != null)
            {
                rt.anchoredPosition = Vector2.zero;
                rt.localScale = startScale;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - Mathf.Pow(1f - t, 3f); // EaseOutCubic

                cg.alpha = eased;
                if (rt != null)
                {
                    rt.localScale = Vector3.Lerp(startScale, Vector3.one, eased);
                }
                yield return null;
            }

            ResetPanelVisuals(panel, 1f);
        }

        /// <summary>
        /// Coroutine animasi keluar singkat (fade out + mengecil tipis) sebelum menonaktifkan panel (mis. saat menutup Pause Menu).
        /// </summary>
        public static IEnumerator PlayPanelExitRoutine(GameObject panel, float duration = 0.16f)
        {
            if (panel == null || !panel.activeSelf) yield break;

            CanvasGroup cg = EnsureCanvasGroup(panel);
            RectTransform rt = panel.GetComponent<RectTransform>();
            cg.interactable = true;
            cg.blocksRaycasts = false;

            float startAlpha = cg.alpha;
            Vector3 startScale = rt != null ? rt.localScale : Vector3.one;
            Vector3 endScale = new Vector3(0.975f, 0.975f, 1f);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = t * t; // EaseInQuad
                cg.alpha = Mathf.Lerp(startAlpha, 0f, eased);
                if (rt != null)
                {
                    rt.localScale = Vector3.Lerp(startScale, endScale, eased);
                }
                yield return null;
            }

            ResetPanelVisuals(panel, 1f);
            panel.SetActive(false);
        }

        /// <summary>
        /// Memasang komponen UIButtonFeedback secara otomatis ke semua tombol (termasuk yang nonaktif) di dalam objek root.
        /// </summary>
        public static void AttachButtonFeedbackInChildren(GameObject root)
        {
            if (root == null) return;
            Button[] buttons = root.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button btn = buttons[i];
                if (btn == null) continue;
                // Hanya tambahkan jika tombol tersebut belum punya komponen UIButtonFeedback.
                if (btn.GetComponent<UIButtonFeedback>() == null)
                {
                    btn.gameObject.AddComponent<UIButtonFeedback>();
                }
            }
        }
    }

    /// <summary>
    /// Memberikan efek responsif saat tombol disorot mouse (membesar halus) dan ditekan (mengecil singkat / squish).
    /// </summary>
    // Mencegah komponen ini terpasang dua kali pada tombol yang sama.
    [DisallowMultipleComponent]
    // Mengimplementasikan 4 interface EventSystem Unity untuk menerima sinyal pointer masuk, keluar, tekan, dan lepas.
    public class UIButtonFeedback : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private float hoverScale = 1.045f; // Skala saat kursor berada di atas tombol (+4.5%).
        [SerializeField] private float pressScale = 0.955f; // Skala saat tombol sedang ditahan klik (-4.5%).
        [SerializeField] private float speed = 16f;         // Kecepatan respons animasi skala.

        private Button button;
        private Vector3 baseScale;  // Skala asli tombol di Inspector sebelum disentuh kode.
        private bool isHovered;     // True saat kursor berada di atas tombol.
        private bool isPressed;     // True saat klik kiri sedang ditahan di tombol.
        private bool baseCaptured;  // Penanda baseScale sudah tersimpan aman sekali di awal.

        private void Awake()
        {
            CaptureBaseScale();
            button = GetComponent<Button>();
        }

        private void OnEnable()
        {
            // Setiap kali panel/tombol dibuka ulang, reset status hover/tekan dan kembalikan ukuran ke skala awal.
            CaptureBaseScale();
            isHovered = false;
            isPressed = false;
            transform.localScale = baseScale;
        }

        private void OnDisable()
        {
            isHovered = false;
            isPressed = false;
            if (baseCaptured)
            {
                transform.localScale = baseScale;
            }
        }

        // Mencatat ukuran asli tombol sekali saja agar tidak tertimpa ukuran animasi.
        private void CaptureBaseScale()
        {
            if (!baseCaptured)
            {
                baseScale = transform.localScale;
                if (baseScale.sqrMagnitude < 0.001f) baseScale = Vector3.one;
                baseCaptured = true;
            }
        }

        private void Update()
        {
            // Tentukan faktor ukuran target: jika sedang ditekan -> pressScale; jika disorot -> hoverScale; selain itu -> normal (1f).
            float targetMul = 1f;
            bool canInteract = button == null || button.IsInteractable();
            if (canInteract)
            {
                if (isPressed) targetMul = pressScale;
                else if (isHovered) targetMul = hoverScale;
            }

            Vector3 target = baseScale * targetMul;
            // Jika skala sekarang belum tepat di target, kejar secara halus menggunakan rumus peluruhan eksponensial (frame-rate independent).
            if ((transform.localScale - target).sqrMagnitude > 0.00001f)
            {
                float t = 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);
                transform.localScale = Vector3.Lerp(transform.localScale, target, t);
            }
            else if (transform.localScale != target)
            {
                // Setelah sangat dekat, kunci langsung tepat ke target agar tidak terus berhitung tanpa batas.
                transform.localScale = target;
            }
        }

        // Keempat method callback interface pointer Unity yang otomatis dipicu oleh EventSystem:
        public void OnPointerEnter(PointerEventData eventData) => isHovered = true;
        public void OnPointerExit(PointerEventData eventData) { isHovered = false; isPressed = false; }
        public void OnPointerDown(PointerEventData eventData) => isPressed = true;
        public void OnPointerUp(PointerEventData eventData) => isPressed = false;
    }
}
