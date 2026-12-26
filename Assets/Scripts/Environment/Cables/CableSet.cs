using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Environment/Cable Set")]
public class CableSet : ScriptableObject
{
    public List<CableKind> kinds = new();
}
