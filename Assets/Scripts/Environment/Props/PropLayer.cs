using UnityEngine;
using UnityEngine.Tilemaps;

[DisallowMultipleComponent]
public class PropLayer : MonoBehaviour
{
    [Tooltip("Предметы какой вкладки Room Painter складываются сюда")]
    public PropTab tab;
    public PropSet set;
    [Tooltip("Тайлмап, на который встают предметы")]
    public Tilemap surface;
}
