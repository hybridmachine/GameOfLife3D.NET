using System.Numerics;
using System.Runtime.InteropServices;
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
    public const int MinTowerHeight = 50;
    public static readonly TimeSpan GrowthBudget = TimeSpan.FromMilliseconds(8);
    private const int MaxUndoSteps = 100;

    private readonly GameEngine _engine;
    private readonly Renderer3D _renderer;
    private readonly GridRayCaster _rayCaster;
    private readonly CameraController _camera;
    private CameraState? _preEditCameraState;
    private bool _preEditAutoOrbit;
    private int _brushSize = 1;
    // Copies of generation 0, oldest first.
    private readonly List<bool[,]> _history = new();
    // Generation 0 as this controller last saw it. Replaced, never modified.
    private bool[,]? _lastSeen;
    private Vector2Int? _strokeCell;
    private bool[,]? _beforeStroke;
    private bool _strokeAlive;

    public bool IsActive { get; private set; }
    /// <summary>The number of generations the tower regrows to after an edit.</summary>
    public int TargetHeight { get; private set; }
    public int BrushSize
    {
        get => _brushSize;
        set => _brushSize = Math.Clamp(value, 1, 10);
    }
    public bool IsStrokeActive => _strokeCell != null;
    public bool CanUndo
    {
        get
        {
            ForgetHistoryIfReplaced();
            return IsActive && _history.Count > 0;
        }
    }
    /// <summary>
    /// Invoked when the pad opens, after an edit to generation 0 (which drops
    /// every computed generation after it) and when the tower grows.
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

        Activate();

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

    /// <summary>Opens the pad, on a blank grid if there is no pattern.</summary>
    public void Activate()
    {
        if (IsActive) return;

        IsActive = true;
        TargetHeight = Math.Max(MinTowerHeight, _engine.GenerationCount);
        EnsureStartingGrid();
        OnPatternEdited?.Invoke();
    }

    /// <summary>
    /// Regrows the tower toward <see cref="TargetHeight"/> for up to the given
    /// time, adding at least one generation if any are missing.
    /// </summary>
    public void Update(TimeSpan growthBudget)
    {
        if (!IsActive) return;

        EnsureStartingGrid();
        if (Grow(growthBudget))
            OnPatternEdited?.Invoke();
    }

    /// <summary>Closes the pad, first finishing the tower however long it takes.</summary>
    public void Deactivate()
    {
        if (!IsActive) return;

        EndStroke();
        if (Grow(Timeout.InfiniteTimeSpan))
            OnPatternEdited?.Invoke();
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

    /// <summary>
    /// Starts a stroke with the cell under the cursor, which may be off the
    /// grid. Toggle erases for the whole stroke if that cell is live and draws
    /// otherwise.
    /// </summary>
    public void BeginStroke(Vector2Int cell)
    {
        if (!IsActive) return;

        EndStroke();
        ForgetHistoryIfReplaced();
        var cells = _lastSeen;
        if (cells == null) return;

        _strokeAlive = CurrentTool switch
        {
            EditTool.Draw => true,
            EditTool.Erase => false,
            _ => !(IsInGrid(cell, _engine.GridSize) && cells[cell.X, cell.Y]),
        };
        _strokeCell = cell;
        _beforeStroke = cells;
        PaintLine(cell, cell);
    }

    /// <summary>Paints from the stroke's previous cell to this one.</summary>
    public void ContinueStroke(Vector2Int cell)
    {
        if (!IsActive) return;

        ForgetHistoryIfReplaced();
        if (_strokeCell is not { } previous) return;

        _strokeCell = cell;
        PaintLine(previous, cell);
    }

    /// <summary>Finishes the stroke, which becomes one undo step.</summary>
    public void EndStroke()
    {
        if (!IsActive) return;

        ForgetHistoryIfReplaced();
        if (_strokeCell == null) return;

        // Every applied change takes a new copy, so the same one means no change.
        if (!ReferenceEquals(_beforeStroke, _lastSeen))
            Remember(_beforeStroke!);
        _strokeCell = null;
        _beforeStroke = null;
    }

    public void Undo()
    {
        if (!IsActive || IsStrokeActive) return;

        ForgetHistoryIfReplaced();
        if (_history.Count == 0) return;

        var previous = _history[^1];
        _history.RemoveAt(_history.Count - 1);
        ApplyGrid(previous);
    }

    /// <summary>Kills every cell of generation 0.</summary>
    public void Clear() => ReplaceGrid((_, size) => new bool[size, size]);

    /// <summary>Rotates generation 0 by 90° around the grid center.</summary>
    public void RotatePattern() => ReplaceGrid((cells, size) =>
    {
        var rotated = new bool[size, size];
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                rotated[x, y] = cells[y, size - 1 - x];
        return rotated;
    });

    /// <summary>The top-left cell of the brush when the cursor is on this cell.</summary>
    public Vector2Int BrushStart(Vector2Int cell) =>
        new(cell.X - (BrushSize - 1) / 2, cell.Y - (BrushSize - 1) / 2);

    /// <summary>Changes all of generation 0 as one undo step.</summary>
    private void ReplaceGrid(Func<bool[,], int, bool[,]> transform)
    {
        if (!IsActive || IsStrokeActive) return;

        ForgetHistoryIfReplaced();
        var before = _lastSeen;
        if (before == null) return;

        if (ApplyGrid(transform(before, _engine.GridSize)))
            Remember(before);
    }

    private void PaintLine(Vector2Int from, Vector2Int to)
    {
        int size = _engine.GridSize;
        ApplyEdits(Line(from, to)
            .SelectMany(cell => BrushCells(cell, size))
            .Select(cell => (cell.X, cell.Y, _strokeAlive)));
    }

    private bool ApplyGrid(bool[,] target)
    {
        int size = _engine.GridSize;
        return ApplyEdits(
            from x in Enumerable.Range(0, size)
            from y in Enumerable.Range(0, size)
            select (x, y, target[x, y]));
    }

    /// <summary>
    /// The one place generation 0 is changed. Returns false, leaving the engine
    /// and its computed generations alone, if no cell would differ.
    /// </summary>
    private bool ApplyEdits(IEnumerable<(int X, int Y, bool Alive)> edits)
    {
        var gen0 = _engine.GetGeneration(0);
        if (gen0 == null) return false;

        var changes = edits.Where(e => gen0.Cells[e.X, e.Y] != e.Alive).ToList();
        if (changes.Count == 0) return false;

        RaiseTarget(); // play may have added generations that are about to drop
        _engine.SetCellsInGen0(changes);
        _lastSeen = (bool[,])gen0.Cells.Clone();
        _renderer.InvalidateState();
        OnPatternEdited?.Invoke();
        return true;
    }

    private void EnsureStartingGrid()
    {
        ForgetHistoryIfReplaced();
        if (_engine.GenerationCount > 0) return;

        _engine.InitializeFromPattern(new bool[_engine.GridSize, _engine.GridSize]);
        _renderer.InvalidateState();
    }

    private void RaiseTarget() => TargetHeight = Math.Max(TargetHeight, _engine.GenerationCount);

    /// <summary>Returns true if any generations were added.</summary>
    private bool Grow(TimeSpan budget)
    {
        RaiseTarget();
        int count = _engine.GenerationCount;
        if (count == 0 || count >= TargetHeight) return false;

        _engine.ComputeGenerations(TargetHeight, budget);
        return true;
    }

    private void Remember(bool[,] cells)
    {
        _history.Add(cells);
        if (_history.Count > MaxUndoSteps)
            _history.RemoveAt(0);
    }

    /// <summary>
    /// If generation 0 is no longer what this controller left, something else
    /// loaded a pattern or resized the grid, so the history no longer applies.
    /// Contents are compared because a rule change recreates the same grid.
    /// </summary>
    private void ForgetHistoryIfReplaced()
    {
        var cells = _engine.GetGeneration(0)?.Cells;
        if (SameCells(cells, _lastSeen)) return;

        _history.Clear();
        _strokeCell = null;
        _beforeStroke = null;
        _lastSeen = (bool[,]?)cells?.Clone();
    }

    private static bool SameCells(bool[,]? a, bool[,]? b)
    {
        if (a == null || b == null) return a == b;

        // Compared as raw bytes: this runs every frame while CanUndo is polled,
        // and enumerating a 2D array boxes every cell. Grids are square.
        return Bytes(a).SequenceEqual(Bytes(b));

        static ReadOnlySpan<byte> Bytes(bool[,] grid) =>
            MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetArrayDataReference(grid), grid.Length);
    }

    /// <summary>Bresenham's line, including both ends.</summary>
    private static IEnumerable<Vector2Int> Line(Vector2Int from, Vector2Int to)
    {
        int dx = Math.Abs(to.X - from.X), dy = -Math.Abs(to.Y - from.Y);
        int stepX = Math.Sign(to.X - from.X), stepY = Math.Sign(to.Y - from.Y);
        int x = from.X, y = from.Y, error = dx + dy;
        while (true)
        {
            yield return new Vector2Int(x, y);
            if (x == to.X && y == to.Y) yield break;

            int doubled = 2 * error;
            if (doubled >= dy) { error += dy; x += stepX; }
            if (doubled <= dx) { error += dx; y += stepY; }
        }
    }

    private static bool IsInGrid(Vector2Int cell, int gridSize) =>
        cell.X >= 0 && cell.X < gridSize && cell.Y >= 0 && cell.Y < gridSize;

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
        var (startX, startZ) = BrushStart(center);
        for (int gx = Math.Max(startX, 0); gx < Math.Min(startX + BrushSize, gridSize); gx++)
            for (int gz = Math.Max(startZ, 0); gz < Math.Min(startZ + BrushSize, gridSize); gz++)
                yield return new Vector2Int(gx, gz);
    }

    private void ApplyBrush(Vector2Int center, int gridSize)
    {
        ForgetHistoryIfReplaced();
        var gen0 = _engine.GetGeneration(0);
        if (gen0 == null) return;

        ApplyEdits(BrushCells(center, gridSize).Select(cell => (cell.X, cell.Y, CurrentTool switch
        {
            EditTool.Draw => true,
            EditTool.Erase => false,
            _ => !gen0.Cells[cell.X, cell.Y],
        })));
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
