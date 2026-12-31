using System.Diagnostics;
using System.Numerics;
using GameOfLife3D.NET.Engine;
using GameOfLife3D.NET.Rendering;

namespace GameOfLife3D.NET.Tests;

/// <summary>
/// Drives Renderer3D's instance tracking the way the app does, one
/// UpdateGenerations call per frame, and checks the cells it would draw.
/// </summary>
public class RendererRebuildTests
{
    private const int GridSize = 200;
    private const int CellsPerGeneration = GridSize * GridSize;

    // A full grid never changes under this rule, so sizes are easy to reason
    // about: 7 generations pass the 250k threshold for background rebuilds.
    private static GameEngine FullEngine(int generations) =>
        TestData.Engine(TestData.FullGrid(GridSize), GridSize, generations, "lifewithoutdeath");

    private static Renderer3D Renderer(int maxInstances = 1_000_000)
    {
        var renderer = Renderer3D.CreateWithoutGL(maxInstances);
        renderer.SetGridSize(GridSize);
        return renderer;
    }

    [Fact]
    public void Small_scenes_follow_the_range_immediately()
    {
        var engine = TestData.Engine(TestData.RandomGrid(GridSize), GridSize, 10);
        var renderer = Renderer();

        foreach (var (start, end) in new[] { (0, 4), (0, 9), (0, 2), (3, 7), (0, 9) })
        {
            renderer.UpdateGenerations(engine.Generations, start, end);
            AssertShows(renderer, engine, start, end);
        }
    }

    [Fact]
    public void A_rebuild_longer_than_a_frame_still_lands()
    {
        // 2M cells take several of these 1 ms frames to rebuild.
        var engine = FullEngine(50);
        var renderer = Renderer(maxInstances: 2_000_000);

        // The first frame must only hand the work off, not block on it.
        renderer.UpdateGenerations(engine.Generations, 0, 49);
        Assert.Equal(0, renderer.GetVisibleCellCount());

        RunFramesUntilShown(renderer, engine, 0, 49);
    }

    [Fact]
    public void Moving_the_start_of_a_large_range_updates_the_scene()
    {
        var engine = FullEngine(12);
        var renderer = Renderer();
        RunFramesUntilShown(renderer, engine, 0, 11);

        RunFramesUntilShown(renderer, engine, 1, 11);
        RunFramesUntilShown(renderer, engine, 0, 11);
    }

    [Fact]
    public void The_range_can_change_while_a_rebuild_is_running()
    {
        var engine = FullEngine(20);
        var renderer = Renderer();

        renderer.UpdateGenerations(engine.Generations, 0, 9);
        RunFramesUntilShown(renderer, engine, 0, 19);

        renderer.InvalidateState();
        renderer.UpdateGenerations(engine.Generations, 0, 19);
        RunFramesUntilShown(renderer, engine, 0, 3);
    }

    [Fact]
    public void A_new_pattern_replaces_one_that_is_still_being_rebuilt()
    {
        var engine = FullEngine(20);
        var renderer = Renderer();
        renderer.UpdateGenerations(engine.Generations, 0, 19);

        engine.SetRule("conway");
        engine.InitializeFromPattern(TestData.RandomGrid(GridSize));
        engine.ComputeGenerations(20);
        renderer.InvalidateState();

        RunFramesUntilShown(renderer, engine, 0, 19);
        Thread.Sleep(50); // let the abandoned rebuild finish
        renderer.UpdateGenerations(engine.Generations, 0, 19);
        AssertShows(renderer, engine, 0, 19);
    }

    [Fact]
    public void Scenes_over_the_instance_limit_are_capped_and_can_be_shortened_again()
    {
        var engine = FullEngine(20);
        var renderer = Renderer(maxInstances: 10 * CellsPerGeneration + 5);

        RunFrames(renderer, engine, 0, 19, () => renderer.GetVisibleCellCount() == 10 * CellsPerGeneration + 5);
        RunFramesUntilShown(renderer, engine, 0, 8);
    }

    [Fact]
    public void Recording_rebuilds_without_waiting()
    {
        var engine = FullEngine(20);
        var renderer = Renderer();
        renderer.UpdateGenerations(engine.Generations, 0, 19); // starts in the background

        renderer.ForceSynchronousRebuilds = true;
        renderer.UpdateGenerations(engine.Generations, 0, 19);

        AssertShows(renderer, engine, 0, 19);
    }

    [Theory]
    [InlineData(CellShape.BeveledCube, 150_000, CellShape.BeveledCube)]
    [InlineData(CellShape.BeveledCube, 150_001, CellShape.Cube)]
    [InlineData(CellShape.Sphere, 500_000, CellShape.Sphere)]
    [InlineData(CellShape.Sphere, 500_001, CellShape.Icosahedron)]
    [InlineData(CellShape.Tetrahedron, 4_000_000, CellShape.Tetrahedron)]
    public void Detailed_shapes_are_simplified_at_high_cell_counts(CellShape shape, int count, CellShape expected) =>
        Assert.Equal(expected, CellMeshGeometryFactory.ResolveRenderShape(shape, count));

    private static void RunFramesUntilShown(Renderer3D renderer, GameEngine engine, int start, int end)
    {
        RunFrames(renderer, engine, start, end, () => IsShown(renderer, engine, start, end));
        AssertShows(renderer, engine, start, end);
    }

    private static void RunFrames(Renderer3D renderer, GameEngine engine, int start, int end, Func<bool> isDone)
    {
        // Normally done in milliseconds; the limit only matters on failure.
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(5))
        {
            renderer.UpdateGenerations(engine.Generations, start, end);
            if (isDone()) return;
            Thread.Sleep(1);
        }
        Assert.Fail($"Generations {start}-{end} never appeared.");
    }

    private static bool IsShown(Renderer3D renderer, GameEngine engine, int start, int end)
    {
        int count = Enumerable.Range(start, end - start + 1).Sum(g => engine.Generations[g].LiveCells.Count);
        var buffer = renderer.GetInstanceBuffer();
        return renderer.GetVisibleCellCount() == count
            && buffer[0].GenerationT == start
            && buffer[count - 1].GenerationT == end;
    }

    private static void AssertShows(Renderer3D renderer, GameEngine engine, int start, int end)
    {
        var buffer = renderer.GetInstanceBuffer();
        int i = 0;
        for (int g = start; g <= end; g++)
        {
            foreach (var cell in engine.Generations[g].LiveCells)
            {
                var expected = new Vector3(cell.X - GridSize / 2f, g, cell.Y - GridSize / 2f);
                if (buffer[i].Position != expected || buffer[i].GenerationT != g)
                    Assert.Fail($"Instance {i} is {buffer[i].Position}, expected {expected}.");
                i++;
            }
        }
        Assert.Equal(i, renderer.GetVisibleCellCount());
    }
}
