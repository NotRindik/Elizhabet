using UnityEditor;
using UnityEngine;

public static class EventSoundMigration
{
    public const string BankPath = "Assets/Resources/Audio/AudioParameterBank.asset";

    public static AudioParameterBank EnsureBank()
    {
        var bank = AssetDatabase.LoadAssetAtPath<AudioParameterBank>(BankPath);
        if (bank != null)
            return bank;
        bank = ScriptableObject.CreateInstance<AudioParameterBank>();
        AssetDatabase.CreateAsset(bank, BankPath);
        return bank;
    }
}
