using UnityEngine;
using TMPro;

namespace Utsuru.UI
{
    /// <summary>
    /// Menyalurkan alamat email dari form Sign Up agar tampil otomatis di layar EmailSentPanel ("cek email kamu").
    /// </summary>
    public class VerificationEmailUI : MonoBehaviour
    {
        [Header("Target UI References")]
        [Tooltip("The TMP InputField for email entry in SignUpPanel.")]
        [SerializeField] private TMP_InputField signUpEmailInput;

        [Tooltip("The TMP_Text component in EmailSentPanel displaying the destination email.")]
        [SerializeField] private TMP_Text emailDisplayText;

        [Header("Settings")]
        [Tooltip("Fallback email shown when no email was entered.")]
        [SerializeField] private string fallbackEmail = "user@example.com";

        public TMP_InputField SignUpEmailInput => signUpEmailInput;
        public TMP_Text EmailDisplayText => emailDisplayText;

        /// <summary>
        /// Membaca teks email yang diketik di SignUpPanel lalu menampilkannya di EmailSentPanel.
        /// </summary>
        public void SyncEmailFromSignUp()
        {
            if (signUpEmailInput != null)
            {
                SetEmail(signUpEmailInput.text);
            }
        }

        /// <summary>
        /// Mengubah teks tampilan alamat email pada EmailSentPanel.
        /// </summary>
        /// <param name="email">Alamat email yang akan ditampilkan.</param>
        public void SetEmail(string email)
        {
            if (emailDisplayText != null)
            {
                // Jika email kosong, tampilkan alamat cadangan (fallbackEmail); jika ada, rapikan spasinya.
                if (string.IsNullOrWhiteSpace(email))
                {
                    emailDisplayText.text = fallbackEmail;
                }
                else
                {
                    emailDisplayText.text = email.Trim();
                }
            }
        }

        /// <summary>
        /// Mengambil teks email yang saat ini diketik pada form Sign Up (dipakai juga saat tombol Resend diklik).
        /// </summary>
        public string GetEnteredSignUpEmail()
        {
            return signUpEmailInput != null ? signUpEmailInput.text.Trim() : string.Empty;
        }

#if UNITY_EDITOR
        // Otomatis mencari referensi objek input dan teks email di Canvas saat diedit di Unity Editor.
        private void OnValidate()
        {
            AutoAssignReferences();
        }

        public void AutoAssignReferences()
        {
            if (signUpEmailInput == null)
            {
                var inputGo = GameObject.Find("Canvas/SignUpPanel/Email-Input");
                if (inputGo != null)
                {
                    signUpEmailInput = inputGo.GetComponent<TMP_InputField>();
                }
            }

            if (emailDisplayText == null)
            {
                var textGo = GameObject.Find("Canvas/EmailSentPanel/youremail.com");
                if (textGo != null)
                {
                    emailDisplayText = textGo.GetComponent<TMP_Text>();
                }
            }
        }
#endif
    }
}
