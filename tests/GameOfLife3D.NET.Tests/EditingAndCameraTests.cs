using System.Numerics;
using GameOfLife3D.NET.Camera;
using GameOfLife3D.NET.Editing;
using GameOfLife3D.NET.Engine;
using GameOfLife3D.NET.IO;
using GameOfLife3D.NET.Rendering;
using Silk.NET.Input;

namespace GameOfLife3D.NET.Tests;

public class EditingTests
{
    private const int GridSize = 50;
    private readonly GameEngine _engine = TestData.Engine(new bool[GridSize, GridSize], GridSize, 10);
    private readonly CameraController _camera = new();
    private readonly EditingController _editor;
    private int _editCount;

    public EditingTests()
    {
        _editor = new EditingController(_engine, Renderer3D.CreateWithoutGL(10_000), new GridRayCaster(), _camera)
        {
            CurrentTool = EditTool.Draw,
            OnPatternEdited = () => _editCount++,
        };
        Assert.True(_editor.TryActivate(isPlaying: false, displayStart: 0, GridSize));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(10)]
    public void A_brush_paints_a_square_of_its_size(int size)
    {
        _editor.BrushSize = size;

        ClickCenter();

        var cells = _engine.LiveCells(0);
        Assert.Equal(size * size, cells.Length);
        Assert.Equal(size - 1, cells.Max(c => c.X) - cells.Min(c => c.X));
        Assert.Equal(size - 1, cells.Max(c => c.Y) - cells.Min(c => c.Y));
    }

    [Fact]
    public void Toggling_twice_restores_the_cells()
    {
        _editor.CurrentTool = EditTool.Toggle;
        _editor.BrushSize = 4;

        ClickCenter();
        Assert.Equal(16, _engine.LiveCells(0).Length);
        ClickCenter();
        Assert.Empty(_engine.LiveCells(0));
    }

    [Fact]
    public void Rotating_turns_the_pattern_a_quarter_turn()
    {
        _engine.InitializeFromPattern(TestData.Grid("##", "#.", "#."));
        var original = _engine.LiveCells(0);

        _editor.RotatePattern();
        // Exact positions, because a mirror image would have the same shape.
        Assert.Equal(
            original.Select(c => new Vector2Int(GridSize - 1 - c.Y, c.X)).ToHashSet(),
            _engine.LiveCells(0).ToHashSet());

        for (int i = 0; i < 3; i++) _editor.RotatePattern();
        Assert.Equal(original, _engine.LiveCells(0));
    }

    [Fact]
    public void Edits_are_reported_so_the_timeline_can_follow()
    {
        ClickCenter();
        Assert.Equal((1, 1), (_editCount, _engine.GenerationCount));

        _editor.RotatePattern();
        Assert.Equal(2, _editCount);
    }

    [Fact]
    public void Nothing_changes_outside_edit_mode()
    {
        _editor.Deactivate();

        ClickCenter();
        _editor.RotatePattern();

        Assert.Equal((0, 10), (_editCount, _engine.GenerationCount));
    }

    private void ClickCenter() =>
        _editor.HandleClick(800, 450, _camera.ViewMatrix, _camera.ProjectionMatrix, 1600, 900, GridSize);
}

public class CameraKeyTests
{
    [Theory]
    [InlineData(Key.W)]
    [InlineData(Key.R)]
    [InlineData(Key.E)]
    public void Key_speed_does_not_depend_on_the_frame_rate(Key key)
    {
        var (slowMove, slowTurn) = HoldForOneSecond(key, fps: 30);
        var (fastMove, fastTurn) = HoldForOneSecond(key, fps: 120);

        Assert.True(slowMove > 1f || slowTurn > 0.1f, "The key should do something.");
        Assert.Equal(slowMove, fastMove, 0.05f);
        Assert.Equal(slowTurn, fastTurn, 0.005f);
    }

    [Fact]
    public void R_does_not_raise_the_camera_while_editing() =>
        Assert.Equal((0f, 0f), HoldForOneSecond(Key.R, fps: 60, editing: true));

    private static (float Moved, float Turned) HoldForOneSecond(Key key, int fps, bool editing = false)
    {
        var camera = new CameraController { IsEditModeActive = editing };
        camera.StopAutoOrbit();
        camera.OnKeyDown(null!, key, 0);
        var before = camera.GetState();
        for (int i = 0; i < fps; i++)
            camera.Update(1f / fps);
        var after = camera.GetState();
        return (Vector3.Distance(before.Target, after.Target), MathF.Abs(after.Theta - before.Theta));
    }
}

public class FfmpegArgumentTests
{
    [Theory]
    [InlineData(VideoCodec.H264Mp4, 1601, 901, "crop=1600:900")]
    [InlineData(VideoCodec.H264Mp4, 1600, 901, "crop=1600:900")]
    [InlineData(VideoCodec.H264Mp4, 1600, 900, null)]
    [InlineData(VideoCodec.Vp9Webm, 1601, 901, null)]
    public void H264_crops_odd_window_sizes(VideoCodec codec, int width, int height, string? crop)
    {
        string args = FfmpegEncoder.BuildArgs(codec, width, height, 30, "out.mp4");

        Assert.Contains($"-s {width}x{height}", args);
        if (crop != null) Assert.Contains(crop, args);
        else Assert.DoesNotContain("crop", args);
    }
}
