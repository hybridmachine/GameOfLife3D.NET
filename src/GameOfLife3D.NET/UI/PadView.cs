using System.Numerics;
using GameOfLife3D.NET.Engine;

namespace GameOfLife3D.NET.UI;

/// <summary>
/// Zoom and pan of the drawing pad. Pad points run from (0, 0) at the top left to (1, 1) at the
/// bottom right; cell coordinates are fractional, with x to the right and y down.
/// </summary>
public sealed class PadView
{
    private const float MinVisibleCells = 10f;
    private const float ZoomPerWheelStep = 1.2f;

    private int _gridSize;

    public int GridSize
    {
        get => _gridSize;
        set
        {
            if (value == _gridSize) return;

            _gridSize = value;
            VisibleCells = value;
            Origin = Vector2.Zero;
        }
    }

    /// <summary>Number of cells along each side of the pad.</summary>
    public float VisibleCells { get; private set; }

    /// <summary>Cell coordinates at the top left of the pad.</summary>
    public Vector2 Origin { get; private set; }

    public Vector2 ToCells(Vector2 padPoint) => Origin + padPoint * VisibleCells;

    public Vector2 ToPad(Vector2 cells) =>
        VisibleCells > 0 ? (cells - Origin) / VisibleCells : Vector2.Zero;

    /// <summary>The cell under a pad point, which can be outside the grid.</summary>
    public Vector2Int CellAt(Vector2 padPoint)
    {
        var cells = ToCells(padPoint);
        return new Vector2Int((int)MathF.Floor(cells.X), (int)MathF.Floor(cells.Y));
    }

    /// <summary>Zooms in for a positive wheel, keeping the cell under the pad point in place.</summary>
    public void ZoomAt(Vector2 padPoint, float wheel)
    {
        var anchor = ToCells(padPoint);
        VisibleCells = Math.Clamp(
            VisibleCells * MathF.Pow(ZoomPerWheelStep, -wheel),
            MathF.Min(MinVisibleCells, GridSize),
            GridSize);
        MoveTo(anchor - padPoint * VisibleCells);
    }

    /// <summary>Drags the content by a distance in pad points.</summary>
    public void Pan(Vector2 padDelta) => MoveTo(Origin - padDelta * VisibleCells);

    /// <summary>
    /// The point on the pad's edge facing the camera, or null when the camera is directly overhead.
    /// </summary>
    public static Vector2? CameraMarker(Vector3 cameraPosition)
    {
        // The grid is centred on the world origin; world +X is pad right and +Z is pad down.
        var direction = new Vector2(cameraPosition.X, cameraPosition.Z);
        float largest = MathF.Max(MathF.Abs(direction.X), MathF.Abs(direction.Y));
        if (largest < 1e-4f) return null;

        return new Vector2(0.5f) + direction * (0.5f / largest);
    }

    private void MoveTo(Vector2 origin) =>
        Origin = Vector2.Clamp(origin, Vector2.Zero, new Vector2(GridSize - VisibleCells));
}
