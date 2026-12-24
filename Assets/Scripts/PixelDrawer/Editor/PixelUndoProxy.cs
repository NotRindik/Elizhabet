#if UNITY_EDITOR
using UnityEngine;

public class PixelUndoProxy : ScriptableObject
{
    public int position;
    public int mark;
}
#endif
