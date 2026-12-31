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
    private readonly EditingController _editor;
    private int _changeCount;

    public EditingTests()
    {
        _editor = new(_engine, Renderer3D.CreateWithoutGL(10_000));
        _editor.CurrentTool = EditTool.Draw;
        _editor.OnTowerChanged = () => _changeCount++;
        _editor.Activate();
        _changeCount = 0; // opening reports a change
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(10)]
    public void A_brush_paints_a_square_of_its_size(int size)
    {
        _editor.BrushSize = size;

        Stroke(new Vector2Int(25, 25));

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

        Stroke(new Vector2Int(25, 25));
        Assert.Equal(16, _engine.LiveCells(0).Length);
        Stroke(new Vector2Int(25, 25));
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
        Stroke(new Vector2Int(25, 25));
        Assert.Equal((1, 1), (_changeCount, _engine.GenerationCount));

        _editor.RotatePattern();
        Assert.Equal(2, _changeCount);
    }

    [Fact]
    public void Opening_growing_and_closing_report_a_change_only_if_the_tower_changed()
    {
        _editor.Deactivate(); // finishes the tower
        _changeCount = 0;
        _editor.Activate();
        Assert.Equal(1, _changeCount);

        _editor.Update(Timeout.InfiniteTimeSpan); // already at its height
        _editor.Deactivate();
        Assert.Equal(1, _changeCount);

        _editor.Activate();
        Stroke(new Vector2Int(25, 25));
        _changeCount = 0;
        _editor.Update(TimeSpan.Zero);
        Assert.Equal(1, _changeCount);
        _editor.Deactivate(); // finishes the rest
        Assert.Equal(2, _changeCount);
    }

    [Fact]
    public void Nothing_changes_while_the_pad_is_closed()
    {
        _editor.Deactivate();
        var afterClosing = (_changeCount, _engine.GenerationCount);

        Stroke(new Vector2Int(25, 25));
        _editor.RotatePattern();

        Assert.Equal(afterClosing, (_changeCount, _engine.GenerationCount));
    }

    [Fact]
    public void Fast_strokes_leave_no_gaps()
    {
        Stroke(new(5, 5), new(25, 12));

        var cells = _engine.LiveCells(0);
        Assert.Equal(Enumerable.Range(5, 21), cells.Select(c => c.X));
        Assert.All(cells.Zip(cells.Skip(1)), pair => Assert.InRange(pair.Second.Y - pair.First.Y, 0, 1));
    }

    [Fact]
    public void The_first_cell_decides_whether_toggle_draws_or_erases()
    {
        _editor.CurrentTool = EditTool.Toggle;

        Stroke(new(5, 5), new(9, 5), new(5, 5)); // going back over it doesn't flicker
        Assert.Equal(5, _engine.LiveCells(0).Length);

        Stroke(new(7, 5), new(12, 5));
        Assert.Equal([new(5, 5), new(6, 5)], _engine.LiveCells(0));
    }

    [Fact]
    public void Strokes_can_leave_the_grid_and_come_back()
    {
        Stroke(new(2, 2), new(-10, 2), new(-10, 4), new(2, 4));

        Assert.Equal(6, _engine.LiveCells(0).Length);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void A_line_from_far_off_the_grid_to_far_off_the_other_side_crosses_it(int brushSize)
    {
        _editor.BrushSize = brushSize;

        Stroke(new(int.MinValue, 10), new(int.MaxValue, 10));

        Assert.Equal(GridSize * brushSize, _engine.LiveCells(0).Length);
    }

    [Theory]
    [InlineData(int.MinValue, 30, 11)]
    [InlineData(int.MaxValue, 30, 40)]
    [InlineData(10, int.MinValue, 31)]
    [InlineData(10, int.MaxValue, 20)]
    [InlineData(int.MinValue, int.MinValue, 11)]
    public void Strokes_can_go_as_far_off_the_grid_as_possible_and_come_back(int x, int y, int expected)
    {
        Stroke(new(10, 30), new(x, y), new(10, 30));

        Assert.Equal(expected, _engine.LiveCells(0).Length);
    }

    [Fact]
    public void A_brush_centered_just_off_the_grid_still_paints_its_edge()
    {
        _editor.BrushSize = 10; // covers 4 cells before its center and 5 after

        Stroke(new(-5, 20), new(-5, 20_000));
        Assert.Equal(GridSize - 16, _engine.LiveCells(0).Length);

        _editor.Clear();
        Stroke(new(GridSize + 3, 20), new(GridSize + 3, -20_000));
        Assert.Equal(26, _engine.LiveCells(0).Length);
    }

    [Fact]
    public void Painting_what_is_already_there_keeps_the_tower()
    {
        Stroke(new(5, 5), new(9, 5));
        _engine.ComputeGenerations(10);

        Stroke(new(5, 5), new(9, 5));

        Assert.Equal(10, _engine.GenerationCount);
        _editor.Undo(); // the second stroke changed nothing, so this undoes the first
        Assert.Empty(_engine.LiveCells(0));
    }

    [Fact]
    public void Undo_takes_back_strokes_rotation_and_clear()
    {
        Stroke(new(5, 5), new(9, 5));
        var drawn = _engine.LiveCells(0);
        _editor.RotatePattern();
        var rotated = _engine.LiveCells(0);
        _editor.Clear();
        Assert.Empty(_engine.LiveCells(0));

        _editor.Undo();
        Assert.Equal(rotated, _engine.LiveCells(0));
        _editor.Undo();
        Assert.Equal(drawn, _engine.LiveCells(0));
        _editor.Undo();
        Assert.Empty(_engine.LiveCells(0));
        Assert.False(_editor.CanUndo);
    }

    [Fact]
    public void Undo_remembers_the_last_100_strokes()
    {
        for (int i = 0; i < 105; i++) Stroke(new Vector2Int(i % GridSize, i / GridSize));

        while (_editor.CanUndo) _editor.Undo();

        Assert.Equal(5, _engine.LiveCells(0).Length);
    }

    [Fact]
    public void Undo_starts_over_with_a_new_pattern_or_grid_but_survives_a_rule_change()
    {
        Stroke(new Vector2Int(5, 5));
        _engine.SetRule("highlife");
        _engine.InitializeFromPattern(_engine.Generations[0].Cells); // how the app recomputes
        Assert.True(_editor.CanUndo);

        _engine.InitializeFromPattern(TestData.Grid("###"));
        Assert.False(_editor.CanUndo);

        Stroke(new Vector2Int(5, 5));
        _editor.ResizeGrid(25);
        Assert.False(_editor.CanUndo);
        _editor.Undo();
        Assert.Equal(25, _engine.GridSize);
    }

    [Theory]
    [InlineData(10, 50)]
    [InlineData(80, 80)]
    public void The_tower_regrows_to_its_height_after_a_stroke(int before, int expected)
    {
        _editor.Deactivate();
        _engine.InitializeFromPattern(TestData.Grid("###"));
        _engine.ComputeGenerations(before);
        _editor.Activate();

        Stroke(new Vector2Int(5, 5));
        _editor.Update(Timeout.InfiniteTimeSpan);

        Assert.Equal((expected, expected), (_editor.TargetHeight, _engine.GenerationCount));
    }

    [Fact]
    public void Generations_added_by_play_raise_the_height()
    {
        _editor.Activate();
        _editor.Update(Timeout.InfiniteTimeSpan);
        _engine.ComputeSingleGeneration();

        Stroke(new Vector2Int(5, 5)); // before the next Update has seen the new one
        _editor.Update(Timeout.InfiniteTimeSpan);

        Assert.Equal(51, _engine.GenerationCount);
    }

    [Fact]
    public void Growth_continues_over_several_frames_and_closing_finishes_it()
    {
        _editor.Activate();
        Stroke(new Vector2Int(5, 5));

        _editor.Update(TimeSpan.Zero);
        _editor.Update(TimeSpan.Zero);
        Assert.Equal(3, _engine.GenerationCount);

        _editor.Deactivate();
        Assert.Equal(50, _engine.GenerationCount);
    }

    [Fact]
    public void Patterns_loaded_while_the_pad_is_open_grow_too()
    {
        _editor.Activate();
        _engine.InitializeFromPattern(TestData.Grid("###"));

        _editor.Update(Timeout.InfiniteTimeSpan);

        Assert.Equal(50, _engine.GenerationCount);
    }

    [Fact]
    public void The_pad_opens_on_an_empty_world()
    {
        _editor.Deactivate();
        _engine.Clear();

        _editor.Activate();
        Stroke(new Vector2Int(5, 5));

        Assert.Single(_engine.LiveCells(0));
    }

    [Fact]
    public void Closing_mid_stroke_keeps_the_drawing_as_one_undo_step()
    {
        _editor.BeginStroke(new(5, 5));
        _editor.ContinueStroke(new(9, 5));

        _editor.Deactivate();

        Assert.False(_editor.IsStrokeActive);
        Assert.Equal(5, _engine.LiveCells(0).Length);
        _editor.Activate();
        _editor.Undo();
        Assert.Empty(_engine.LiveCells(0));
    }

    [Fact]
    public void A_large_tower_is_up_to_date_on_every_frame_of_a_stroke()
    {
        var engine = TestData.Engine(TestData.FullGrid(200), 200, 10, "lifewithoutdeath");
        var renderer = Renderer3D.CreateWithoutGL(1_000_000);
        renderer.SetGridSize(200);
        renderer.ForceSynchronousRebuilds = true; // as App sets while the pad is open
        var editor = new EditingController(engine, renderer);
        editor.CurrentTool = EditTool.Erase;
        editor.Activate();
        editor.BeginStroke(new(10, 10));

        for (int frame = 1; frame <= 5; frame++)
        {
            editor.ContinueStroke(new(10 + frame, 10));
            editor.Update(TimeSpan.Zero); // one more generation: 80,000 cells
            engine.ComputeGenerations(10);
            renderer.UpdateGenerations(engine.Generations, 0, 9);
            Assert.Equal(10 * (200 * 200 - 1 - frame), renderer.GetVisibleCellCount());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_show_gives_the_drawing_back(bool padOpen)
    {
        _engine.SetRule("highlife");
        _engine.InitializeFromPattern(TestData.RandomGrid(GridSize));
        _engine.ComputeGenerations(60);
        _editor.BeginStroke(new(5, 5));
        _editor.ContinueStroke(new(9, 5));
        if (!padOpen) _editor.Deactivate();
        var drawing = _engine.LiveCells(0);

        _editor.SetDrawingAside();
        Assert.False(_editor.IsActive);
        _engine.ComputeGenerations(60);
        var tower = Tower();
        PlayShow();
        _engine.SetRule("highlife");

        Assert.True(_editor.RestoreDrawing());
        Assert.False(_editor.IsActive);
        Assert.Equal(60, _engine.GenerationCount);
        Assert.Equal(drawing, _engine.LiveCells(0));
        Assert.Equal(tower, Tower());
    }

    [Fact]
    public void A_show_does_not_wait_for_a_tower_it_is_about_to_replace()
    {
        _engine.ComputeGenerations(60);
        _editor.Update(TimeSpan.Zero); // raises the height to 60
        _editor.BeginStroke(new(5, 5));
        _editor.ContinueStroke(new(9, 5));

        _editor.SetDrawingAside();

        Assert.Equal(1, _engine.GenerationCount);
        Assert.False(_editor.IsActive);
        PlayShow();
        Assert.True(_editor.RestoreDrawing());
        Assert.Equal(60, _engine.GenerationCount);
        _editor.Activate();
        _editor.Undo(); // the interrupted stroke is one step
        Assert.Empty(_engine.LiveCells(0));
    }

    [Fact]
    public void Undo_still_works_on_a_drawing_a_show_gave_back()
    {
        Stroke(new Vector2Int(5, 5));
        Stroke(new Vector2Int(7, 7));

        _editor.SetDrawingAside();
        PlayShow();
        Assert.False(_editor.CanUndo); // the show's pattern isn't the user's
        _editor.RestoreDrawing();
        _editor.Activate();

        _editor.Undo();
        Assert.Equal([new(5, 5)], _engine.LiveCells(0));
        _editor.Undo();
        Assert.Empty(_engine.LiveCells(0));
        Assert.False(_editor.CanUndo);
    }

    [Fact]
    public void A_show_gives_a_cleared_drawing_back_blank()
    {
        Stroke(new Vector2Int(5, 5));
        _editor.Clear();

        _editor.SetDrawingAside();
        PlayShow();

        Assert.True(_editor.RestoreDrawing());
        Assert.Empty(_engine.LiveCells(0));
        _editor.Activate();
        _editor.Undo();
        Assert.Single(_engine.LiveCells(0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_show_keeps_its_last_pattern_if_there_was_no_drawing(bool replaced)
    {
        if (replaced)
        {
            Stroke(new Vector2Int(5, 5));
            _engine.InitializeFromPattern(TestData.Grid("##", "##"));
        }

        _editor.SetDrawingAside();
        PlayShow();
        var shown = Tower();

        Assert.False(_editor.RestoreDrawing());
        Assert.Equal(shown, Tower());
    }

    [Fact]
    public void Each_show_gives_back_only_the_drawing_it_interrupted()
    {
        Stroke(new Vector2Int(5, 5));
        _editor.SetDrawingAside();
        PlayShow();
        _editor.RestoreDrawing();

        // Drawn on since the first show.
        _editor.Activate();
        Stroke(new Vector2Int(7, 7));
        _editor.SetDrawingAside();
        PlayShow();
        Assert.True(_editor.RestoreDrawing());
        Assert.Equal([new(5, 5), new(7, 7)], _engine.LiveCells(0));

        // Replaced since the second.
        _engine.InitializeFromPattern(TestData.Grid("##", "##"));
        _editor.SetDrawingAside();
        PlayShow();
        var shown = Tower();
        Assert.False(_editor.RestoreDrawing());
        Assert.Equal(shown, Tower());
    }

    [Theory]
    [InlineData(true, 75)]
    [InlineData(false, 75)]
    [InlineData(true, 75, 100)]
    [InlineData(false, 75, 100)]
    [InlineData(false, 75, 25)]
    public void Shows_give_back_a_drawing_on_a_resized_grid(bool padOpen, params int[] sizes)
    {
        Stroke(new(20, 25), new(30, 25));
        if (!padOpen) _editor.Deactivate();

        foreach (int size in sizes) _editor.ResizeGrid(size);
        var drawing = _engine.LiveCells(0);
        Assert.Equal(11, drawing.Length);

        for (int show = 0; show < 2; show++)
        {
            _editor.SetDrawingAside();
            PlayShow();
            Assert.True(_editor.RestoreDrawing());
            Assert.Equal((sizes[^1], 50), (_engine.GridSize, _engine.GenerationCount));
            Assert.Equal(drawing, _engine.LiveCells(0));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Resizing_does_not_turn_a_loaded_pattern_into_a_drawing(bool padOpen)
    {
        Stroke(new Vector2Int(5, 5));
        if (!padOpen) _editor.Deactivate();
        _engine.InitializeFromPattern(TestData.Grid("##", "##"));
        _editor.Update(TimeSpan.Zero); // regrows part of the tower if the pad is open

        _editor.ResizeGrid(75);

        _editor.Update(Timeout.InfiniteTimeSpan);
        Assert.Equal(4, _engine.LiveCells(0).Length);
        Assert.Equal(padOpen ? 50 : 1, _engine.GenerationCount);
        _editor.SetDrawingAside();
        PlayShow();
        Assert.False(_editor.RestoreDrawing());
    }

    /// <summary>Replaces the pattern and rule as cinematic mode does.</summary>
    private void PlayShow()
    {
        _engine.SetRule("conway");
        _engine.InitializeFromPattern(TestData.Grid("###"));
        _engine.ComputeGenerations(50);
        _ = _editor.CanUndo; // the menu may ask at any time
    }

    private Vector2Int[][] Tower() =>
        [.. Enumerable.Range(0, _engine.GenerationCount).Select(_engine.LiveCells)];

    private void Stroke(params Vector2Int[] cells)
    {
        _editor.BeginStroke(cells[0]);
        foreach (var cell in cells.Skip(1)) _editor.ContinueStroke(cell);
        _editor.EndStroke();
    }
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
    public void R_does_not_raise_the_camera_while_it_is_suppressed() =>
        Assert.Equal((0f, 0f), HoldForOneSecond(Key.R, fps: 60, suppressRaise: true));

    private static (float Moved, float Turned) HoldForOneSecond(Key key, int fps, bool suppressRaise = false)
    {
        var camera = new CameraController { SuppressRaiseKey = suppressRaise };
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
