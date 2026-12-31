using GameOfLife3D.NET.Engine;

namespace GameOfLife3D.NET.Tests;

public class GameEngineTests
{
    public static TheoryData<string, bool, int> RuleCases()
    {
        var cases = new TheoryData<string, bool, int>();
        foreach (string rule in RulePresets.All.Keys)
            foreach (bool toroidal in new[] { true, false })
                foreach (int size in new[] { 1, 2, 3, 25, 32 })
                    cases.Add(rule, toroidal, size);
        return cases;
    }

    // The engine's generation step is written for speed; this checks it against
    // a direct transcription of the rules.
    [Theory]
    [MemberData(nameof(RuleCases))]
    public void Generations_match_a_straightforward_implementation(string rule, bool toroidal, int size)
    {
        var engine = TestData.Engine(TestData.RandomGrid(size, seed: size), size, 20, rule, toroidal);

        var expected = TestData.RandomGrid(size, seed: size);
        for (int generation = 0; generation < 20; generation++)
        {
            Assert.Equal(expected, engine.Generations[generation].Cells);
            Assert.Equal(CellsOf(expected), engine.LiveCells(generation));
            expected = StepNaively(expected, RulePresets.All[rule], toroidal);
        }
    }

    [Fact]
    public void Birth_with_zero_neighbors_fills_an_empty_grid()
    {
        var engine = new GameEngine(10);
        engine.SetCustomRule([0], []);
        engine.InitializeFromPattern(new bool[10, 10]);
        engine.ComputeGenerations(3);

        Assert.Equal(100, engine.LiveCells(1).Length);
        Assert.Empty(engine.LiveCells(2));
    }

    [Fact]
    public void Glider_wraps_around_a_toroidal_grid_and_returns_home()
    {
        // A glider moves one cell diagonally every 4 generations.
        var engine = TestData.Engine(TestData.Grid(".#.", "..#", "###"), 10, 41);

        Assert.Equal(engine.LiveCells(0), engine.LiveCells(40));
        Assert.NotEqual(engine.LiveCells(0), engine.LiveCells(20));
    }

    [Fact]
    public void Computing_stops_at_1000_generations()
    {
        var engine = TestData.Engine(TestData.Grid("###"), 5, 5000);

        Assert.Equal(1000, engine.GenerationCount);
        Assert.False(engine.ComputeSingleGeneration());
    }

    [Fact]
    public void Growth_can_be_spread_over_several_calls()
    {
        var pattern = TestData.RandomGrid(25);
        var engine = TestData.Engine(pattern, 25);

        // Even with no time left, each call makes progress.
        Assert.False(engine.ComputeGenerations(4, TimeSpan.Zero));
        Assert.Equal(2, engine.GenerationCount);
        Assert.False(engine.ComputeGenerations(4, TimeSpan.Zero));
        Assert.True(engine.ComputeGenerations(4, TimeSpan.Zero));
        Assert.True(engine.ComputeGenerations(4, TimeSpan.Zero));

        Assert.Equal(4, engine.GenerationCount);
        Assert.Equal(TestData.Engine(pattern, 25, 4).LiveCells(3), engine.LiveCells(3));
        Assert.True(engine.ComputeGenerations(5000, Timeout.InfiniteTimeSpan));
        Assert.Equal(1000, engine.GenerationCount);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(25)]
    public void Resizing_the_grid_keeps_the_pattern_and_generation_count(int newSize)
    {
        var engine = TestData.Engine(TestData.Grid(".#.", "..#", "###"), 50, 12);

        engine.SetGridSize(newSize);

        Assert.Equal(newSize, engine.GridSize);
        Assert.Equal(12, engine.GenerationCount);
        Assert.All(engine.Generations, g => Assert.Equal(5, g.LiveCells.Count));
        Assert.All(engine.LiveCells(0), c => Assert.InRange(c.X, newSize / 2 - 3, newSize / 2 + 3));
    }

    [Fact]
    public void Shrinking_the_grid_crops_cells_that_no_longer_fit()
    {
        var engine = TestData.Engine(TestData.FullGrid(50), 50);

        engine.SetGridSize(25);

        Assert.Equal(25 * 25, engine.LiveCells(0).Length);
    }

    [Fact]
    public void Resizing_with_no_pattern_gives_a_blank_editable_grid()
    {
        var engine = new GameEngine(50);

        engine.SetGridSize(75);
        engine.SetCellsInGen0([(74, 74, true)]);

        Assert.Equal([new Vector2Int(74, 74)], engine.LiveCells(0));
    }

    [Fact]
    public void Editing_generation_0_drops_the_later_ones_and_ignores_cells_off_the_grid()
    {
        var engine = TestData.Engine(TestData.Grid("###"), 5, 10);

        engine.SetCellsInGen0([(0, 0, true), (2, 2, false), (-1, 0, true), (0, 5, true)]);

        Assert.Equal(1, engine.GenerationCount);
        Assert.Equal([new(0, 0), new(2, 1), new(2, 3)], engine.LiveCells(0));
    }

    [Fact]
    public void Rules_that_match_a_preset_use_its_name()
    {
        var engine = new GameEngine();

        engine.SetRule([6, 3], [3, 2]);
        Assert.Equal("highlife", engine.RuleName);

        engine.SetRule([1], [1]);
        Assert.Equal("custom", engine.RuleName);
        Assert.Equal("B1/S1", engine.RuleString);
    }

    private static bool[,] StepNaively(bool[,] cells, Rule rule, bool toroidal)
    {
        int n = cells.GetLength(0);
        var next = new bool[n, n];
        for (int x = 0; x < n; x++)
        {
            for (int y = 0; y < n; y++)
            {
                int neighbors = 0;
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = x + dx, ny = y + dy;
                        if (toroidal) (nx, ny) = ((nx + n) % n, (ny + n) % n);
                        else if (nx < 0 || nx >= n || ny < 0 || ny >= n) continue;
                        if (cells[nx, ny]) neighbors++;
                    }
                }
                next[x, y] = (cells[x, y] ? rule.Survival : rule.Birth).Contains(neighbors);
            }
        }
        return next;
    }

    private static List<Vector2Int> CellsOf(bool[,] cells)
    {
        var result = new List<Vector2Int>();
        for (int x = 0; x < cells.GetLength(0); x++)
            for (int y = 0; y < cells.GetLength(1); y++)
                if (cells[x, y]) result.Add(new(x, y));
        return result;
    }
}
