// Mengimpor koleksi generik seperti HashSet dan List untuk melacak tombol yang sudah dipasang suara.
using System.Collections.Generic;
// Mengimpor tipe inti Unity (MonoBehaviour, GameObject, AudioSource, AudioClip, Time, Input, dll.).
using UnityEngine;
// Mengimpor sistem deteksi input UI Unity (EventSystem, RaycastResult, PointerEventData).
using UnityEngine.EventSystems;
// Mengimpor pengelola perpindahan scene agar manager ini tahu kapan scene baru selesai dimuat.
using UnityEngine.SceneManagement;
// Mengimpor komponen UI Unity, khususnya tipe Button.
using UnityEngine.UI;
// Blok #if UNITY_EDITOR hanya ikut dikompilasi saat berada di dalam Unity Editor (tidak ikut ke build .exe).
#if UNITY_EDITOR
using UnityEditor;
#endif
// Blok #if ENABLE_INPUT_SYSTEM aktif jika proyek memakai paket Input System baru milik Unity.
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Namespace mengelompokkan script berdasarkan modul agar rapi dan tidak bentrok nama class.
namespace Utsuru.Sound
{
    /// <summary>
    /// Pengelola suara klik tombol UI secara global ("satu pintu" untuk seluruh tombol di semua scene).
    /// Otomatis memasang SFX klik kayu ke semua Button, KECUALI tombol yang sudah punya suara khusus
    /// (tombol di dalam buku Dictionary, tombol kamera, pemutar audio/voice, dan backdrop dimmer).
    /// Tetap berbunyi walaupun game di-pause (Time.timeScale == 0) dan tetap hidup lintas scene.
    /// </summary>
    // [DefaultExecutionOrder(-45)] menyuruh Unity menjalankan Awake/OnEnable script ini lebih awal (-45 < 0).
    [DefaultExecutionOrder(-45)]
    public class GlobalButtonSoundManager : MonoBehaviour
    {
        // Pola Singleton: '{ get; private set; }' artinya script lain boleh MEMBACA Instance, tapi hanya class ini yang bisa MENGUBAH-nya.
        public static GlobalButtonSoundManager Instance { get; private set; }

        // [Header(...)] membuat judul pemisah di Inspector Unity agar mudah dibaca.
        [Header("Audio Source & Clip")]
        // [SerializeField] membuat variabel private tetap tampil & bisa diisi lewat Inspector tanpa membuka akses ubah ke script lain (Enkapsulasi OOP).
        [SerializeField] private AudioSource audioSource;        // Komponen pemutar suara.
        [SerializeField] private AudioClip buttonClickClip;      // File audio klik kayu yang akan diputar.

        [Header("Pengaturan Volume & Variasi")]
        // [Range(0f, 1f)] membatasi nilai slider di Inspector hanya antara 0 sampai 1.
        [Range(0f, 1f)]
        [SerializeField] private float clickVolume = 0.85f;      // Keras-pelannya suara klik (0.85 = 85%).
        [SerializeField] private bool randomizePitch = true;     // Jika true, nada suara sedikit diacak tiap klik agar tidak monoton.
        [SerializeField] private float pitchVariation = 0.03f;   // Besar acakan nada (+/- 0.03 dari nada normal 1.0).

        // HashSet menyimpan kumpulan ID tombol unik agar satu tombol tidak dipasangi listener klik berkali-kali.
        private readonly HashSet<int> boundButtonIds = new HashSet<int>();
        // List menampung hasil raycast (tembakan titik mouse ke elemen UI) dengan kapasitas awal 16 agar hemat memori.
        private readonly List<RaycastResult> pointerRaycastResults = new List<RaycastResult>(16);
        // Objek data posisi pointer yang dipakai ulang setiap pengecekan (mencegah pemborosan RAM / garbage collection).
        private PointerEventData reusablePointerEventData;
        // Menyimpan nomor frame terakhir suara diputar agar 1 klik tidak memutar 2 suara bersamaan di frame yang sama.
        private int lastPlayedFrame = -1;

        // 'const' = nilai tetap yang tidak bisa berubah saat runtime.
        private const string PrefabResourcePath = "Audio/GlobalButtonSoundManager";
        private const string ClipAssetPath = "Assets/Sounds/chisper-ui-click-wooden-634791.mp3";

        // [RuntimeInitializeOnLoadMethod] memerintahkan Unity memanggil fungsi static ini otomatis tepat setelah scene pertama dimuat,
        // bahkan jika kita lupa menaruh prefab GlobalButtonSoundManager di scene tersebut!
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitializeAtRuntime()
        {
            // Jika Instance sudah hidup di memori, tidak perlu buat baru.
            if (Instance != null) return;

            // Cari di scene (termasuk GameObject yang nonaktif / Include) apakah sudah ada objek dengan script ini.
            var existing = FindFirstObjectByType<GlobalButtonSoundManager>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Instance = existing;
                DontDestroyOnLoad(existing.gameObject); // Pertahankan agar tidak hancur saat pindah scene.
                return;
            }

            // Jika belum ada di scene, coba muat dari folder Assets/Resources/Audio/GlobalButtonSoundManager.
            GameObject prefab = Resources.Load<GameObject>(PrefabResourcePath);
            if (prefab != null)
            {
                GameObject instanceGo = Instantiate(prefab);
                instanceGo.name = "[Auto_GlobalButtonSoundManager]";
                DontDestroyOnLoad(instanceGo);
                return;
            }

            // Fallback terakhir: buat GameObject kosong baru dan tempelkan script ini secara otomatis lewat kode.
            var soundObj = new GameObject("[Auto_GlobalButtonSoundManager]");
            soundObj.AddComponent<GlobalButtonSoundManager>();
            DontDestroyOnLoad(soundObj);
        }

        // Awake() dipanggil Unity paling awal 1x saat objek hidup.
        private void Awake()
        {
            // Pola Singleton: pastikan hanya ada 1 instance aktif di seluruh game.
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                // Kalau ada duplikat saat pindah scene, hancurkan duplikatnya.
                Destroy(gameObject);
                return;
            }

            // Siapkan AudioSource & AudioClip supaya langsung siap pakai.
            EnsureAudioReady();
        }

        // OnEnable() berjalan setiap kali komponen diaktifkan; dipakai untuk mendaftar (subscribe) ke event Unity.
        private void OnEnable()
        {
            // Trik aman "-=" lalu "+=": hapus langganan lama dulu agar tidak terdaftar ganda saat event terpanggil.
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        // Start() berjalan sebelum frame Update() pertama kali dieksekusi.
        private void Start()
        {
            // Pasang suara klik ke semua tombol yang ada di scene awal.
            BindAllButtonsInLoadedScenes();
        }

        // OnDisable() berjalan saat komponen dimatikan/dihancurkan; wajib melepas (unsubscribe) event agar tidak memory leak.
        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        // OnDestroy() berjalan saat GameObject benar-benar dihancurkan dari memori.
        private void OnDestroy()
        {
            // Kosongkan Instance jika objek yang hancur ini memang Instance utamanya.
            if (Instance == this) Instance = null;
        }

        // Fungsi callback yang otomatis dipanggil Unity setiap kali pindah ke scene baru.
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // Pasang suara klik ke semua tombol yang baru muncul di scene baru.
            BindAllButtonsInLoadedScenes();
        }

        // Update() dipanggil setiap frame (misal 60x per detik).
        private void Update()
        {
            // Tangkap tombol yang dibuat secara dinamis saat runtime (misalnya pilihan jawaban dialog NPC atau popup toko)
            // tepat pada frame ketika mouse/layar disentuh atau tombol Enter/Spasi ditekan.
            if (IsPointerOrSubmitPressedThisFrame())
            {
                TryBindHoveredOrSelectedButton();
            }
        }

        /// <summary>
        /// Mencari seluruh komponen Button yang ada di scene (termasuk yang masih tersembunyi/nonaktif) dan mendaftarkannya.
        /// </summary>
        public void BindAllButtonsInLoadedScenes()
        {
            // FindObjectsInactive.Include memastikan tombol di dalam panel tertutup (seperti PauseMenu / Settings) ikut terjangkau.
            Button[] allButtons = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            // Loop dari indeks 0 sampai seluruh elemen array allButtons selesai diproses.
            for (int i = 0; i < allButtons.Length; i++)
            {
                TryBindButton(allButtons[i]);
            }
        }

        // Mengecek tombol mana yang sedang diklik atau dipilih lewat keyboard pada frame ini, lalu mengikat suaranya jika belum terikat.
        private void TryBindHoveredOrSelectedButton()
        {
            EventSystem es = EventSystem.current;
            if (es == null) return; // Jika tidak ada EventSystem UI di scene, batalkan.

            // Cek apakah ada objek UI yang sedang aktif terseleksi (keyboard/gamepad navigation).
            if (es.currentSelectedGameObject != null)
            {
                Button selectedBtn = es.currentSelectedGameObject.GetComponentInParent<Button>();
                if (selectedBtn != null) TryBindButton(selectedBtn);
            }

            // Ambil posisi koordinat kursor mouse atau sentuhan jari pada layar.
            Vector2 pointerPos;
            if (!TryGetPointerPosition(out pointerPos)) return;

            // Buat PointerEventData sekali saja lalu pakai ulang.
            if (reusablePointerEventData == null)
                reusablePointerEventData = new PointerEventData(es);

            reusablePointerEventData.position = pointerPos;
            pointerRaycastResults.Clear();
            // Tembak raycast UI ke koordinat mouse untuk melihat semua komponen UI tepat di bawah kursor.
            es.RaycastAll(reusablePointerEventData, pointerRaycastResults);

            for (int i = 0; i < pointerRaycastResults.Count; i++)
            {
                GameObject hitGo = pointerRaycastResults[i].gameObject;
                if (hitGo == null) continue;
                // Cari komponen Button pada objek yang terkena klik maupun induknya (karena tombol sering terdiri dari teks/ikon anak).
                Button hitBtn = hitGo.GetComponentInParent<Button>();
                if (hitBtn != null)
                {
                    TryBindButton(hitBtn);
                }
            }
        }

        // Mendaftarkan listener PlayButtonClick ke satu tombol (maksimal 1 kali per tombol).
        private void TryBindButton(Button btn)
        {
            if (btn == null) return;

            // GetInstanceID() memberi ID angka unik tiap objek Unity.
            // boundButtonIds.Add(id) mengembalikan false jika ID sudah ada di dalam HashSet (berarti tombol ini sudah diproses sebelumnya).
            int id = btn.GetInstanceID();
            if (!boundButtonIds.Add(id)) return;

            // Jika tombol ini termasuk daftar pengecualian (punya SFX sendiri), jangan tambahkan suara klik kayu.
            if (IsExcludedButton(btn)) return;

            // Daftarkan fungsi PlayButtonClick ke event onClick tombol.
            btn.onClick.AddListener(PlayButtonClick);
        }

        // Mengecek apakah tombol termasuk pengecualian yang tidak boleh memakai suara klik kayu standar.
        private static bool IsExcludedButton(Button btn)
        {
            // 1. Seluruh tombol di dalam Dictionary (sudah memiliki suara khusus dari DictionarySoundManager).
            // Operator "||" (OR): jika salah satu kondisi di kiri atau kanan bernilai true, hasilnya true.
            if (btn.GetComponentInParent<Utsuru.DictionaryUI.DictionaryUIController>(true) != null ||
                HasAncestorNamed(btn.transform, "Dictionary"))
                return true;

            // 2. Tombol mekanik kamera / pemutar audio kosakata / layer penutup gelap (backdrop).
            string n = btn.name;
            if (n == "BtnAudio" ||
                n == "ReplayAudioButton" ||
                n == "BtnShutter" ||
                n == "Btn_Shutter" ||
                n == "BtnCamera" ||
                n == "Btn_Camera" ||
                n == "BackdropClose" ||
                n == "Dimmer" ||
                n == "BlurBackdrop")
            {
                return true;
            }

            // Jika tidak cocok dengan pengecualian mana pun, tombol ini boleh diberi SFX klik kayu.
            return false;
        }

        // Menelusuri silsilah parent GameObject ke atas satu per satu untuk memeriksa apakah berada di dalam objek bernama targetName.
        private static bool HasAncestorNamed(Transform tr, string targetName)
        {
            Transform cur = tr;
            // Terus naik ke parent selama 'cur' belum sampai puncak hierarki (null).
            while (cur != null)
            {
                if (cur.name == targetName) return true;
                cur = cur.parent;
            }
            return false;
        }

        /// <summary>
        /// Memutar SFX klik tombol satu kali (menggunakan PlayOneShot agar bisa tumpang tindih tanpa memotong suara sebelumnya).
        /// </summary>
        public void PlayButtonClick()
        {
            // Cegah suara terputar 2 kali dalam 1 frame yang sama.
            if (Time.frameCount == lastPlayedFrame) return;
            EnsureAudioReady();
            if (buttonClickClip == null || audioSource == null) return;

            // Catat frame saat ini sebagai frame terakhir suara diputar.
            lastPlayedFrame = Time.frameCount;

            // Jika randomizePitch aktif, geser nada (pitch) sedikit secara acak di sekitar 1.0 agar terdengar alami.
            if (randomizePitch)
                audioSource.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
            else
                audioSource.pitch = 1f;

            // Putar klip audio sekali jalan pada volume clickVolume.
            audioSource.PlayOneShot(buttonClickClip, clickVolume);
        }

        // Memastikan AudioSource dan AudioClip selalu siap sebelum suara diputar.
        private void EnsureAudioReady()
        {
            if (audioSource == null)
            {
                // Operator "??" (null-coalescing): pakai GetComponent jika ada; jika null (tidak ketemu), buat komponen AudioSource baru.
                audioSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();
            }
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            // ignoreListenerPause = true sangat penting agar suara tombol tetap bunyi meskipun game sedang Pause.
            audioSource.ignoreListenerPause = true;

#if UNITY_EDITOR
            // Di dalam Unity Editor, otomatis muat file mp3 bila lupa diisi di Inspector.
            if (buttonClickClip == null)
            {
                buttonClickClip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClipAssetPath);
            }
#endif
        }

        // Mengecek apakah klik kiri mouse, sentuhan layar, Enter, atau Spasi baru ditekan tepat pada frame ini.
        private static bool IsPointerOrSubmitPressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                return true;
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
                return true;
            if (Keyboard.current != null && (Keyboard.current.enterKey.wasPressedThisFrame ||
                                             Keyboard.current.numpadEnterKey.wasPressedThisFrame ||
                                             Keyboard.current.spaceKey.wasPressedThisFrame))
                return true;
#endif
            // Fallback untuk proyek yang memakai Legacy Input Manager.
            return Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space);
        }

        // Mengambil koordinat (X, Y) kursor atau jari di layar melalui parameter 'out Vector2 pos'.
        private static bool TryGetPointerPosition(out Vector2 pos)
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                pos = Mouse.current.position.ReadValue();
                return true;
            }
            if (Touchscreen.current != null)
            {
                pos = Touchscreen.current.primaryTouch.position.ReadValue();
                return true;
            }
#endif
            pos = Input.mousePosition;
            return true;
        }

#if UNITY_EDITOR
        // Helper khusus script Editor untuk menyuntikkan klip dan AudioSource langsung ke prefab/scene.
        public void SetClickClipEditor(AudioClip clip, AudioSource source)
        {
            buttonClickClip = clip;
            audioSource = source;
        }
#endif
    }
}
