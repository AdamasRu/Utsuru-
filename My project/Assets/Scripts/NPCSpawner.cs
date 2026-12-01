// Mengimpor List untuk mengelola daftar NPC aktif, lokasi tersedia, dan preset karakter anti-kembar.
using System.Collections.Generic;
// Mengimpor tipe inti Unity (MonoBehaviour, Transform, Vector3, Quaternion, Physics, Random, GameObject).
using UnityEngine;
// Mengimpor namespace sistem kostum karakter modular BoZo agar NPC memakai penampilan berbeda-beda.
using Bozo.ModularCharacters;

/// <summary>
/// Mewakili satu titik lokasi spawn NPC di dunia kota beserta daftar skenario soal NPC yang relevan dengan lokasi tersebut
/// (contoh: di depan Vending Machine membicarakan uang koin, di depan Toko membicarakan belanja).
/// </summary>
[System.Serializable]
public class ContextualSpawnPoint
{
    [Tooltip("Nama penanda (contoh: Depan Vending Machine, Dekat Sepeda, dsb.)")]
    public string locationName = "Lokasi Baru";

    [Tooltip("Transform titik spawn di jalan/trotoar")]
    public Transform pointTransform;       // Lokasi koordinat & arah hadap di dunia 3D.

    [Tooltip("Daftar soal khusus yang relevan dengan lokasi ini")]
    public NPCData[] locationQuestions;    // Kumpulan pertanyaan yang cocok dengan objek sekitar titik spawn ini.
}

/// <summary>
/// Memunculkan (spawn) sejumlah NPC secara acak di berbagai titik kota dengan jaminan:
/// 1. Tidak ada dua NPC muncul di lokasi yang sama.
/// 2. Tidak ada tampilan karakter (preset BoZo) yang kembar pada saat bersamaan.
/// 3. Posisi dan arah hadap Point_1..Point_11 tetap kanonis walau terjadi merge Git antar anggota tim.
/// 4. Kaki NPC menempel akurat di permukaan trotoar/tanah memakai Raycast ke bawah (Ground Snapping).
/// </summary>
public class NPCSpawner : MonoBehaviour
{
    // Pola Singleton agar manager lain dapat mengakses NPCSpawner.Instance dengan mudah.
    public static NPCSpawner Instance { get; private set; }

    [Header("Prefab NPC")]
    [SerializeField] private GameObject npcPrefab; // Template objek NPC yang memiliki OutfitSystem & NPCInteractable.

    [Header("Titik Spawn & Soal Berdasarkan Lokasi")]
    [SerializeField] public ContextualSpawnPoint[] spawnLocations; // Daftar semua titik spawn yang tersedia di peta.

    [Tooltip("Berapa banyak NPC yang ingin dimunculkan bersamaan")]
    [SerializeField] private int numberOfNpcs = 7;                 // Target maksimal NPC yang muncul dalam 1 sesi main.

    [Header("Kunci Posisi & Arah Spawn (Anti-Geser Saat Merge)")]
    [Tooltip("Jika aktif, seluruh titik spawn Point_1..Point_11 selalu dikunci ke posisi & arah hadap kanonis scene saat ini di branch mana pun.")]
    [SerializeField] private bool lockCanonicalSpawnPoints = true; // Pengaman agar koordinat spawn tidak bergeser akibat konflik scene merge.

    // Data kanonis tetap untuk setiap titik Point_1..Point_11 (nama titik, lokasi, posisi XYZ, rotasi Quaternion, dan kalimat Jepang baku).
    private struct CanonicalSpawnPointData
    {
        public string pointName;
        public string locationName;
        public Vector3 position;
        public Quaternion rotation;
        public string questionJapanese;

        // Constructor untuk mengisi nilai CanonicalSpawnPointData dengan ringkas dalam 1 baris.
        public CanonicalSpawnPointData(string pointName, string locationName, Vector3 position, Quaternion rotation, string questionJapanese)
        {
            this.pointName = pointName;
            this.locationName = locationName;
            this.position = position;
            this.rotation = rotation;
            this.questionJapanese = questionJapanese;
        }
    }

    // Tabel koordinat dan pertanyaan kanonis untuk 11 titik di jalanan kota Day_Showcase.
    private static readonly CanonicalSpawnPointData[] CanonicalSpawnPoints = new CanonicalSpawnPointData[]
    {
        new CanonicalSpawnPointData("Point_1",  "VendingMachine",  new Vector3(-4.648f,  0.05f,  24.69f),  new Quaternion(0f, -0.1784914f,  0f,  0.9839415f),  "「自販機にお札が入らないな…小銭持ってる？」"),
        new CanonicalSpawnPointData("Point_2",  "Toko",            new Vector3( 5.71f,   0.05f,  13.09f),  new Quaternion(0f,  0.69232297f, 0f, -0.72158784f), "「いらっしゃい！何を探しているのかい？」"),
        new CanonicalSpawnPointData("Point_3",  "Sampah",          new Vector3(-6.029f,  0.05f,  -0.3f),    new Quaternion(0f,  0f,          0f,  1f),          "「ペットボトルのキャップは外して捨てるんだっけ？」"),
        new CanonicalSpawnPointData("Point_4",  "Bunga",           new Vector3(-3.163f,  0.05f,  34.684f), new Quaternion(0f, -0.901942f,   0f,  0.4318573f),  "「このお花、綺麗に咲いたでしょう？」"),
        new CanonicalSpawnPointData("Point_5",  "Mobil",           new Vector3( 1.402f,  0.05f, -37.65f),  new Quaternion(0f,  0f,          0f,  1f),          "「ここに少し車を止めても平気かな？」"),
        new CanonicalSpawnPointData("Point_6",  "Zebracross",      new Vector3( 3.12f,   0.05f, -16.57f),  new Quaternion(0f, -0.68627435f, 0f,  0.72734284f), "「いい天気ですね。どちらへお出かけですか？」"),
        new CanonicalSpawnPointData("Point_7",  "VendingMachine2", new Vector3(17.664f,  0.05f,  -9.66f),  new Quaternion(0f, -0.12609576f, 0f,  0.9920181f),  "「喉が渇いたな。どっちがいいと思う？」"),
        new CanonicalSpawnPointData("Point_8",  "TokoTutup",       new Vector3(63.804f,  0.126f, -14.448f), new Quaternion(0f,  0.40020856f, 0f,  0.9164241f),  "「シャッターが閉まってる…今日休みかな？」"),
        new CanonicalSpawnPointData("Point_9",  "PipadanGas",      new Vector3(-11.46f,  0.05f, -10.49f),  new Quaternion(0f,  0f,          0f,  1f),          "「壁にガスメーターがたくさん並んでいて面白いね。」"),
        new CanonicalSpawnPointData("Point_10", "Sampah2",         new Vector3(-37.16f,  0.05f, -16.73f),  new Quaternion(0f,  0.7279224f,  0f,  0.68565965f), "「青いゴミ箱があるね。今日は資源ごみの日？」"),
        new CanonicalSpawnPointData("Point_11", "LampuMerah",      new Vector3(-2.706f,  0.05f,  47.562f), new Quaternion(0f,  0.7020071f,  0f,  0.71216995f), "「車は通ってないけど、青になるまで待とうね。」"),
    };

    [Header("Preset Karakter BoZo (11 Karakter)")]
    [SerializeField] private DataObject[] characterPresets;   // Preset outfit & bentuk karakter 3D.

    [Header("Foto Avatar Karakter BoZo (Sesuai Model 3D)")]
    [SerializeField] private Sprite[] characterAvatars;       // Foto avatar 2D yang namanya dicocokkan dengan nama preset.

    // Menyimpan daftar GameObject NPC yang sedang muncul di scene saat ini agar mudah dibersihkan saat respawn.
    private List<GameObject> activeNPCs = new List<GameObject>();

    private void Awake()
    {
        if (Instance == null) Instance = this;
        // Kunci koordinat titik spawn lebih awal sebelum Start() menjalankan pemunculan NPC.
        if (lockCanonicalSpawnPoints)
        {
            ApplyCanonicalSpawnPoints(this);
        }
    }

    private void Start()
    {
        // Mulai memunculkan NPC acak saat permainan berjalan.
        SpawnRandomNPCs();
    }

    // [ContextMenu] menambahkan menu klik kanan langsung pada komponen NPCSpawner di Inspector Editor Unity!
    [ContextMenu("Kunci Ulang Titik & Arah Hadap Spawn Saat Ini")]
    public void EnforceCanonicalSpawnPointsContextMenu()
    {
        ApplyCanonicalSpawnPoints(this);
    }

    /// <summary>
    /// Memastikan parent 'SpawnPoints' dan anak-anak Point_1..Point_11 berada tepat di koordinat dan rotasi kanonisnya.
    /// Mengembalikan true jika ada posisi/referensi yang diperbaiki.
    /// </summary>
    public static bool ApplyCanonicalSpawnPoints(NPCSpawner spawner)
    {
        if (spawner == null) return false;
        bool changed = false;

        // 1. Cari GameObject induk "SpawnPoints" yang membungkus titik-titik spawn.
        GameObject spawnPointsParent = null;
        if (spawner.spawnLocations != null)
        {
            foreach (var loc in spawner.spawnLocations)
            {
                if (loc != null && loc.pointTransform != null && loc.pointTransform.parent != null && loc.pointTransform.parent.name == "SpawnPoints")
                {
                    spawnPointsParent = loc.pointTransform.parent.gameObject;
                    break;
                }
            }
        }
        if (spawnPointsParent == null)
        {
            spawnPointsParent = GameObject.Find("SpawnPoints");
        }
        if (spawnPointsParent == null)
        {
            spawnPointsParent = new GameObject("SpawnPoints");
            changed = true;
        }

        // Pastikan induk 'SpawnPoints' berada di titik pusat (0,0,0), tanpa rotasi, skala 1 agar koordinat anak akurat.
        Transform parentTr = spawnPointsParent.transform;
        if ((parentTr.position - Vector3.zero).sqrMagnitude > 1e-6f ||
            Quaternion.Angle(parentTr.rotation, Quaternion.identity) > 0.001f ||
            (parentTr.localScale - Vector3.one).sqrMagnitude > 1e-6f)
        {
            parentTr.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            parentTr.localScale = Vector3.one;
            changed = true;
        }

        // 2. Cocokkan / buat masing-masing titik Point_1..Point_11 dan paksa ke posisi kanonis.
        Transform[] canonicalTransforms = new Transform[CanonicalSpawnPoints.Length];
        for (int i = 0; i < CanonicalSpawnPoints.Length; i++)
        {
            CanonicalSpawnPointData data = CanonicalSpawnPoints[i];
            Transform pt = parentTr.Find(data.pointName);
            if (pt == null)
            {
                GameObject ptObj = new GameObject(data.pointName);
                ptObj.transform.SetParent(parentTr, false);
                pt = ptObj.transform;
                changed = true;
            }

            if ((pt.position - data.position).sqrMagnitude > 1e-6f ||
                Quaternion.Angle(pt.rotation, data.rotation) > 0.001f ||
                (pt.localScale - Vector3.one).sqrMagnitude > 1e-6f)
            {
                pt.SetPositionAndRotation(data.position, data.rotation);
                pt.localScale = Vector3.one;
                changed = true;
            }

            canonicalTransforms[i] = pt;
        }

        // 3. Pastikan panjang array spawnLocations di Inspector minimal memuat seluruh titik kanonis.
        if (spawner.spawnLocations == null || spawner.spawnLocations.Length < CanonicalSpawnPoints.Length)
        {
            System.Array.Resize(ref spawner.spawnLocations, CanonicalSpawnPoints.Length);
            changed = true;
        }

        // 4. Tautkan setiap elemen spawnLocations ke Transform Point_i yang sesuai berdasarkan nama lokasi.
        for (int i = 0; i < spawner.spawnLocations.Length; i++)
        {
            if (spawner.spawnLocations[i] == null)
            {
                spawner.spawnLocations[i] = new ContextualSpawnPoint();
                changed = true;
            }

            int targetIdx = i < CanonicalSpawnPoints.Length ? i : -1;
            string currentLocName = spawner.spawnLocations[i].locationName;
            if (!string.IsNullOrEmpty(currentLocName))
            {
                for (int k = 0; k < CanonicalSpawnPoints.Length; k++)
                {
                    if (string.Equals(currentLocName.Trim(), CanonicalSpawnPoints[k].locationName, System.StringComparison.OrdinalIgnoreCase))
                    {
                        targetIdx = k;
                        break;
                    }
                }
            }

            if (targetIdx >= 0 && targetIdx < canonicalTransforms.Length)
            {
                if (string.IsNullOrEmpty(currentLocName) || currentLocName == "Lokasi Baru")
                {
                    spawner.spawnLocations[i].locationName = CanonicalSpawnPoints[targetIdx].locationName;
                    changed = true;
                }

                if (spawner.spawnLocations[i].pointTransform != canonicalTransforms[targetIdx])
                {
                    spawner.spawnLocations[i].pointTransform = canonicalTransforms[targetIdx];
                    changed = true;
                }
            }
        }

        // Operator "|=" menggabungkan hasil boolean dengan OR agar nilai 'changed' tetap true jika salah satu langkah mengubah sesuatu.
        changed |= EnsureCanonicalQuestionJapanese(spawner);
        return changed;
    }

    /// <summary>
    /// Mengisi otomatis field questionJapanese yang masih kosong dari tabel kanonis berdasarkan lokasi spawn.
    /// </summary>
    public static bool EnsureCanonicalQuestionJapanese(NPCSpawner spawner)
    {
        if (spawner == null || spawner.spawnLocations == null) return false;
        bool changed = false;

        for (int i = 0; i < spawner.spawnLocations.Length; i++)
        {
            ContextualSpawnPoint loc = spawner.spawnLocations[i];
            if (loc == null || loc.locationQuestions == null || loc.locationQuestions.Length == 0) continue;

            int canonicalIdx = -1;
            if (!string.IsNullOrEmpty(loc.locationName))
            {
                string trimmed = loc.locationName.Trim();
                for (int k = 0; k < CanonicalSpawnPoints.Length; k++)
                {
                    if (string.Equals(trimmed, CanonicalSpawnPoints[k].locationName, System.StringComparison.OrdinalIgnoreCase))
                    {
                        canonicalIdx = k;
                        break;
                    }
                }
            }
            if (canonicalIdx < 0 && i < CanonicalSpawnPoints.Length)
            {
                canonicalIdx = i;
            }
            if (canonicalIdx < 0) continue;

            string canonicalJp = CanonicalSpawnPoints[canonicalIdx].questionJapanese;
            for (int q = 0; q < loc.locationQuestions.Length; q++)
            {
                NPCData data = loc.locationQuestions[q];
                if (data != null && string.IsNullOrEmpty(data.questionJapanese))
                {
                    data.questionJapanese = canonicalJp;
                    changed = true;
                }
            }
        }

        return changed;
    }

    /// <summary>
    /// Memunculkan NPC baru secara acak tanpa mengulang lokasi ataupun karakter kembar dalam satu kali spawn.
    /// </summary>
    public void SpawnRandomNPCs()
    {
        if (lockCanonicalSpawnPoints)
        {
            ApplyCanonicalSpawnPoints(this);
        }
        else
        {
            EnsureCanonicalQuestionJapanese(this);
        }

        // 1. Bersihkan seluruh NPC dari sesi spawn sebelumnya agar tidak bertumpuk.
        foreach (var npc in activeNPCs)
        {
            if (npc != null) Destroy(npc);
        }
        activeNPCs.Clear();

        if (spawnLocations == null || spawnLocations.Length == 0 || npcPrefab == null || characterPresets == null || characterPresets.Length == 0)
        {
            Debug.LogWarning("[NPCSpawner] Pastikan prefab, preset BoZo, dan spawn locations sudah terisi!");
            return;
        }

        // 2. Buat salinan daftar lokasi agar saat dihapus dari 'availableLocations', data asli spawnLocations tetap utuh.
        List<ContextualSpawnPoint> availableLocations = new List<ContextualSpawnPoint>(spawnLocations);
        int spawnCount = Mathf.Min(numberOfNpcs, availableLocations.Count);

        // KUNCI ANTI-KEMBAR: Buat salinan daftar karakter BoZo yang langsung dicoret begitu dipilih.
        List<DataObject> availablePresets = new List<DataObject>(characterPresets);

        for (int i = 0; i < spawnCount; i++)
        {
            int randomIndex = Random.Range(0, availableLocations.Count);
            ContextualSpawnPoint chosenLoc = availableLocations[randomIndex];
            availableLocations.RemoveAt(randomIndex); // Coret lokasi terpilih agar 1 titik tidak ditempati 2 orang.

            if (chosenLoc.pointTransform == null) continue;

            // 3. Ground Snapping aman: tembak Raycast sedikit dari atas (y + 0.5m) ke bawah untuk menempelkan kaki ke trotoar.
            // Dibatasi hanya toleransi tipis (+0.15m .. -0.35m) agar NPC tidak salah naik ke atas pagar atau mobil terdekat.
            Vector3 spawnPos = chosenLoc.pointTransform.position;
            Vector3 rayStart = spawnPos + Vector3.up * 0.5f;
            if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 1.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.point.y <= spawnPos.y + 0.15f && hit.point.y >= spawnPos.y - 0.35f)
                {
                    spawnPos.y = hit.point.y;
                }
            }

            // 4. Instansiasi (munculkan) prefab NPC di koordinat & arah hadap titik spawn.
            GameObject newNPC = Instantiate(npcPrefab, spawnPos, chosenLoc.pointTransform.rotation);
            activeNPCs.Add(newNPC);

            // 5. Pilih preset karakter 3D unik (Anti-Kembar).
            if (availablePresets.Count == 0)
                availablePresets = new List<DataObject>(characterPresets); // Isi ulang hanya bila jumlah NPC lebih banyak daripada jumlah preset.

            int presetIndex = Random.Range(0, availablePresets.Count);
            DataObject chosenPreset = availablePresets[presetIndex];
            availablePresets.RemoveAt(presetIndex); // Hapus preset terpilih agar tidak terpakai NPC berikutnya!

            // Muat pakaian & penampilan BoZo ke model 3D NPC yang baru dibuat.
            OutfitSystem outfit = newNPC.GetComponentInChildren<OutfitSystem>();
            if (outfit != null && chosenPreset != null)
            {
                outfit.LoadFromObject(chosenPreset);
            }

            // 6. Pilih satu skenario soal secara acak yang khusus dibuat untuk lokasi tersebut, lalu kirim ke NPCInteractable.
            NPCInteractable interactable = newNPC.GetComponent<NPCInteractable>();
            if (interactable != null && chosenLoc.locationQuestions != null && chosenLoc.locationQuestions.Length > 0)
            {
                NPCData chosenQuestion = chosenLoc.locationQuestions[Random.Range(0, chosenLoc.locationQuestions.Length)];
                
                // Format nama tampilan sesuai desain Figma: "Nama (Katakana)".
                string characterName = GetFigmaFormattedName(chosenQuestion.npcName);
                // Ambil sprite avatar 2D yang cocok dengan nama model 3D BoZo terpilih.
                Sprite avatarSprite = (chosenPreset != null) ? GetAvatarForPreset(chosenPreset.name) : chosenQuestion.avatarPortrait;

                interactable.SetNPCData(chosenQuestion, characterName, avatarSprite);
            }
        }
    }

    /// <summary>
    /// Memformat nama NPC dasar menjadi gaya dwibahasa sesuai UI Figma (contoh: "Aoi" -> "Aoi (アオイ)").
    /// </summary>
    public static string GetFigmaFormattedName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "Hana (ハナ)";
        name = name.Trim();

        switch (name)
        {
            case "Aoi": return "Aoi (アオイ)";
            case "Ren": return "Ren (レン)";
            case "Sora": return "Sora (ソラ)";
            case "Kaoru": return "Kaoru (カオル)";
            case "Makoto": return "Makoto (マコト)";
            case "Haru": return "Haru (ハル)";
            case "Hikaru": return "Hikaru (ヒカル)";
            case "Yuuki": return "Yuuki (ユウキ)";
            case "Ibuki": return "Ibuki (イブキ)";
            case "Chihiro": return "Chihiro (チヒロ)";
            case "Rin": return "Rin (リン)";
            case "Natsuki": return "Natsuki (ナツキ)";
            case "Hana": return "Hana (ハナ)";
            default:
                // Jika sudah mengandung tanda kurung "(...)", kembalikan apa adanya.
                if (name.Contains("(") && name.Contains(")")) return name;
                return name;
        }
    }

    /// <summary>
    /// Mencari foto avatar 2D di array characterAvatars yang namanya sama (tidak peduli huruf besar/kecil) dengan nama preset BoZo.
    /// </summary>
    public Sprite GetAvatarForPreset(string presetName)
    {
        if (characterAvatars != null)
        {
            foreach (var s in characterAvatars)
            {
                if (s != null && s.name.Equals(presetName, System.StringComparison.OrdinalIgnoreCase))
                    return s;
            }
        }
        return null;
    }
}
