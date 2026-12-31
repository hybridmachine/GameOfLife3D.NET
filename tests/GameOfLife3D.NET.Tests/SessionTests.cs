using System.Numerics;
using GameOfLife3D.NET.Camera;
using GameOfLife3D.NET.Engine;
using GameOfLife3D.NET.IO;
using GameOfLife3D.NET.Rendering;

namespace GameOfLife3D.NET.Tests;

public sealed class SessionTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"gol3d-test-{Guid.NewGuid():N}.json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Sessions_survive_a_save_and_load()
    {
        var engine = TestData.Engine(TestData.RandomGrid(25), 25, 30, "highlife", toroidal: false);
        var camera = new CameraController();
        camera.SetState(new CameraState { Target = new Vector3(1, 2, 3), Distance = 44, Phi = 0.5f, Theta = 1.5f });
        var settings = new RenderSettings
        {
            CellPadding = 0.1f,
            FloorMode = FloorMode.Off,
            Shape = CellShape.Capsule,
            FogEnabled = true,
            CellColor = new Vector3(0.1f, 0.2f, 0.3f),
            GradientStops = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ],
        };

        SessionManager.Save(_path, engine, camera, settings, 2, 20);
        var session = SessionManager.Load(_path)!;
        var loadedEngine = new GameEngine();
        loadedEngine.ImportState(session.GameState!);
        var loadedSettings = new RenderSettings();
        SessionManager.ApplyRenderSettings(session.RenderSettings!, loadedSettings);

        Assert.Equal((2, 20), (session.DisplayStart, session.DisplayEnd));
        Assert.Equal((25, "highlife", false, 30),
            (loadedEngine.GridSize, loadedEngine.RuleName, loadedEngine.IsToroidal, loadedEngine.GenerationCount));
        Assert.Equal(engine.LiveCells(29), loadedEngine.LiveCells(29));

        var cameraState = SessionManager.ToCameraState(session.Camera!);
        Assert.Equal((new Vector3(1, 2, 3), 44f, 0.5f, 1.5f),
            (cameraState.Target, cameraState.Distance, cameraState.Phi, cameraState.Theta));

        Assert.Equal((0.1f, FloorMode.Off, CellShape.Capsule, true, new Vector3(0.1f, 0.2f, 0.3f)),
            (loadedSettings.CellPadding, loadedSettings.FloorMode, loadedSettings.Shape, loadedSettings.FogEnabled, loadedSettings.CellColor));
        Assert.Equal(settings.GradientStops, loadedSettings.GradientStops);
    }

    [Theory]
    [InlineData("""{ "ShowGridLines": true, "UseBeveledCubes": false }""", FloorMode.Grid, CellShape.Cube)]
    [InlineData("""{ "ShowGridLines": false, "UseBeveledCubes": true }""", FloorMode.Off, CellShape.BeveledCube)]
    [InlineData("""{ "ShowGridLines": true, "FloorMode": 0 }""", FloorMode.Off, CellShape.BeveledCube)]
    [InlineData("{ }", FloorMode.Reflective, CellShape.BeveledCube)]
    public void Older_sessions_still_load(string renderSettings, FloorMode floor, CellShape shape)
    {
        File.WriteAllText(_path, $$"""{ "RenderSettings": {{renderSettings}} }""");
        var settings = new RenderSettings();

        SessionManager.ApplyRenderSettings(SessionManager.Load(_path)!.RenderSettings!, settings);

        Assert.Equal((floor, shape), (settings.FloorMode, settings.Shape));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, 25)]
    [InlineData(2_000_000, 1)]
    [InlineData(100, 9)]
    public void Malformed_sessions_leave_the_engine_as_it_was(int gridSize, int cellCount)
    {
        var engine = TestData.Engine(TestData.RandomGrid(25), 25, 10, "highlife");
        Generation[] before = [.. engine.Generations];

        Assert.Throws<InvalidDataException>(() => engine.ImportState(new GameState
        {
            GridSize = gridSize,
            RuleName = "seeds",
            Gen0Cells = new bool[cellCount],
        }));

        Assert.Equal((25, "highlife"), (engine.GridSize, engine.RuleName));
        Assert.Equal(before, engine.Generations);
        Assert.True(engine.ComputeSingleGeneration());
    }

    [Fact]
    public void Custom_rules_ignore_impossible_neighbor_counts()
    {
        var engine = new GameEngine();

        engine.ImportState(new GameState
        {
            GridSize = 10,
            RuleName = "custom",
            BirthRule = [3, 9, -1],
            SurvivalRule = [2, 42],
        });

        Assert.Equal("B3/S2", engine.RuleString);
    }
}
