// Mengimpor tipe inti Unity (Tooltip, Header, TextArea, Sprite, AudioClip, Range).
using UnityEngine;

// [System.Serializable] mengizinkan struct ini disimpan di dalam scene/asset Unity serta ditampilkan & diedit langsung di Inspector.
[System.Serializable]
/// <summary>
/// Struktur data (struct) untuk satu opsi jawaban pemain dalam dialog NPC beserta balasan NPC atas jawaban tersebut.
/// Dipilih 'struct' (value type) karena hanya menampung sekumpulan data teks, skor, dan boolean ringan.
/// </summary>
public struct DialogueChoice
{
    [Tooltip("Teks pilihan dalam bahasa Jepang")]
    public string choiceText;          // Pilihan jawaban dalam huruf Jepang (Kanji/Kana).

    [Tooltip("Teks pilihan dalam Romaji")]
    public string choiceRomaji;        // Cara baca alfabet latin (Romaji) untuk opsi jawaban.

    [Tooltip("Centang jika ini pilihan yang tepat/benar")]
    public bool isCorrect;             // Menandai apakah opsi ini jawaban yang benar (berhadiah poin).

    [Tooltip("Poin yang didapatkan untuk pilihan ini (default: 20)")]
    public int scoreReward;            // Jumlah poin yang diberikan jika memilih opsi ini (bila isCorrect == true).

    [Header("Respon Balasan NPC")]
    [Tooltip("Balasan NPC dalam bahasa Jepang")]
    // [TextArea(2, 4)] mengubah kotak input string satu baris di Inspector menjadi kotak paragraf tinggi 2..4 baris.
    [TextArea(2, 4)]
    public string npcResponse;         // Kalimat balasan NPC (Jepang) setelah pemain memilih jawaban ini.

    [Tooltip("Balasan NPC dalam Romaji")]
    [TextArea(2, 4)]
    public string npcResponseRomaji;   // Cara baca Romaji untuk balasan NPC.

    [Tooltip("Balasan NPC dalam bahasa Inggris")]
    [TextArea(2, 4)]
    public string npcResponseEnglish;  // Terjemahan bahasa Inggris dari balasan NPC.
}

// [System.Serializable] agar objek NPCData di dalam array spawnLocations bisa di-edit lewat Inspector Unity.
[System.Serializable]
/// <summary>
/// Paket data lengkap untuk satu skenario percakapan NPC: identitas (nama, avatar, tag tingkat JLPT),
/// pertanyaan 3 lapis (Jepang, Romaji, Inggris), daftar pilihan jawaban, poin default, dan klip suara.
/// </summary>
public class NPCData
{
    [Header("Identitas Karakter")]
    public string npcName = "Warga";                                     // Nama tokoh NPC yang muncul di NamePill UI.
    public Sprite avatarPortrait;                                        // Gambar wajah 2D karakter di sebelah kotak dialog.
    public string roleTag = "";                                          // Label peran opsional (mis. "Clerk", "Student").
    public string jlptTag = "Formality: Casual & Friendly • JLPT N5";    // Info tingkat kesopanan & level JLPT percakapan.

    [Header("Pertanyaan (3 Layer)")]
    [Tooltip("Teks pertanyaan dalam bahasa Jepang")]
    [TextArea(2, 4)]
    public string questionJapanese = "";                                 // Kalimat pembuka / pertanyaan NPC dalam bahasa Jepang.

    [Tooltip("Teks pertanyaan dalam Romaji")]
    public string questionRomaji = "";                                   // Cara baca Romaji dari pertanyaan NPC.

    [Tooltip("Teks pertanyaan terjemahan bahasa Inggris / Indonesia")]
    public string questionEnglish = "";                                  // Arti pertanyaan dalam bahasa Inggris/Indonesia.

    // Properti backward-compatibility untuk sistem lama agar script lain yang mengakses '.questionText' tetap jalan
    // dengan membaca/menulis ke field 'questionJapanese'.
    public string questionText
    {
        // Operator '? :': jika questionJapanese tidak kosong, kembalikan isinya; jika kosong, kembalikan string "".
        get => !string.IsNullOrEmpty(questionJapanese) ? questionJapanese : "";
        set => questionJapanese = value;
    }

    [Header("Pilihan Jawaban")]
    // Array ('[]') berisi kumpulan beberapa DialogueChoice yang muncul sebagai tombol 1, 2, dst. saat dialog.
    public DialogueChoice[] choices;

    [Header("Hadiah Poin Default")]
    public int scoreReward = 20;                                         // Hadiah poin cadangan jika scoreReward pada pilihan bernilai 0.

    [Header("Suara & Voice Line")]
    [Tooltip("Audio klip suara/voice line NPC untuk tombol Replay Audio")]
    public AudioClip voiceSound;                                         // Klip suara/efek bicara NPC saat dialog muncul atau tombol Replay ditekan.
    // [Range(0.5f, 2.0f)] membuat slider pitch agar suara NPC terdengar lebih berat (0.5) atau lebih cempreng (2.0).
    [Range(0.5f, 2.0f)] public float basePitch = 1.0f;
}
