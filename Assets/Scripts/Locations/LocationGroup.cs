using UnityEngine;

public class LocationGroup : ScriptableObject
{
    public Color color = Color.gray;
    public string title;
    public LocationTheme music = new();
    public LocationTheme ambience = new();
    public LocationReverb reverb = new();
    public LocationLook look = new();
}
