// Mengimpor tipe inti Unity (MonoBehaviour, GameObject, Time, Cursor, Application).
using UnityEngine;
// Mengimpor komponen UI (Button).
using UnityEngine.UI;
// Mengimpor SceneManager sebagai cadangan apabila pemuatan scene HomeScreen lewat fader gagal.
using UnityEngine.SceneManagement;
// Mengimpor StarterAssets agar karakter berhenti berjalan dan melepas kursor saat menu Pause dibuka.
using StarterAssets;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Pengelola Pause Menu saat berada di dalam gameplay (Day_Showcase).
/// Mendengarkan tombol ESC untuk menghentikan waktu game (Time.timeScale = 0), mengunci kontrol karakter,
/// membebaskan kursor mouse, mengatur navigasi animasi ke sub-panel Settings, serta kembali ke HomeScreen.
/// </summary>
public class PauseMenuManager : MonoBehaviour
{
    // Pola Singleton untuk memudahkan SettingsManager/NPCInteractable/dll mengecek status 'PauseMenuManager.Instance.IsPaused'.
    public static PauseMenuManager Instance { get; private set; }

    [Header("UI References")]
    [SerializeField] private GameObject pausePanel;       // Panel utama menu Pause (latar + container isi).
    [SerializeField] private Button settingsButton;       // Tombol "Settings" di dalam menu Pause.
    [SerializeField] private Button backToMenuButton;     // Tombol "Back To Menu" untuk pulang ke HomeScreen.

    [Header("Sub Panels")]
    [SerializeField] private GameObject mainPauseContent; // Halaman utama Pause (Resume, Settings, Back To Menu).
    [SerializeField] private GameObject settingsPanel;    // Halaman panel Settings di dalam Pause.

    [Header("Player References")]
    [SerializeField] private FirstPersonController playerController;
    [SerializeField] private StarterAssetsInputs playerInputs;

    [Header("Scene Settings")]
    [SerializeField] private string mainMenuSceneName = "HomeScreen"; // Nama scene tujuan saat keluar ke menu utama.

    // '{ get; private set; }' -> bisa dibaca script lain, hanya boleh diubah lewat PauseGame()/ResumeGame().
    public bool IsPaused { get; private set; } = false;

    private Coroutine pauseVisibilityCoroutine; // Melacak animasi buka/tutup panel Pause utama.
    private Coroutine subPanelCoroutine;        // Melacak animasi geser antar sub-panel Pause <-> Settings.
    private GameObject currentSubPanel;         // Melacak sub-panel mana yang sedang tampil sekarang.
    private bool isNavigatingToMenu;          // Mencegah klik ganda pada tombol Back To Menu.

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // Pastikan game tidak dimulai dalam kondisi ter-pause.
        IsPaused = false;
        isNavigatingToMenu = false;
        Time.timeScale = 1f;

        if (pausePanel != null)
        {
            // Pasang efek hover/tekan halus ke semua tombol di dalam pausePanel, lalu sembunyikan di awal.
            Utsuru.UI.UIPanelAnimator.AttachButtonFeedbackInChildren(pausePanel);
            pausePanel.SetActive(false);
        }

        if (settingsPanel != null)
            settingsPanel.SetActive(false);

        // Sambungkan listener klik tombol Settings dan Back To Menu.
        if (settingsButton != null)
        {
            settingsButton.onClick.RemoveAllListeners();
            settingsButton.onClick.AddListener(OnSettingsClicked);
        }

        if (backToMenuButton != null)
        {
            backToMenuButton.onClick.RemoveAllListeners();
            backToMenuButton.onClick.AddListener(OnBackToMenuClicked);
        }
    }

    private void Start()
    {
        if (!IsPaused)
        {
            Time.timeScale = 1f;
        }

        // Cari otomatis komponen player bila belum diisi di Inspector.
        if (playerController == null)
            playerController = Object.FindAnyObjectByType<FirstPersonController>();

        if (playerInputs == null)
            playerInputs = Object.FindAnyObjectByType<StarterAssetsInputs>();
    }

    private void Update()
    {
        // Baca tombol ESC dari Legacy Input maupun Input System baru.
        bool escPressed = Input.GetKeyDown(KeyCode.Escape);

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            escPressed = true;
#endif

        if (escPressed)
        {
            // Jangan buka Pause Menu jika pemain sedang di dalam dialog NPC, baru saja menutup dialog/kartu Polaroid di frame ini,
            // atau sedang membuka modal Achievements / Store (agar ESC menutup modal tersebut terlebih dahulu, bukan menumpuk Pause).
            if (DialogueManager.Instance != null &&
                (DialogueManager.Instance.IsDialogueActive || DialogueManager.Instance.WasClosedThisFrame))
                return;

            if (Utsuru.Capture.PolaroidCardUI.WasAnyClosedThisFrame)
                return;

            if (Utsuru.Achievements.AchievementUIController.Instance != null && Utsuru.Achievements.AchievementUIController.Instance.IsOpen)
                return;

            if (Utsuru.Store.StoreUIController.Instance != null && Utsuru.Store.StoreUIController.Instance.IsOpen)
                return;

            // Jika sub-panel Settings sedang terbuka, tombol ESC cukup kembali ke halaman utama Pause (bukan langsung Resume).
            if (settingsPanel != null && settingsPanel.activeSelf)
            {
                CloseSettingsView();
                return;
            }

            // Toggle antara Pause dan Resume.
            if (IsPaused)
            {
                ResumeGame();
            }
            else
            {
                PauseGame();
            }
        }
    }

    /// <summary>
    /// Menghentikan waktu game (Time.timeScale = 0), membuka menu Pause, mengunci gerak player, dan memunculkan kursor mouse.
    /// </summary>
    public void PauseGame()
    {
        IsPaused = true;
        isNavigatingToMenu = false;

        if (pauseVisibilityCoroutine != null)
        {
            StopCoroutine(pauseVisibilityCoroutine);
            pauseVisibilityCoroutine = null;
        }
        if (subPanelCoroutine != null)
        {
            StopCoroutine(subPanelCoroutine);
            subPanelCoroutine = null;
        }

        // Reset kondisi sub-panel agar selalu membuka ke halaman utama Pause terlebih dahulu.
        if (mainPauseContent != null)
        {
            Utsuru.UI.UIPanelAnimator.ResetPanelVisuals(mainPauseContent, 1f);
            mainPauseContent.SetActive(true);
        }

        if (settingsPanel != null)
        {
            Utsuru.UI.UIPanelAnimator.ResetPanelVisuals(settingsPanel, 1f);
            settingsPanel.SetActive(false);
        }

        currentSubPanel = mainPauseContent;

        if (pausePanel != null)
        {
            pauseVisibilityCoroutine = StartCoroutine(PlayPauseOpenRoutine());
        }

        // Bekukan seluruh simulasi berbasis deltaTime (animasi dunia, timer siang/malam).
        Time.timeScale = 0f;

        if (playerController != null)
            playerController.enabled = false;

        if (playerInputs != null)
        {
            playerInputs.MoveInput(Vector2.zero);
            playerInputs.cursorLocked = false;
            playerInputs.cursorInputForLook = false;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    /// <summary>
    /// Melanjutkan permainan kembali (Time.timeScale = 1), menutup panel Pause dengan animasi, dan mengembalikan kendali ke pemain.
    /// </summary>
    public void ResumeGame()
    {
        IsPaused = false;

        if (pauseVisibilityCoroutine != null)
        {
            StopCoroutine(pauseVisibilityCoroutine);
            pauseVisibilityCoroutine = null;
        }
        if (subPanelCoroutine != null)
        {
            StopCoroutine(subPanelCoroutine);
            subPanelCoroutine = null;
        }

        Time.timeScale = 1f;

        // Hanya kembalikan kontrol gerak & kunci kursor jika kotak dialog NPC tidak sedang aktif.
        bool dialogueActive = DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive;
        if (!dialogueActive)
        {
            if (playerController != null)
                playerController.enabled = true;

            if (playerInputs != null)
            {
                playerInputs.cursorLocked = true;
                playerInputs.cursorInputForLook = true;
            }

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        if (pausePanel != null && pausePanel.activeSelf)
        {
            pauseVisibilityCoroutine = StartCoroutine(PlayPauseCloseRoutine());
        }
        else if (settingsPanel != null)
        {
            settingsPanel.SetActive(false);
        }
    }

    /// <summary>
    /// Berpindah dari halaman Pause utama ke sub-panel Settings dengan animasi geser ke kanan (+1).
    /// </summary>
    public void OpenSettingsView()
    {
        if (settingsPanel == null) return;
        if (currentSubPanel == settingsPanel && settingsPanel.activeSelf) return;

        SwitchPauseSubPanel(mainPauseContent, settingsPanel, slideDirection: 1);
    }

    /// <summary>
    /// Kembali dari sub-panel Settings ke halaman Pause utama dengan animasi geser ke kiri (-1).
    /// </summary>
    public void CloseSettingsView()
    {
        if (mainPauseContent == null) return;
        if (currentSubPanel == mainPauseContent && mainPauseContent.activeSelf) return;

        SwitchPauseSubPanel(settingsPanel, mainPauseContent, slideDirection: -1);
    }

    // Memulai Coroutine animasi pergantian sub-panel di dalam Pause Menu.
    private void SwitchPauseSubPanel(GameObject fromPanel, GameObject toPanel, int slideDirection)
    {
        if (subPanelCoroutine != null)
        {
            StopCoroutine(subPanelCoroutine);
            subPanelCoroutine = null;
        }

        GameObject[] subPanels = new GameObject[] { mainPauseContent, settingsPanel };
        currentSubPanel = toPanel;
        subPanelCoroutine = StartCoroutine(RunPauseSubPanelSwitch(fromPanel, toPanel, subPanels, slideDirection));
    }

    private System.Collections.IEnumerator PlayPauseOpenRoutine()
    {
        yield return Utsuru.UI.UIPanelAnimator.PlayPanelEntranceRoutine(pausePanel, 0.20f);
        pauseVisibilityCoroutine = null;
    }

    private System.Collections.IEnumerator PlayPauseCloseRoutine()
    {
        yield return Utsuru.UI.UIPanelAnimator.PlayPanelExitRoutine(pausePanel, 0.16f);
        if (settingsPanel != null)
        {
            Utsuru.UI.UIPanelAnimator.ResetPanelVisuals(settingsPanel, 1f);
            settingsPanel.SetActive(false);
        }
        pauseVisibilityCoroutine = null;
    }

    private System.Collections.IEnumerator RunPauseSubPanelSwitch(GameObject fromPanel, GameObject toPanel, GameObject[] subPanels, int direction)
    {
        yield return Utsuru.UI.UIPanelAnimator.SwitchPanelRoutine(fromPanel, toPanel, subPanels, direction);
        subPanelCoroutine = null;
    }

    /// <summary>
    /// Pintu masuk publik agar SettingsManager ("Back To Title") bisa memicu navigasi ke Main Menu lewat alur yang sama.
    /// </summary>
    public void GoToMainMenu()
    {
        OnBackToMenuClicked();
    }

    private void OnSettingsClicked()
    {
        Debug.Log("[PauseMenuManager] Tombol 'Settings' diklik!");
        OpenSettingsView();
    }

    // Mengembalikan waktu game normal, mematikan klik berulang, dan memudarkan layar menuju scene HomeScreen.
    private void OnBackToMenuClicked()
    {
        if (isNavigatingToMenu) return;
        isNavigatingToMenu = true;

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (pausePanel != null)
        {
            CanvasGroup cg = Utsuru.UI.UIPanelAnimator.EnsureCanvasGroup(pausePanel);
            cg.blocksRaycasts = false;
        }
        Debug.Log("[PauseMenuManager] Tombol 'Back To Menu' diklik! Memuat HomeScreen...");

        try
        {
            // Cek dulu apakah mainMenuSceneName terdaftar di Build Settings; kalau tidak, fallback aman ke "HomeScreen".
            string target = Application.CanStreamedLevelBeLoaded(mainMenuSceneName) ? mainMenuSceneName : "HomeScreen";
            Utsuru.UI.UISceneFader.LoadSceneWithFade(target);
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[PauseMenuManager] Gagal memuat scene '{mainMenuSceneName}': {ex.Message}. Kembali ke HomeScreen.");
            SceneManager.LoadScene("HomeScreen");
        }
    }
}
