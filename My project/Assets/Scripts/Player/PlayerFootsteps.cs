// Mengimpor tipe inti Unity (MonoBehaviour, CharacterController, AudioSource, Physics, Raycast, Time, Random).
using UnityEngine;
// Mengimpor StarterAssets agar script bisa mengecek apakah FirstPersonController pemain sedang aktif atau dikunci.
using StarterAssets;

/// <summary>
/// Mengelola suara langkah kaki pemain berdasarkan jarak tempuh fisik (distance-based), bukan sekadar timer tetap.
/// Hasilnya ritme langkah otomatis melambat saat jalan santai, cepat saat sprint, dan langsung berhenti saat diam.
/// </summary>
// [RequireComponent] memaksa Unity memastikan CharacterController dan AudioSource selalu terpasang di objek Player.
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(AudioSource))]
public class PlayerFootsteps : MonoBehaviour
{
    [Header("Audio Clips")]
    [Tooltip("Daftar file suara langkah kaki")]
    [SerializeField] private AudioClip[] footstepClips; // Array kumpulan variasi suara langkah kaki agar diacak tiap langkah.
    [SerializeField] private AudioClip landingClip;     // Suara mendarat setelah jatuh/turun dari tempat lebih tinggi.

    [Header("Pengaturan Irama Langkah (Distance-Based)")]
    [Tooltip("Jarak langkah saat jalan santai (meter). Standar: 1.8m")]
    [SerializeField] private float walkStepDistance = 1.8f;   // Setiap menempuh X meter saat jalan, bunyikan 1 langkah.

    [Tooltip("Jarak langkah saat sprint/lari (meter). Standar: 2.3m")]
    [SerializeField] private float sprintStepDistance = 2.3f; // Jarak antar langkah sedikit lebih lebar saat berlari cepat.

    [Range(0f, 1f)]
    [SerializeField] private float footstepVolume = 0.35f;    // Volume suara langkah (35%).

    private CharacterController controller;       // Untuk membaca status pijakan (isGrounded) & kecepatan gerak (velocity).
    private FirstPersonController playerController; // Untuk mengecek apakah pemain boleh bergerak (tidak sedang dialog/pause).
    private AudioSource audioSource;              // Komponen pemutar efek suara.

    private float accumulatedDistance = 0f;       // Jarak tempuh yang terus dijumlahkan sebelum menyentuh batas targetDistance.
    private float airTime = 0f;                   // Berapa lama pemain berada di udara berturut-turut (detik).
    private bool wasGrounded = true;              // Menyimpan status pijakan pada frame sebelumnya untuk mendeteksi momen mendarat.

    private void Awake()
    {
        // Ambil referensi semua komponen di GameObject yang sama.
        controller = GetComponent<CharacterController>();
        playerController = GetComponent<FirstPersonController>();
        audioSource = GetComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f; // 0f = audio 2D penuh di kedua telinga pemain.

        EnsureFootstepClipsLoaded();
    }

    // Jika di Unity Editor array klip lupa diisi lewat Inspector, muat otomatis dari aset Starter Assets.
    private void EnsureFootstepClipsLoaded()
    {
#if UNITY_EDITOR
        bool hasClips = footstepClips != null && footstepClips.Length > 0;
        if (!hasClips)
        {
            var loaded = new System.Collections.Generic.List<AudioClip>();
            for (int i = 1; i <= 10; i++)
            {
                // Format ":00" mencetak angka 2 digit: 01, 02, ..., 10.
                string path = $"Assets/Starter Assets/Runtime/ThirdPersonController/Character/Sfx/Player_Footstep_{i:00}.wav";
                AudioClip clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null) loaded.Add(clip);
            }
            if (loaded.Count > 0)
            {
                footstepClips = loaded.ToArray();
                footstepVolume = Mathf.Max(footstepVolume, 0.4f);
            }
        }

        if (landingClip == null)
        {
            landingClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(
                "Assets/Starter Assets/Runtime/ThirdPersonController/Character/Sfx/Player_Land.wav");
        }
#endif
    }

    private void OnDisable()
     {
        // Jika script dimatikan, hentikan suara tersisa dan reset jarak langkah.
        if (audioSource != null && audioSource.isPlaying)
            audioSource.Stop();
        accumulatedDistance = 0f;
    }

    private void Update()
    {
        // 1. Jangan bunyikan langkah saat kontrol gerak pemain sedang dimatikan (mis. saat Cutscene atau Dialog NPC).
        if (playerController != null && !playerController.enabled)
        {
            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();
            accumulatedDistance = 0f;
            return;
        }

        // 2. Deteksi apakah kaki menyentuh tanah (kebal medan tidak rata / sambungan trotoar).
        // Toleransi raycast 0.35m ke bawah mencegah 'isGrounded' kedip sesaat saat melewati celah paving/undakan trotoar.
        bool isGrounded = controller.isGrounded || Physics.Raycast(transform.position, Vector3.down, 0.35f, ~0, QueryTriggerInteraction.Ignore);

        if (!isGrounded)
        {
            airTime += Time.deltaTime;
            wasGrounded = false;
            return; // Sedang tidak menapak tanah, hentikan hitungan langkah.
        }

        // 3. Deteksi momen mendarat: jika frame sebelumnya di udara (!wasGrounded) dan sekarang sudah menapak.
        // Hanya bunyikan landingClip jika melayang > 0.22 detik agar turun trotoar tipis tidak berbunyi suara jatuh.
        if (!wasGrounded)
        {
            if (airTime > 0.22f && landingClip != null)
            {
                audioSource.pitch = Random.Range(0.95f, 1.05f);
                audioSource.PlayOneShot(landingClip, footstepVolume);
            }
            airTime = 0f;
            wasGrounded = true;
            accumulatedDistance = 0f; // Reset agar irama langkah setelah mendarat tetap rapi.
        }

        // 4. Hitung laju gerak mendatar (sumbu X dan Z saja; abaikan sumbu Y naik-turun).
        Vector3 horizontalVel = new Vector3(controller.velocity.x, 0, controller.velocity.z);
        float currentSpeed = horizontalVel.magnitude; // Panjang vektor kecepatan = laju (meter/detik).

        // Hanya hitung langkah jika pemain benar-benar bergerak (> 0.5 m/s) untuk menghindari drift mikro.
        if (currentSpeed > 0.5f)
        {
            // Rumus fisika sederhana: jarak = kecepatan * waktu (Time.deltaTime).
            accumulatedDistance += currentSpeed * Time.deltaTime;

            // Tentukan batas jarak per langkah sesuai kecepatan jalan santai vs lari (sprint > 4.5 m/s).
            float targetDistance = (currentSpeed > 4.5f) ? sprintStepDistance : walkStepDistance;

            if (accumulatedDistance >= targetDistance)
            {
                PlayRandomFootstep();
                accumulatedDistance = 0f; // Nol-kan lagi untuk menghitung langkah berikutnya.
            }
        }
        else
        {
            // Saat berhenti sesaat, tahan akumulasi max 70% supaya begitu mulai jalan lagi langkah pertama langsung responsif (tidak delay).
            accumulatedDistance = Mathf.Min(accumulatedDistance, walkStepDistance * 0.7f);
        }
    }

    // Memilih 1 klip suara langkah secara acak dan memutarnya dengan sedikit variasi pitch supaya alami.
    private void PlayRandomFootstep()
    {
        if (footstepClips == null || footstepClips.Length == 0) return;

        AudioClip clip = footstepClips[Random.Range(0, footstepClips.Length)];
        audioSource.pitch = Random.Range(0.92f, 1.08f);
        audioSource.PlayOneShot(clip, footstepVolume);
    }
}
