using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Utsuru.UI
{
    /// <summary>
    /// Mengatur tombol ikon mata untuk menampilkan atau menyembunyikan teks password di kotak input,
    /// tanpa menghapus atau mengubah teks yang sudah diketik pemain.
    /// </summary>
    public class PasswordVisibilityToggle : MonoBehaviour
    {
        [Header("Target References")]
        [Tooltip("The TMP Input Field whose password visibility is toggled.")]
        [SerializeField] private TMP_InputField passwordInputField;

        [Tooltip("The Button component triggering the toggle.")]
        [SerializeField] private Button toggleButton;

        [Tooltip("The Image component displaying the eye icon.")]
        [SerializeField] private Image targetIconImage;

        [Header("Sprites")]
        [Tooltip("Sprite displayed when password is visible (Eye).")]
        [SerializeField] private Sprite eyeVisibleSprite;

        [Tooltip("Sprite displayed when password is hidden (Eye-Slash).")]
        [SerializeField] private Sprite eyeHiddenSprite;

        [Header("State")]
        // Status apakah password sedang terlihat (true) atau disembunyikan menjadi titik-titik (false).
        [SerializeField] private bool isPasswordVisible = false;

        public bool IsPasswordVisible => isPasswordVisible;

        private void Awake()
        {
            // 1. Cari otomatis komponen InputField, Button, dan Image jika belum diisi di Inspector.
            if (passwordInputField == null)
            {
                passwordInputField = GetComponentInParent<TMP_InputField>(true);
            }

            if (toggleButton == null)
            {
                toggleButton = GetComponent<Button>();
            }

            if (targetIconImage == null)
            {
                targetIconImage = GetComponent<Image>();
            }

            // 2. Muat sprite ikon mata (Eye / Eye-Slash) di Editor jika belum dipasang.
            if (eyeVisibleSprite == null)
            {
#if UNITY_EDITOR
                eyeVisibleSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Login-Page/Eye.png");
#endif
            }
            if (eyeHiddenSprite == null)
            {
#if UNITY_EDITOR
                eyeHiddenSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Login-Page/Eye-Slash.png");
#endif
            }

            // 3. Pasang listener klik tombol dengan pengaman agar tidak terdaftar ganda (jika sudah dipasang di Inspector).
            if (toggleButton != null)
            {
                toggleButton.onClick.RemoveListener(TogglePasswordVisibility);

                bool hasPersistentListener = false;
                for (int i = 0; i < toggleButton.onClick.GetPersistentEventCount(); i++)
                {
                    if (toggleButton.onClick.GetPersistentTarget(i) == (Object)this &&
                        toggleButton.onClick.GetPersistentMethodName(i) == nameof(TogglePasswordVisibility))
                    {
                        hasPersistentListener = true;
                        break;
                    }
                }

                if (!hasPersistentListener)
                {
                    toggleButton.onClick.AddListener(TogglePasswordVisibility);
                }
            }
        }

        private void OnEnable()
        {
            // Setiap kali panel dibuka ulang, kembalikan password ke kondisi tersembunyi (aman).
            SetPasswordVisibility(false);
        }

        /// <summary>
        /// Membalik status tampil/sembunyi password saat ikon mata diklik.
        /// </summary>
        public void TogglePasswordVisibility()
        {
            SetPasswordVisibility(!isPasswordVisible);
        }

        /// <summary>
        /// Mengatur secara langsung apakah password ditampilkan polos (visible = true) atau disensor (visible = false).
        /// </summary>
        /// <param name="visible">True untuk menampilkan teks asli, False untuk menyensor sebagai password.</param>
        public void SetPasswordVisibility(bool visible)
        {
            isPasswordVisible = visible;

            if (passwordInputField != null)
            {
                // Ubah tipe input antara Standard (polos) dan Password (titik-titik), lalu refresh tampilan teksnya.
                passwordInputField.contentType = visible ? TMP_InputField.ContentType.Standard : TMP_InputField.ContentType.Password;
                passwordInputField.inputType = visible ? TMP_InputField.InputType.Standard : TMP_InputField.InputType.Password;
                passwordInputField.ForceLabelUpdate();
            }

            if (targetIconImage != null)
            {
                // Tersembunyi = gambar Eye-Slash, Terlihat = gambar Eye.
                Sprite targetSprite = visible ? eyeVisibleSprite : eyeHiddenSprite;
                if (targetSprite != null)
                {
                    targetIconImage.sprite = targetSprite;
                }
            }
        }

#if UNITY_EDITOR
        // Otomatis mengisi referensi komponen saat diedit di Unity Editor (dikecualikan saat build .exe).
        private void OnValidate()
        {
            if (passwordInputField == null)
            {
                passwordInputField = GetComponentInParent<TMP_InputField>(true);
            }

            if (toggleButton == null)
            {
                toggleButton = GetComponent<Button>();
            }

            if (targetIconImage == null)
            {
                targetIconImage = GetComponent<Image>();
            }

            if (eyeVisibleSprite == null)
            {
                eyeVisibleSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Login-Page/Eye.png");
            }

            if (eyeHiddenSprite == null)
            {
                eyeHiddenSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Login-Page/Eye-Slash.png");
            }

            if (passwordInputField == null)
            {
                passwordInputField = GetComponentInParent<TMP_InputField>(true);
            }
        }
#endif
    }
}
