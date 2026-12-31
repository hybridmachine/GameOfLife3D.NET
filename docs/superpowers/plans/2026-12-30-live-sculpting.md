# Live Sculpting Drawing Pad Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Draw on a flat pad and watch the whole tower regrow while the mouse button is still down.

**Architecture:** `EditingController` owns strokes, undo and tower growth, with no UI code. `PadView` is the pad's zoom and pan math. `DrawingPad` is a thin ImGui window that turns mouse input into controller calls. `App` calls the controller once per frame to grow the tower within a time budget.

**Tech Stack:** .NET 10, Silk.NET 2.23 (OpenGL 3.3), ImGui.NET, xunit.v3.

**Spec:** `docs/superpowers/specs/2026-12-30-live-sculpting-design.md`

## Global Constraints

- Minimum tower height 50 generations; engine cap 1000. Growth budget 8 ms per frame. Undo keeps the last 100 strokes. Brush sizes 1–10.
- No new packages. File-scoped namespaces, nullable enabled, `_camelCase` private fields.
- Grid cells are `[x, y]`, where `x` is world X and `y` is world Z. On the pad, `x` runs right and `y` runs down, so the far edge of the scene (−Z) is at the top.
- Every task ends with `dotnet build` at 0 warnings and `dotnet test` fully passing.
- Work on `feature/live-sculpting`. Commit messages end with `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`. Never add `.local/`, `Library/` or `graphify-out/`. Don't push.

## Review Focus

1. Dragging off the pad and back in mid-stroke: the stroke continues, and nothing outside the grid is touched. (Task 2)
2. Painting over cells that already have the right state: the tower must not drop and regrow. (Task 2)
3. Changing the rule or wraparound with the pad open: undo history survives, because the drawing is the same. (Task 2)
4. Painting while playing: generations that Play just added still count toward the target height. (Task 3)
5. Recording with the pad open: every frame gets the full tower, so the video doesn't depend on machine speed. (Tasks 3 and 5)

## Files

| File | Change |
|---|---|
| `src/GameOfLife3D.NET/Engine/GameEngine.cs` | Time-limited generation |
| `src/GameOfLife3D.NET/Editing/EditingController.cs` | Strokes, undo, target height; loses picking and camera code |
| `src/GameOfLife3D.NET/Editing/GridRayCaster.cs` | Deleted |
| `src/GameOfLife3D.NET/UI/PadView.cs` | New: zoom, pan and coordinate math |
| `src/GameOfLife3D.NET/UI/DrawingPad.cs` | New: the window and its texture |
| `src/GameOfLife3D.NET/UI/ImGuiUI.cs` | Edit menu and shortcuts list |
| `src/GameOfLife3D.NET/App.cs` | Wiring, keys, per-frame growth |
| `src/GameOfLife3D.NET/Camera/CameraController.cs` | Rename one property |
| `src/GameOfLife3D.NET/Rendering/Renderer3D.cs` | Remove the unused brush preview |
| `tests/GameOfLife3D.NET.Tests/` | `GameEngineTests`, `EditingAndCameraTests`, new `PadViewTests` |

The shaders' `isPreview` branches become unreachable. They are harmless and stay out of this plan.

---

### Task 1: Compute generations within a time budget

**Files:** Modify `Engine/GameEngine.cs` (`ComputeGenerations`). Test: `GameEngineTests.cs`.

**Interfaces:**
- Produces: `public bool ComputeGenerations(int count, TimeSpan budget)`. Returns true once the engine holds `Math.Min(count, 1000)` generations. `Timeout.InfiniteTimeSpan` means no limit.

- [ ] **Step 1: Write the failing test**

```csharp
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
```

- [ ] **Step 2:** Run `dotnet test`. Expected: build error, no overload takes 2 arguments.
- [ ] **Step 3: Implement.** Check the elapsed time after each generation, so a call always adds at least one if any are missing. `ComputeGenerations(int)` calls the new overload with `Timeout.InfiniteTimeSpan`.
- [ ] **Step 4:** Run `dotnet test`. Expected: all pass.
- [ ] **Step 5:** Commit: `Let the engine compute generations within a time budget`

---

### Task 2: Strokes and undo

**Files:** Modify `Editing/EditingController.cs`. Test: `EditingTests` in `EditingAndCameraTests.cs`.

**Interfaces** (all do nothing unless `IsActive`):
- `void BeginStroke(Vector2Int cell)`, `void ContinueStroke(Vector2Int cell)`, `void EndStroke()`, `bool IsStrokeActive { get; }`
- `void Undo()`, `bool CanUndo { get; }`, `void Clear()`; `RotatePattern()` keeps its signature
- `Vector2Int BrushStart(Vector2Int cell)`: the brush's top-left cell, `cell - (BrushSize - 1) / 2` on each axis
- `BrushSize` clamps itself to 1–10

The old `HandleClick` path stays until Task 5, so the app keeps working.

- [ ] **Step 1: Write the failing tests.** Add this helper, then the tests:

```csharp
private void Stroke(params Vector2Int[] cells)
{
    _editor.BeginStroke(cells[0]);
    foreach (var cell in cells.Skip(1)) _editor.ContinueStroke(cell);
    _editor.EndStroke();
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
    _engine.SetGridSize(25);
    Assert.False(_editor.CanUndo);
    _editor.Undo();
    Assert.Equal(25, _engine.GridSize);
}
```

- [ ] **Step 2:** Run `dotnet test`. Expected: build errors for the missing members.
- [ ] **Step 3: Implement.** Decisions the tests don't settle:
  - Connect consecutive positions with Bresenham's line and stamp the brush at every cell on it, as one `SetCellsInGen0` call.
  - Drop edits that change nothing. If none are left, don't touch the engine.
  - History holds copies of generation 0. The controller also keeps a copy of generation 0 as it last left it; if the engine's differs in size or content when any member is used, something else loaded a pattern, so clear the history. Compare contents, not references, because a rule change recreates the same grid.
  - A stroke becomes one undo step in `EndStroke`, and only if it changed something. `Undo`, `RotatePattern` and `Clear` do nothing during a stroke. `Deactivate` ends the stroke first.
  - Rotate and Clear go through the same change-and-record path, and every change calls `InvalidateState` and `OnPatternEdited` as today.
- [ ] **Step 4:** Run `dotnet test`. Expected: all pass, including the existing brush and rotation tests.
- [ ] **Step 5:** Commit: `Add continuous strokes and undo to pattern editing`

---

### Task 3: Keep the tower grown

**Files:** Modify `Editing/EditingController.cs`. Test: `EditingTests`.

**Interfaces:**
- Consumes: `GameEngine.ComputeGenerations(int, TimeSpan)` from Task 1.
- Produces: `void Activate()`, `int TargetHeight { get; }`, `void Update(TimeSpan growthBudget)`, `static readonly TimeSpan GrowthBudget` (8 ms), `const int MinTowerHeight = 50`. `Deactivate()` also finishes the tower.

- [ ] **Step 1: Write the failing tests.** The test class's constructor already opens the pad on 10 blank generations, so `Activate` here is a no-op unless the test closed it first.

```csharp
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
public void A_large_tower_is_up_to_date_on_every_frame_of_a_stroke()
{
    var engine = TestData.Engine(TestData.FullGrid(200), 200, 10, "lifewithoutdeath");
    var renderer = Renderer3D.CreateWithoutGL(1_000_000);
    renderer.SetGridSize(200);
    renderer.ForceSynchronousRebuilds = true; // as App sets while the pad is open
    var editor = NewEditor(engine, renderer);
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
```

`NewEditor(GameEngine, Renderer3D)` is a private helper around the constructor, so Task 5 changes one line.

- [ ] **Step 2:** Run `dotnet test`. Expected: build errors for the missing members.
- [ ] **Step 3: Implement.** `Activate` does nothing if already active. Otherwise it sets the target to `Math.Max(MinTowerHeight, GenerationCount)`, creates a blank generation 0 if there is none, and calls `OnPatternEdited` so the display starts at generation 0. The target is raised to the current count both in `Update` and right before an edit drops generations. `Update` calls `OnPatternEdited` only when it added generations, so scrubbing the timeline isn't overridden. Leave `TryActivate` alone for now, except that it calls the same setup.
- [ ] **Step 4:** Run `dotnet test`. Expected: all pass. Two existing tests need adjusting: set `_editCount = 0` after activation in the constructor, since opening now reports a change, and in `Nothing_changes_outside_edit_mode` compare against the counts taken right after closing, since closing completes the tower.
- [ ] **Step 5:** Commit: `Regrow the tower after each edit`

---

### Task 4: Pad zoom and coordinates

**Files:** Create `UI/PadView.cs`. Test: create `PadViewTests.cs`.

**Interfaces:**
- Produces `public sealed class PadView`. Pad points run from (0, 0) at the top left to (1, 1) at the bottom right; cell coordinates are fractional, and cell `(3, 4)` covers 3–4 across and 4–5 down.
  - `int GridSize { get; set; }` (changing it resets the view), `float VisibleCells { get; }`, `Vector2 Origin { get; }` (cell at the top left)
  - `Vector2 ToCells(Vector2 padPoint)`, `Vector2 ToPad(Vector2 cells)`, `Vector2Int CellAt(Vector2 padPoint)` (floors, so it can be outside the grid)
  - `void ZoomAt(Vector2 padPoint, float wheel)`: 1.2× per wheel step, showing between 10 cells and the whole grid
  - `void Pan(Vector2 padDelta)`: the content follows the mouse and stops at the grid's edges
  - `static Vector2? CameraMarker(Vector3 cameraPosition)`: the point on the pad's edge facing the camera, or null when it is directly overhead

- [ ] **Step 1: Write the failing tests**

```csharp
public class PadViewTests
{
    private readonly PadView _view = new() { GridSize = 50 };

    [Fact]
    public void Opens_showing_the_whole_grid()
    {
        Assert.Equal(new Vector2Int(0, 0), _view.CellAt(new(0.001f, 0.001f)));
        Assert.Equal(new Vector2Int(49, 0), _view.CellAt(new(0.999f, 0.001f)));
        Assert.Equal(new Vector2Int(-1, 50), _view.CellAt(new(-0.01f, 1.01f)));
    }

    [Fact]
    public void Zooming_keeps_the_cell_under_the_cursor()
    {
        var cursor = new Vector2(0.3f, 0.6f);
        var before = _view.ToCells(cursor);

        _view.ZoomAt(cursor, 3);

        Assert.True(_view.VisibleCells < 50);
        Assert.Equal(before.X, _view.ToCells(cursor).X, 0.001f);
        Assert.Equal(before.Y, _view.ToCells(cursor).Y, 0.001f);
        Assert.Equal(cursor.X, _view.ToPad(before).X, 0.001f);
    }

    [Fact]
    public void Zoom_and_pan_stay_within_the_grid()
    {
        _view.ZoomAt(new(0.5f, 0.5f), 100);
        Assert.Equal(10f, _view.VisibleCells, 0.001f);

        _view.Pan(new(100, -100));
        Assert.Equal(0f, _view.Origin.X, 0.001f);
        Assert.Equal(40f, _view.Origin.Y, 0.001f);

        _view.ZoomAt(new(0.5f, 0.5f), -100);
        Assert.Equal((50f, Vector2.Zero), (_view.VisibleCells, _view.Origin));
    }

    [Fact]
    public void Changing_the_grid_size_shows_the_whole_grid_again()
    {
        _view.ZoomAt(new(0.5f, 0.5f), 5);
        _view.GridSize = 200;
        Assert.Equal((200f, Vector2.Zero), (_view.VisibleCells, _view.Origin));
    }

    [Theory]
    [InlineData(0, 90, 0.5f, 1f)]   // in front of the scene: bottom edge
    [InlineData(90, 0, 1f, 0.5f)]
    [InlineData(-30, -30, 0f, 0f)]
    public void Marker_sits_on_the_edge_facing_the_camera(float x, float z, float padX, float padY)
    {
        var marker = PadView.CameraMarker(new Vector3(x, 40, z))!.Value;
        Assert.Equal(padX, marker.X, 0.001f);
        Assert.Equal(padY, marker.Y, 0.001f);
    }

    [Fact]
    public void Marker_is_hidden_when_looking_straight_down() =>
        Assert.Null(PadView.CameraMarker(new Vector3(0, 40, 0)));
}
```

- [ ] **Step 2:** Run `dotnet test`. Expected: build error, `PadView` not found.
- [ ] **Step 3: Implement `PadView`.** Grids of 10 cells or fewer always show whole.
- [ ] **Step 4:** Run `dotnet test`. Expected: all pass.
- [ ] **Step 5:** Commit: `Add zoom and pan math for the drawing pad`

---

### Task 5: The drawing pad window replaces edit mode

**Files:** Create `UI/DrawingPad.cs`. Modify `App.cs`, `UI/ImGuiUI.cs` (`RenderEditMenu`, `RenderShortcutsPopup`, flythrough item), `Editing/EditingController.cs`, `Camera/CameraController.cs`, `Rendering/Renderer3D.cs`, `EditingAndCameraTests.cs`. Delete `Editing/GridRayCaster.cs`.

**Interfaces:**
- Consumes: everything from Tasks 2–4.
- Produces: `DrawingPad(GL gl, EditingController editor, GameEngine engine, CameraController camera) : IDisposable`, `void Render(int windowWidth, int windowHeight)`, `bool IsHovered { get; }`; `ImGuiUI.OnDrawingPadToggleRequested` (`Action?`); `CameraController.SuppressRaiseKey` (renamed from `IsEditModeActive`); constructor `EditingController(GameEngine engine, Renderer3D renderer)`.

- [ ] **Step 1: Remove the old mode.** Delete `GridRayCaster`, `TryActivate`, `HandleClick`, `HandleMouseMove`, `UpdatePreview`, the camera save and restore, the two mouse handlers in `App`, and `Renderer3D.SetPreviewCells`, `ClearPreviewCells` and `_previewCount`. Rename `OnPatternEdited` to `OnTowerChanged`, since growth raises it too. Move the brush-size, toggle, edit-callback and inactive tests from `ClickCenter` to `Stroke`, and rename the camera test to `R_does_not_raise_the_camera_while_it_is_suppressed`.
- [ ] **Step 2: Build `DrawingPad`.**
  - Window "Drawing Pad" with a close button that calls `Deactivate`. `NoScrollbar | NoScrollWithMouse | NoCollapse`. First opens with its bottom-left corner just above the timeline. The canvas is the largest square that fits.
  - Rows as in the spec's sketch: tool buttons with the current one highlighted, `Brush N [-][+]`, canvas, then Undo (disabled unless `CanUndo`), Rotate, Clear.
  - Cells are one RGBA texture of `GridSize²`, white with alpha 0 or 255, nearest filtering, drawn with `Theme.Accent` as tint. Texture column = `x`, row = `y`, so copy with the axes swapped. Upload on texture unit 0, only when `engine.Generations[0]` is a different object than last time (every edit creates a new one).
  - Grid lines only when a cell is at least 6 pixels wide. Brush outline from `BrushStart`, clipped to the grid. Camera marker as a small triangle.
  - Input through one `InvisibleButton` accepting left and right. Left press begins a stroke, movement while held continues it (also outside the canvas), release ends it. Right-drag pans, wheel zooms; both are ignored during a stroke.
  - `IsHovered` is true while the cursor is over the window or a stroke is active, and false when closed.
- [ ] **Step 3: Wire `App`.**
  - Before `_ui.Tick`: `_editController.Update(recording ? Timeout.InfiniteTimeSpan : EditingController.GrowthBudget)`.
  - `_camera.SuppressRaiseKey = _drawingPad.IsHovered`, and R rotates only when `IsHovered`.
  - `_renderer.ForceSynchronousRebuilds = recording || _editController.IsActive`.
  - B and `OnDrawingPadToggleRequested` share `ToggleDrawingPad()`, which stops an active flythrough before opening. Opening while playing or scrubbed is now allowed.
  - Ctrl+Z or Cmd+Z undoes, on key press only, and not with Shift held, so a redo habit doesn't undo.
  - Call `_drawingPad.Render` right after `_ui.Render`, except in cinematic mode. Dispose it before `_gl`.
  - ImGui captures the keyboard while a mouse button is held on the canvas, so camera keys and shortcuts pause during a stroke. Auto orbit doesn't. That is expected; don't work around it.
- [ ] **Step 4: Update the menus.** Edit menu: Drawing Pad (B, checked when open), Tool, Brush Size, Undo (Ctrl+Z), Rotate Pattern (R), Clear. Shortcuts list: `B` "Drawing Pad", `Ctrl+Z` "Undo Drawing", `R` "Rotate (over pad)", `Esc` "Close Pad / Cinematic".
- [ ] **Step 5:** Run `dotnet build` and `dotnet test`. Expected: 0 warnings, all pass. Run `grep -rn "GridRayCaster\|TryActivate\|PreviewCells\|IsEditModeActive\|OnPatternEdited" src tests`. Expected: no output.
- [ ] **Step 6:** Commit: `Replace edit mode with a live drawing pad`

---

### Task 6: Check it in the real app and update the docs

**Files:** Modify `README.md`, `CLAUDE.md`, `AGENTS.md`. The check script stays in the scratchpad and is not committed.

- [ ] **Step 1: Drive the real app by script.** Run the real `App` on a background-thread script, as in the scratchpad's `verify6`. Replace the private input context of its `ImGuiController` with a fake whose mouse position, buttons and wheel are scripted, so clicks go through the actual window. Check, with a screenshot of each state:
  - the pad opens on a pattern and matches generation 0 the right way round (use an asymmetric pattern and compare with the scene from above);
  - a diagonal drag leaves a connected line, and the tower on screen changes before the button is released;
  - auto orbit keeps turning during a stroke;
  - zoom, right-drag, Undo, Rotate, Clear and the close button work;
  - starting cinematic mode mid-stroke closes the pad, and stopping it brings the drawing back;
  - opening the pad during a flythrough stops the flythrough.
- [ ] **Step 2: Measure frame times** with VSync off during a 2-second continuous stroke on dense 50, 100 and 200 grids with 100 generations. Pass: 95% of frames under 16.7 ms on the 50 and 100 grids. For 200, report the figures, and check the tower is back to full height within 1 second of the last change. If a limit is missed, stop and report it before tuning anything.
- [ ] **Step 3: Update the docs.** README: feature list and the B, R and Ctrl+Z rows. `CLAUDE.md`: the `Editing/` and `UI/` entries in the diagram, and a "Live sculpting" decision covering the growth budget and why rebuilds are synchronous while the pad is open. `AGENTS.md`: test coverage sentence.
- [ ] **Step 4:** Run `dotnet build`, `dotnet test` and `dotnet build --configuration Release`. Expected: 0 warnings, all pass.
- [ ] **Step 5:** Commit: `Document the drawing pad`

Real mouse and trackpad feel can't be scripted, so that stays a manual check for the project owner.
