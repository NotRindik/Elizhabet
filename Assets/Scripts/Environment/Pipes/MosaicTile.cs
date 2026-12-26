using UnityEngine;
using UnityEngine.Tilemaps;

[CreateAssetMenu(menuName = "Environment/Mosaic Tile")]
public class MosaicTile : TileBase
{
    [Tooltip("Куски большого рисунка построчно, снизу вверх")]
    public Sprite[] sprites = { };
    [Tooltip("Размер рисунка в клетках, дальше он повторяется")]
    public Vector2Int size = Vector2Int.one;

    public override void GetTileData(Vector3Int position, ITilemap tilemap, ref TileData tileData)
    {
        tileData.color = Color.white;
        tileData.transform = Matrix4x4.identity;
        tileData.flags = TileFlags.LockTransform;
        tileData.colliderType = Tile.ColliderType.None;
        int index = Wrap(position.y, size.y) * size.x + Wrap(position.x, size.x);
        if (index < sprites.Length) tileData.sprite = sprites[index];
    }

    private static int Wrap(int value, int length) => (value % length + length) % length;

    private void OnValidate() => size = Vector2Int.Max(size, Vector2Int.one);
}
