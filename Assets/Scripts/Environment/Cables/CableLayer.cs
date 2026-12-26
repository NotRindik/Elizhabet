using System;
using UnityEngine;

[Serializable]
public class CableKind
{
    public string label;
    public WireRope prefab;
}

[DisallowMultipleComponent]
public class CableLayer : MonoBehaviour
{
    [Tooltip("Виды проводов для кнопок в панели")]
    public CableSet set;
    public int sortingOrder = -4;
}
