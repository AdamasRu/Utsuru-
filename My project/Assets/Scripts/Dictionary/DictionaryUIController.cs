// Mengimpor IEnumerator untuk menjalankan animasi bertahap antar-frame (Coroutine)
using System.Collections;
// Mengimpor tipe inti Unity (MonoBehaviour, GameObject, Time, Mathf, Debug, dll.)
using UnityEngine;
// Mengimpor komponen UI Unity seperti Button dan Image
using UnityEngine.UI;
// Mengimpor sistem (CameraCaptureSystem, CameraModeController, PolaroidCardUI)
using Utsuru.Capture;

namespace Utsuru.DictionaryUI
{
    /// <summary>
    /// Controller utama buku Dictionary Rework (DPPL UI-05).
    /// Mengelola fading background (BG_dictionary.png), buka/tutup container buku (Book),
    /// serta 7 tab bookmark di atas buku (Album, Like, Favorite, Quiz, Hiragana, Module, Exit).
    /// Berada di GameObject Canvas/Dictionary yang selalu aktif mendengarkan input 'B' / Escape.
    /// </summary>
    // Mewarisi MonoBehaviour agar script bisa ditempel ke GameObject di Scene dan memakai Awake/Update/Coroutine
    public class DictionaryUIController : MonoBehaviour
    {
        // [Header] membuat judul pemisah di Inspector Unity; [SerializeField] memunculkan field private di Inspector
        [Header("Tampilan Utama (Yang Di-toggle)")]
        [Tooltip("Kontainer DictionaryView yang memuat Dimmer + BookContainer.")]
        // Wadah utama visual Kamus (Dimmer + Buku). Dimatikan saat tertutup, dinyalakan saat terbuka.
        // Catatan: Script ini TIDAK menempel di viewRoot, melainkan di induknya agar Update() tetap jalan saat buku tertutup.
        [SerializeField] private GameObject viewRoot;
        // Komponen pengontrol transparansi (alpha 0..1) seluruh UI kamus sekaligus saat animasi fade-in / fade-out
        [SerializeField] private CanvasGroup viewCanvasGroup;
        // Transform khusus UI (RectTransform) milik wadah buku untuk animasi skala zoom halus (0.94 -> 1.0)
        [SerializeField] private RectTransform bookContainerRt;

        [Header("Pengaturan Transisi")]
        // Lama animasi buka/tutup dalam detik (dipakai di FadeRoutine dengan Time.unscaledDeltaTime)
        [SerializeField] private float fadeDuration = 0.25f;
        // Tombol keyboard pemicu buka/tutup buku Kamus (bawaan: Tab)
        [SerializeField] private KeyCode toggleKey = KeyCode.Tab;

        [Header("Tab Bookmark Atas")]
        // Referensi 7 tombol tab mode buku + 1 tombol Exit di deretan bookmark atas
        [SerializeField] private Button tabAlbumButton;
        [SerializeField] private Button tabLikeButton;
        [SerializeField] private Button tabFavoriteButton;
        [SerializeField] private Button tabQuizButton;
        [SerializeField] private Button tabHiraganaButton;
        [SerializeField] private Button tabModuleButton;
        [SerializeField] private Button tabThemeButton;
        [SerializeField] private Button tabExitButton;

        [Header("Spread Buku (Isi 2 Halaman)")]
        // Referensi ke script router halaman buku kiri & kanan (DictionaryBookSpreadUI.cs)
        [SerializeField] private DictionaryBookSpreadUI bookSpread;
        // Referensi ke script pengatur sprite sampul buku berdasarkan tema aktif (DictionaryThemeApplier.cs)
        [SerializeField] private DictionaryThemeApplier themeApplier;

        // Read-only property (hanya bisa dibaca): bernilai true jika viewRoot terpasang DAN sedang aktif di Hierarchy.
        // Dipantau juga oleh DictionarySoundManager (Dev 4), StoreUIController (Dev 5), dan AchievementUIController (Dev 5).
        public bool IsOpen => viewRoot != null && viewRoot.activeSelf;

        // Menyimpan Time.timeScale sebelum Kamus dibuka agar bisa dikembalikan persis saat Kamus ditutup
        private float prevTimeScale = 1f;
        // Menyimpan pegangan Coroutine FadeRoutine yang sedang berjalan agar bisa dihentikan jika buka-tutup cepat
        private Coroutine transitionCoroutine;
        // Menyimpan mode tab yang sedang aktif saat ini (bawaan awal: Album)
        private DictionaryBookMode currentTab = DictionaryBookMode.Album;

        // Dipanggil Unity satu kali paling awal saat objek diinisialisasi
        private void Awake()
        {
            // Daftarkan listener tombol tab
            // Memakai lambda () => SelectTab(...) karena SelectTab butuh parameter DictionaryBookMode (tidak bisa langsung nama fungsi)
            // Cek != null mencegah NullReferenceException bila salah satu tombol belum di-drag di Inspector
            if (tabAlbumButton != null) tabAlbumButton.onClick.AddListener(() => SelectTab(DictionaryBookMode.Album));
            if (tabLikeButton != null) tabLikeButton.onClick.AddListener(() => SelectTab(DictionaryBookMode.Like));
            if (tabFavoriteButton != null) tabFavoriteButton.onClick.AddListener(() => SelectTab(DictionaryBookMode.Favorite));
            if (tabQuizButton != null) tabQuizButton.onClick.AddListener(() => SelectTab(DictionaryBookMode.Quiz));
            if (tabHiraganaButton != null) tabHiraganaButton.onClick.AddListener(() => SelectTab(DictionaryBookMode.Hiragana));
            if (tabModuleButton != null) tabModuleButton.onClick.AddListener(() => SelectTab(DictionaryBookMode.Module));
            if (tabThemeButton != null) tabThemeButton.onClick.AddListener(() => SelectTab(DictionaryBookMode.Theme));
            // Close() tidak punya parameter, sehingga nama method-nya bisa langsung dikirim ke AddListener
            if (tabExitButton != null) tabExitButton.onClick.AddListener(Close);

            // Default: tertutup saat awal mulai
            // Pastikan wadah visual mati dan transparansinya 0 sebelum pemain menekan tombol buka
            if (viewRoot != null) viewRoot.SetActive(false);
            if (viewCanvasGroup != null) viewCanvasGroup.alpha = 0f;
        }

        // Dipanggil Unity setiap frame (tetap berjalan meskipun Time.timeScale = 0f)
        private void Update()
        {
            // Penjaga: jika pemain sedang mengetik di dalam kolom input teks (TMP_InputField), jangan buka/tutup Kamus
            if (IsTypingInInputField())
                return;

            // Jika buku sedang terbuka, menekan tombol toggle (Tab/B) atau Esc akan menutup buku
            if (IsOpen)
            {
                if (IsTogglePressed() || IsEscapePressed())
                {
                    Close();
                }
            }
            // Jika buku sedang tertutup, cek apakah tombol toggle baru ditekan DAN kondisi scene aman (tidak ada modal lain)
            else if (IsTogglePressed() && CanOpenDictionary())
            {
                Open();
            }
        }

        // Memastikan tidak ada menu modal lain yang sedang aktif agar UI tidak saling menumpuk
        private bool CanOpenDictionary()
        {
            // Tolak jika menu Pause (Esc) sedang terbuka
            if (PauseMenuManager.Instance != null && PauseMenuManager.Instance.IsPaused)
                return false;

            // Tolak jika sedang berdialog dengan NPC atau dialog baru saja ditutup di frame ini
            if (DialogueManager.Instance != null &&
                (DialogueManager.Instance.IsDialogueActive || DialogueManager.Instance.WasClosedThisFrame))
                return false;

            // Tolak jika panel Achievements (Q) sedang terbuka
            if (Utsuru.Achievements.AchievementUIController.Instance != null &&
                Utsuru.Achievements.AchievementUIController.Instance.IsOpen)
                return false;

            // Tolak jika panel Theme Store (T) sedang terbuka
            if (Utsuru.Store.StoreUIController.Instance != null &&
                Utsuru.Store.StoreUIController.Instance.IsOpen)
                return false;

            // Tolak jika kartu Polaroid hasil jepretan kamera masih tampil di layar
            var polaroid = FindFirstObjectByType<PolaroidCardUI>();
            if (polaroid != null && polaroid.IsOpen)
                return false;

            // Semua aman -> Kamus boleh dibuka
            return true;
        }

        // Mengecek apakah fokus UI saat ini sedang berada di dalam TMP_InputField yang aktif diketik
        private bool IsTypingInInputField()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return false;
            var input = es.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>();
            return input != null && input.isFocused;
        }

        // Mendeteksi apakah tombol buka/tutup Kamus baru saja ditekan pada frame ini (mendukung New & Legacy Input)
        private bool IsTogglePressed()
        {
// Preprocessor directive: blok ini hanya di-compile jika paket New Input System aktif di proyek
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null)
            {
                // wasPressedThisFrame hanya bernilai true pada 1 frame saat tombol turun (setara GetKeyDown)
                if (toggleKey == KeyCode.Tab && kb.tabKey.wasPressedThisFrame) return true;
                if (toggleKey == KeyCode.B && kb.bKey.wasPressedThisFrame) return true;
            }
#endif
            // Cadangan Legacy Input Manager, dibungkus try-catch agar tidak crash jika proyek memakai New Input Only
            try
            {
                if (Input.GetKeyDown(toggleKey)) return true;
            }
            catch {}
            return false;
        }

        // Mendeteksi apakah tombol Escape baru saja ditekan pada frame ini (mendukung New & Legacy Input)
        private bool IsEscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
#endif
            try
            {
                if (Input.GetKeyDown(KeyCode.Escape)) return true;
            }
            catch {}
            return false;
        }

        // Method publik praktis untuk tombol UI (misal ikon buku di HUD) untuk buka/tutup bergantian
        public void Toggle()
        {
            if (IsOpen) Close();
            else if (CanOpenDictionary()) Open();
        }

        // Membuka buku Kamus; startingTab bersifat opsional (bawaannya langsung membuka tab Album)
        public void Open(DictionaryBookMode startingTab = DictionaryBookMode.Album)
        {
            // Jangan jalankan ulang jika buku sudah terbuka atau kondisi modal lain tidak memungkinkan
            if (IsOpen) return;
            if (!CanOpenDictionary()) return;

            // Jika themeApplier belum di-drag di Inspector, cari di objek ini atau di seluruh scene (termasuk objek non-aktif)
            if (themeApplier == null)
                themeApplier = GetComponent<DictionaryThemeApplier>() ?? FindFirstObjectByType<DictionaryThemeApplier>(FindObjectsInactive.Include);
            // Operator ?. memastikan ApplyCurrentTheme hanya dipanggil jika themeApplier tidak null
            themeApplier?.ApplyCurrentTheme();

            // Blok shutter kamera agar tidak memotret saat buka buku
            if (CameraCaptureSystem.Instance != null)
            {
                CameraCaptureSystem.Instance.InputBlocked = true;
            }

            // Simpan kecepatan waktu saat ini, lalu bekukan dunia game 3D selama membaca buku
            prevTimeScale = Time.timeScale;
            Time.timeScale = 0f;

            // Kunci kontrol jalan/kamera player & munculkan kursor mouse agar bisa klik tombol di buku
            var cameraMode = FindFirstObjectByType<CameraModeController>();
            if (cameraMode != null)
            {
                cameraMode.SetControlsLocked(true);
            }
            else
            {
                // Cadangan jika CameraModeController tidak ditemukan di scene
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            // Nyalakan kontainer buku (alpha masih 0, akan dimunculkan halus oleh FadeRoutine)
            if (viewRoot != null) viewRoot.SetActive(true);

            // Muat konten tab awal dan sorot tombol tab-nya
            SelectTab(startingTab);

            // Hentikan animasi buka/tutup lama (jika ada) agar tidak bertabrakan, lalu mulai fade-in
            if (transitionCoroutine != null) StopCoroutine(transitionCoroutine);
            transitionCoroutine = StartCoroutine(FadeRoutine(true));

            Debug.Log("[DictionaryUIController] Dictionary DIBUKA.");
        }

        // Menutup buku Kamus secara halus lalu mengembalikan kontrol game jika tidak ada modal lain
        public void Close()
        {
            // Jangan jalankan jika buku memang sudah tertutup
            if (!IsOpen) return;

            // Hentikan animasi lama lalu jalankan fade-out; callback () => { ... } baru dijalankan setelah animasi selesai
            if (transitionCoroutine != null) StopCoroutine(transitionCoroutine);
            transitionCoroutine = StartCoroutine(FadeRoutine(false, () =>
            {
                // Matikan GameObject viewRoot setelah alpha mencapai 0
                if (viewRoot != null) viewRoot.SetActive(false);

                // Cek apakah saat animasi tutup selesai ternyata ada modal lain terbuka (misal pindah dari Tab Theme ke Store)
                bool otherModalOpen =
                    (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) ||
                    (Utsuru.Store.StoreUIController.Instance != null && Utsuru.Store.StoreUIController.Instance.IsOpen) ||
                    (Utsuru.Achievements.AchievementUIController.Instance != null && Utsuru.Achievements.AchievementUIController.Instance.IsOpen);

                // Hanya kembalikan waktu, shutter, dan kunci kursor jika TIDAK ada modal lain yang sedang butuh pause/kursor
                if (!otherModalOpen)
                {
                    // Ternary operator: kembalikan ke prevTimeScale jika > 0, atau paksa 1f agar game tidak terjebak freeze
                    Time.timeScale = prevTimeScale > 0f ? prevTimeScale : 1f;

                    // Izinkan kembali shutter kamera untuk memotret
                    if (CameraCaptureSystem.Instance != null)
                    {
                        CameraCaptureSystem.Instance.InputBlocked = false;
                    }

                    // Kembalikan kontrol FirstPersonController dan sembunyikan/kunci kursor mouse
                    var cameraMode = FindFirstObjectByType<CameraModeController>();
                    if (cameraMode != null)
                    {
                        cameraMode.SetControlsLocked(false);
                    }
                    else
                    {
                        Cursor.lockState = CursorLockMode.Locked;
                        Cursor.visible = false;
                    }
                }

                Debug.Log("[DictionaryUIController] Dictionary DITUTUP.");
            }));
        }

        // Mengganti tab aktif buku dan memperbarui visual highlight tombol tab
        public void SelectTab(DictionaryBookMode tab)
        {
            // Catat tab aktif sekarang
            currentTab = tab;
            // Perintahkan DictionaryBookSpreadUI mengganti isi 2 halaman sesuai mode tab
            if (bookSpread != null)
            {
                bookSpread.SetMode(tab);
            }
            // Perbarui warna ke-7 tombol bookmark atas
            UpdateTabVisuals();
        }

        // Memperbarui status terang/redup seluruh 7 tombol tab bookmark
        private void UpdateTabVisuals()
        {
            // Highlight visual tab aktif: tab yang aktif sedikit menjorok ke bawah / full opacity
            SetTabHighlight(tabAlbumButton, currentTab == DictionaryBookMode.Album);
            SetTabHighlight(tabLikeButton, currentTab == DictionaryBookMode.Like);
            SetTabHighlight(tabFavoriteButton, currentTab == DictionaryBookMode.Favorite);
            SetTabHighlight(tabQuizButton, currentTab == DictionaryBookMode.Quiz);
            SetTabHighlight(tabHiraganaButton, currentTab == DictionaryBookMode.Hiragana);
            SetTabHighlight(tabModuleButton, currentTab == DictionaryBookMode.Module);
            SetTabHighlight(tabThemeButton, currentTab == DictionaryBookMode.Theme);
        }

        // Mengubah warna Image tombol: putih penuh jika aktif, sedikit redup/transparan jika tidak aktif
        private void SetTabHighlight(Button btn, bool isActive)
        {
            if (btn == null) return;
            var img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = isActive ? Color.white : new Color(0.85f, 0.85f, 0.85f, 0.88f);
            }
        }

        // Coroutine animasi fade alpha (viewCanvasGroup) + scale pop-in/out (bookContainerRt)
        // Memakai System.Action onComplete opsional untuk tugas bersih-bersih setelah animasi tuntas
        private IEnumerator FadeRoutine(bool fadeIn, System.Action onComplete = null)
        {
            // Penghitung waktu yang sudah berlalu (detik)
            float elapsed = 0f;
            // Ambil alpha sekarang sebagai titik awal agar mulus meski memotong animasi sebelumnya
            float startAlpha = viewCanvasGroup != null ? viewCanvasGroup.alpha : (fadeIn ? 0f : 1f);
            float targetAlpha = fadeIn ? 1f : 0f;

            // Tentukan skala awal dan akhir buku (0.94 -> 1.0 saat buka; 1.0 -> 0.94 saat tutup)
            Vector3 startScale = fadeIn ? Vector3.one * 0.94f : Vector3.one;
            Vector3 targetScale = fadeIn ? Vector3.one : Vector3.one * 0.94f;

            while (elapsed < fadeDuration)
            {
                // WAJIB memakai unscaledDeltaTime karena Time.timeScale = 0f saat Kamus buka!
                elapsed += Time.unscaledDeltaTime;
                // Normalisasi progres waktu menjadi rentang 0.0 s.d. 1.0
                float t = Mathf.Clamp01(elapsed / fadeDuration);
                // Ease out cubic
                // Kurva melengkung: bergerak cepat di awal lalu melambat mulus di akhir
                float ease = 1f - Mathf.Pow(1f - t, 3f);

                // Geser nilai alpha dan skala secara bertahap (Linear Interpolation)
                if (viewCanvasGroup != null)
                    viewCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, ease);

                if (bookContainerRt != null)
                    bookContainerRt.localScale = Vector3.Lerp(startScale, targetScale, ease);

                // Jeda hingga frame berikutnya sebelum lanjut iterasi while
                yield return null;
            }

            // Pastikan posisi akhir mendarat tepat di nilai target (tidak kurang/lebih)
            if (viewCanvasGroup != null) viewCanvasGroup.alpha = targetAlpha;
            if (bookContainerRt != null) bookContainerRt.localScale = targetScale;

            // Panggil callback penutup jika ada (misal dari Close()), lalu kosongkan pegangan coroutine
            onComplete?.Invoke();
            transitionCoroutine = null;
        }
    }
}
