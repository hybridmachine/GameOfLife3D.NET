using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GameOfLife3D.NET.Engine;

public sealed class GameEngine
{
    private const int MaxGenerations = 1000;
    // Well above the UI's largest grid (200); bounds allocations from session files.
    private const int MaxImportGridSize = 1000;

    private int _gridSize;
    private readonly List<Generation> _generations = new();
    private bool _toroidal = true;
    private HashSet<int> _birthRule = new([3]);
    private HashSet<int> _survivalRule = new([2, 3]);
    private string _currentRuleName = "conway";

    public int GridSize => _gridSize;
    public bool IsToroidal => _toroidal;
    public string RuleName => _currentRuleName;
    public int GenerationCount => _generations.Count;
    public IReadOnlyList<Generation> Generations => _generations;

    public GameEngine(int gridSize = 50)
    {
        _gridSize = gridSize;
    }

    public string RuleString
    {
        get
        {
            var b = string.Join("", _birthRule.Order());
            var s = string.Join("", _survivalRule.Order());
            return $"B{b}/S{s}";
        }
    }

    public int[] BirthRule => [.. _birthRule.Order()];
    public int[] SurvivalRule => [.. _survivalRule.Order()];

    /// <summary>
    /// Resizes the grid, re-centering the current starting pattern (cropped if
    /// the grid shrank) and recomputing as many generations as before. With no
    /// pattern loaded the result is a blank, editable generation 0.
    /// </summary>
    public void SetGridSize(int size)
    {
        var gen0 = _generations.Count > 0 ? _generations[0].Cells : new bool[size, size];
        int count = _generations.Count;

        _gridSize = size;
        InitializeFromPattern(gen0);
        ComputeGenerations(count);
    }

    public void SetRule(string ruleKey)
    {
        if (RulePresets.All.TryGetValue(ruleKey, out var rule))
        {
            _birthRule = new HashSet<int>(rule.Birth);
            _survivalRule = new HashSet<int>(rule.Survival);
            _currentRuleName = ruleKey;
        }
    }

    public void SetCustomRule(int[] birth, int[] survival)
    {
        // A cell has 0-8 neighbors; anything else (e.g. from a hand-edited
        // session) could never match and would only show up in the rule text.
        _birthRule = birth.Where(n => n is >= 0 and <= 8).ToHashSet();
        _survivalRule = survival.Where(n => n is >= 0 and <= 8).ToHashSet();
        _currentRuleName = "custom";
    }

    /// <summary>
    /// Sets a rule from its birth/survival counts, using the matching preset
    /// when there is one so the UI shows its name instead of "Custom".
    /// </summary>
    public void SetRule(int[] birth, int[] survival)
    {
        foreach (var (key, preset) in RulePresets.All)
        {
            if (preset.Birth.ToHashSet().SetEquals(birth) && preset.Survival.ToHashSet().SetEquals(survival))
            {
                SetRule(key);
                return;
            }
        }
        SetCustomRule(birth, survival);
    }

    public void SetToroidal(bool enabled) => _toroidal = enabled;

    public void InitializeFromPattern(bool[,] pattern)
    {
        _generations.Clear();
        var grid = new bool[_gridSize, _gridSize];

        int patRows = pattern.GetLength(0);
        int patCols = pattern.GetLength(1);
        int startX = (_gridSize - patRows) / 2;
        int startY = (_gridSize - patCols) / 2;

        for (int i = 0; i < patRows; i++)
        {
            for (int j = 0; j < patCols; j++)
            {
                int gx = startX + i;
                int gy = startY + j;
                if (gx >= 0 && gx < _gridSize && gy >= 0 && gy < _gridSize)
                {
                    grid[gx, gy] = pattern[i, j];
                }
            }
        }

        AddGeneration(grid);
    }

    public void InitializeRandom(float density = 0.3f)
    {
        _generations.Clear();
        var grid = new bool[_gridSize, _gridSize];
        var rng = Random.Shared;

        for (int x = 0; x < _gridSize; x++)
            for (int y = 0; y < _gridSize; y++)
                grid[x, y] = rng.NextSingle() < density;

        AddGeneration(grid);
    }

    public void ComputeGenerations(int count) =>
        ComputeGenerations(count, Timeout.InfiniteTimeSpan);

    /// <summary>
    /// Computes generations until there are <paramref name="count"/> (capped at
    /// 1000) or the time budget runs out. At least one generation is computed
    /// per call while any are missing. Returns true when the target is reached.
    /// <see cref="Timeout.InfiniteTimeSpan"/> means no time limit.
    /// </summary>
    public bool ComputeGenerations(int count, TimeSpan budget)
    {
        if (_generations.Count == 0)
            throw new InvalidOperationException("No initial generation set.");

        int target = Math.Min(count, MaxGenerations);
        bool limited = budget != Timeout.InfiniteTimeSpan;
        long start = Stopwatch.GetTimestamp();
        for (int i = _generations.Count; i < target; i++)
        {
            var next = ComputeNextGeneration(_generations[i - 1].Cells);
            AddGeneration(next);
            if (limited && Stopwatch.GetElapsedTime(start) >= budget)
                break;
        }
        return _generations.Count >= target;
    }

    public bool ComputeSingleGeneration()
    {
        if (_generations.Count == 0 || _generations.Count >= MaxGenerations)
            return false;

        var next = ComputeNextGeneration(_generations[^1].Cells);
        AddGeneration(next);
        return true;
    }

    public Generation? GetGeneration(int index)
    {
        if (index >= 0 && index < _generations.Count)
            return _generations[index];
        return null;
    }

    /// <summary>
    /// Applies a batch of cell edits to generation 0 and drops every computed
    /// generation after it. Out-of-range cells are ignored.
    /// </summary>
    public void SetCellsInGen0(IEnumerable<(int X, int Y, bool Alive)> edits)
    {
        if (_generations.Count == 0) return;

        var cells = _generations[0].Cells;
        foreach (var (x, y, alive) in edits)
        {
            if (x >= 0 && x < _gridSize && y >= 0 && y < _gridSize)
                cells[x, y] = alive;
        }

        _generations.Clear();
        AddGeneration(cells);
    }

    public void Clear() => _generations.Clear();

    public GameState ExportState() => new()
    {
        GridSize = _gridSize,
        Toroidal = _toroidal,
        RuleName = _currentRuleName,
        BirthRule = BirthRule,
        SurvivalRule = SurvivalRule,
        GenerationCount = _generations.Count,
        Gen0Cells = _generations.Count > 0 ? SerializeGrid(_generations[0].Cells) : null,
    };

    public void ImportState(GameState state)
    {
        // Validate and decode first so a malformed session leaves the engine as it was.
        if (state.GridSize is < 1 or > MaxImportGridSize)
            throw new InvalidDataException($"Unsupported grid size: {state.GridSize}.");
        if (state.Gen0Cells != null && state.Gen0Cells.Length != state.GridSize * state.GridSize)
            throw new InvalidDataException("Cell data does not match the grid size.");
        var grid = state.Gen0Cells != null ? DeserializeGrid(state.Gen0Cells, state.GridSize) : null;

        _gridSize = state.GridSize;
        _toroidal = state.Toroidal;

        if (state.RuleName is not (null or "custom") && RulePresets.All.ContainsKey(state.RuleName))
            SetRule(state.RuleName);
        else if (state.BirthRule != null && state.SurvivalRule != null)
            SetCustomRule(state.BirthRule, state.SurvivalRule);

        _generations.Clear();
        if (grid != null)
        {
            AddGeneration(grid);
            if (state.GenerationCount > 1)
                ComputeGenerations(state.GenerationCount);
        }
    }

    private void AddGeneration(bool[,] grid)
    {
        // Populations change slowly, so the previous count is a good capacity guess.
        var liveCells = new List<Vector2Int>(_generations.Count > 0 ? _generations[^1].LiveCells.Count : 0);
        for (int x = 0; x < _gridSize; x++)
            for (int y = 0; y < _gridSize; y++)
                if (grid[x, y])
                    liveCells.Add(new Vector2Int(x, y));

        _generations.Add(new Generation(_generations.Count, grid, liveCells));
    }

    private bool[,] ComputeNextGeneration(bool[,] current)
    {
        int n = _gridSize;
        var next = new bool[n, n];
        if (n == 0) return next;

        // The spans below bypass array bounds checks, so the shape must match.
        if (current.GetLength(0) != n || current.GetLength(1) != n)
            throw new InvalidOperationException("Generation does not match the grid size.");

        // Rule lookup indexed by [neighbors + 9 * alive].
        Span<bool> rule = stackalloc bool[18];
        for (int count = 0; count <= 8; count++)
        {
            rule[count] = _birthRule.Contains(count);
            rule[count + 9] = _survivalRule.Contains(count);
        }

        // Bools are single 0/1 bytes, so rows can be summed directly.
        var src = MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetArrayDataReference(current), n * n);
        var dst = MemoryMarshal.Cast<byte, bool>(
            MemoryMarshal.CreateSpan(ref MemoryMarshal.GetArrayDataReference(next), n * n));
        ReadOnlySpan<byte> deadRow = new byte[n];

        // columnSums[y + 1] is the live count of the three vertically adjacent
        // cells at y; the two end slots hold the wrapped (or empty) neighbors.
        Span<byte> columnSums = new byte[n + 2];

        for (int x = 0; x < n; x++)
        {
            var row = src.Slice(x * n, n);
            var above = x > 0 ? src.Slice((x - 1) * n, n) : _toroidal ? src.Slice((n - 1) * n, n) : deadRow;
            var below = x < n - 1 ? src.Slice((x + 1) * n, n) : _toroidal ? src[..n] : deadRow;

            for (int y = 0; y < n; y++)
                columnSums[y + 1] = (byte)(above[y] + row[y] + below[y]);
            columnSums[0] = _toroidal ? columnSums[n] : (byte)0;
            columnSums[n + 1] = _toroidal ? columnSums[1] : (byte)0;

            var outRow = dst.Slice(x * n, n);
            for (int y = 0; y < n; y++)
            {
                int alive = row[y];
                int neighbors = columnSums[y] + columnSums[y + 1] + columnSums[y + 2] - alive;
                outRow[y] = rule[neighbors + 9 * alive];
            }
        }
        return next;
    }

    private static bool[]? SerializeGrid(bool[,] grid)
    {
        int rows = grid.GetLength(0);
        int cols = grid.GetLength(1);
        var flat = new bool[rows * cols];
        for (int x = 0; x < rows; x++)
            for (int y = 0; y < cols; y++)
                flat[x * cols + y] = grid[x, y];
        return flat;
    }

    private static bool[,] DeserializeGrid(bool[] flat, int size)
    {
        var grid = new bool[size, size];
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                grid[x, y] = flat[x * size + y];
        return grid;
    }
}
