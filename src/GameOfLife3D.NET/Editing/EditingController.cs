using System.Runtime.InteropServices;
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
    private int _brushSize = 1;
    // Copies of generation 0, oldest first.
    private readonly List<bool[,]> _history = new();
    // Generation 0 as this controller last saw it. Replaced, never modified.
    private bool[,]? _lastSeen;
    // True if generation 0 comes from the user's edits. Unlike the history,
    // this outlives a grid resize.
    private bool _isDrawing;
    private Vector2Int? _strokeCell;
    private bool[,]? _beforeStroke;
    private bool _strokeAlive;
    // The drawing that cinematic mode interrupted.
    private (bool[,] Cells, int GenerationCount, List<bool[,]> History)? _setAside;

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
    public Action? OnTowerChanged { get; set; }

    public EditTool CurrentTool { get; set; } = EditTool.Toggle;

    public EditingController(GameEngine engine, Renderer3D renderer)
    {
        _engine = engine;
        _renderer = renderer;
    }

    /// <summary>Opens the pad, on a blank grid if there is no pattern.</summary>
    public void Activate()
    {
        if (IsActive) return;

        IsActive = true;
        TargetHeight = Math.Max(MinTowerHeight, _engine.GenerationCount);
        EnsureStartingGrid();
        OnTowerChanged?.Invoke();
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
            OnTowerChanged?.Invoke();
    }

    /// <summary>Closes the pad, first finishing the tower however long it takes.</summary>
    public void Deactivate()
    {
        if (!IsActive) return;

        EndStroke();
        if (Grow(Timeout.InfiniteTimeSpan))
            OnTowerChanged?.Invoke();
        IsActive = false;
    }

    /// <summary>
    /// Resizes the grid around its pattern. This starts a new undo history, but
    /// a drawing is still a drawing.
    /// </summary>
    public void ResizeGrid(int size)
    {
        ForgetHistoryIfReplaced();
        bool wasDrawing = _isDrawing;

        _engine.SetGridSize(size);
        _renderer.SetGridSize(size);

        ForgetHistoryIfReplaced();
        _isDrawing = wasDrawing;
    }

    /// <summary>
    /// Closes the pad and keeps the user's drawing, if there is one, while
    /// cinematic mode loads its own patterns. Unlike <see cref="Deactivate"/>,
    /// this leaves the tower unfinished, since it is about to be replaced.
    /// </summary>
    public void SetDrawingAside()
    {
        EndStroke();
        ForgetHistoryIfReplaced();
        int height = IsActive ? Math.Max(TargetHeight, _engine.GenerationCount) : _engine.GenerationCount;
        IsActive = false;
        _setAside = _isDrawing ? (_lastSeen!, height, [.. _history]) : null;
    }

    /// <summary>
    /// Puts back the drawing that was set aside, computed under the current
    /// rule, and its undo history. Returns false, changing nothing, if there
    /// was none.
    /// </summary>
    public bool RestoreDrawing()
    {
        if (_setAside is not { } drawing) return false;
        _setAside = null;

        _engine.InitializeFromPattern(drawing.Cells);
        _engine.ComputeGenerations(drawing.GenerationCount);
        _renderer.InvalidateState();

        _lastSeen = drawing.Cells;
        _isDrawing = true;
        _history.Clear();
        _history.AddRange(drawing.History);
        return true;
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
        ApplyEdits(Line(from, to, -BrushSize, size + BrushSize)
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
        _isDrawing = true;
        _renderer.InvalidateState();
        OnTowerChanged?.Invoke();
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
    /// loaded a pattern or resized the grid, so the history no longer applies
    /// and, except in <see cref="ResizeGrid"/>, it isn't the user's drawing.
    /// Contents are compared because a rule change recreates the same grid.
    /// </summary>
    private void ForgetHistoryIfReplaced()
    {
        var cells = _engine.GetGeneration(0)?.Cells;
        if (SameCells(cells, _lastSeen)) return;

        _history.Clear();
        _isDrawing = false;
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

    /// <summary>
    /// The cells of a line without gaps, including both ends. Skips cells whose
    /// coordinate on the line's longer axis is outside min to max, so a cursor
    /// far off the grid costs nothing.
    /// </summary>
    private static IEnumerable<Vector2Int> Line(Vector2Int from, Vector2Int to, int min, int max)
    {
        // Differences between ints don't always fit in one.
        long dx = (long)to.X - from.X, dy = (long)to.Y - from.Y;
        long steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (steps == 0)
        {
            yield return from;
            yield break;
        }

        // One cell per step along the longer axis.
        var (start, direction) = Math.Abs(dx) == steps ? (from.X, Math.Sign(dx)) : (from.Y, Math.Sign(dy));
        long toMin = ((long)min - start) * direction, toMax = ((long)max - start) * direction;
        long first = Math.Max(0, Math.Min(toMin, toMax));
        long last = Math.Min(steps, Math.Max(toMin, toMax));
        for (long i = first; i <= last; i++)
        {
            double progress = (double)i / steps;
            yield return new Vector2Int(
                (int)(from.X + (long)Math.Round(dx * progress)),
                (int)(from.Y + (long)Math.Round(dy * progress)));
        }
    }

    private static bool IsInGrid(Vector2Int cell, int gridSize) =>
        cell.X >= 0 && cell.X < gridSize && cell.Y >= 0 && cell.Y < gridSize;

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
}
