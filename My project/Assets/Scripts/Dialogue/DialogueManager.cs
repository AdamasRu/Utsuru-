// Mengimpor IEnumerator untuk animasi ketik teks bertahap (Typewriter Coroutine).
using System.Collections;
// Mengimpor List untuk menyimpan pilihan jawaban dialog yang sedang aktif di layar.
using System.Collections.Generic;
// Mengimpor tipe inti Unity (MonoBehaviour, GameObject, Cursor, PlayerPrefs, Random, Time).
using UnityEngine;
// Mengimpor komponen UI (Button, Image, Transform).
using UnityEngine.UI;
// Mengimpor TextMeshPro untuk merender teks Jepang, Romaji, dan Inggris.
using TMPro;
// Mengimpor FirstPersonController agar pergerakan pemain dikunci penuh selama dialog berlangsung.
using StarterAssets;
// Mengimpor sistem kamera agar Mode Kamera / bidikan jepret ikut terkunci selama dialog berlangsung.
using Utsuru.Capture;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Pengelola utama panel percakapan (Dialogue Box) dengan NPC.
/// Menangani seluruh siklus dialog: mengunci gerak/kamera pemain, menampilkan identitas karakter & portrait,
/// animasi mengetik teks 3 lapis (Jepang, Romaji, Inggris sesuai Setting Character Set & Hide English),
/// tombol shortcut angka 1-3, pemberian poin jawaban benar + pencatatan Achievement, serta menutup dialog bersih.
/// </summary>
public class DialogueManager : MonoBehaviour
{
    // Pola Singleton agar NPCInteractable dan SettingsManager bisa memanggil DialogueManager.Instance langsung.
    public static DialogueManager Instance { get; private set; }
    // Status global apakah terjemahan Inggris harus disembunyikan (diatur lewat SettingsManager).
    public static bool HideEnglishTranslation = false;
    // Properti ringkas ('=>'): true jika panel dialog sedang tampil di layar.
    public bool IsDialogueActive => dialoguePanel != null && dialoguePanel.activeSelf;
    // True jika dialog baru saja ditutup tepat di frame ini (mencegah tombol E menutup dialog langsung membuka dialog ulang!).
    public bool WasClosedThisFrame => Time.frameCount == dialogueClosedFrame;

    [Header("Panel Utama")]
    [SerializeField] private GameObject dialoguePanel;       // Panel besar kotak dialog.
    [SerializeField] private GameObject interactionPrompt;   // Tulisan petunjuk "[E] Talk" saat dekat NPC.

    [Header("Avatar & Identitas Karakter")]
    [SerializeField] private Image avatarImage;              // Gambar potret wajah 2D NPC.
    [SerializeField] private TMP_Text nameText;              // Nama karakter di dalam pil kapsul.
    [SerializeField] private TMP_Text roleTagText;           // Tag peran opsional (di sebelah nama).
    [SerializeField] private TMP_Text jlptTagText;           // Tag level kesulitan bahasa (mis. JLPT N5).

    [Header("Header Buttons")]
    [SerializeField] private Button replayAudioButton;       // Tombol putar ulang suara/voice NPC.
    [SerializeField] private Button closeButton;             // Tombol (X) tutup dialog setelah respon selesai.

    [Header("Konten Dialog (3 Layer)")]
    [SerializeField] private TMP_Text textJapanese;          // Lapisan 1: Teks bahasa Jepang / Kanji+Kana.
    [SerializeField] private TMP_Text textRomaji;            // Lapisan 2: Cara baca alfabet latin (Romaji).
    [SerializeField] private TMP_Text textEnglish;           // Lapisan 3: Terjemahan bahasa Inggris.

    [Header("Pilihan & Interaksi")]
    [SerializeField] private TMP_Text choosePromptText;      // Label arahan "CHOOSE YOUR KAIWA RESPONSE [1 to 2]:".
    [SerializeField] private Transform choicesContainer;     // Wadah parent (VerticalLayoutGroup) tempat tombol jawaban ditaruh.
    [SerializeField] private GameObject choiceButtonPrefab;  // Template prefab ChoiceButtonUI untuk di-Instantiate.

    [Header("Indikator Skor")]
    [SerializeField] private GameObject scoreBadgePill;      // Teks badge "+20 Points" saat pemain menjawab benar.
    [SerializeField] private TMP_Text scoreBadgeText;

    [Header("Sprite Varian Tombol")]
    [SerializeField] private Sprite choiceCardNormalBg;    // Sprite latar tombol jawaban biasa.
    [SerializeField] private Sprite choiceCardSelectedBg;  // Sprite latar tombol opsi pertama/highlight.

    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;        // Sumber audio suara NPC & bunyi ketikan.
    // Pintu baca VoiceAudioSource agar SettingsManager dapat memperbarui volume suara NPC.
    public AudioSource VoiceAudioSource => audioSource;
    [SerializeField] private float typingSpeed = 0.025f;     // Jeda waktu (detik) antar huruf saat animasi mengetik.
    [SerializeField] private float pitchVariation = 0.08f;   // Variasi nada suara ketikan agar terdengar hidup.

    [Header("Player")]
    [SerializeField] private FirstPersonController playerController; // Untuk mengaktifkan/mematikan gerak jalan & lihat mouse pemain.

    private Coroutine typingRoutine;         // Menyimpan Coroutine ketikan yang sedang jalan agar bisa dihentikan bila skip/close.
    private NPCData currentData;             // Paket data NPC yang sedang diajak bicara.
    private bool isTyping = false;           // True selama efek ketik huruf per huruf belum selesai.
    private bool isShowingResponse = false;  // True setelah pemain memilih jawaban (sedang menampilkan balasan NPC).
    private bool isWaitingToClose = false;   // True bila balasan sudah selesai & siap ditutup oleh pemain.
    private int dialogueOpenedFrame = -1;    // Nomor frame dialog dibuka agar tombol E pembuka tidak langsung men-skip ketikan di frame yang sama.
    private int dialogueClosedFrame = -1;    // Nomor frame dialog ditutup untuk anti-retrigger 1 frame.
    private NPCInteractable currentSourceNpc; // Referensi objek 3D NPC yang sedang diajak bicara (untuk menandai selesai).
    private List<DialogueChoice> currentActiveChoices = new List<DialogueChoice>(); // Daftar opsi aktif untuk shortcut keyboard 1-3.

    // Cache teks pertanyaan & respon aktif agar fungsi FinishTypingInstantly (skip) tetap bisa menampilkannya lengkap dengan setting terbaru.
    private string currentNpcDisplayName = "";
    private string currentJpQuestion = "";
    private string currentRmQuestion = "";
    private string currentEnQuestion = "";

    private string currentJpResponse = "";
    private string currentRmResponse = "";
    private string currentEnResponse = "";

    private void Awake()
    {
        if (Instance == null) Instance = this;
        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            if (audioSource.isPlaying) audioSource.Stop();
        }
        UpdateSettingsVisibility();

        // Pastikan dialog dan prompt selalu tertutup rapi saat game baru dimulai.
        if (dialoguePanel != null) dialoguePanel.SetActive(false);
        if (interactionPrompt != null) interactionPrompt.SetActive(false);
        if (closeButton != null)
        {
            closeButton.onClick.RemoveAllListeners();
            closeButton.onClick.AddListener(CloseDialogue);
            closeButton.gameObject.SetActive(false);
        }
        if (replayAudioButton != null)
        {
            replayAudioButton.onClick.RemoveAllListeners();
            replayAudioButton.onClick.AddListener(PlayDialogueAudio);
        }

        // Pastikan gambar background/border pada ScoreBadgePill dinonaktifkan agar hanya menampilkan teks poin bersih.
        if (scoreBadgePill != null)
        {
            UnityEngine.UI.Image img = scoreBadgePill.GetComponent<UnityEngine.UI.Image>();
            if (img != null) img.enabled = false;
        }
    }

    private void Update()
    {
        // Jalankan pembacaan shortcut hanya saat dialog benar-benar tampil, dan lewati frame tepat saat baru dibuka.
        if (dialoguePanel == null || !dialoguePanel.activeSelf) return;
        if (Time.frameCount == dialogueOpenedFrame) return;

        // 1. Shortcut keyboard angka 1, 2, 3 untuk memilih opsi jawaban secara cepat tanpa harus mengklik mouse.
        if (!isShowingResponse && currentActiveChoices.Count > 0)
        {
            bool press1 = Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1);
            bool press2 = Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2);
            bool press3 = Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3);

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                if (Keyboard.current.digit1Key.wasPressedThisFrame || Keyboard.current.numpad1Key.wasPressedThisFrame)
                    press1 = true;
                if (Keyboard.current.digit2Key.wasPressedThisFrame || Keyboard.current.numpad2Key.wasPressedThisFrame)
                    press2 = true;
                if (Keyboard.current.digit3Key.wasPressedThisFrame || Keyboard.current.numpad3Key.wasPressedThisFrame)
                    press3 = true;
            }
#endif

            if (press1 && currentActiveChoices.Count >= 1)
            {
                OnChoiceClicked(currentActiveChoices[0]);
                return;
            }
            if (press2 && currentActiveChoices.Count >= 2)
            {
                OnChoiceClicked(currentActiveChoices[1]);
                return;
            }
            if (press3 && currentActiveChoices.Count >= 3)
            {
                OnChoiceClicked(currentActiveChoices[2]);
                return;
            }
        }

        // 2. Tombol percepat ketikan atau tutup dialog (Spasi, E, Enter, Escape).
        bool confirmClose = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E) ||
                            Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Escape);

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.eKey.wasPressedThisFrame ||
                Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.escapeKey.wasPressedThisFrame)
                confirmClose = true;
        }
#endif

        if (confirmClose)
        {
            if (isTyping)
            {
                // Bila teks masih berjalan diketik, selesaikan semuanya seketika.
                FinishTypingInstantly();
            }
            else if (isWaitingToClose)
            {
                // Bila balasan sudah selesai & menunggu penutupan, tutup dialog dan kembalikan kendali pemain.
                CloseDialogue();
            }
        }
    }

    /// <summary>
    /// Membaca pengaturan 'Setting_HideEnglish' dari PlayerPrefs lalu menampilkan/menyembunyikan terjemahan Inggris.
    /// </summary>
    public void UpdateSettingsVisibility()
    {
        HideEnglishTranslation = PlayerPrefs.GetInt("Setting_HideEnglish", 0) == 1;
        if (textEnglish != null) textEnglish.gameObject.SetActive(!HideEnglishTranslation);
    }

    /// <summary>
    /// Membuka UI dialog untuk NPC tertentu, mengunci kontrol gerak/kamera pemain, serta memulai ketikan pertanyaan.
    /// </summary>
    public void StartDialogue(NPCData data, string customName = "", Sprite customAvatar = null, NPCInteractable sourceNpc = null)
    {
        if (data == null || IsDialogueActive) return;

        dialogueOpenedFrame = Time.frameCount;
        currentData = data;
        currentSourceNpc = sourceNpc;
        isShowingResponse = false;
        isWaitingToClose = false;
        currentActiveChoices.Clear();
        ClearChoices();

        ShowInteractionPrompt(false);
        dialoguePanel.SetActive(true);
        UpdateSettingsVisibility();

        // Kunci penuh pergerakan jalan, putaran kamera, jepret kamera, serta shortcut menu lain agar pemain hanya fokus pada dialog!
        if (CameraCaptureSystem.Instance != null)
            CameraCaptureSystem.Instance.InputBlocked = true;

        var cameraMode = CameraModeController.Instance ?? FindFirstObjectByType<CameraModeController>();
        if (cameraMode != null)
        {
            // Jika sebelumnya Mode Kamera sempat aktif, keluar dulu dengan rapi sebelum dikunci.
            if (cameraMode.IsCameraActive)
                cameraMode.SetCameraActive(false);

            cameraMode.SetControlsLocked(true);
        }

        if (playerController != null) playerController.enabled = false;
        // Bebaskan kursor mouse supaya pemain bisa menggerakkan pointer dan mengeklik opsi dialog.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        SetupCharacterHeader(data, customName, customAvatar);

        // Jika pemain pernah menuntaskan dialog dengan NPC ini sebelumnya, langsung tampilkan ulang balasan terakhirnya tanpa memberi poin ganda.
        if (sourceNpc != null && sourceNpc.HasCompletedDialogue)
        {
            if (replayAudioButton != null) replayAudioButton.gameObject.SetActive(true);
            if (scoreBadgePill != null) scoreBadgePill.SetActive(false);
            if (choosePromptText != null) choosePromptText.gameObject.SetActive(false);
            if (choicesContainer != null) choicesContainer.gameObject.SetActive(false);

            isShowingResponse = true;
            PlayDialogueAudio();
            DisplayChoiceResponse(sourceNpc.CompletedChoice);
            return;
        }

        // Reset tombol header & indikator untuk percakapan baru.
        if (replayAudioButton != null) replayAudioButton.gameObject.SetActive(true);
        if (closeButton != null) closeButton.gameObject.SetActive(false);
        if (scoreBadgePill != null) scoreBadgePill.SetActive(false);

        // Aktifkan teks arahan dan wadah daftar pilihan jawaban.
        if (choosePromptText != null)
        {
            int numChoices = (data.choices != null) ? data.choices.Length : 2;
            choosePromptText.text = $"CHOOSE YOUR KAIWA RESPONSE [1 to {numChoices}]:";
            choosePromptText.gameObject.SetActive(true);
        }
        if (choicesContainer != null) choicesContainer.gameObject.SetActive(true);

        PlayDialogueAudio();

        // Urai teks soal menjadi 3 lapis (Jepang, Romaji, Inggris). Prioritaskan field terpisah; bila belum terisi, pecah berdasar baris baru (\n).
        string jpText = "";
        string rmText = "";
        string enText = "";

        if (!string.IsNullOrEmpty(data.questionJapanese) && !string.IsNullOrEmpty(data.questionRomaji) && !string.IsNullOrEmpty(data.questionEnglish))
        {
            jpText = data.questionJapanese;
            rmText = data.questionRomaji;
            enText = data.questionEnglish;
        }
        else
        {
            string rawText = data.questionText;
            if (!string.IsNullOrEmpty(rawText) && rawText.Contains("\n"))
            {
                string[] lines = rawText.Split(new char[] { '\n' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length >= 1) jpText = lines[0].Trim();
                if (lines.Length >= 2) rmText = lines[1].Trim();
                if (lines.Length >= 3) enText = lines[2].Trim();
            }
            else
            {
                jpText = !string.IsNullOrEmpty(data.questionJapanese) ? data.questionJapanese : rawText;
                rmText = data.questionRomaji;
                enText = data.questionEnglish;
            }
        }

        currentJpQuestion = jpText;
        currentRmQuestion = rmText;
        currentEnQuestion = enText;

        // Sesuaikan tampilan teks dengan Setting_CharacterSet (0 = Kanji+Furigana & Romaji, 1 = Hiragana Only tanpa Romaji, 2 = Romaji Only).
        int charSet = PlayerPrefs.GetInt("Setting_CharacterSet", 0);
        string displayJp = jpText;
        string displayRm = rmText;
        if (charSet == 2) // Romaji Only
        {
            displayJp = !string.IsNullOrEmpty(rmText) ? rmText : jpText;
            displayRm = "";
        }
        else if (charSet == 1) // Hiragana Only (sembunyikan Romaji)
        {
            displayRm = "";
        }

        if (textRomaji != null)
            textRomaji.gameObject.SetActive(!string.IsNullOrEmpty(displayRm));

        // Mulai efek ketik karakter per karakter; setelah selesai, panggil ShowChoices() melalui callback onComplete.
        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = StartCoroutine(TypewriterRoutine(displayJp, displayRm, enText, onComplete: () =>
        {
            ShowChoices(data.choices);
        }));
    }

    // Coroutine efek mesin tik: mengetik teks Jepang huruf demi huruf (sambil melompati tag RichText "<...>"), lalu memunculkan Romaji & Inggris.
    private IEnumerator TypewriterRoutine(string jp, string romaji, string english, System.Action onComplete)
    {
        isTyping = true;
        if (textJapanese != null) textJapanese.text = "";
        if (textRomaji != null) textRomaji.text = "";
        if (textEnglish != null) textEnglish.text = "";

        for (int i = 0; i < jp.Length; i++)
        {
            // Jika bertemu pembuka tag RichText '<' (seperti <color=#...>), tempelkan seluruh tag langsung sekaligus
            // supaya tag warna/ukuran tidak rusak tampil mentah huruf per huruf di layar!
            if (jp[i] == '<')
            {
                int closingIndex = jp.IndexOf('>', i);
                if (closingIndex != -1)
                {
                    if (textJapanese != null) textJapanese.text += jp.Substring(i, closingIndex - i + 1);
                    i = closingIndex;
                    continue;
                }
            }

            if (textJapanese != null) textJapanese.text += jp[i];

            // Putar bunyi ketik/suara halus untuk tiap karakter (kecuali spasi dan baris baru).
            if (jp[i] != ' ' && jp[i] != '\n' && audioSource != null)
            {
                AudioClip clip = (currentData != null && currentData.voiceSound != null) ? currentData.voiceSound : audioSource.clip;
                if (clip != null)
                {
                    float basePitch = (currentData != null) ? currentData.basePitch : 1.0f;
                    audioSource.pitch = basePitch + Random.Range(-pitchVariation, pitchVariation);
                    float voiceVol = PlayerPrefs.GetFloat("Setting_VoiceVol", 75f) / 100f;
                    audioSource.PlayOneShot(clip, voiceVol);
                }
            }

            yield return new WaitForSeconds(typingSpeed);
        }

        // Setelah kalimat Jepang utuh tertulis, munculkan lapisan Romaji & terjemahan Inggris sekaligus.
        if (textRomaji != null) textRomaji.text = romaji;
        if (textEnglish != null) textEnglish.text = english;

        isTyping = false;
        onComplete?.Invoke();
    }

    // Menyelesaikan animasi ketik seketika jika pemain menekan Spasi/Enter sebelum teks selesai.
    private void FinishTypingInstantly()
    {
        if (typingRoutine != null)
        {
            StopCoroutine(typingRoutine);
            typingRoutine = null;
        }

        isTyping = false;

        int charSet = PlayerPrefs.GetInt("Setting_CharacterSet", 0);

        if (!isShowingResponse)
        {
            string displayJp = currentJpQuestion;
            string displayRm = currentRmQuestion;

            if (charSet == 2) // Romaji Only
            {
                displayJp = !string.IsNullOrEmpty(currentRmQuestion) ? currentRmQuestion : currentJpQuestion;
                displayRm = "";
            }
            else if (charSet == 1) // Hiragana Only
            {
                displayRm = "";
            }

            if (textJapanese != null) textJapanese.text = displayJp;
            if (textRomaji != null)
            {
                textRomaji.text = displayRm;
                textRomaji.gameObject.SetActive(!string.IsNullOrEmpty(displayRm));
            }
            if (textEnglish != null)
            {
                textEnglish.text = currentEnQuestion;
                textEnglish.gameObject.SetActive(!HideEnglishTranslation);
            }

            ShowChoices(currentData.choices);
        }
        else
        {
            string displayJp = currentJpResponse;
            string displayRm = currentRmResponse;

            if (charSet == 2) // Romaji Only
            {
                displayJp = !string.IsNullOrEmpty(currentRmResponse) ? currentRmResponse : currentJpResponse;
                displayRm = "";
            }
            else if (charSet == 1) // Hiragana Only
            {
                displayRm = "";
            }

            if (textJapanese != null) textJapanese.text = displayJp;
            if (textRomaji != null)
            {
                textRomaji.text = displayRm;
                textRomaji.gameObject.SetActive(!string.IsNullOrEmpty(displayRm));
            }
            if (textEnglish != null)
            {
                textEnglish.text = currentEnResponse;
                textEnglish.gameObject.SetActive(!HideEnglishTranslation);
            }

            isWaitingToClose = true;
            if (closeButton != null) closeButton.gameObject.SetActive(true);
        }
    }

    // Membuat tombol-tombol pilihan jawaban secara dinamis berdasarkan array DialogueChoice milik NPC.
    private void ShowChoices(DialogueChoice[] choices)
    {
        ClearChoices();
        currentActiveChoices.Clear();
        if (choices == null || choices.Length == 0) return;

        for (int i = 0; i < choices.Length; i++)
        {
            DialogueChoice choice = choices[i];
            currentActiveChoices.Add(choice);

            if (choiceButtonPrefab != null && choicesContainer != null)
            {
                GameObject btnObj = Instantiate(choiceButtonPrefab, choicesContainer);
                ChoiceButtonUI btnUI = btnObj.GetComponent<ChoiceButtonUI>();

                int choiceNumber = i + 1;
                Sprite bgSprite = (i == 0 && choiceCardSelectedBg != null) ? choiceCardSelectedBg : choiceCardNormalBg;
                Color? badgeColor = (i == 0) ? new Color(0.36f, 0.24f, 0.15f) : new Color(0.88f, 0.85f, 0.82f);

                // Jika romaji belum dipisah dan masih terselip di dalam tanda kurung "(...)", pisahkan otomatis.
                string jpChoice = choice.choiceText;
                string rmChoice = choice.choiceRomaji;
                if (string.IsNullOrEmpty(rmChoice) && jpChoice != null && jpChoice.Contains("(") && jpChoice.Contains(")"))
                {
                    int pOpen = jpChoice.IndexOf('(');
                    int pClose = jpChoice.IndexOf(')', pOpen);
                    if (pOpen != -1 && pClose != -1)
                    {
                        rmChoice = jpChoice.Substring(pOpen + 1, pClose - pOpen - 1).Trim();
                        jpChoice = jpChoice.Substring(0, pOpen).Trim();
                    }
                }

                // Terapkan pengaturan Character Set ke tiap tombol pilihan juga.
                int charSet = PlayerPrefs.GetInt("Setting_CharacterSet", 0);
                string displayJp = jpChoice;
                string displayRm = rmChoice;
                if (charSet == 2)
                {
                    displayJp = !string.IsNullOrEmpty(rmChoice) ? rmChoice : jpChoice;
                    displayRm = "";
                }
                else if (charSet == 1)
                {
                    displayRm = "";
                }

                if (btnUI != null)
                {
                    btnUI.Setup(choiceNumber, displayJp, displayRm, () => OnChoiceClicked(choice), bgSprite, badgeColor);
                    if (btnUI.romajiText != null)
                        btnUI.romajiText.gameObject.SetActive(!string.IsNullOrEmpty(displayRm));
                }
                else
                {
                    // Fallback jika prefab belum memasang script ChoiceButtonUI.
                    TMP_Text btnText = btnObj.GetComponentInChildren<TMP_Text>();
                    if (btnText != null) btnText.text = $"{choiceNumber}. {choice.choiceText}";
                    Button btn = btnObj.GetComponent<Button>();
                    if (btn != null) btn.onClick.AddListener(() => OnChoiceClicked(choice));
                }
            }
        }
    }

    // Dipanggil saat pemain mengklik salah satu tombol pilihan jawaban (atau menekan angka 1-3).
    private void OnChoiceClicked(DialogueChoice choice)
    {
        ClearChoices();
        isShowingResponse = true;

        // Sembunyikan teks petunjuk memilih & wadah tombol.
        if (choosePromptText != null) choosePromptText.gameObject.SetActive(false);
        if (choicesContainer != null) choicesContainer.gameObject.SetActive(false);

        // Hanya tambahkan poin dan catat Achievement apabila pemain memilih jawaban BENAR!
        if (choice.isCorrect)
        {
            int reward = choice.scoreReward > 0 ? choice.scoreReward : (currentData.scoreReward > 0 ? currentData.scoreReward : 100);
            if (ScoreManager.Instance != null)
            {
                ScoreManager.Instance.AddScore(reward);
            }

            // Kunci unik NPC berbasis nama + pertanyaan Jepang supaya pencapaian dialog dihitung akurat per NPC.
            string npcKey = currentData != null
                ? $"{currentNpcDisplayName}::{currentData.questionJapanese}"
                : currentNpcDisplayName;
            Utsuru.Achievements.AchievementManager.EnsureInstance()?.RecordNpcDialogueCorrect(npcKey);

            if (scoreBadgePill != null)
            {
                scoreBadgePill.SetActive(true);
                if (scoreBadgeText != null)
                {
                    scoreBadgeText.text = $"+{reward} Points";
                }
            }
        }
        else
        {
            // Jawaban SALAH: jangan beri poin dan pastikan badge poin tetap tersembunyi.
            if (scoreBadgePill != null)
            {
                scoreBadgePill.SetActive(false);
            }
        }

        // Catat ke NPC sumber bahwa percakapan dengannya sudah selesai agar nanti tidak bisa di-farming poin berulang.
        if (currentSourceNpc != null)
        {
            currentSourceNpc.MarkDialogueCompleted(choice);
        }

        DisplayChoiceResponse(choice);
    }

    // Mengisi foto profil avatar, tag peran, tag JLPT, dan menyesuaikan ukuran pil kapsul nama secara dinamis.
    private void SetupCharacterHeader(NPCData data, string customName, Sprite customAvatar)
    {
        string displayName = !string.IsNullOrEmpty(customName) ? customName : data.npcName;
        currentNpcDisplayName = displayName;
        if (nameText != null)
        {
            nameText.text = displayName;
            if (nameText.transform.parent != null)
            {
                nameText.transform.parent.gameObject.SetActive(true);
                RectTransform pillRt = nameText.transform.parent as RectTransform;
                if (pillRt != null)
                {
                    // Hitung lebar ideal teks lalu beri padding kanan-kiri 36px (minimal 130px) supaya pil kapsul pas membungkus nama panjang/pendek.
                    float textWidth = nameText.preferredWidth;
                    float autoWidth = Mathf.Max(textWidth + 36f, 130f);
                    pillRt.sizeDelta = new Vector2(autoWidth, 36f);
                }
            }
        }

        // Atur tag peran & geser posisi JLPT Tag supaya tidak bertabrakan dengannya.
        if (roleTagText != null)
        {
            if (!string.IsNullOrEmpty(data.roleTag))
            {
                roleTagText.text = data.roleTag;
                if (roleTagText.transform.parent != null)
                {
                    roleTagText.transform.parent.gameObject.SetActive(true);
                    RectTransform rpRt = roleTagText.transform.parent as RectTransform;
                    if (rpRt != null)
                    {
                        float textWidth = roleTagText.preferredWidth;
                        float autoWidth = Mathf.Max(textWidth + 28f, 110f);
                        rpRt.sizeDelta = new Vector2(autoWidth, 34f);

                        if (jlptTagText != null)
                        {
                            RectTransform jlptRt = jlptTagText.rectTransform;
                            if (jlptRt != null)
                            {
                                jlptRt.anchoredPosition = new Vector2(autoWidth + 16f, jlptRt.anchoredPosition.y);
                            }
                        }
                    }
                }
            }
            else
            {
                if (roleTagText.transform.parent != null)
                    roleTagText.transform.parent.gameObject.SetActive(false);

                if (jlptTagText != null)
                {
                    RectTransform jlptRt = jlptTagText.rectTransform;
                    if (jlptRt != null)
                    {
                        jlptRt.anchoredPosition = new Vector2(0f, jlptRt.anchoredPosition.y);
                    }
                }
            }
        }

        // Pasang teks level JLPT & gaya bicara.
        if (jlptTagText != null)
        {
            jlptTagText.text = !string.IsNullOrEmpty(data.jlptTag) ? data.jlptTag : "Formality: Casual & Friendly • JLPT N5";
            jlptTagText.gameObject.SetActive(true);
        }

        // Pasang foto avatar sesuai model karakter 3D yang sedang diajak bicara.
        Sprite avatarToUse = customAvatar != null ? customAvatar : data.avatarPortrait;
        if (avatarImage != null)
        {
            if (avatarToUse != null)
            {
                avatarImage.sprite = avatarToUse;
                avatarImage.gameObject.SetActive(true);
            }
            else
            {
                avatarImage.gameObject.SetActive(false);
            }
        }
    }

    // Mengurai dan menampilkan balasan NPC setelah pilihan dijawab oleh pemain.
    private void DisplayChoiceResponse(DialogueChoice choice)
    {
        string rawResponse = choice.npcResponse;
        string jpResponse = "";
        string rmResponse = "";
        string enResponse = "";

        if (!string.IsNullOrEmpty(rawResponse) && rawResponse.Contains("\n"))
        {
            string[] rLines = rawResponse.Split(new char[] { '\n' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (rLines.Length >= 1) jpResponse = rLines[0].Trim();
            if (rLines.Length >= 2) rmResponse = rLines[1].Trim();
            if (rLines.Length >= 3) enResponse = rLines[2].Trim();
        }
        else
        {
            jpResponse = rawResponse;
            rmResponse = choice.npcResponseRomaji;
            enResponse = choice.npcResponseEnglish;
        }

        currentJpResponse = jpResponse;
        currentRmResponse = rmResponse;
        currentEnResponse = enResponse;

        // Munculkan tombol tutup (X) di pojok kanan atas panel.
        if (closeButton != null) closeButton.gameObject.SetActive(true);
        isWaitingToClose = true;

        int charSet = PlayerPrefs.GetInt("Setting_CharacterSet", 0);
        string displayJp = jpResponse;
        string displayRm = rmResponse;
        if (charSet == 2)
        {
            displayJp = !string.IsNullOrEmpty(rmResponse) ? rmResponse : jpResponse;
            displayRm = "";
        }
        else if (charSet == 1)
        {
            displayRm = "";
        }

        if (textRomaji != null)
            textRomaji.gameObject.SetActive(!string.IsNullOrEmpty(displayRm));

        if (typingRoutine != null) StopCoroutine(typingRoutine);
        typingRoutine = StartCoroutine(TypewriterRoutine(displayJp, displayRm, enResponse, onComplete: () =>
        {
            isWaitingToClose = true;
        }));
    }

    /// <summary>
    /// Memutar klip suara NPC (dipanggil saat dialog dibuka & saat tombol speaker Replay Audio diklik).
    /// </summary>
    public void PlayDialogueAudio()
    {
        if (audioSource == null) return;
        AudioClip clip = (currentData != null && currentData.voiceSound != null) ? currentData.voiceSound : audioSource.clip;
        if (clip != null)
        {
            audioSource.pitch = (currentData != null) ? currentData.basePitch : 1.0f;
            float voiceVol = PlayerPrefs.GetFloat("Setting_VoiceVol", 75f) / 100f;
            audioSource.PlayOneShot(clip, voiceVol);
        }
    }

    /// <summary>
    /// Menutup kotak dialog sepenuhnya, membersihkan tombol pilihan, dan mengembalikan kendali jalan + kursor kamera ke pemain.
    /// </summary>
    public void CloseDialogue()
    {
        if (typingRoutine != null) StopCoroutine(typingRoutine);
        dialogueClosedFrame = Time.frameCount;
        isTyping = false;
        isShowingResponse = false;
        isWaitingToClose = false;
        currentSourceNpc = null;
        ClearChoices();

        if (dialoguePanel != null) dialoguePanel.SetActive(false);
        if (scoreBadgePill != null) scoreBadgePill.SetActive(false);

        // Buka kembali kontrol kamera, jepret foto, dan pergerakan karakter; kunci kursor ke tengah layar kembali.
        if (CameraCaptureSystem.Instance != null)
            CameraCaptureSystem.Instance.InputBlocked = false;

        var cameraMode = CameraModeController.Instance ?? FindFirstObjectByType<CameraModeController>();
        if (cameraMode != null)
        {
            cameraMode.SetControlsLocked(false);
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        if (playerController != null) playerController.enabled = true;
    }

    // Menghancurkan seluruh tombol jawaban lama dari dalam choicesContainer agar siap diisi soal baru.
    private void ClearChoices()
    {
        currentActiveChoices.Clear();
        if (choicesContainer != null)
        {
            foreach (Transform child in choicesContainer)
                Destroy(child.gameObject);
        }
    }

    /// <summary>
    /// Menampilkan atau menyembunyikan teks petunjuk "[E] Talk" (hanya muncul bila dialog tidak sedang aktif).
    /// </summary>
    public void ShowInteractionPrompt(bool show)
    {
        if (dialoguePanel != null && dialoguePanel.activeSelf && show)
            return;

        if (interactionPrompt != null)
            interactionPrompt.SetActive(show);
    }
}
