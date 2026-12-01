// Mengimpor tipe inti Unity (MonoBehaviour, GameObject, Destroy).
using UnityEngine;
// Mengimpor TextMeshPro untuk label skor UI.
using TMPro;
// Mengimpor namespace sistem capture/kamera agar bisa mengakses PointRewardSystem.
using Utsuru.Capture;

/// <summary>
/// ScoreManager: Pengelola tampilan skor di UI Day_Showcase / Dialog NPC.
/// Bertindak sebagai "jembatan tampilan" yang terhubung langsung ke PointRewardSystem sebagai pusat data poin
/// agar poin dari dialog NPC tersimpan permanen ke LocalStorage dan otomatis menyamakan UI di HUD kamera/Store.
/// </summary>
public class ScoreManager : MonoBehaviour
{
    // Pola Singleton untuk akses mudah lewat ScoreManager.Instance.
    public static ScoreManager Instance { get; private set; }

    [SerializeField] private TMP_Text scoreText;                  // Label teks UI yang menampilkan angka poin total pemain.
    [SerializeField] private GameObject scoreBadgeRoot;           // GameObject pembungkus badge skor (jika ada).
    [SerializeField] private PointRewardSystem pointRewardSystem; // Referensi ke backend poin utama.
    [SerializeField] private string scoreFormat = "{0}";          // Format tampilan angka (mis. "{0}" atau "{0} Pts").

    // Nilai cadangan sementara di RAM hanya terpakai jika PointRewardSystem tidak ditemukan sama sekali di scene.
    private int fallbackScore = 0;

    /// <summary>
    /// Nilai skor total pemain saat ini. Selalu mencerminkan data aktual dari PointRewardSystem (atau fallbackScore jika null).
    /// </summary>
    public int currentScore => pointRewardSystem != null ? pointRewardSystem.Points : fallbackScore;

    private void Awake()
    {
        // Pola Singleton standar: simpan objek pertama sebagai Instance, hancurkan jika ada duplikat di scene yang sama.
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        FindAndBindPointSystem();
        ResolveScoreBadgeRoot();
    }

    private void Start()
    {
        // Cek ulang binding jika PointRewardSystem baru hidup setelah Awake ScoreManager.
        if (pointRewardSystem == null)
        {
            FindAndBindPointSystem();
        }
        ResolveScoreBadgeRoot();
        // Pastikan badge skor dalam kondisi aktif tampil saat permainan dimulai.
        if (scoreBadgeRoot != null && !scoreBadgeRoot.activeSelf)
        {
            scoreBadgeRoot.SetActive(true);
        }
        UpdateScoreUI();
    }

    // Mencari pembungkus (parent) label skor secara otomatis apabila belum diisi di Inspector.
    private void ResolveScoreBadgeRoot()
    {
        if (scoreBadgeRoot != null || scoreText == null) return;
        Transform parent = scoreText.transform.parent;
        // Jika induk bernama "ScoreBadge", gunakan induk itu sebagai root; jika tidak, pakai objek scoreText-nya sendiri.
        scoreBadgeRoot = (parent != null && parent.name == "ScoreBadge") ? parent.gameObject : scoreText.gameObject;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        // Wajib lepaskan langganan (unsubscribe) event OnPointsChanged agar tidak memicu error saat objek sudah hancur.
        if (pointRewardSystem != null)
        {
            pointRewardSystem.OnPointsChanged -= HandlePointsChanged;
        }
    }

    /// <summary>
    /// Menghubungkan ScoreManager dengan instance PointRewardSystem tertentu dan mendengarkan event perubahan nilai poin.
    /// </summary>
    public void BindPointRewardSystem(PointRewardSystem system)
    {
        // Lepas dulu langganan dari sistem lama jika sebelumnya pernah terhubung.
        if (pointRewardSystem != null)
        {
            pointRewardSystem.OnPointsChanged -= HandlePointsChanged;
        }

        pointRewardSystem = system;

        if (pointRewardSystem != null)
        {
            pointRewardSystem.OnPointsChanged += HandlePointsChanged;
            UpdateScoreUI(pointRewardSystem.Points);
        }
    }

    // Mencari PointRewardSystem aktif secara otomatis lalu mengikat event OnPointsChanged-nya.
    private void FindAndBindPointSystem()
    {
        if (pointRewardSystem == null)
        {
            // Operator "??": ambil Instance bila ada; jika belum, cari objeknya langsung di scene.
            pointRewardSystem = PointRewardSystem.Instance ?? FindFirstObjectByType<PointRewardSystem>();
        }

        if (pointRewardSystem != null)
        {
            // Pola aman '-=' lalu '+=' memastikan event handler tidak terdaftar dua kali.
            pointRewardSystem.OnPointsChanged -= HandlePointsChanged;
            pointRewardSystem.OnPointsChanged += HandlePointsChanged;
        }
    }

    // Callback yang otomatis terpanggil setiap kali PointRewardSystem mengirim event OnPointsChanged (mis. habis motret objek / beli tema Store).
    private void HandlePointsChanged(int totalPoints)
    {
        UpdateScoreUI(totalPoints);
    }

    /// <summary>
    /// Menambah skor (dipanggil dari interaksi dialog NPC pada DialogueManager).
    /// Skor diteruskan ke PointRewardSystem agar tersimpan persisten ke LocalStorage
    /// dan otomatis menyinkronkan seluruh UI (ScoreText, Store, dan CameraHUD).
    /// </summary>
    public void AddScore(int amount)
    {
        if (pointRewardSystem == null)
        {
            FindAndBindPointSystem();
        }

        if (pointRewardSystem != null)
        {
            pointRewardSystem.EarnPoints(amount);
        }
        else
        {
            // Jika hanya uji coba scene tanpa PointRewardSystem, simpan sementara di fallbackScore.
            fallbackScore += amount;
            UpdateScoreUI(fallbackScore);
        }
    }

    /// <summary>
    /// Memperbarui tulisan angka poin di label UI.
    /// Jika scoreToDisplay < 0 (default -1), otomatis mengambil nilai terbaru dari currentScore.
    /// </summary>
    public void UpdateScoreUI(int scoreToDisplay = -1)
    {
        int displayValue = scoreToDisplay >= 0 ? scoreToDisplay : currentScore;
        if (scoreText != null)
        {
            scoreText.text = string.IsNullOrEmpty(scoreFormat)
                ? displayValue.ToString()
                : string.Format(scoreFormat, displayValue);
        }
    }
}
