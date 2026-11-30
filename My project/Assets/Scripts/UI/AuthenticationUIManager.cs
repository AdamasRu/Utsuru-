using System;
using System.Collections;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using TMPro;
using Utsuru.Authentication;

namespace Utsuru.UI
{
    /// <summary>
    /// Pengendali utama seluruh tampilan antarmuka di scene LoginPage.
    /// Mengatur perpindahan 5 panel (Login, Sign Up, Email Sent, Forgot Password, Reset Password),
    /// validasi input awal, tombol Guest, toast notifikasi, serta meneruskan aksi tombol ke AuthManager & SessionManager.
    /// </summary>
    public class AuthenticationUIManager : MonoBehaviour
    {
        [Header("Authentication Backend")]
        [Tooltip("Core manager handling Supabase Authentication REST API calls.")]
        [SerializeField] private AuthManager authManager;

        [Header("Authentication Panels")]
        [Tooltip("The Login panel GameObject.")]
        [SerializeField] private GameObject loginPanel;

        [Tooltip("The Sign Up panel GameObject.")]
        [SerializeField] private GameObject signUpPanel;

        [Tooltip("The Email Sent verification panel GameObject.")]
        [SerializeField] private GameObject emailSentPanel;

        [Tooltip("The Forgot Password panel GameObject.")]
        [SerializeField] private GameObject forgotPasswordPanel;

        [Tooltip("The Reset Password panel GameObject.")]
        [SerializeField] private GameObject resetPasswordPanel;

        [Header("Verification Email Helper")]
        [SerializeField] private VerificationEmailUI verificationEmailUI;

        [Header("Login Panel Controls")]
        [SerializeField] private Button loginButton;
        [SerializeField] private Button playAsGuestButton;
        [SerializeField] private Button signUpNavigationButton;
        [SerializeField] private Button forgotPasswordNavigationButton;
        [FormerlySerializedAs("loginUsernameInput")]
        [SerializeField] private TMP_InputField loginEmailInput;
        [SerializeField] private TMP_InputField loginPasswordInput;
        [SerializeField] private Toggle rememberMeToggle;
        [SerializeField] private Button rememberMeTextButton;
        [Tooltip("UI Alert box displayed when email or password is incorrect.")]
        [SerializeField] private GameObject incorrectCredentialsAlertBox;

        [Header("Sign Up Panel Controls")]
        [SerializeField] private Button signUpSubmitButton;
        [SerializeField] private Button signUpBackToLoginButton;
        [SerializeField] private TMP_InputField signUpUsernameInput;
        [SerializeField] private TMP_InputField signUpEmailInput;
        [SerializeField] private TMP_InputField signUpPasswordInput;

        [Header("Email Sent Panel Controls")]
        [SerializeField] private Button emailSentBackToLoginButton;
        [SerializeField] private Button resendVerificationEmailButton;

        [Header("Forgot Password Panel Controls")]
        [SerializeField] private Button forgotPasswordBackButton;
        [SerializeField] private Button forgotPasswordSubmitButton;
        [SerializeField] private TMP_InputField forgotPasswordEmailInput;

        [Header("Reset Password Panel Controls")]
        [SerializeField] private Button resetPasswordBackButton;
        [SerializeField] private Button resetPasswordSubmitButton;
        [SerializeField] private TMP_InputField resetPasswordCodeInput;
        [SerializeField] private TMP_InputField resetPasswordNewInput;
        [SerializeField] private TMP_InputField resetPasswordConfirmInput;

        [Header("Prototype Notification / Toast UI")]
        [SerializeField] private GameObject toastRoot;
        [SerializeField] private TMP_Text toastText;
        [SerializeField] private CanvasGroup toastCanvasGroup;

        private Coroutine toastCoroutine;
        private TMP_Text loginButtonText;
        private string originalLoginButtonText = "Log In";
        private TMP_Text signUpSubmitButtonText;
        private string originalSignUpSubmitText = "Sign Up";
        private TMP_Text resendVerificationButtonText;
        private string originalResendVerificationText = "Resend Verification Email";
        private TMP_Text forgotPasswordSubmitButtonText;
        private string originalForgotPasswordSubmitText = "Continue";
        private TMP_Text resetPasswordSubmitButtonText;
        private string originalResetPasswordSubmitText = "Continue";
        private float resendCooldownRemaining = 0f;
        private Coroutine resendCooldownCoroutine;
        private UISakuraRain sakuraRain;
        private Coroutine panelTransitionCoroutine;
        private GameObject currentActivePanel;
        private bool initialEntrancePlayed;

        private void Awake()
        {
            // Langkah 0 (Startup Bypass): Cek dulu apakah pemain kemarin sudah login + Remember Me.
            // Jika ya, langsung pindah ke HomeScreen dan hentikan inisialisasi UI Login agar tidak berkedip.
            if (StartupManager.CheckAndPerformStartupBypass(gameObject))
            {
                return;
            }

            // Hanya dijalankan di Unity Editor untuk mencari referensi UI secara otomatis (dibungkus #if UNITY_EDITOR agar build .exe tidak error).
#if UNITY_EDITOR
            AutoAssignReferences();
#endif
            // Siapkan teks tombol asli, pasang event klik semua tombol, nyalakan efek visual sakura, dan siapkan toast notifikasi.
            CacheButtonTexts();
            SetupButtonListeners();
            InitializeVisualEffects();
            EnsureToastUI();
            HideIncorrectCredentialsAlert();
            HideToast();
        }

        // Menyalakan background bersama, efek hujan bunga sakura (UISakuraRain), dan efek hover/klik tombol (UIPanelAnimator).
        private void InitializeVisualEffects()
        {
            Canvas canvas = GetComponentInParent<Canvas>() ?? FindFirstObjectByType<Canvas>();
            GameObject[] panels = GetAllAuthPanels();

            UIPanelAnimator.EnsureSharedBackground(canvas, panels);

            sakuraRain = UISakuraRain.EnsureForCanvas(canvas);
            sakuraRain?.AttachToCanvasBackgroundLayer(canvas, true);

            for (int i = 0; i < panels.Length; i++)
            {
                UIPanelAnimator.AttachButtonFeedbackInChildren(panels[i]);
            }
        }

        // Mengumpulkan ke-5 GameObject panel ke dalam satu array agar mudah di-loop.
        private GameObject[] GetAllAuthPanels()
        {
            return new GameObject[]
            {
                loginPanel,
                signUpPanel,
                emailSentPanel,
                forgotPasswordPanel,
                resetPasswordPanel
            };
        }

        // Menyimpan teks asli tombol (misal "Log In", "Sign Up") sebelum diubah sementara menjadi "Logging In..." saat loading.
        private void CacheButtonTexts()
        {
            if (loginButton != null)
            {
                loginButtonText = loginButton.GetComponentInChildren<TMP_Text>();
                if (loginButtonText != null)
                {
                    originalLoginButtonText = loginButtonText.text;
                }
            }

            if (signUpSubmitButton != null)
            {
                signUpSubmitButtonText = signUpSubmitButton.GetComponentInChildren<TMP_Text>();
                if (signUpSubmitButtonText != null)
                {
                    originalSignUpSubmitText = signUpSubmitButtonText.text;
                }
            }

            if (resendVerificationEmailButton != null)
            {
                resendVerificationButtonText = resendVerificationEmailButton.GetComponentInChildren<TMP_Text>();
                if (resendVerificationButtonText != null)
                {
                    originalResendVerificationText = resendVerificationButtonText.text;
                }
            }

            if (forgotPasswordSubmitButton != null)
            {
                forgotPasswordSubmitButtonText = forgotPasswordSubmitButton.GetComponentInChildren<TMP_Text>();
                if (forgotPasswordSubmitButtonText != null)
                {
                    originalForgotPasswordSubmitText = forgotPasswordSubmitButtonText.text;
                }
            }

            if (resetPasswordSubmitButton != null)
            {
                resetPasswordSubmitButtonText = resetPasswordSubmitButton.GetComponentInChildren<TMP_Text>();
                if (resetPasswordSubmitButtonText != null)
                {
                    originalResetPasswordSubmitText = resetPasswordSubmitButtonText.text;
                }
            }
        }

        private void Start()
        {
            // Saat scene LoginPage mulai tampil, panel pertama yang dibuka adalah LoginPanel.
            ShowLoginPanel();
        }

        #region Panel Navigation

        /// <summary>
        /// Mengaktifkan panel yang dituju dan menyembunyikan ke-4 panel lainnya dengan animasi transisi.
        /// </summary>
        /// <param name="activePanel">GameObject panel yang ingin ditampilkan.</param>
        public void ShowPanel(GameObject activePanel)
        {
            if (activePanel == null) return;

            GameObject[] allPanels = GetAllAuthPanels();

            if (!initialEntrancePlayed)
            {
                initialEntrancePlayed = true;
                for (int i = 0; i < allPanels.Length; i++)
                {
                    GameObject p = allPanels[i];
                    if (p != null && p != activePanel)
                    {
                        UIPanelAnimator.ResetPanelVisuals(p, 1f);
                        p.SetActive(false);
                    }
                }

                currentActivePanel = activePanel;
                sakuraRain?.SetVisible(true, immediate: true);
                panelTransitionCoroutine = StartCoroutine(UIPanelAnimator.PlayPanelEntranceRoutine(activePanel));
                return;
            }

            if (currentActivePanel == activePanel && activePanel.activeSelf)
            {
                sakuraRain?.SetVisible(true);
                return;
            }

            GameObject previousPanel = currentActivePanel;
            int slideDirection = activePanel == loginPanel ? -1 : 1;

            if (panelTransitionCoroutine != null)
            {
                StopCoroutine(panelTransitionCoroutine);
                // Hentikan animasi sebelumnya dengan rapi sebelum memulai perpindahan panel yang baru.
                for (int i = 0; i < allPanels.Length; i++)
                {
                    if (allPanels[i] != null && allPanels[i] != previousPanel)
                    {
                        UIPanelAnimator.ResetPanelVisuals(allPanels[i], 1f);
                        allPanels[i].SetActive(false);
                    }
                }
            }

            sakuraRain?.SetVisible(true);
            currentActivePanel = activePanel;
            panelTransitionCoroutine = StartCoroutine(RunPanelSwitch(previousPanel, activePanel, allPanels, slideDirection));
        }

        private IEnumerator RunPanelSwitch(GameObject fromPanel, GameObject toPanel, GameObject[] allPanels, int direction)
        {
            yield return UIPanelAnimator.SwitchPanelRoutine(fromPanel, toPanel, allPanels, direction);
            panelTransitionCoroutine = null;
        }

        public void ShowLoginPanel()
        {
            ShowPanel(loginPanel);
            HideIncorrectCredentialsAlert();
            HideToast();
        }

        public void ShowSignUpPanel()
        {
            ShowPanel(signUpPanel);
        }

        public void ShowEmailSentPanel()
        {
            ShowPanel(emailSentPanel);
        }

        public void ShowForgotPasswordPanel()
        {
            ShowPanel(forgotPasswordPanel);
            HideIncorrectCredentialsAlert();
            HideToast();
        }

        public void ShowResetPasswordPanel()
        {
            ShowPanel(resetPasswordPanel);
            HideIncorrectCredentialsAlert();
            HideToast();
        }

        #endregion

        #region Button Event Listeners Setup

        // Menghubungkan event klik setiap tombol di ke-5 panel ke method aksinya masing-masing.
        private void SetupButtonListeners()
        {
            // Login Panel
            SafeAddListener(loginButton, OnLoginButtonClicked);
            SafeAddListener(playAsGuestButton, OnPlayAsGuestButtonClicked);
            SafeAddListener(signUpNavigationButton, ShowSignUpPanel);
            SafeAddListener(forgotPasswordNavigationButton, ShowForgotPasswordPanel);
            SafeAddListener(rememberMeTextButton, ToggleRememberMe);

            if (loginEmailInput != null)
            {
                loginEmailInput.onValueChanged.RemoveListener(OnLoginInputChanged);
                loginEmailInput.onValueChanged.AddListener(OnLoginInputChanged);
            }

            if (loginPasswordInput != null)
            {
                loginPasswordInput.onValueChanged.RemoveListener(OnLoginInputChanged);
                loginPasswordInput.onValueChanged.AddListener(OnLoginInputChanged);
            }

            // Sign Up Panel
            SafeAddListener(signUpBackToLoginButton, ShowLoginPanel);
            SafeAddListener(signUpSubmitButton, OnSignUpSubmitClicked);

            // Email Sent Panel
            SafeAddListener(emailSentBackToLoginButton, ShowLoginPanel);
            SafeAddListener(resendVerificationEmailButton, OnResendVerificationClicked);

            // Forgot Password Panel
            SafeAddListener(forgotPasswordBackButton, ShowLoginPanel);
            SafeAddListener(forgotPasswordSubmitButton, OnForgotPasswordSubmitClicked);

            // Reset Password Panel
            SafeAddListener(resetPasswordBackButton, ShowLoginPanel);
            SafeAddListener(resetPasswordSubmitButton, OnResetPasswordSubmitClicked);
        }

        private void SafeAddListener(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button == null || action == null) return;

            string targetMethodName = action.Method.Name;
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (button.onClick.GetPersistentTarget(i) == (UnityEngine.Object)this &&
                    button.onClick.GetPersistentMethodName(i) == targetMethodName)
                {
                    return; // Sudah terdaftar di Inspector! Jangan didaftarkan lagi agar tidak terpanggil dua kali saat diklik.
                }
            }

            button.onClick.RemoveListener(action);
            button.onClick.AddListener(action);
        }

        #endregion

        #region Panel Actions & Validation

        private void SetLoginLoadingState(bool isLoading)
        {
            if (loginButton != null)
            {
                loginButton.interactable = !isLoading;
            }

            if (loginButtonText != null)
            {
                loginButtonText.text = isLoading ? "Logging In..." : originalLoginButtonText;
            }
        }

        // Dipanggil saat tombol "Log In" diklik pemain.
        public async void OnLoginButtonClicked()
        {
            // Ambil teks email (rapikan spasi) dan password dari kotak input.
            string email = loginEmailInput != null ? loginEmailInput.text.Trim() : string.Empty;
            string password = loginPasswordInput != null ? loginPasswordInput.text : string.Empty;

            // 1. Validasi lokal di laptop pemain sebelum memanggil internet:
            //    Jika email kosong, format salah, atau password kosong, langsung munculkan kotak alert merah (bukan toast hitam di bawah).
            if (string.IsNullOrEmpty(email) || !IsValidEmail(email) || string.IsNullOrEmpty(password))
            {
                ShowIncorrectCredentialsAlert();
                return;
            }

            // 2. Matikan tombol (ubah teks jadi "Logging In...") agar tidak diklik berulang saat menunggu server.
            SetLoginLoadingState(true);
            HideIncorrectCredentialsAlert();
            HideToast();

            try
            {
                // 3. Panggil AuthManager.LoginAsync dan tunggu (await) balasan dari server Supabase.
                var auth = EnsureAuthManager();
                var result = await auth.LoginAsync(email, password);

                if (result.IsSuccess)
                {
                    // 4a. Login sukses! Cek apakah kotak Remember Me dicentang lalu simpan sesi ke SessionManager.
                    bool rememberMe = rememberMeToggle != null && rememberMeToggle.isOn;
                    SessionManager.EnsureInstance().SaveRegisteredSession(result.Session, rememberMe);

                    // Kosongkan kotak input password demi keamanan.
                    if (loginPasswordInput != null)
                    {
                        loginPasswordInput.text = string.Empty;
                    }
                    HideIncorrectCredentialsAlert();
                    HideToast();

                    // 4b. Pindah ke scene HomeScreen dengan efek transisi fade halus.
                    Debug.Log("[AuthenticationUIManager] Login successful. Navigating to HomeScreen scene...");
                    UISceneFader.LoadSceneWithFade("HomeScreen");
                }
                else
                {
                    // 5. Jika login ditolak server:
                    //    Jika karena email belum diverifikasi, tampilkan email ke VerificationEmailUI dan beri pesan verifikasi.
                    if (result.ErrorCode == "email_not_confirmed")
                    {
                        HideIncorrectCredentialsAlert();
                        if (verificationEmailUI != null)
                        {
                            verificationEmailUI.SetEmail(email);
                        }
                        ShowTemporaryMessage("Please verify your email address before logging in.");
                    }
                    else if (IsCredentialError(result.ErrorCode, result.StatusCode))
                    {
                        // Email salah/tidak terdaftar atau password salah: tampilkan kotak alert merah.
                        ShowIncorrectCredentialsAlert();
                    }
                    else
                    {
                        // Error lainnya (offline, timeout, rate limit): tampilkan pesan toast di bawah.
                        HideIncorrectCredentialsAlert();
                        ShowTemporaryMessage(result.ErrorMessage);
                    }
                }
            }
            catch (Exception ex)
            {
                HideIncorrectCredentialsAlert();
                ShowTemporaryMessage($"Login error: {ex.Message}");
            }
            finally
            {
                // Apapun hasilnya (sukses atau gagal), aktifkan tombol Login kembali di blok finally.
                SetLoginLoadingState(false);
            }
        }

        // Mengecek apakah error dari Supabase termasuk kesalahan email/password (yang harus memunculkan kotak merah alert).
        private bool IsCredentialError(string errorCode, int statusCode)
        {
            if (errorCode == "invalid_credentials" ||
                errorCode == "invalid_grant" ||
                errorCode == "invalid_email_format" ||
                errorCode == "empty_email" ||
                errorCode == "empty_password" ||
                errorCode == "user_not_found")
            {
                return true;
            }

            if (statusCode == 400 && errorCode != "email_not_confirmed")
            {
                return true;
            }

            return false;
        }

        public void ShowIncorrectCredentialsAlert()
        {
            HideToast();
            if (incorrectCredentialsAlertBox != null)
            {
                incorrectCredentialsAlertBox.SetActive(true);
            }
        }

        public void HideIncorrectCredentialsAlert()
        {
            if (incorrectCredentialsAlertBox != null)
            {
                incorrectCredentialsAlertBox.SetActive(false);
            }
        }

        public void HideToast()
        {
            if (toastCoroutine != null)
            {
                StopCoroutine(toastCoroutine);
                toastCoroutine = null;
            }
            if (toastRoot != null)
            {
                toastRoot.SetActive(false);
            }
        }

        // Dipanggil saat tombol "Play as Guest" diklik pemain (langsung main offline tanpa login Supabase).
        public void OnPlayAsGuestButtonClicked()
        {
            if (UISceneFader.IsTransitioning) return;

            Debug.Log("[AuthenticationUIManager] Starting game in Guest mode...");

            // Nonaktifkan tombol agar tidak bisa diklik dua kali saat transisi.
            if (playAsGuestButton != null)
            {
                playAsGuestButton.interactable = false;
            }

            // Aktifkan mode sesi Guest pada SessionManager (is_logged_in = false, local_profile_id stabil).
            SessionManager.EnsureInstance().SetGuestSession("Guest");

            // Pindah ke scene HomeScreen dengan transisi fade halus.
            Time.timeScale = 1f;
            UISceneFader.LoadSceneWithFade("HomeScreen");
        }

        public void ToggleRememberMe()
        {
            if (rememberMeToggle != null)
            {
                rememberMeToggle.isOn = !rememberMeToggle.isOn;
            }
        }

        private void OnLoginInputChanged(string _)
        {
            HideIncorrectCredentialsAlert();
        }

        // Dipanggil saat tombol "Continue / Sign Up" di panel pendaftaran diklik pemain.
        public async void OnSignUpSubmitClicked()
        {
            string email = signUpEmailInput != null ? signUpEmailInput.text.Trim() : string.Empty;
            string username = signUpUsernameInput != null ? signUpUsernameInput.text.Trim() : string.Empty;
            string password = signUpPasswordInput != null ? signUpPasswordInput.text : string.Empty;

            // 1. Validasi seluruh input secara lokal terlebih dahulu sebelum mengirim request ke internet.
            if (string.IsNullOrEmpty(email) && string.IsNullOrEmpty(password))
            {
                ShowTemporaryMessage("Please enter your email and password.");
                return;
            }

            if (string.IsNullOrEmpty(email) || !IsValidEmail(email))
            {
                ShowTemporaryMessage("Please enter a valid email address.");
                return;
            }

            if (string.IsNullOrEmpty(password))
            {
                ShowTemporaryMessage("Please enter your password.");
                return;
            }

            if (password.Length < 6)
            {
                ShowTemporaryMessage("Password must be at least 6 characters long.");
                return;
            }

            // 2. Matikan tombol ("Signing Up...") selama menunggu balasan server.
            SetSignUpLoadingState(true);

            try
            {
                // 3. Panggil AuthManager.SignUpAsync untuk mendaftarkan akun ke Supabase.
                var auth = EnsureAuthManager();
                var result = await auth.SignUpAsync(email, password, username);

                if (result.IsSuccess)
                {
                    // Kosongkan input password setelah pendaftaran berhasil.
                    if (signUpPasswordInput != null)
                    {
                        signUpPasswordInput.text = string.Empty;
                    }

                    if (result.IsEmailConfirmationRequired)
                    {
                        // Kirim email pendaftaran ke VerificationEmailUI agar ditampilkan di EmailSentPanel.
                        if (verificationEmailUI != null)
                        {
                            verificationEmailUI.SetEmail(email);
                        }

                        // Pindah ke panel "Cek email kamu untuk verifikasi".
                        ShowEmailSentPanel();
                        ShowTemporaryMessage("Verification email sent! Check your inbox.");
                    }
                    else
                    {
                        // Jika konfirmasi email dimatikan di Supabase, langsung arahkan ke LoginPanel dan isikan emailnya.
                        ShowLoginPanel();
                        if (loginEmailInput != null)
                        {
                            loginEmailInput.text = email;
                        }
                        ShowTemporaryMessage("Account created successfully! Please log in.");
                    }
                }
                else
                {
                    // Jika pendaftaran ditolak (misal email sudah terdaftar), tetap di SignUpPanel dan tampilkan pesan error.
                    ShowTemporaryMessage(result.ErrorMessage);
                }
            }
            catch (System.Exception ex)
            {
                ShowTemporaryMessage($"Registration error: {ex.Message}");
            }
            finally
            {
                SetSignUpLoadingState(false);
            }
        }

        // Dipanggil saat tombol "Resend Verification Email" diklik di EmailSentPanel.
        public async void OnResendVerificationClicked()
        {
            // 1. Cek apakah masa tunggu (cooldown 60 detik) masih berjalan agar user tidak spam kirim email.
            if (resendCooldownRemaining > 0f)
            {
                ShowTemporaryMessage($"Please wait {Mathf.CeilToInt(resendCooldownRemaining)}s before resending.");
                return;
            }

            // 2. Ambil alamat email yang baru didaftarkan dari VerificationEmailUI; kalau kosong, ambil langsung dari kotak input Sign Up.
            string email = verificationEmailUI != null ? verificationEmailUI.GetEnteredSignUpEmail() : string.Empty;
            if (string.IsNullOrEmpty(email) && signUpEmailInput != null)
            {
                email = signUpEmailInput.text.Trim();
            }

            // 3. Validasi lokal format email sebelum memanggil server.
            if (string.IsNullOrEmpty(email) || !IsValidEmail(email))
            {
                ShowTemporaryMessage("No valid email address found to resend verification.");
                return;
            }

            // Kunci tombol sementara ("Sending...") selama request berjalan.
            SetResendLoadingState(true);

            try
            {
                // 4. Kirim ulang email verifikasi lewat AuthManager lalu tunggu hasilnya (await).
                var auth = EnsureAuthManager();
                var result = await auth.ResendVerificationEmailAsync(email);

                if (result.IsSuccess)
                {
                    // Jika sukses terkirim, tampilkan pesan dan jalankan timer cooldown 60 detik.
                    ShowTemporaryMessage("Verification email resent! Check your inbox.");
                    StartResendCooldown(60f);
                }
                else
                {
                    ShowTemporaryMessage(result.ErrorMessage);
                }
            }
            catch (System.Exception ex)
            {
                ShowTemporaryMessage($"Resend error: {ex.Message}");
            }
            finally
            {
                SetResendLoadingState(false);
            }
        }

        // Memastikan referensi AuthManager ada; jika belum dipasang di Inspector, buat/cari otomatis lewat AuthManager.EnsureInstance().
        private AuthManager EnsureAuthManager()
        {
            if (authManager == null)
            {
                authManager = AuthManager.EnsureInstance();
            }
            return authManager;
        }

        private void SetSignUpLoadingState(bool isLoading)
        {
            if (signUpSubmitButton != null)
            {
                signUpSubmitButton.interactable = !isLoading;
            }

            if (signUpSubmitButtonText != null)
            {
                signUpSubmitButtonText.text = isLoading ? "Signing Up..." : originalSignUpSubmitText;
            }
        }

        private void SetResendLoadingState(bool isLoading)
        {
            if (resendVerificationEmailButton != null)
            {
                resendVerificationEmailButton.interactable = !isLoading && resendCooldownRemaining <= 0f;
            }

            if (resendVerificationButtonText != null)
            {
                if (isLoading)
                {
                    resendVerificationButtonText.text = "Sending...";
                }
                else if (resendCooldownRemaining <= 0f)
                {
                    resendVerificationButtonText.text = originalResendVerificationText;
                }
            }
        }

        private void StartResendCooldown(float durationSeconds)
        {
            if (resendCooldownCoroutine != null)
            {
                StopCoroutine(resendCooldownCoroutine);
            }
            resendCooldownCoroutine = StartCoroutine(ResendCooldownRoutine(durationSeconds));
        }

        // Coroutine hitung mundur (1 detik per langkah) agar tombol Resend terkunci selama 60 detik.
        private IEnumerator ResendCooldownRoutine(float durationSeconds)
        {
            resendCooldownRemaining = durationSeconds;
            if (resendVerificationEmailButton != null)
            {
                resendVerificationEmailButton.interactable = false;
            }

            while (resendCooldownRemaining > 0f)
            {
                if (resendVerificationButtonText != null)
                {
                    resendVerificationButtonText.text = $"Resend in {Mathf.CeilToInt(resendCooldownRemaining)}s";
                }
                yield return new WaitForSecondsRealtime(1f);
                resendCooldownRemaining -= 1f;
            }

            resendCooldownRemaining = 0f;
            if (resendVerificationEmailButton != null)
            {
                resendVerificationEmailButton.interactable = true;
            }
            if (resendVerificationButtonText != null)
            {
                resendVerificationButtonText.text = originalResendVerificationText;
            }
            resendCooldownCoroutine = null;
        }

        private void SetForgotPasswordLoadingState(bool isLoading)
        {
            if (forgotPasswordSubmitButton != null)
            {
                forgotPasswordSubmitButton.interactable = !isLoading;
            }

            if (forgotPasswordSubmitButtonText != null)
            {
                forgotPasswordSubmitButtonText.text = isLoading ? "Sending..." : originalForgotPasswordSubmitText;
            }
        }

        private void SetResetPasswordLoadingState(bool isLoading)
        {
            if (resetPasswordSubmitButton != null)
            {
                resetPasswordSubmitButton.interactable = !isLoading;
            }

            if (resetPasswordSubmitButtonText != null)
            {
                resetPasswordSubmitButtonText.text = isLoading ? "Updating..." : originalResetPasswordSubmitText;
            }
        }

        // Dipanggil saat tombol "Continue" di panel Lupa Password (ForgotPasswordPanel) diklik.
        public async void OnForgotPasswordSubmitClicked()
        {
            string email = forgotPasswordEmailInput != null ? forgotPasswordEmailInput.text.Trim() : string.Empty;

            // 1. Validasi lokal format email sebelum memanggil server.
            if (string.IsNullOrEmpty(email))
            {
                ShowTemporaryMessage("Please enter your email address.");
                return;
            }

            if (!IsValidEmail(email))
            {
                ShowTemporaryMessage("Please enter a valid email address.");
                return;
            }

            SetForgotPasswordLoadingState(true);

            try
            {
                // 2. Minta AuthManager mengirim email berisi kode OTP reset password.
                var auth = EnsureAuthManager();
                var result = await auth.SendPasswordResetEmailAsync(email);

                if (result.IsSuccess)
                {
                    // Jika berhasil terkirim, buka panel untuk memasukkan kode OTP dan password baru.
                    ShowTemporaryMessage("Reset code sent! Please check your email inbox.");
                    ShowResetPasswordPanel();
                }
                else
                {
                    ShowTemporaryMessage(result.ErrorMessage);
                }
            }
            catch (Exception ex)
            {
                ShowTemporaryMessage($"Recovery error: {ex.Message}");
            }
            finally
            {
                SetForgotPasswordLoadingState(false);
            }
        }

        // Dipanggil saat tombol "Continue" di panel Reset Password (masukkan kode OTP + password baru) diklik.
        public async void OnResetPasswordSubmitClicked()
        {
            // 1. Cari alamat email tujuan dari AuthManager, input ForgotPassword, atau input Login.
            string email = EnsureAuthManager().LastRecoveryEmail;
            if (string.IsNullOrEmpty(email) && forgotPasswordEmailInput != null)
            {
                email = forgotPasswordEmailInput.text.Trim();
            }
            if (string.IsNullOrEmpty(email) && loginEmailInput != null)
            {
                email = loginEmailInput.text.Trim();
            }

            if (string.IsNullOrEmpty(email) || !IsValidEmail(email))
            {
                ShowTemporaryMessage("Please enter your email in the Forgot Password screen first.");
                ShowForgotPasswordPanel();
                return;
            }

            // 2. Ambil kode OTP, password baru, dan konfirmasi password baru dari kotak input.
            string resetCode = resetPasswordCodeInput != null ? resetPasswordCodeInput.text.Trim() : string.Empty;
            string newPassword = resetPasswordNewInput != null ? resetPasswordNewInput.text : string.Empty;
            string confirmPassword = resetPasswordConfirmInput != null ? resetPasswordConfirmInput.text : string.Empty;

            // 3. Validasi kode tidak kosong, password minimal 6 karakter, dan password baru == konfirmasi password.
            if (string.IsNullOrEmpty(resetCode))
            {
                ShowTemporaryMessage("Please enter your reset code.");
                return;
            }

            if (string.IsNullOrEmpty(newPassword))
            {
                ShowTemporaryMessage("Please enter a new password.");
                return;
            }

            if (newPassword.Length < 6)
            {
                ShowTemporaryMessage("Password must be at least 6 characters long.");
                return;
            }

            if (string.IsNullOrEmpty(confirmPassword))
            {
                ShowTemporaryMessage("Please confirm your new password.");
                return;
            }

            if (newPassword != confirmPassword)
            {
                ShowTemporaryMessage("Passwords do not match. Please re-enter.");
                return;
            }

            SetResetPasswordLoadingState(true);

            try
            {
                // 4. Jalankan proses 2 tahap di AuthManager (verifikasi OTP lalu update password baru).
                var auth = EnsureAuthManager();
                var result = await auth.ResetPasswordWithCodeAsync(email, resetCode, newPassword);

                if (result.IsSuccess)
                {
                    // Kosongkan semua kotak input reset password.
                    if (resetPasswordCodeInput != null) resetPasswordCodeInput.text = string.Empty;
                    if (resetPasswordNewInput != null) resetPasswordNewInput.text = string.Empty;
                    if (resetPasswordConfirmInput != null) resetPasswordConfirmInput.text = string.Empty;

                    // Isikan email otomatis ke form Login agar pemain tinggal memasukkan password baru.
                    if (loginEmailInput != null)
                    {
                        loginEmailInput.text = email;
                    }
                    if (loginPasswordInput != null)
                    {
                        loginPasswordInput.text = string.Empty;
                    }

                    ShowLoginPanel();
                    ShowTemporaryMessage("Password reset successfully! Please log in with your new password.");
                }
                else
                {
                    ShowTemporaryMessage(result.ErrorMessage);
                }
            }
            catch (Exception ex)
            {
                ShowTemporaryMessage($"Reset error: {ex.Message}");
            }
            finally
            {
                SetResetPasswordLoadingState(false);
            }
        }

        // Mengecek format email standar (ada teks, '@', dan domain bertitik) memakai Regex.
        private bool IsValidEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return false;
            return Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$");
        }

        #endregion

        #region Temporary Feedback / Toast

        /// <summary>
        /// Menampilkan pesan notifikasi toast melayang di layar sekaligus mencetaknya ke Console.
        /// </summary>
        /// <param name="message">Teks pesan status/error yang akan ditampilkan.</param>
        public void ShowTemporaryMessage(string message)
        {
            Debug.Log($"[Authentication UI]: {message}");

            if (toastText != null)
            {
                toastText.text = message;
            }

            if (toastRoot != null && toastCanvasGroup != null)
            {
                if (toastCoroutine != null)
                {
                    StopCoroutine(toastCoroutine);
                }
                toastCoroutine = StartCoroutine(AnimateToastCoroutine());
            }
        }

        private IEnumerator AnimateToastCoroutine()
        {
            toastRoot.SetActive(true);
            toastCanvasGroup.alpha = 0f;

            // Fade In
            float duration = 0.2f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                toastCanvasGroup.alpha = Mathf.Clamp01(elapsed / duration);
                yield return null;
            }
            toastCanvasGroup.alpha = 1f;

            // Hold display
            yield return new WaitForSecondsRealtime(2.5f);

            // Fade Out
            elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                toastCanvasGroup.alpha = Mathf.Clamp01(1f - (elapsed / duration));
                yield return null;
            }
            toastCanvasGroup.alpha = 0f;
            toastRoot.SetActive(false);
            toastCoroutine = null;
        }

        private void EnsureToastUI()
        {
            if (toastRoot != null) return;

            // Buat overlay toast otomatis di bawah Canvas jika belum dipasang di Inspector.
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
            {
#if UNITY_2023_1_OR_NEWER
                canvas = FindFirstObjectByType<Canvas>();
#else
                canvas = FindObjectOfType<Canvas>();
#endif
            }

            if (canvas == null) return;

            GameObject toastGO = new GameObject("PrototypeToastNotification", typeof(RectTransform), typeof(CanvasGroup));
            toastGO.transform.SetParent(canvas.transform, false);

            RectTransform rt = toastGO.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.08f);
            rt.anchorMax = new Vector2(0.5f, 0.08f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(620f, 64f);

            Image bg = toastGO.AddComponent<Image>();
            bg.color = new Color(0.18f, 0.12f, 0.08f, 0.92f); // Menyesuaikan palet warna tema Utsuru
            bg.raycastTarget = false;

            GameObject textGO = new GameObject("ToastText", typeof(RectTransform));
            textGO.transform.SetParent(toastGO.transform, false);

            RectTransform textRt = textGO.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.sizeDelta = Vector2.zero;
            textRt.offsetMin = new Vector2(16f, 8f);
            textRt.offsetMax = new Vector2(-16f, -8f);

            TextMeshProUGUI tmp = textGO.AddComponent<TextMeshProUGUI>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = 20f;
            tmp.color = Color.white;
            tmp.raycastTarget = false;

            // Coba pasangkan aset font TMP jika tersedia di memori.
            TMP_FontAsset font = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().Length > 0 ?
                Resources.FindObjectsOfTypeAll<TMP_FontAsset>()[0] : null;
            if (font != null)
            {
                tmp.font = font;
            }

            toastRoot = toastGO;
            toastText = tmp;
            toastCanvasGroup = toastGO.GetComponent<CanvasGroup>();
            toastCanvasGroup.blocksRaycasts = false;
            toastCanvasGroup.interactable = false;
            toastRoot.SetActive(false);
        }

        #endregion

#if UNITY_EDITOR
        private void OnValidate()
        {
            AutoAssignReferences();
        }

        public void AutoAssignReferences()
        {
            Transform canvasTransform = transform;
            if (canvasTransform.GetComponent<Canvas>() == null)
            {
                var canvas = GetComponentInParent<Canvas>();
                if (canvas != null) canvasTransform = canvas.transform;
            }

            // Find Panels
            if (loginPanel == null)
            {
                var t = canvasTransform.Find("LoginPanel");
                if (t != null) loginPanel = t.gameObject;
            }
            if (signUpPanel == null)
            {
                var t = canvasTransform.Find("SignUpPanel");
                if (t != null) signUpPanel = t.gameObject;
            }
            if (emailSentPanel == null)
            {
                var t = canvasTransform.Find("EmailSentPanel");
                if (t != null) emailSentPanel = t.gameObject;
            }
            if (forgotPasswordPanel == null)
            {
                var t = canvasTransform.Find("ForgotPasswordPanel");
                if (t != null) forgotPasswordPanel = t.gameObject;
            }
            if (resetPasswordPanel == null)
            {
                var t = canvasTransform.Find("ResetPasswordPanel");
                if (t != null) resetPasswordPanel = t.gameObject;
            }

            // Auth Manager
            if (authManager == null)
            {
                authManager = GetComponent<AuthManager>();
                if (authManager == null) authManager = GetComponentInParent<AuthManager>();
                if (authManager == null) authManager = GetComponentInChildren<AuthManager>(true);
            }

            // Verification Email UI
            if (verificationEmailUI == null)
            {
                verificationEmailUI = GetComponentInChildren<VerificationEmailUI>(true);
            }

            // Login Panel Controls
            if (loginPanel != null)
            {
                if (loginButton == null)
                {
                    var t = loginPanel.transform.Find("Login-Button");
                    if (t != null) loginButton = t.GetComponent<Button>();
                }
                if (playAsGuestButton == null)
                {
                    var t = loginPanel.transform.Find("PlayAsGuest-Button");
                    if (t != null) playAsGuestButton = t.GetComponent<Button>();
                }
                if (signUpNavigationButton == null)
                {
                    var t = loginPanel.transform.Find("Sign-Up");
                    if (t != null) signUpNavigationButton = t.GetComponent<Button>();
                }
                if (forgotPasswordNavigationButton == null)
                {
                    var t = loginPanel.transform.Find("Forgot Password");
                    if (t != null) forgotPasswordNavigationButton = t.GetComponent<Button>();
                }
                if (loginEmailInput == null)
                {
                    var t = loginPanel.transform.Find("Email-Input") ?? loginPanel.transform.Find("Username-Input");
                    if (t != null) loginEmailInput = t.GetComponent<TMP_InputField>();
                }
                if (loginPasswordInput == null)
                {
                    var t = loginPanel.transform.Find("Password-Input");
                    if (t != null) loginPasswordInput = t.GetComponent<TMP_InputField>();
                }
                if (rememberMeToggle == null)
                {
                    var t = loginPanel.transform.Find("RememberMeCheck");
                    if (t != null) rememberMeToggle = t.GetComponent<Toggle>();
                }
                if (rememberMeTextButton == null)
                {
                    var t = loginPanel.transform.Find("Remember-me");
                    if (t != null) rememberMeTextButton = t.GetComponent<Button>();
                }
                if (incorrectCredentialsAlertBox == null)
                {
                    var t = loginPanel.transform.Find("IncorrectEmailPassword-Box");
                    if (t != null) incorrectCredentialsAlertBox = t.gameObject;
                }
            }

            // SignUp Panel Controls
            if (signUpPanel != null)
            {
                if (signUpBackToLoginButton == null)
                {
                    var t = signUpPanel.transform.Find("Login");
                    if (t != null) signUpBackToLoginButton = t.GetComponent<Button>();
                }
                if (signUpSubmitButton == null)
                {
                    var t = signUpPanel.transform.Find("Continue-Button");
                    if (t != null) signUpSubmitButton = t.GetComponent<Button>();
                }
                if (signUpUsernameInput == null)
                {
                    var t = signUpPanel.transform.Find("Password-Username");
                    if (t != null) signUpUsernameInput = t.GetComponent<TMP_InputField>();
                }
                if (signUpEmailInput == null)
                {
                    var t = signUpPanel.transform.Find("Email-Input");
                    if (t != null) signUpEmailInput = t.GetComponent<TMP_InputField>();
                }
                if (signUpPasswordInput == null)
                {
                    var t = signUpPanel.transform.Find("Password-Input");
                    if (t != null) signUpPasswordInput = t.GetComponent<TMP_InputField>();
                }
            }

            // Email Sent Panel Controls
            if (emailSentPanel != null)
            {
                if (emailSentBackToLoginButton == null)
                {
                    var t = emailSentPanel.transform.Find("GoBackToLoginButton");
                    if (t != null) emailSentBackToLoginButton = t.GetComponent<Button>();
                }
                if (resendVerificationEmailButton == null)
                {
                    var t = emailSentPanel.transform.Find("ResendVerification");
                    if (t != null) resendVerificationEmailButton = t.GetComponent<Button>();
                }
            }

            // Forgot Password Panel Controls
            if (forgotPasswordPanel != null)
            {
                if (forgotPasswordBackButton == null)
                {
                    var t = forgotPasswordPanel.transform.Find("GoBackToLogin");
                    if (t != null) forgotPasswordBackButton = t.GetComponent<Button>();
                }
                if (forgotPasswordSubmitButton == null)
                {
                    var t = forgotPasswordPanel.transform.Find("Continue-Button");
                    if (t != null) forgotPasswordSubmitButton = t.GetComponent<Button>();
                }
                if (forgotPasswordEmailInput == null)
                {
                    var t = forgotPasswordPanel.transform.Find("EnterEmail-Input");
                    if (t != null) forgotPasswordEmailInput = t.GetComponent<TMP_InputField>();
                }
            }

            // Reset Password Panel Controls
            if (resetPasswordPanel != null)
            {
                if (resetPasswordBackButton == null)
                {
                    var t = resetPasswordPanel.transform.Find("GoBackToLogin");
                    if (t != null) resetPasswordBackButton = t.GetComponent<Button>();
                }
                if (resetPasswordSubmitButton == null)
                {
                    var t = resetPasswordPanel.transform.Find("Continue-Button");
                    if (t != null) resetPasswordSubmitButton = t.GetComponent<Button>();
                }
                if (resetPasswordCodeInput == null)
                {
                    var t = resetPasswordPanel.transform.Find("ResetCode-Input");
                    if (t != null) resetPasswordCodeInput = t.GetComponent<TMP_InputField>();
                }
                if (resetPasswordNewInput == null)
                {
                    var t = resetPasswordPanel.transform.Find("NewPassword-Input");
                    if (t != null) resetPasswordNewInput = t.GetComponent<TMP_InputField>();
                }
                if (resetPasswordConfirmInput == null)
                {
                    var t = resetPasswordPanel.transform.Find("ConfirmPassword-Input");
                    if (t != null) resetPasswordConfirmInput = t.GetComponent<TMP_InputField>();
                }
            }
        }
#endif
    }
}
