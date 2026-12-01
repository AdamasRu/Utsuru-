// Mengimpor tipe dasar C#.
using System;
// Mengimpor IEnumerator untuk Coroutine transisi resolusi & Canvas.
using System.Collections;
// Mengimpor List generik.
using System.Collections.Generic;
// Mengimpor tipe inti Unity (MonoBehaviour, Screen, AudioListener, QualitySettings, PlayerPrefs, Mathf).
using UnityEngine;
// Mengimpor komponen UI (Button, Image, Slider, CanvasScaler).
using UnityEngine.UI;
// Mengimpor SceneManager sebagai fallback pindah scene ke HomeScreen.
using UnityEngine.SceneManagement;
// Mengimpor TextMeshPro untuk label nilai & teks tab.
using TMPro;
// Mengimpor StarterAssets untuk menerapkan sensitivitas dan invert mouse ke FirstPersonController.
using StarterAssets;
// Mengimpor Cinemachine untuk memperbarui Field of View (FOV) kamera pemain.
using Unity.Cinemachine;
// Mengimpor Universal Render Pipeline (URP) untuk mengatur mode Anti-Aliasing kamera.
using UnityEngine.Rendering.Universal;

/// <summary>
/// Pengelola penuh menu Settings di HomeScreen maupun di dalam Pause Menu.
/// Menangani 4 kategori tab: Gameplay, Controls, Graphics, dan Audio.
/// Memakai sistem "Draft lalu Apply": mengubah slider/tombol hanya mengubah pratinjau UI di memori;
/// pengaturan baru benar-benar disimpan (PlayerPrefs) dan diterapkan ke game setelah tombol Apply ditekan.
/// Jika pemain keluar lewat Back/ESC tanpa Apply, perubahan draft dibatalkan otomatis.
/// </summary>
public class SettingsManager : MonoBehaviour
{
    // Pola Singleton untuk scene aktif.
    public static SettingsManager Instance { get; private set; }

    [Header("Navigation Tabs")]
    [SerializeField] private Button tabGameplayBtn;   // Tombol tab 0: Gameplay.
    [SerializeField] private Button tabControlsBtn;   // Tombol tab 1: Controls.
    [SerializeField] private Button tabGraphicsBtn;   // Tombol tab 2: Graphics.
    [SerializeField] private Button tabAudioBtn;      // Tombol tab 3: Audio.

    [SerializeField] private TMP_Text tabGameplayText;
    [SerializeField] private TMP_Text tabControlsText;
    [SerializeField] private TMP_Text tabGraphicsText;
    [SerializeField] private TMP_Text tabAudioText;

    [Header("Tab Panels")]
    [SerializeField] private GameObject gameplayPanel;
    [SerializeField] private GameObject controlsPanel;
    [SerializeField] private GameObject graphicsPanel;
    [SerializeField] private GameObject audioPanel;

    [Header("Action Buttons")]
    [SerializeField] private Button applyBtn;        // Tombol Apply untuk menyimpan & menerapkan semua draft setting.
    [SerializeField] private Button backBtn;         // Tombol Back untuk kembali (membatalkan draft yang belum di-apply).
    [SerializeField] private Button backToTitleBtn;  // Tombol keluar ke HomeScreen (jika ada di menu Pause).

    [Header("Gameplay Controls")]
    [SerializeField] private Button charSetPrevBtn;
    [SerializeField] private Button charSetNextBtn;
    [SerializeField] private TMP_Text charSetValueText;
    [SerializeField] private Button hideEnglishToggleBtn;
    [SerializeField] private Image hideEnglishDotImg;
    [SerializeField] private Slider fovSlider;
    [SerializeField] private TMP_Text fovValueText;
    [SerializeField] private Button disableOutlineToggleBtn;
    [SerializeField] private Image disableOutlineDotImg;

    [Header("Controls Controls")]
    [SerializeField] private Slider sensitivitySlider;
    [SerializeField] private TMP_Text sensitivityValueText;
    [SerializeField] private Button invertXToggleBtn;
    [SerializeField] private Image invertXDotImg;
    [SerializeField] private Button invertYToggleBtn;
    [SerializeField] private Image invertYDotImg;

    [Header("Graphics Controls")]
    [SerializeField] private Button displayModePrevBtn;
    [SerializeField] private Button displayModeNextBtn;
    [SerializeField] private TMP_Text displayModeValueText;

    [SerializeField] private Button resolutionPrevBtn;
    [SerializeField] private Button resolutionNextBtn;
    [SerializeField] private TMP_Text resolutionValueText;

    [SerializeField] private Button qualityPrevBtn;
    [SerializeField] private Button qualityNextBtn;
    [SerializeField] private TMP_Text qualityValueText;

    [SerializeField] private Button fpsLimitPrevBtn;
    [SerializeField] private Button fpsLimitNextBtn;
    [SerializeField] private TMP_Text fpsLimitValueText;

    [SerializeField] private Button aaPrevBtn;
    [SerializeField] private Button aaNextBtn;
    [SerializeField] private TMP_Text aaValueText;

    [SerializeField] private Button vsyncToggleBtn;
    [SerializeField] private Image vsyncDotImg;

    [Header("Audio Controls")]
    [SerializeField] private Slider masterVolSlider;
    [SerializeField] private TMP_Text masterVolValueText;
    [SerializeField] private Slider musicVolSlider;
    [SerializeField] private TMP_Text musicVolValueText;
    [SerializeField] private Slider voiceVolSlider;
    [SerializeField] private TMP_Text voiceVolValueText;

    [Header("References")]
    [SerializeField] private FirstPersonController playerController;

    // Daftar pilihan tetap (array string & int) untuk masing-masing opsi bertipe panah kiri-kanan.
    private readonly string[] charSetOptions = { "kanji + furigana", "hiragana only", "romaji only" };
    private readonly string[] displayModeOptions = { "Full Screen", "Windowed", "Borderless" };
    private readonly string[] resolutionOptions = { "1920 x 1080", "1600 x 900", "1366 x 768", "1280 x 720", "2560 x 1440" };
    private readonly string[] qualityOptions = { "Low", "Medium", "High", "Epic" };
    private readonly string[] fpsLimitOptions = { "30 FPS", "60 FPS", "120 FPS", "144 FPS", "Unlimited" };
    private readonly int[] fpsLimitValues = { 30, 60, 120, 144, -1 }; // -1 di Unity berarti Unlimited FPS.
    private readonly string[] aaOptions = { "Off", "FXAA", "SMAA", "TSR" };

    // State draft saat ini di RAM (diisi dari PlayerPrefs saat muat, lalu berubah sementara selama user mengutak-atik UI).
    private int curCharSetIndex = 0;
    private bool curHideEnglish = false;
    private float curFov = 90f;
    private bool curDisableOutline = false;

    private float curSensitivity = 90f;
    private bool curInvertX = false;
    private bool curInvertY = false;

    private int curDisplayModeIndex = 0;
    private int curResolutionIndex = 0;
    private int curQualityIndex = 3; // Epic
    private int curFpsLimitIndex = 4; // Unlimited
    private int curAaIndex = 3; // TSR
    private bool curVsync = false;

    private float curMasterVol = 90f;
    private float curMusicVol = 100f;
    private float curVoiceVol = 75f;

    private bool isInitialized = false; // Penanda Initialize() sudah jalan supaya OnEnable/OnDisable aman memanggil LoadSettings().
// Blok #if !UNITY_EDITOR hanya aktif di hasil build (.exe), karena mengubah resolusi jendela tidak relevan/mengganggu jendela Game Unity Editor.
#if !UNITY_EDITOR
    private Coroutine displayApplyCoroutine;
#endif

    // Konstanta warna visual untuk tab aktif vs tidak aktif serta titik tombol toggle ON vs OFF.
    private readonly Color activeTabColor = new Color32(106, 67, 47, 255);    // Cokelat tua #6A432F
    private readonly Color inactiveTabColor = new Color32(165, 138, 125, 255); // Cokelat redup #A58A7D
    private readonly Color toggleOnColor = new Color32(106, 67, 47, 255);     // Cokelat tua saat ON
    private readonly Color toggleOffColor = new Color32(213, 199, 188, 255); // Krem abu lembut saat OFF

    private void Awake()
    {
        Initialize();
    }

    /// <summary>
    /// Menyiapkan instance, memuat setting tersimpan, mendaftarkan seluruh tombol/slider, lalu langsung menerapkan setting saat scene terbuka.
    /// </summary>
    public void Initialize()
    {
        if (Instance == null) Instance = this;
        else if (Instance != this)
        {
            Destroy(this);
            return;
        }

        LoadSettings();
        EnsureSceneCanvasScalers();
        SetupListeners();
        SwitchTab(0); // Tab bawaan saat pertama buka: Gameplay
        ApplySettings();
        isInitialized = true;
    }

    private void OnEnable()
    {
        // Setiap kali panel Settings dibuka kembali, tarik ulang nilai tersimpan agar draft batal sebelumnya tidak tertinggal.
        if (isInitialized)
        {
            LoadSettings();
        }
    }

    private void OnDisable()
    {
        // Jika panel ditutup lewat Back / ESC tanpa menekan Apply, buang draft dan pulihkan nilai tersimpan.
        if (isInitialized)
        {
            LoadSettings();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        if (playerController == null)
            playerController = UnityEngine.Object.FindAnyObjectByType<FirstPersonController>(FindObjectsInactive.Include);

        // Terapkan kembali Controls & FOV di Start() untuk memastikan FirstPersonController dan Cinemachine sudah siap sepenuhnya.
        ApplyControlsSettings();
        ApplyFOV(curFov);
    }

    // Menghubungkan seluruh tombol tab, tombol aksi, tombol panah (< >), toggle, dan slider ke method handler-nya.
    private void SetupListeners()
    {
        // Tabs
        if (tabGameplayBtn != null) tabGameplayBtn.onClick.AddListener(() => SwitchTab(0));
        if (tabControlsBtn != null) tabControlsBtn.onClick.AddListener(() => SwitchTab(1));
        if (tabGraphicsBtn != null) tabGraphicsBtn.onClick.AddListener(() => SwitchTab(2));
        if (tabAudioBtn != null) tabAudioBtn.onClick.AddListener(() => SwitchTab(3));

        // Action Buttons
        if (applyBtn != null) applyBtn.onClick.AddListener(OnApplyClicked);
        if (backBtn != null) backBtn.onClick.AddListener(OnBackClicked);
        if (backToTitleBtn != null) backToTitleBtn.onClick.AddListener(OnBackToTitleClicked);

        // Gameplay
        if (charSetPrevBtn != null) charSetPrevBtn.onClick.AddListener(() => CycleCharSet(-1));
        if (charSetNextBtn != null) charSetNextBtn.onClick.AddListener(() => CycleCharSet(1));
        if (hideEnglishToggleBtn != null) hideEnglishToggleBtn.onClick.AddListener(() => ToggleHideEnglish());
        if (fovSlider != null) fovSlider.onValueChanged.AddListener(OnFovChanged);
        if (disableOutlineToggleBtn != null) disableOutlineToggleBtn.onClick.AddListener(() => ToggleDisableOutline());

        // Controls
        if (sensitivitySlider != null) sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
        if (invertXToggleBtn != null) invertXToggleBtn.onClick.AddListener(() => ToggleInvertX());
        if (invertYToggleBtn != null) invertYToggleBtn.onClick.AddListener(() => ToggleInvertY());

        // Graphics
        if (displayModePrevBtn != null) displayModePrevBtn.onClick.AddListener(() => CycleDisplayMode(-1));
        if (displayModeNextBtn != null) displayModeNextBtn.onClick.AddListener(() => CycleDisplayMode(1));
        if (resolutionPrevBtn != null) resolutionPrevBtn.onClick.AddListener(() => CycleResolution(-1));
        if (resolutionNextBtn != null) resolutionNextBtn.onClick.AddListener(() => CycleResolution(1));
        if (qualityPrevBtn != null) qualityPrevBtn.onClick.AddListener(() => CycleQuality(-1));
        if (qualityNextBtn != null) qualityNextBtn.onClick.AddListener(() => CycleQuality(1));
        if (fpsLimitPrevBtn != null) fpsLimitPrevBtn.onClick.AddListener(() => CycleFpsLimit(-1));
        if (fpsLimitNextBtn != null) fpsLimitNextBtn.onClick.AddListener(() => CycleFpsLimit(1));
        if (aaPrevBtn != null) aaPrevBtn.onClick.AddListener(() => CycleAA(-1));
        if (aaNextBtn != null) aaNextBtn.onClick.AddListener(() => CycleAA(1));
        if (vsyncToggleBtn != null) vsyncToggleBtn.onClick.AddListener(() => ToggleVsync());

        // Audio
        if (masterVolSlider != null) masterVolSlider.onValueChanged.AddListener(OnMasterVolChanged);
        if (musicVolSlider != null) musicVolSlider.onValueChanged.AddListener(OnMusicVolChanged);
        if (voiceVolSlider != null) voiceVolSlider.onValueChanged.AddListener(OnVoiceVolChanged);
    }

    /// <summary>
    /// Berpindah panel tab Settings (0 = Gameplay, 1 = Controls, 2 = Graphics, 3 = Audio).
    /// </summary>
    public void SwitchTab(int tabIndex)
    {
        Debug.Log($"[SettingsManager] Switch tab to: {tabIndex}");
        if (gameplayPanel != null) gameplayPanel.SetActive(tabIndex == 0);
        if (controlsPanel != null) controlsPanel.SetActive(tabIndex == 1);
        if (graphicsPanel != null) graphicsPanel.SetActive(tabIndex == 2);
        if (audioPanel != null) audioPanel.SetActive(tabIndex == 3);

        UpdateTabVisuals(tabIndex);
    }

    private void UpdateTabVisuals(int activeTab)
    {
        SetTabText(tabGameplayText, activeTab == 0);
        SetTabText(tabControlsText, activeTab == 1);
        SetTabText(tabGraphicsText, activeTab == 2);
        SetTabText(tabAudioText, activeTab == 3);
    }

    private void SetTabText(TMP_Text text, bool isActive)
    {
        if (text == null) return;
        text.color = isActive ? activeTabColor : inactiveTabColor;
        text.fontStyle = FontStyles.Normal; // Tetap Normal agar font Baloo tidak rusak/terdistorsi saat dipilih
    }

    // --- State Handlers (Seluruhnya hanya memperbarui draft di RAM & UI, baru diterapkan setelah tombol Apply ditekan) ---

    // Rumus modulo melingkar: (index + arah + panjang) % panjang -> jika geser kiri dari indeks 0 otomatis melompat ke indeks terakhir.
    private void CycleCharSet(int dir)
    {
        curCharSetIndex = (curCharSetIndex + dir + charSetOptions.Length) % charSetOptions.Length;
        if (charSetValueText != null) charSetValueText.text = charSetOptions[curCharSetIndex];
    }

    private void ToggleHideEnglish()
    {
        // Operator '!' membalik boolean (true menjadi false, false menjadi true).
        curHideEnglish = !curHideEnglish;
        UpdateToggleDot(hideEnglishDotImg, curHideEnglish);
    }

    private void OnFovChanged(float val)
    {
        curFov = Mathf.Round(val);
        if (fovValueText != null) fovValueText.text = curFov.ToString("0");
    }

    private void ToggleDisableOutline()
    {
        curDisableOutline = !curDisableOutline;
        UpdateToggleDot(disableOutlineDotImg, curDisableOutline);
    }

    private void OnSensitivityChanged(float val)
    {
        curSensitivity = Mathf.Round(val);
        if (sensitivityValueText != null) sensitivityValueText.text = curSensitivity.ToString("0");
    }

    private void ToggleInvertX()
    {
        curInvertX = !curInvertX;
        UpdateToggleDot(invertXDotImg, curInvertX);
    }

    private void ToggleInvertY()
    {
        curInvertY = !curInvertY;
        UpdateToggleDot(invertYDotImg, curInvertY);
    }

    private void CycleDisplayMode(int dir)
    {
        curDisplayModeIndex = (curDisplayModeIndex + dir + displayModeOptions.Length) % displayModeOptions.Length;
        if (displayModeValueText != null) displayModeValueText.text = displayModeOptions[curDisplayModeIndex];
    }

    private void CycleResolution(int dir)
    {
        curResolutionIndex = (curResolutionIndex + dir + resolutionOptions.Length) % resolutionOptions.Length;
        if (resolutionValueText != null) resolutionValueText.text = resolutionOptions[curResolutionIndex];
    }

    private void CycleQuality(int dir)
    {
        curQualityIndex = (curQualityIndex + dir + qualityOptions.Length) % qualityOptions.Length;
        if (qualityValueText != null) qualityValueText.text = qualityOptions[curQualityIndex];
    }

    private void CycleFpsLimit(int dir)
    {
        curFpsLimitIndex = (curFpsLimitIndex + dir + fpsLimitOptions.Length) % fpsLimitOptions.Length;
        if (fpsLimitValueText != null) fpsLimitValueText.text = fpsLimitOptions[curFpsLimitIndex];
    }

    private void CycleAA(int dir)
    {
        curAaIndex = (curAaIndex + dir + aaOptions.Length) % aaOptions.Length;
        if (aaValueText != null) aaValueText.text = aaOptions[curAaIndex];
    }

    private void ToggleVsync()
    {
        curVsync = !curVsync;
        UpdateToggleDot(vsyncDotImg, curVsync);
    }

    private void OnMasterVolChanged(float val)
    {
        curMasterVol = Mathf.Round(val);
        if (masterVolValueText != null) masterVolValueText.text = curMasterVol.ToString("0");
    }

    private void OnMusicVolChanged(float val)
    {
        curMusicVol = Mathf.Round(val);
        if (musicVolValueText != null) musicVolValueText.text = curMusicVol.ToString("0");
    }

    private void OnVoiceVolChanged(float val)
    {
        curVoiceVol = Mathf.Round(val);
        if (voiceVolValueText != null) voiceVolValueText.text = curVoiceVol.ToString("0");
    }

    // Mengubah warna titik indikator toggle sesuai status ON atau OFF.
    private void UpdateToggleDot(Image dot, bool isOn)
    {
        if (dot != null) dot.color = isOn ? toggleOnColor : toggleOffColor;
    }

    // --- Apply & Save Logic ---

    /// <summary>
    /// Dipanggil saat tombol 'Apply' diklik: menyimpan permanen ke PlayerPrefs dulu, baru menerapkannya ke game.
    /// </summary>
    public void OnApplyClicked()
    {
        SaveSettings();
        ApplySettings();
        Debug.Log("<color=green>[SettingsManager] PENGATURAN BERHASIL DISIMPAN & DITERAPKAN KE GAME!</color>");
    }

    /// <summary>
    /// Dipanggil saat tombol 'Back' diklik: membatalkan draft yang belum di-apply, lalu kembali ke menu sebelumnya.
    /// </summary>
    public void OnBackClicked()
    {
        LoadSettings();

        if (Utsuru.UI.HomeScreenUIManager.Instance != null)
        {
            Utsuru.UI.HomeScreenUIManager.Instance.ShowHomeScreen();
        }
        else if (PauseMenuManager.Instance != null)
        {
            PauseMenuManager.Instance.CloseSettingsView();
        }
        else
        {
            gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// Dipanggil saat tombol 'Back To Title' diklik untuk kembali ke scene HomeScreen.
    /// </summary>
    public void OnBackToTitleClicked()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (PauseMenuManager.Instance != null)
        {
            PauseMenuManager.Instance.GoToMainMenu();
        }
        else
        {
            SceneManager.LoadScene("HomeScreen");
        }
    }

    /// <summary>
    /// Menerapkan seluruh nilai pengaturan aktif ke sistem Audio, Controls, FOV, Display, Grafis, dan DialogueManager.
    /// </summary>
    public void ApplySettings()
    {
        // 1. Audio (Master Volume, BGM Music, dan Voice NPC)
        AudioListener.volume = curMasterVol / 100f;
        Utsuru.Sound.BGMManager.Instance?.RefreshVolume();
        if (DialogueManager.Instance != null && DialogueManager.Instance.VoiceAudioSource != null)
        {
            DialogueManager.Instance.VoiceAudioSource.volume = curVoiceVol / 100f;
        }

        // 2. Controls (Sensitivitas mouse & Invert X/Y)
        ApplyControlsSettings();

        // 3. FOV (Kamera Utama & Cinemachine)
        ApplyFOV(curFov);

        // 4. Graphics (Display Mode & Resolusi jendela/layar penuh)
        ApplyDisplayAndResolution();

        // 5. Graphics Quality, Anti-Aliasing, VSync & FPS Limit
        ApplyGraphicsQuality();

        // 6. Dialogue Manager (Sembunyikan/tampilkan terjemahan Inggris)
        if (DialogueManager.Instance != null)
        {
            DialogueManager.HideEnglishTranslation = curHideEnglish;
            DialogueManager.Instance.UpdateSettingsVisibility();
        }
    }

    // Mengirim nilai sensitivitas serta status Invert X/Y ke FirstPersonController.
    private void ApplyControlsSettings()
    {
        if (playerController == null)
            playerController = UnityEngine.Object.FindAnyObjectByType<FirstPersonController>(FindObjectsInactive.Include);

        if (playerController != null)
        {
            playerController.RotationSpeed = (curSensitivity / 90f) * 1.0f;
            playerController.InvertX = curInvertX;
            playerController.InvertY = curInvertY;
            Debug.Log($"[SettingsManager] Player sensitivity: {curSensitivity}, InvertX: {curInvertX}, InvertY: {curInvertY}");
        }
    }

    // Menerapkan Field Of View ke Camera.main, CinemachineCamera, serta FOV normal kamera potret.
    private void ApplyFOV(float fov)
    {
        curFov = fov;

        if (Camera.main != null)
            Camera.main.fieldOfView = fov;

        var vcam = UnityEngine.Object.FindAnyObjectByType<CinemachineCamera>(FindObjectsInactive.Include);
        if (vcam != null)
        {
            var lens = vcam.Lens;
            lens.FieldOfView = fov;
            vcam.Lens = lens;
            Debug.Log($"[SettingsManager] Cinemachine FOV diubah ke: {fov}");
        }

        if (Utsuru.Capture.CameraModeController.Instance != null)
        {
            Utsuru.Capture.CameraModeController.Instance.SetNormalFov(fov);
        }
    }

    // Memastikan seluruh CanvasScaler di scene memakai mode ScaleWithScreenSize (patokan 1920x1080)
    // agar saat pemain mengganti resolusi/Windowed di .exe, UI ikut mengecil proporsional dan tidak terpotong ("nge-zoom").
    private void EnsureSceneCanvasScalers()
    {
        CanvasScaler[] scalers = UnityEngine.Object.FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < scalers.Length; i++)
        {
            CanvasScaler cs = scalers[i];
            if (cs == null) continue;
            if (cs.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize)
            {
                cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                cs.referenceResolution = new Vector2(1920f, 1080f);
                cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                cs.matchWidthOrHeight = 0.5f;
            }
        }
    }

    // Mengubah ukuran & mode tampilan layar (hanya berjalan di hasil build standalone .exe, bukan di Unity Editor).
    private void ApplyDisplayAndResolution()
    {
        EnsureSceneCanvasScalers();

#if !UNITY_EDITOR
        FullScreenMode mode = FullScreenMode.ExclusiveFullScreen;
        if (curDisplayModeIndex == 1) mode = FullScreenMode.Windowed;
        else if (curDisplayModeIndex == 2) mode = FullScreenMode.FullScreenWindow;

        ParseResolution(curResolutionIndex, out int targetW, out int targetH);

        if (gameObject.activeInHierarchy)
        {
            if (displayApplyCoroutine != null) StopCoroutine(displayApplyCoroutine);
            displayApplyCoroutine = StartCoroutine(ApplyDisplayAndResolutionRoutine(targetW, targetH, mode));
        }
        else
        {
            Screen.SetResolution(targetW, targetH, mode);
            Canvas.ForceUpdateCanvases();
        }
#endif
    }

    // Memanggil Screen.SetResolution lalu menunggu 1 frame sebelum memaksa tata letak Canvas dihitung ulang agar rapi.
    private IEnumerator ApplyDisplayAndResolutionRoutine(int targetW, int targetH, FullScreenMode mode)
    {
        Screen.SetResolution(targetW, targetH, mode);
        yield return null;
        Canvas.ForceUpdateCanvases();
#if !UNITY_EDITOR
        displayApplyCoroutine = null;
#endif
    }

    // Memecah teks seperti "1920 x 1080" di array resolutionOptions menjadi dua angka integer lebar & tinggi.
    private void ParseResolution(int index, out int width, out int height)
    {
        width = 1920;
        height = 1080;
        if (index < 0 || index >= resolutionOptions.Length) return;

        string[] parts = resolutionOptions[index].Split('x');
        if (parts.Length == 2)
        {
            if (!int.TryParse(parts[0].Trim(), out width)) width = 1920;
            if (!int.TryParse(parts[1].Trim(), out height)) height = 1080;
        }
    }

    // Menerapkan tingkat kualitas grafis, VSync, FPS Limit, jarak bayangan (shadowDistance), LOD Bias, dan Anti-Aliasing URP.
    private void ApplyGraphicsQuality()
    {
        QualitySettings.SetQualityLevel(Mathf.Clamp(curQualityIndex, 0, QualitySettings.names.Length - 1), true);
        QualitySettings.vSyncCount = curVsync ? 1 : 0;
        Application.targetFrameRate = fpsLimitValues[curFpsLimitIndex];

        // Terapkan Shadow Distance & LOD Bias nyata agar perbedaan grafis Low/Medium/High/Epic langsung terlihat jelas.
        switch (curQualityIndex)
        {
            case 0: // Low
                QualitySettings.shadowDistance = 20f;
                QualitySettings.lodBias = 0.5f;
                break;
            case 1: // Medium
                QualitySettings.shadowDistance = 50f;
                QualitySettings.lodBias = 0.8f;
                break;
            case 2: // High
                QualitySettings.shadowDistance = 90f;
                QualitySettings.lodBias = 1.0f;
                break;
            case 3: // Epic
                QualitySettings.shadowDistance = 160f;
                QualitySettings.lodBias = 1.5f;
                break;
        }

        // Terapkan mode Anti-Aliasing URP langsung pada komponen UniversalAdditionalCameraData di Main Camera.
        if (Camera.main != null)
        {
            var camData = Camera.main.GetComponent<UniversalAdditionalCameraData>();
            if (camData != null)
            {
                switch (curAaIndex)
                {
                    case 0: camData.antialiasing = AntialiasingMode.None; break;
                    case 1: camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing; break;
                    case 2: camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; break;
                    case 3: camData.antialiasing = AntialiasingMode.TemporalAntiAliasing; break;
                }
            }
        }
    }

    // Menyimpan seluruh setting aktif ke penyimpanan PlayerPrefs di disk (dipanggil saat tombol Apply ditekan).
    private void SaveSettings()
    {
        PlayerPrefs.SetInt("Setting_CharacterSet", curCharSetIndex);
        PlayerPrefs.SetInt("Setting_HideEnglish", curHideEnglish ? 1 : 0);
        PlayerPrefs.SetFloat("Setting_FOV", curFov);
        PlayerPrefs.SetInt("Setting_DisableOutline", curDisableOutline ? 1 : 0);

        PlayerPrefs.SetFloat("Setting_Sensitivity", curSensitivity);
        PlayerPrefs.SetInt("Setting_InvertX", curInvertX ? 1 : 0);
        PlayerPrefs.SetInt("Setting_InvertY", curInvertY ? 1 : 0);

        PlayerPrefs.SetInt("Setting_DisplayMode", curDisplayModeIndex);
        PlayerPrefs.SetInt("Setting_Resolution", curResolutionIndex);
        PlayerPrefs.SetInt("Setting_Quality", curQualityIndex);
        PlayerPrefs.SetInt("Setting_FPSLimit", curFpsLimitIndex);
        PlayerPrefs.SetInt("Setting_AA", curAaIndex);
        PlayerPrefs.SetInt("Setting_VSync", curVsync ? 1 : 0);

        PlayerPrefs.SetFloat("Setting_MasterVol", curMasterVol);
        PlayerPrefs.SetFloat("Setting_MusicVol", curMusicVol);
        PlayerPrefs.SetFloat("Setting_VoiceVol", curVoiceVol);
        PlayerPrefs.Save(); // Paksa langsung ditulis ke disk agar tidak hilang bila game tiba-tiba tertutup.
    }

    // Membaca seluruh setting tersimpan dari PlayerPrefs (atau nilai default bila baru pertama kali main) lalu memperbarui UI.
    private void LoadSettings()
    {
        curCharSetIndex = PlayerPrefs.GetInt("Setting_CharacterSet", 0);
        curHideEnglish = PlayerPrefs.GetInt("Setting_HideEnglish", 0) == 1;
        curFov = PlayerPrefs.GetFloat("Setting_FOV", 90f);
        curDisableOutline = PlayerPrefs.GetInt("Setting_DisableOutline", 0) == 1;

        curSensitivity = PlayerPrefs.GetFloat("Setting_Sensitivity", 90f);
        curInvertX = PlayerPrefs.GetInt("Setting_InvertX", 0) == 1;
        curInvertY = PlayerPrefs.GetInt("Setting_InvertY", 0) == 1;

        curDisplayModeIndex = PlayerPrefs.GetInt("Setting_DisplayMode", 0);
        curResolutionIndex = PlayerPrefs.GetInt("Setting_Resolution", 0);
        curQualityIndex = PlayerPrefs.GetInt("Setting_Quality", 3);
        curFpsLimitIndex = PlayerPrefs.GetInt("Setting_FPSLimit", 4);
        curAaIndex = PlayerPrefs.GetInt("Setting_AA", 3);
        curVsync = PlayerPrefs.GetInt("Setting_VSync", 0) == 1;

        curMasterVol = PlayerPrefs.GetFloat("Setting_MasterVol", 90f);
        curMusicVol = PlayerPrefs.GetFloat("Setting_MusicVol", 100f);
        curVoiceVol = PlayerPrefs.GetFloat("Setting_VoiceVol", 75f);

        UpdateAllUIElements();
    }

    // Menyinkronkan teks label, posisi slider, dan titik indikator seluruh kontrol UI di semua tab agar cocok dengan state saat ini.
    private void UpdateAllUIElements()
    {
        if (charSetValueText != null) charSetValueText.text = charSetOptions[curCharSetIndex];
        UpdateToggleDot(hideEnglishDotImg, curHideEnglish);
        if (fovSlider != null) fovSlider.value = curFov;
        if (fovValueText != null) fovValueText.text = curFov.ToString("0");
        UpdateToggleDot(disableOutlineDotImg, curDisableOutline);

        if (sensitivitySlider != null) sensitivitySlider.value = curSensitivity;
        if (sensitivityValueText != null) sensitivityValueText.text = curSensitivity.ToString("0");
        UpdateToggleDot(invertXDotImg, curInvertX);
        UpdateToggleDot(invertYDotImg, curInvertY);

        if (displayModeValueText != null) displayModeValueText.text = displayModeOptions[curDisplayModeIndex];
        if (resolutionValueText != null) resolutionValueText.text = resolutionOptions[curResolutionIndex];
        if (qualityValueText != null) qualityValueText.text = qualityOptions[curQualityIndex];
        if (fpsLimitValueText != null) fpsLimitValueText.text = fpsLimitOptions[curFpsLimitIndex];
        if (aaValueText != null) aaValueText.text = aaOptions[curAaIndex];
        UpdateToggleDot(vsyncDotImg, curVsync);

        if (masterVolSlider != null) masterVolSlider.value = curMasterVol;
        if (masterVolValueText != null) masterVolValueText.text = curMasterVol.ToString("0");
        if (musicVolSlider != null) musicVolSlider.value = curMusicVol;
        if (musicVolValueText != null) musicVolValueText.text = curMusicVol.ToString("0");
        if (voiceVolSlider != null) voiceVolSlider.value = curVoiceVol;
        if (voiceVolValueText != null) voiceVolValueText.text = curVoiceVol.ToString("0");
    }
}
