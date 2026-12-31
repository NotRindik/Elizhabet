using System.Collections.Generic;
using Sirenix.OdinInspector;
using Systems;
using UnityEngine;

[CreateAssetMenu(fileName = "WeaponType", menuName = "WeaponsData/WeaponType")]
public class WeaponType : SerializedScriptableObject
{
    public List<PiercingData> piercingDatas;

    public PiercingData GetPiercingByBody(BodyType bodyType)
    {
        foreach (var data in piercingDatas)
            if (data.bodyType == bodyType)
                return data;
        return null;
    }
}

[System.Serializable]
public class PiercingData
{
    public BodyType bodyType;
    public float damageMultiplier = 1f;

    private const float ResistedBelow = 0.35f;

    public HitEffectiveness Effectiveness => damageMultiplier switch
    {
        <= ResistedBelow => HitEffectiveness.Resisted,
        < 1f => HitEffectiveness.Weak,
        > 1f => HitEffectiveness.Strong,
        _ => HitEffectiveness.Normal
    };
}
