using UnityEngine;
using UnityEngine.Tilemaps;

[CreateAssetMenu(menuName = "Environment/Pipe End Tile")]
public class PipeEndTile : RuleTile
{
    [Tooltip("Труба, которую этот тайл заканчивает: конец сам разворачивается от неё")]
    public TileBase pipe;

    public override bool RuleMatch(int neighbor, TileBase other)
    {
        if (neighbor == TilingRuleOutput.Neighbor.This) return other == pipe;
        if (neighbor == TilingRuleOutput.Neighbor.NotThis) return other != pipe;
        return base.RuleMatch(neighbor, other);
    }
}
