using UnityEngine;

/// <summary>Guarda niveles terminados; cada carga genera un intento nuevo.</summary>
internal static class CampaignProgress
{
    public const int LevelCount = 6;
    public const int GhostLevel = 2;
    public const int SwarmLevel = 3;
    public const int MannequinLevel = 4;
    public const int MonsterLevel = 5;
    public const int DemonLevel = 6;
    public const string ProceduralTip = "Cada intento genera un laberinto nuevo. El nivel marca la dificultad.";
    const string CompletedKey = "ProyectoFinal.Campaign.CompletedLevels";
    static readonly string[] Introductions =
    {
        "Fotones de oscuridad",
        "Fantasmas corrompidos",
        "Enjambres de ciempiés",
        "Maniquíes de luz y oscuridad",
        "Gatito tétrico y monstruo",
        "Demonio cazador"
    };

    public static int CompletedLevels => Mathf.Clamp(PlayerPrefs.GetInt(CompletedKey, 0), 0, LevelCount);
    public static int ResumeIndex => Mathf.Min(CompletedLevels, LevelCount - 1);
    public static bool CanSelectLevels => CompletedLevels == LevelCount;
    public static bool IsReplay { get; private set; }
    public static int CurrentNumber => Mathf.Clamp(ProceduralLevelGenerator.currentLevel + 1, 1, LevelCount);
    public static bool Includes(int introducedAt) => CurrentNumber >= introducedAt;
    public static string Introduction(int levelIndex) => Introductions[Mathf.Clamp(levelIndex, 0, LevelCount - 1)];

    public static void Resume()
    {
        IsReplay = false;
        ProceduralLevelGenerator.currentLevel = ResumeIndex;
    }

    public static bool TryReplay(int levelIndex)
    {
        if (!CanSelectLevels || levelIndex < 0 || levelIndex >= LevelCount) return false;
        IsReplay = true;
        ProceduralLevelGenerator.currentLevel = levelIndex;
        return true;
    }

    public static void CompleteCurrentLevel()
    {
        int completed = CompletedLevels;
        if (IsReplay || CurrentNumber != completed + 1) return;
        PlayerPrefs.SetInt(CompletedKey, CurrentNumber);
        PlayerPrefs.Save();
    }
}
