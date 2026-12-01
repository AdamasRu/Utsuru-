// Mengimpor tipe inti Unity (MonoBehaviour, Transform, Quaternion, Collider, CharacterController, Input).
using UnityEngine;
// Hanya aktif jika memakai paket Input System terbaru agar tombol [E] tetap terbaca di kedua sistem input.
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Komponen yang menempel pada setiap model 3D NPC di dunia.
/// Mengatur: (1) NPC menoleh halus ke arah pemain saat berada di dekatnya, (2) memunculkan prompt "[E] Talk",
/// dan (3) membuka DialogueManager saat pemain menekan tombol E.
/// </summary>
public class NPCInteractable : MonoBehaviour
{
    [Header("Data Soal")]
    [SerializeField] private NPCData npcData;            // Data percakapan & pilihan jawaban milik NPC ini.

    [Header("Pengaturan Menoleh")]
    [Tooltip("Kecepatan NPC memutar badan")]
    [SerializeField] private float rotationSpeed = 5f;   // Kecepatan interpolasi rotasi NPC saat menoleh ke pemain.

    private bool isPlayerNearby = false;                 // True ketika collider pemain berada di dalam area trigger NPC.
    private string npcNameOverride = "";                 // Nama karakter spesifik hasil penunjukan NPCSpawner.
    private Sprite npcAvatarOverride = null;             // Avatar portrait 2D hasil pencocokan preset karakter BoZo oleh NPCSpawner.
    private Transform playerTransform;                   // Menyimpan posisi Transform pemain selagi berada di dekat NPC.
    private Quaternion defaultRotation;                  // Menyimpan arah hadap awal NPC agar bisa balik lagi saat pemain menjauh.

    // '{ get; private set; }' -> bisa dibaca DialogueManager, hanya boleh diubah lewat MarkDialogueCompleted/SetNPCData di class ini.
    public bool HasCompletedDialogue { get; private set; }      // True jika pemain sudah selesai menjawab dialog NPC ini.
    public DialogueChoice CompletedChoice { get; private set; } // Menyimpan jawaban yang pernah dipilih pemain (untuk diulang bila diajak bicara lagi).

    private void Start()
    {
        // Rekam arah hadap awal NPC saat baru di-spawn.
        defaultRotation = transform.rotation;
    }

    private void Update()
    {
        HandleLookingAtPlayer();
        HandleInteractionInput();
    }

    // Memutar badan NPC agar menghadap ke pemain ketika dekat, lalu kembali ke arah asal ketika pemain pergi.
    private void HandleLookingAtPlayer()
    {
        if (isPlayerNearby && playerTransform != null)
        {
            // Hitung vektor arah dari posisi NPC ke posisi pemain.
            Vector3 directionToPlayer = playerTransform.position - transform.position;
            directionToPlayer.y = 0f; // Nol-kan sumbu Y supaya badan NPC tidak ikut mendongak/menunduk miring.

            if (directionToPlayer != Vector3.zero)
            {
                // Ubah vektor arah menjadi sudut rotasi target, lalu putar perlahan dengan Quaternion.Slerp.
                Quaternion targetRotation = Quaternion.LookRotation(directionToPlayer);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * rotationSpeed);
            }
        }
        else
        {
            // Kembalikan badan menghadap arah awal secara halus saat pemain pergi.
            transform.rotation = Quaternion.Slerp(transform.rotation, defaultRotation, Time.deltaTime * rotationSpeed);
        }
    }

    // Mendengarkan tombol E ketika pemain berada dalam jarak bicara dan tidak ada menu modal lain yang sedang terbuka.
    private void HandleInteractionInput()
    {
        if (!isPlayerNearby || npcData == null || DialogueManager.Instance == null)
            return;

        // Jangan buka dialog lagi jika dialog masih berlangsung atau baru saja ditutup di frame yang sama (mencegah langsung terbuka ulang saat tombol E dipakai menutup dialog!).
        if (DialogueManager.Instance.IsDialogueActive || DialogueManager.Instance.WasClosedThisFrame)
            return;

        // Jangan picu dialog jika pemain sedang membuka Pause Menu, Achievements, atau Store.
        if (PauseMenuManager.Instance != null && PauseMenuManager.Instance.IsPaused)
            return;
        if (Utsuru.Achievements.AchievementUIController.Instance != null && Utsuru.Achievements.AchievementUIController.Instance.IsOpen)
            return;
        if (Utsuru.Store.StoreUIController.Instance != null && Utsuru.Store.StoreUIController.Instance.IsOpen)
            return;

        // Baca tombol E dari Legacy Input maupun Input System baru.
        bool ePressed = Input.GetKeyDown(KeyCode.E);
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            ePressed = true;
#endif

        if (ePressed)
        {
            DialogueManager.Instance.StartDialogue(npcData, npcNameOverride, npcAvatarOverride, this);
        }
    }

    /// <summary>
    /// Mengisi paket soal, nama, dan portrait ke NPC ini (biasanya dipanggil oleh NPCSpawner tepat setelah Instantiate).
    /// </summary>
    public void SetNPCData(NPCData data, string characterName = "", Sprite avatar = null)
    {
        npcData = data;
        npcNameOverride = characterName;
        npcAvatarOverride = avatar;
        HasCompletedDialogue = false;
        CompletedChoice = default;
    }

    /// <summary>
    /// Menandai bahwa pemain sudah menyelesaikan pertanyaan NPC ini dengan pilihan jawaban tertentu.
    /// </summary>
    public void MarkDialogueCompleted(DialogueChoice chosenResponse)
    {
        HasCompletedDialogue = true;
        CompletedChoice = chosenResponse;
    }

    // Dipanggil otomatis Unity saat sebuah Collider (misalnya pemain) masuk ke dalam Trigger Collider milik NPC ini.
    private void OnTriggerEnter(Collider other)
    {
        CharacterController cc = other.GetComponentInParent<CharacterController>();
        // Pastikan yang masuk benar-benar GameObject bertag "Player".
        if ((cc != null && cc.CompareTag("Player")) || other.CompareTag("Player"))
        {
            isPlayerNearby = true;
            playerTransform = (cc != null) ? cc.transform : other.transform;

            // Munculkan petunjuk interaksi "[E] Talk" di layar.
            if (DialogueManager.Instance != null)
                DialogueManager.Instance.ShowInteractionPrompt(true);
        }
    }

    // Dipanggil otomatis Unity saat Collider pemain berjalan keluar menjauh dari Trigger Collider NPC ini.
    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player") || (playerTransform != null && other.transform.IsChildOf(playerTransform)))
        {
            isPlayerNearby = false;
            playerTransform = null;

            // Sembunyikan kembali petunjuk "[E] Talk" saat pemain menjauh.
            if (DialogueManager.Instance != null)
                DialogueManager.Instance.ShowInteractionPrompt(false);
        }
    }
}
