using System.Numerics;
using GameOfLife3D.NET.Camera;
using GameOfLife3D.NET.Engine;
using GameOfLife3D.NET.Rendering;

namespace GameOfLife3D.NET.Editing;

public enum EditTool
{
    Toggle,
    Draw,
    Erase,
}

public sealed class EditingController
{
    private readonly GameEngine _engine;
    private readonly Renderer3D _renderer;
    private readonly GridRayCaster _rayCaster;
    private readonly CameraController _camera;
    private CameraState? _preEditCameraState;
    private bool _preEditAutoOrbit;

    public bool IsActive { get; private set; }
    public int BrushSize { get; set; } = 1;
    /// <summary>
    /// Invoked after an edit to generation 0, which drops every computed
    /// generation after it.
    /// </summary>
    public Action? OnPatternEdited { get; set; }

    public EditTool CurrentTool { get; set; } = EditTool.Toggle;

    public EditingController(GameEngine engine, Renderer3D renderer, GridRayCaster rayCaster, CameraController camera)
    {
        _engine = engine;
        _renderer = renderer;
        _rayCaster = rayCaster;
        _camera = camera;
    }

    public bool TryActivate(bool isPlaying, int displayStart, int gridSize)
    {
        // Editing only available when paused and viewing generation 0
        if (isPlaying || displayStart != 0)
            return false;

        IsActive = true;

        // Save camera state and snap to top-down view for easy grid editing
        _preEditCameraState = _camera.GetState();
        _preEditAutoOrbit = _camera.IsAutoOrbitEnabled;
        _camera.StopAutoOrbit();
        _camera.SetState(new CameraState
        {
            Target = new Vector3(0, 0, 0),
            Distance = gridSize * 0.75f,
            Phi = 0.1f,
            Theta = 0f,
        });

        return true;
    }

    public void Deactivate()
    {
        IsActive = false;
        _renderer.ClearPreviewCells();

        // Restore camera to pre-edit state
        if (_preEditCameraState != null)
        {
            _camera.SetState(_preEditCameraState);
            _preEditCameraState = null;
        }

        if (_preEditAutoOrbit)
            _camera.StartAutoOrbit();
    }

    /// <summary>Rotates generation 0 by 90° around the grid center.</summary>
    public void RotatePattern()
    {
        if (!IsActive) return;

        var gen0 = _engine.GetGeneration(0);
        if (gen0 == null) return;

        int size = _engine.GridSize;
        var rotated = new bool[size, size];
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                rotated[x, y] = gen0.Cells[y, size - 1 - x];

        _engine.InitializeFromPattern(rotated);
        _renderer.InvalidateState();
        OnPatternEdited?.Invoke();
    }

    public void HandleClick(float screenX, float screenY, Matrix4x4 view, Matrix4x4 proj, int viewportW, int viewportH, int gridSize)
    {
        if (!IsActive) return;

        var cell = _rayCaster.ScreenToGrid(screenX, screenY, view, proj, viewportW, viewportH, gridSize);
        if (cell == null) return;

        ApplyBrush(cell.Value, gridSize);
    }

    public void HandleMouseMove(float screenX, float screenY, Matrix4x4 view, Matrix4x4 proj, int viewportW, int viewportH, int gridSize)
    {
        if (!IsActive) return;

        var cell = _rayCaster.ScreenToGrid(screenX, screenY, view, proj, viewportW, viewportH, gridSize);
        if (cell == null)
        {
            _renderer.ClearPreviewCells();
            return;
        }

        UpdatePreview(cell.Value, gridSize);
    }

    /// <summary>
    /// In-bounds cells of the BrushSize × BrushSize square under the cursor.
    /// Even sizes have no middle cell, so they extend one further in +X/+Z.
    /// </summary>
    private IEnumerable<Vector2Int> BrushCells(Vector2Int center, int gridSize)
    {
        int startX = center.X - (BrushSize - 1) / 2;
        int startZ = center.Y - (BrushSize - 1) / 2;
        for (int gx = Math.Max(startX, 0); gx < Math.Min(startX + BrushSize, gridSize); gx++)
            for (int gz = Math.Max(startZ, 0); gz < Math.Min(startZ + BrushSize, gridSize); gz++)
                yield return new Vector2Int(gx, gz);
    }

    private void ApplyBrush(Vector2Int center, int gridSize)
    {
        var gen0 = _engine.GetGeneration(0);
        if (gen0 == null) return;

        var edits = new List<(int X, int Y, bool Alive)>(BrushSize * BrushSize);
        foreach (var (gx, gz) in BrushCells(center, gridSize))
        {
            bool newState = CurrentTool switch
            {
                EditTool.Draw => true,
                EditTool.Erase => false,
                _ => !gen0.Cells[gx, gz],
            };
            edits.Add((gx, gz, newState));
        }

        _engine.SetCellsInGen0(edits);
        _renderer.InvalidateState();
        OnPatternEdited?.Invoke();
    }

    private void UpdatePreview(Vector2Int center, int gridSize)
    {
        var previewList = new List<InstanceData>();
        float halfSize = gridSize / 2f;

        foreach (var (gx, gz) in BrushCells(center, gridSize))
        {
            previewList.Add(new InstanceData
            {
                Position = new Vector3(gx - halfSize, 0, gz - halfSize),
                GenerationT = -1.0f, // Marker for preview
            });
        }

        if (previewList.Count > 0)
        {
            _renderer.SetPreviewCells(previewList.ToArray());
        }
        else
        {
            _renderer.ClearPreviewCells();
        }
    }
}
