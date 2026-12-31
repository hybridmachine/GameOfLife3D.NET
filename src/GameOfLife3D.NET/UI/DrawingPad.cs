using System.Numerics;
using GameOfLife3D.NET.Camera;
using GameOfLife3D.NET.Editing;
using GameOfLife3D.NET.Engine;
using ImGuiNET;
using Silk.NET.OpenGL;

namespace GameOfLife3D.NET.UI;

/// <summary>
/// The window for drawing generation 0, shown from directly above with the far
/// edge of the scene at the top. Open while the <see cref="EditingController"/>
/// is active.
/// </summary>
public sealed class DrawingPad : IDisposable
{
    private const float MinGridLineSpacing = 6f;
    private const float WindowGap = 12f;
    // Enough for one pixel per cell on the largest grid in the menu.
    private const float MinCanvasSize = 200f;
    private const float DefaultCanvasLines = 24f;

    private static readonly EditTool[] Tools = Enum.GetValues<EditTool>();

    private readonly GL _gl;
    private readonly EditingController _editor;
    private readonly GameEngine _engine;
    private readonly CameraController _camera;
    private readonly uint _texture;

    private PadView _view = new();
    private Generation? _uploaded;
    private uint[] _pixels = [];
    private bool _isWindowHovered;
    private float _titleBarBottom;

    /// <summary>True while the cursor is over the open window or a stroke is active.</summary>
    public bool IsHovered => _editor.IsActive && (_isWindowHovered || _editor.IsStrokeActive);

    public DrawingPad(GL gl, EditingController editor, GameEngine engine, CameraController camera)
    {
        _gl = gl;
        _editor = editor;
        _engine = engine;
        _camera = camera;

        _texture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        _gl.BindTexture(TextureTarget.Texture2D, 0);
    }

    public void Render(int windowWidth, int windowHeight)
    {
        if (!_editor.IsActive)
        {
            _isWindowHovered = false;
            return;
        }

        PlaceWindow(windowWidth, windowHeight);

        var flags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse;
        // Only the title bar moves the pad, so a stroke that starts just
        // outside the canvas doesn't.
        if (ImGui.GetIO().MousePos.Y >= _titleBarBottom)
            flags |= ImGuiWindowFlags.NoMove;

        bool open = true;
        ImGui.Begin("Drawing Pad", ref open, flags);
        _titleBarBottom = ImGui.GetWindowPos().Y + ImGui.GetFrameHeight();

        // The pad always opens showing the whole grid.
        if (ImGui.IsWindowAppearing())
            _view = new PadView();
        _view.GridSize = _engine.GridSize;
        _isWindowHovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);

        RenderToolRow();
        RenderBrushRow();
        RenderCanvas();
        RenderActionRow();

        ImGui.End();

        if (!open)
            _editor.Deactivate();
    }

    public void Dispose() => _gl.DeleteTexture(_texture);

    // Space around the canvas for the camera marker.
    private static float MarkerMargin => ImGui.GetTextLineHeight() * 0.6f;

    private static void PlaceWindow(int windowWidth, int windowHeight)
    {
        var chrome = WindowSizeFor(0f);
        float bottom = windowHeight - UILayoutMetrics.StatusBarHeight - UILayoutMetrics.TimelineBarHeight - WindowGap;
        float menuBarHeight = ImGui.GetFrameHeight();
        float top = menuBarHeight + WindowGap;
        float canvas = MathF.Min(
            ImGui.GetTextLineHeight() * DefaultCanvasLines,
            MathF.Min(bottom - top - chrome.Y, windowWidth - 2 * WindowGap - chrome.X));

        // Always fits between the menu bar and the status bar, which is drawn on
        // top, so that the title bar and the bottom row can both be in view. A
        // minimized app window can have no size, which must not shrink the pad.
        var minSize = WindowSizeFor(MinCanvas());
        var maxSize = windowHeight > 0
            ? Vector2.Max(minSize, new Vector2(windowWidth, windowHeight - UILayoutMetrics.StatusBarHeight - menuBarHeight))
            : new Vector2(float.MaxValue);
        ImGui.SetNextWindowSizeConstraints(minSize, maxSize);
        ImGui.SetNextWindowSize(WindowSizeFor(canvas), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(new Vector2(WindowGap, bottom), ImGuiCond.FirstUseEver, new Vector2(0f, 1f));
    }

    /// <summary>The window size that fits a canvas of this size exactly.</summary>
    private static Vector2 WindowSizeFor(float canvas)
    {
        var style = ImGui.GetStyle();
        float area = canvas + 2 * MarkerMargin;
        // Four bars: title, tools, brush and actions.
        return new Vector2(area, area + 4 * ImGui.GetFrameHeight() + 3 * style.ItemSpacing.Y) + 2 * style.WindowPadding;
    }

    private static float MinCanvas()
    {
        var style = ImGui.GetStyle();
        float widestButton = ImGui.CalcTextSize("Toggle").X + 2 * style.FramePadding.X;
        return MathF.Max(MinCanvasSize, 3 * widestButton + 2 * style.ItemSpacing.X);
    }

    private void RenderToolRow()
    {
        var size = new Vector2(ThirdOfRow(), 0);
        foreach (var tool in Tools)
        {
            if (tool != Tools[0]) ImGui.SameLine();

            string label = tool.ToString();
            bool clicked = tool == _editor.CurrentTool
                ? UIHelpers.AccentButton(label, size)
                : ImGui.Button(label, size);
            if (clicked)
                _editor.CurrentTool = tool;
        }
    }

    private void RenderBrushRow()
    {
        var buttonSize = new Vector2(ImGui.GetFrameHeight());
        float left = ImGui.GetCursorPosX();

        ImGui.AlignTextToFramePadding();
        ImGui.Text($"Brush {_editor.BrushSize}");
        // Sized for the longest label so the buttons stay put.
        ImGui.SameLine(left + ImGui.CalcTextSize("Brush 10").X + ImGui.GetStyle().ItemSpacing.X);
        if (ImGui.Button("-", buttonSize))
            _editor.BrushSize--;
        UIHelpers.Tooltip("Smaller brush ([)");
        ImGui.SameLine();
        if (ImGui.Button("+", buttonSize))
            _editor.BrushSize++;
        UIHelpers.Tooltip("Larger brush (])");
    }

    private void RenderActionRow()
    {
        var size = new Vector2(ThirdOfRow(), 0);

        ImGui.BeginDisabled(!_editor.CanUndo);
        if (ImGui.Button("Undo", size))
            _editor.Undo();
        ImGui.EndDisabled();

        ImGui.SameLine();
        if (ImGui.Button("Rotate", size))
            _editor.RotatePattern();

        ImGui.SameLine();
        if (ImGui.Button("Clear", size))
            _editor.Clear();
    }

    private static float ThirdOfRow() =>
        (ImGui.GetContentRegionAvail().X - 2 * ImGui.GetStyle().ItemSpacing.X) / 3;

    private void RenderCanvas()
    {
        float margin = MarkerMargin;
        float spacing = ImGui.GetStyle().ItemSpacing.Y;
        var areaMin = ImGui.GetCursorScreenPos();
        var available = ImGui.GetContentRegionAvail();
        float actionRow = ImGui.GetFrameHeight() + spacing;
        float size = MathF.Max(1f, MathF.Min(available.X, available.Y - actionRow) - 2 * margin);
        var min = areaMin + new Vector2((available.X - size) / 2, margin);

        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton("##canvas", new Vector2(size),
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        var cursor = (ImGui.GetIO().MousePos - min) / size;
        HandleInput(cursor, size);

        DrawCells(min, size);
        DrawGridLines(min, size);
        if (ImGui.IsItemHovered() || _editor.IsStrokeActive)
            DrawBrushOutline(min, size, _view.CellAt(cursor));
        ImGui.GetWindowDrawList().AddRect(min, min + new Vector2(size), Theme.BorderU32);
        DrawCameraMarker(min, size, margin);

        ImGui.SetCursorScreenPos(areaMin + new Vector2(0, size + 2 * margin + spacing));
    }

    /// <summary>Uses the canvas button, which must be the last item.</summary>
    private void HandleInput(Vector2 cursor, float canvasSize)
    {
        // Without a cursor position, a stroke waits where it was.
        bool hasCursor = ImGui.IsMousePosValid();
        var cell = _view.CellAt(cursor);
        if (ImGui.IsItemActivated() && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            if (hasCursor && cell.X >= 0 && cell.X < _engine.GridSize && cell.Y >= 0 && cell.Y < _engine.GridSize)
                _editor.BeginStroke(cell);
        }
        else if (hasCursor)
        {
            // Also on release, so the end of a fast stroke isn't lost.
            _editor.ContinueStroke(cell);
        }
        if (_editor.IsStrokeActive && !ImGui.IsItemActive())
            _editor.EndStroke();

        if (_editor.IsStrokeActive) return;

        var io = ImGui.GetIO();
        if (ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Right))
            _view.Pan(io.MouseDelta / canvasSize);
        if (hasCursor && ImGui.IsItemHovered() && io.MouseWheel != 0)
            _view.ZoomAt(cursor, io.MouseWheel);
    }

    private void DrawCells(Vector2 min, float size)
    {
        var drawList = ImGui.GetWindowDrawList();
        var max = min + new Vector2(size);
        drawList.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(Theme.BgDeep));

        if (_engine.GetGeneration(0) is not { } generation) return;

        // Every edit creates a new generation 0.
        if (generation != _uploaded)
        {
            Upload(generation.Cells);
            _uploaded = generation;
        }

        drawList.AddImage((nint)_texture, min, max,
            _view.ToCells(Vector2.Zero) / _view.GridSize,
            _view.ToCells(Vector2.One) / _view.GridSize,
            Theme.AccentU32);
    }

    private void Upload(bool[,] cells)
    {
        int size = cells.GetLength(0);
        if (_pixels.Length != size * size)
            _pixels = new uint[size * size];

        // Texture columns are x and rows are y, the reverse of the array's layout.
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                _pixels[y * size + x] = cells[x, y] ? 0xFFFFFFFF : 0x00FFFFFF;

        // Materials keep their textures on other units, so only use unit 0.
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
        _gl.TexImage2D<uint>(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, (uint)size, (uint)size, 0,
            PixelFormat.Rgba, PixelType.UnsignedByte, _pixels);
        _gl.BindTexture(TextureTarget.Texture2D, 0);
    }

    private void DrawGridLines(Vector2 min, float size)
    {
        float spacing = size / _view.VisibleCells;
        if (spacing < MinGridLineSpacing) return;

        var drawList = ImGui.GetWindowDrawList();
        uint color = ImGui.ColorConvertFloat4ToU32(Theme.BorderLight);
        var first = _view.ToCells(Vector2.Zero);
        var last = _view.ToCells(Vector2.One);

        for (float x = MathF.Ceiling(first.X); x < last.X; x++)
        {
            float screenX = min.X + (x - first.X) * spacing;
            drawList.AddLine(new Vector2(screenX, min.Y), new Vector2(screenX, min.Y + size), color);
        }
        for (float y = MathF.Ceiling(first.Y); y < last.Y; y++)
        {
            float screenY = min.Y + (y - first.Y) * spacing;
            drawList.AddLine(new Vector2(min.X, screenY), new Vector2(min.X + size, screenY), color);
        }
    }

    private void DrawBrushOutline(Vector2 min, float size, Vector2Int cell)
    {
        var start = _editor.BrushStart(cell);
        var gridMax = new Vector2(_view.GridSize);
        var from = Vector2.Clamp(new Vector2(start.X, start.Y), Vector2.Zero, gridMax);
        var to = Vector2.Clamp(new Vector2(start.X, start.Y) + new Vector2(_editor.BrushSize), Vector2.Zero, gridMax);
        if (from.X >= to.X || from.Y >= to.Y) return; // entirely off the grid

        var drawList = ImGui.GetWindowDrawList();
        drawList.PushClipRect(min, min + new Vector2(size), true);
        drawList.AddRect(min + _view.ToPad(from) * size, min + _view.ToPad(to) * size, Theme.TextPrimaryU32);
        drawList.PopClipRect();
    }

    /// <summary>A triangle just outside the canvas, pointing in from the camera's side.</summary>
    private void DrawCameraMarker(Vector2 min, float size, float margin)
    {
        if (PadView.CameraMarker(_camera.Position) is not { } marker) return;

        var tip = min + marker * size;
        var outward = Vector2.Normalize(marker - new Vector2(0.5f));
        var side = new Vector2(-outward.Y, outward.X) * margin * 0.6f;
        var back = tip + outward * margin * 0.8f;
        ImGui.GetWindowDrawList().AddTriangleFilled(tip, back - side, back + side, Theme.TextPrimaryU32);
    }
}
