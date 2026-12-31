using GameOfLife3D.NET.Engine;

namespace GameOfLife3D.NET.Tests;

internal static class TestData
{
    /// <summary>Builds a grid from rows of text, where '#' is a live cell.</summary>
    public static bool[,] Grid(params string[] rows)
    {
        var grid = new bool[rows.Length, rows[0].Length];
        for (int x = 0; x < rows.Length; x++)
            for (int y = 0; y < rows[x].Length; y++)
                grid[x, y] = rows[x][y] == '#';
        return grid;
    }

    /// <summary>A repeatable random grid.</summary>
    public static bool[,] RandomGrid(int size, double density = 0.3, int seed = 1)
    {
        var random = new Random(seed);
        var grid = new bool[size, size];
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                grid[x, y] = random.NextDouble() < density;
        return grid;
    }

    public static bool[,] FullGrid(int size)
    {
        var grid = new bool[size, size];
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                grid[x, y] = true;
        return grid;
    }

    public static GameEngine Engine(bool[,] pattern, int gridSize, int generations = 1, string rule = "conway", bool toroidal = true)
    {
        var engine = new GameEngine(gridSize);
        engine.SetRule(rule);
        engine.SetToroidal(toroidal);
        engine.InitializeFromPattern(pattern);
        engine.ComputeGenerations(generations);
        return engine;
    }

    public static Vector2Int[] LiveCells(this GameEngine engine, int generation) =>
        [.. engine.Generations[generation].LiveCells];
}
