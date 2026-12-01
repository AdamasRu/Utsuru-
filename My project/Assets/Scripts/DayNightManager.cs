// Mengimpor IEnumerator untuk menjalankan Coroutine transisi pergantian waktu.
using System.Collections;
// Mengimpor tipe inti Unity (MonoBehaviour, Material, RenderSettings, DynamicGI, Time).
using UnityEngine;
// Mengimpor StarterAssets agar kontrol FirstPersonController dan input gerak pemain dapat dikunci selama cutscene pergantian hari.
using StarterAssets;

/// <summary>
/// Pilihan tetap kondisi waktu di dalam kota Utsuru (Siang atau Malam).
/// </summary>
public enum TimeOfDayState
{
    Day,    // Kondisi Siang hari
    Night   // Kondisi Malam hari
}

/// <summary>
/// Pengatur siklus Siang dan Malam otomatis selama eksplorasi kota.
/// Menghitung mundur durasi tiap fase (dijeda saat pemain mengobrol dengan NPC), lalu memicu cutscene gelap
/// untuk mengganti lampu jalan/matahari, Material Skybox, pencahayaan URP, musik BGM, dan mengacak ulang NPC.
/// </summary>
public class DayNightManager : MonoBehaviour
{
    [Header("Waktu Siklus")]
    [Tooltip("Durasi siang/malam dalam menit (contoh: 5 untuk 5 menit, atau 0.2 untuk tes cepat)")]
    [SerializeField] private float durationInMinutes = 5f;  // Lama tiap fase siang/malam dalam satuan menit.
    public TimeOfDayState currentState = TimeOfDayState.Day; // Waktu aktif saat ini (bisa dibaca BGMManager).

    [Header("Referensi UI Cutscene")]
    [SerializeField] private CutsceneTransitionUI cutsceneUI; // Panel tirai transisi saat pergantian waktu.

    [Header("Referensi Player")]
    [SerializeField] private FirstPersonController playerController; // Untuk mengunci gerak selama transisi.
    [SerializeField] private StarterAssetsInputs playerInputs;       // Untuk mengenolkan input gerak agar karakter tidak terus meluncur.

    [Header("Lampu Siang & Malam")]
    [SerializeField] private GameObject lightDayObject;     // Kumpulan cahaya matahari & lampu siang.
    [SerializeField] private GameObject lightNightObject;   // Kumpulan cahaya bulan & lampu jalan malam.

    [Header("Skybox Materials")]
    [SerializeField] private Material daySkybox;            // Material langit siang hari.
    [SerializeField] private Material nightSkybox;          // Material langit malam hari.

    private float timer;                  // Hitung mundur waktu tersisa sebelum berganti (dalam detik).
    private bool isTransitioning = false; // Penanda sedang cutscene agar Update() tidak memulai transisi ganda.

    private void Start()
    {
        // Ubah satuan menit menjadi detik (1 menit = 60 detik).
        timer = durationInMinutes * 60f;

        // Terapkan lampu, skybox, dan BGM sesuai state awal (Siang).
        ApplyEnvironment(currentState);
    }

    private void Update()
    {
        // 1. Jangan jalankan hitungan mundur selama cutscene pergantian waktu sedang berlangsung.
        if (isTransitioning) return;

        // 2. PAUSE TIMER: Jangan kurangi waktu atau memotong percakapan jika pemain sedang berbicara dengan NPC!
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
            return;

        // Kurangi timer berdasar waktu antar frame (Time.deltaTime otomatis ikut berhenti saat Time.timeScale == 0 ketika Pause).
        timer -= Time.deltaTime;

        if (timer <= 0f)
        {
            StartCoroutine(StartTransitionRoutine());
        }
    }

    // Coroutine proses ganti siang <-> malam: kunci player -> gelap -> ubah lingkungan & respawn NPC -> terang -> buka kontrol player.
    private IEnumerator StartTransitionRoutine()
    {
        isTransitioning = true;

        // 1. Kunci kendali jalan dan langkah kaki pemain selama transisi berlangsung.
        SetPlayerControl(false);

        // Tentukan fase tujuan: jika sekarang Day maka targetnya Night (true); jika Night maka targetnya Day (false).
        bool targetIsNight = (currentState == TimeOfDayState.Day);

        // 2. Bungkus perubahan dunia ke dalam Action (fungsi titipan) untuk dijalankan oleh CutsceneTransitionUI saat layar hitam pekat.
        System.Action applyTransition = () =>
        {
            // BAGIAN INI DIEKSEKUSI TEPAT SAAT LAYAR SEDANG HITAM PEKAT
            currentState = targetIsNight ? TimeOfDayState.Night : TimeOfDayState.Day;
            ApplyEnvironment(currentState);

            // Kocok ulang NPC dengan model karakter & posisi baru supaya kota terasa hidup berganti jam!
            if (NPCSpawner.Instance != null)
            {
                NPCSpawner.Instance.SpawnRandomNPCs();
            }
        };

        if (cutsceneUI != null)
        {
            // Tunggu sampai seluruh animasi fade in -> hold -> fade out di CutsceneTransitionUI selesai.
            yield return StartCoroutine(cutsceneUI.PlayTransitionRoutine(targetIsNight, applyTransition));
        }
        else
        {
            // Fallback jika UI cutscene belum dipasangkan di Inspector.
            applyTransition();
        }

        // 3. Setelah transisi beres, reset hitung mundur & kembalikan kontrol gerak pemain.
        timer = durationInMinutes * 60f;
        SetPlayerControl(true);
        isTransitioning = false;
    }

    // Mengubah seluruh atmosfer visual dan musik sesuai TimeOfDayState (Day atau Night).
    private void ApplyEnvironment(TimeOfDayState state)
    {
        bool isNight = (state == TimeOfDayState.Night);

        // 1. Nyalakan lampu yang sesuai dan matikan lampu satunya.
        if (lightDayObject != null)
            lightDayObject.SetActive(!isNight);

        if (lightNightObject != null)
            lightNightObject.SetActive(isNight);

        // 2. Ganti Material Skybox & intensitas cahaya pantulan lingkungan (ambientIntensity).
        if (isNight && nightSkybox != null)
        {
            RenderSettings.skybox = nightSkybox;
            RenderSettings.ambientIntensity = 0.83f;
        }
        else if (!isNight && daySkybox != null)
        {
            RenderSettings.skybox = daySkybox;
            RenderSettings.ambientIntensity = 0.93f;
        }

        // 3. Perintahkan Unity memperbarui pantulan cahaya global (Global Illumination) sesuai skybox baru.
        DynamicGI.UpdateEnvironment();

        // 4. Kabari BGMManager untuk melakukan crossfade antara musik Siang dan musik Malam.
        Utsuru.Sound.BGMManager.Instance?.SetTimeOfDay(isNight);
    }

    // Mengaktifkan atau menonaktifkan kontrol berjalan pemain, suara langkah, serta mereset input gerak agar tidak meluncur.
    private void SetPlayerControl(bool isEnabled)
    {
        if (playerController != null)
        {
            playerController.enabled = isEnabled;

            PlayerFootsteps footsteps = playerController.GetComponent<PlayerFootsteps>();
            if (footsteps != null)
                footsteps.enabled = isEnabled;
        }

        // Netralkan input WASD menjadi nol ketika kontrol dikunci.
        if (playerInputs != null && !isEnabled)
            playerInputs.MoveInput(Vector2.zero);
    }
}
