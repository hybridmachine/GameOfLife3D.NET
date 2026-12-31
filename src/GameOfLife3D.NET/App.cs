using GameOfLife3D.NET.Camera;
using GameOfLife3D.NET.Editing;
using GameOfLife3D.NET.Engine;
using GameOfLife3D.NET.IO;
using GameOfLife3D.NET.Recording;
using GameOfLife3D.NET.Rendering;
using GameOfLife3D.NET.UI;
using ImGuiNET;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.OpenGL.Extensions.ImGui;
using Silk.NET.Windowing;
using System.Reflection;
using System.Runtime.InteropServices;

namespace GameOfLife3D.NET;

public sealed class App : IDisposable
{
    private IWindow? _window;
    private GL? _gl;
    private IInputContext? _input;
    private ImGuiController? _imGuiController;

    private GameEngine? _engine;
    private PatternLoader? _patternLoader;
    private PatternLibrary? _patternLibrary;
    private Renderer3D? _renderer;
    private CameraController? _camera;
    private ImGuiUI? _ui;
    private EditingController? _editController;
    private DrawingPad? _drawingPad;

    private float _dpiScale = 1.0f;
    private UiSettingsState _uiSettings = new();
    private float _currentFontSize = UiSettingsState.BaseFontSize;
    private double _startTime;
    private bool _exitRequested;
    private bool _spaceWasDown;
    private bool _f12WasDown;

    // Key edge detection for the drawing pad
    private bool _bWasDown;
    private bool _leftBracketWasDown;
    private bool _rightBracketWasDown;
    private bool _rWasDown;
    private bool _zWasDown;
    private bool _escWasDown;
    private bool _zeroWasDown;
    private bool _fWasDown;
    private bool _tWasDown;

    // Cinematic mode
    private CinematicController? _cinematic;
    private bool _pWasDown;
    private bool _escCinematicWasDown;

    // Video recording
    private RecordingController? _recording;
    private bool _ctrlRWasDown;
    private string? _pendingTempPath;
    private VideoCodec _pendingCodec;
    private double _recordingStatusUntil;

    public void Run()
    {
        var options = WindowOptions.Default;
        options.Size = new Vector2D<int>(1600, 900);
        options.Title = "Game of Life 3D";
        options.API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(3, 3));
        options.VSync = true;

        _window = Window.Create(options);
        _window.Load += OnLoad;
        _window.Render += OnRender;
        _window.FramebufferResize += OnResize;
        _window.Closing += OnClosing;

        _window.Run();
    }

    private void OnLoad()
    {
        _gl = GL.GetApi(_window!);
        _input = _window!.CreateInput();

        // Detect DPI scale from framebuffer vs logical window size
        _dpiScale = (float)_window!.FramebufferSize.X / _window.Size.X;
        if (_dpiScale <= 1.0f)
            _dpiScale = DpiHelper.GetSystemDpiScale();
        _dpiScale = Math.Max(1.0f, _dpiScale);

        _uiSettings = UiSettingsState.Load();

        _imGuiController = new ImGuiController(_gl, _window, _input, onConfigureIO: () =>
        {
            var io = ImGui.GetIO();
            io.Fonts.Clear();
            float fontSize = UiSettingsState.FontAtlasLogicalSize * _dpiScale;
            unsafe
            {
                // Load the primary system font with basic Unicode coverage
                string? fontPath = FindSystemFont();
                if (fontPath != null)
                {
                    var config = ImGuiNative.ImFontConfig_ImFontConfig();
                    config->OversampleH = 2;
                    config->OversampleV = 2;

                    var builder = new ImFontGlyphRangesBuilderPtr(ImGuiNative.ImFontGlyphRangesBuilder_ImFontGlyphRangesBuilder());
                    builder.AddRanges(io.Fonts.GetGlyphRangesDefault());
                    builder.AddChar((char)0x00B0); // °
                    builder.AddRange(0x2010, 0x2030); // General punctuation (–, —, etc.)
                    builder.BuildRanges(out var ranges);

                    io.Fonts.AddFontFromFileTTF(fontPath, fontSize, config, ranges.Data);
                    builder.Destroy();
                    ImGuiNative.ImFontConfig_destroy(config);
                }
                else
                {
                    var config = ImGuiNative.ImFontConfig_ImFontConfig();
                    config->SizePixels = fontSize;
                    config->OversampleH = 2;
                    config->OversampleV = 2;
                    io.Fonts.AddFontDefault(config);
                    ImGuiNative.ImFontConfig_destroy(config);
                }

                // Merge Font Awesome icons into the font atlas
                MergeIconFont(io, fontSize);
            }
        });

        ApplyFontScale();

        // Apply the centralized UI theme (colors and base geometry, no DPI scaling needed)
        Theme.Apply();

        // Initialize engine
        _engine = new GameEngine(50);
        _patternLoader = new PatternLoader();
        _patternLibrary = new PatternLibrary();

        // Load default pattern and compute some generations
        var pattern = _patternLoader.GetBuiltInPattern("r-pentomino");
        if (pattern != null)
        {
            _engine.InitializeFromPattern(pattern);
            _engine.ComputeGenerations(50);
        }

        // Initialize renderer
        _renderer = new Renderer3D(_gl);
        _renderer.Initialize();
        _renderer.SetGridSize(_engine.GridSize);

        // Initialize post-process pipeline
        var fbSize = _window.FramebufferSize;
        _renderer.InitializePostProcess(fbSize.X, fbSize.Y);

        // Initialize camera
        _camera = new CameraController();
        _camera.Initialize(_input);
        _camera.AspectRatio = (float)_window!.Size.X / _window.Size.Y;

        // Initialize editing
        _editController = new EditingController(_engine, _renderer);
        _drawingPad = new DrawingPad(_gl, _editController, _engine, _camera);

        // Initialize UI
        _ui = new ImGuiUI(_engine, _renderer, _camera, _patternLoader, _patternLibrary, _editController);
        _ui.SyncDisplayRange();
        _editController.OnTowerChanged = _ui.SyncDisplayRange;
        _ui.OnScreenshotRequested = TakeScreenshot;
        _ui.OnExitRequested = () => _exitRequested = true;
        _ui.OnCinematicToggleRequested = ToggleCinematicMode;
        _ui.OnDrawingPadToggleRequested = ToggleDrawingPad;
        _ui.OnRecordingStartRequested = StartRecording;
        _ui.OnExportSTL = path => ExportModel(path, "stl");
        _ui.OnExportOBJ = path => ExportModel(path, "obj");
        _ui.OnExportRLE = ExportRLE;
        _ui.OnFontSizeChanged = SetFontSizeOverride;
        _ui.OnFontSizeReset = ResetFontSizeToAutomatic;
        _ui.OnMaterialChanged = material => _renderer!.SetMaterial(material);
        SyncFontSizeState();

        // Initialize cinematic controller
        _cinematic = new CinematicController(_engine, _camera, _ui, _renderer, _patternLoader, _patternLibrary, _editController);

        // Initialize video recording
        _recording = new RecordingController();

        // OpenGL setup
        _gl.ClearColor(0.05f, 0.05f, 0.08f, 1.0f);
        _gl.Enable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.CullFace);

        _startTime = _window.Time;

        // Start cinematic mode on launch
        _ui.IsCinematicModeActive = true;
        _ui.StartCinematicHint(_startTime);
        _cinematic!.Start(_startTime);
    }

    private void OnRender(double deltaTime)
    {
        if (_gl == null || _engine == null || _renderer == null || _camera == null || _ui == null || _imGuiController == null ||
            _editController == null || _drawingPad == null)
            return;

        bool recording = _recording?.IsActive == true;
        // During recording, drive the world with a deterministic 1/fps clock so output is frame-accurate.
        // Otherwise camera/playback/cinematic all behave normally — the recording captures whatever the user does.
        double frameDelta = recording ? _recording!.Clock.FrameDelta : deltaTime;
        double currentTime = recording ? _recording!.CurrentRecordingTime : _window!.Time;

        ApplyFontScale();
        SyncFontSizeState();

        // Update ImGui
        _imGuiController.Update((float)frameDelta);

        var io = ImGui.GetIO();
        _camera.SetImGuiCapture(io.WantCaptureMouse, io.WantCaptureKeyboard);

        // Recording is an app-level shortcut and should work even in cinematic mode.
        HandleRecordingShortcut();

        // Handle cinematic mode shortcuts (always active, even during WantCaptureKeyboard)
        HandleCinematicShortcuts(currentTime);

        // Handle keyboard shortcuts (blocked during cinematic mode and ImGui keyboard capture)
        if (!io.WantCaptureKeyboard && !(_cinematic?.IsActive ?? false))
        {
            HandleKeyboardShortcuts();
        }
        else if (!ImGui.IsMouseReleased(ImGuiMouseButton.Left) && !ImGui.IsMouseReleased(ImGuiMouseButton.Right))
        {
            // Keys held here must not count as pressed when ImGui lets go. It
            // still has the keyboard in the frame a mouse button comes up, so a
            // key first pressed in that frame is left for the next one.
            _spaceWasDown = IsAnyKeyPressed(Key.Space);
            _f12WasDown = IsAnyKeyPressed(Key.F12);
            _bWasDown = IsAnyKeyPressed(Key.B);
            _leftBracketWasDown = IsAnyKeyPressed(Key.LeftBracket);
            _rightBracketWasDown = IsAnyKeyPressed(Key.RightBracket);
            _rWasDown = IsAnyKeyPressed(Key.R);
            _zWasDown = IsAnyKeyPressed(Key.Z);
            _escWasDown = IsAnyKeyPressed(Key.Escape);
            _zeroWasDown = IsAnyKeyPressed(Key.Number0) || IsAnyKeyPressed(Key.Keypad0);
            _fWasDown = IsAnyKeyPressed(Key.F);
            _tWasDown = IsAnyKeyPressed(Key.T);
        }

        // Update systems — same path whether recording or not.
        _camera.SuppressRaiseKey = _drawingPad.IsHovered;
        _camera.Update((float)frameDelta);
        _editController.Update(recording ? Timeout.InfiniteTimeSpan : EditingController.GrowthBudget);
        _ui.Tick(currentTime);
        _cinematic?.Update(currentTime);
        _ui.StatusBar.UpdateFPS(currentTime);

        // Update renderer with current generations. Recording forces sync
        // rebuilds so frame content tracks the fixed-step recording clock, and
        // the open drawing pad does so the tower keeps up with the brush.
        _renderer.ForceSynchronousRebuilds = recording || _editController.IsActive;
        _renderer.UpdateGenerations(_engine.Generations, _ui.DisplayStart, _ui.DisplayEnd);

        // Render
        var view = _camera.ViewMatrix;
        var proj = _camera.ProjectionMatrix;
        var fbSize = _window!.FramebufferSize;
        var logicalSize = _window.Size;
        _renderer.Render(view, proj, fbSize.X, fbSize.Y, currentTime, logicalSize.X, logicalSize.Y);

        // CAPTURE — must happen after EndSceneAndComposite (post-bloom) and before any ImGui draw.
        if (recording)
        {
            try
            {
                byte[] pixels = _renderer.PostProcess!.ReadFinalPixels(out int byteCount);
                _recording!.WriteFrame(pixels, byteCount); // ownership transferred; encoder returns to ArrayPool
                _recording.AdvanceFrame();

                _ui.IsRecording = _recording.IsActive;
                _ui.RecordingProgress01 = _recording.TotalFrames > 0
                    ? Math.Clamp(_recording.CurrentFrame / (double)_recording.TotalFrames, 0.0, 1.0)
                    : 0.0;

                // WriteFrame catches encoder errors internally and deactivates. Surface that here.
                if (!_recording.IsActive && !_recording.IsComplete)
                {
                    string err = _recording.LastError ?? "encoder failed";
                    Console.Error.WriteLine($"Recording aborted: {err}");
                    _ui.IsRecording = false;
                    _ui.RecordingProgress01 = 0.0;
                    _pendingTempPath = null; // encoder.Cancel already deleted the file
                    SetRecordingStatus($"Recording failed: {err}", 8.0);
                }
                else if (_recording.IsComplete)
                {
                    _recording.Finish();
                    _ui.IsRecording = false;
                    _ui.RecordingProgress01 = 0.0;
                    PromptSaveAndMove();
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Recording failed: {ex.Message}");
                _recording?.Cancel();
                _ui.IsRecording = false;
                _ui.RecordingProgress01 = 0.0;
                CleanupTempFile();
                SetRecordingStatus($"Recording failed: {ex.Message}", 8.0);
            }
        }

        // Expire status messages after their TTL. Always uses wall-clock so messages don't
        // disappear when the recording clock yields back to wall-clock at end-of-recording.
        if (_ui.RecordingStatusMessage != null && _window!.Time > _recordingStatusUntil)
            _ui.RecordingStatusMessage = null;

        // Render ImGui UI. Capture happens before ImGui draws, so the HUD is never in the recording.
        _ui.Render(logicalSize.X, logicalSize.Y);
        if (!_ui.IsCinematicModeActive)
            _drawingPad.Render(logicalSize.X, logicalSize.Y);
        _imGuiController.Render();

        // Defer window close to after ImGui rendering is complete
        if (_exitRequested)
            _window?.Close();
    }

    private void SetFontSizeOverride(float fontSize)
    {
        _uiSettings.FontSize = UiSettingsState.ClampFontSize(fontSize);
        _uiSettings.Save();
        ApplyFontScale();
        SyncFontSizeState();
    }

    private void ResetFontSizeToAutomatic()
    {
        _uiSettings.FontSize = null;
        _uiSettings.Save();
        ApplyFontScale();
        SyncFontSizeState();
    }

    private void ApplyFontScale()
    {
        if (_window == null || _dpiScale <= 0f)
            return;

        var fbSize = _window.FramebufferSize;
        _currentFontSize = _uiSettings.GetEffectiveFontSize(fbSize.X, fbSize.Y);
        ImGui.GetIO().FontGlobalScale = _currentFontSize / (UiSettingsState.FontAtlasLogicalSize * _dpiScale);
    }

    private void SyncFontSizeState()
    {
        if (_window == null || _ui == null)
            return;

        var fbSize = _window.FramebufferSize;
        _ui.SetFontSizeState(
            _currentFontSize,
            UiSettingsState.GetAutomaticFontSize(fbSize.X, fbSize.Y),
            _uiSettings.IsFontSizeAutomatic);
    }

    private void HandleRecordingShortcut()
    {
        bool ctrlR = IsShortcutModifierDown() && IsAnyKeyPressed(Key.R);
        if (ctrlR && !_ctrlRWasDown)
            StartRecording();
        _ctrlRWasDown = ctrlR;
    }

    private void HandleKeyboardShortcuts()
    {
        bool spaceDown = false;
        bool f12Down = false;
        bool bDown = false;
        bool leftBracketDown = false;
        bool rightBracketDown = false;
        bool rDown = false;
        bool zDown = false;
        bool escDown = false;
        bool zeroDown = false;
        bool tDown = false;
        bool ctrlDown = IsShortcutModifierDown();

        foreach (var keyboard in _input!.Keyboards)
        {
            if (keyboard.IsKeyPressed(Key.Space)) spaceDown = true;
            if (keyboard.IsKeyPressed(Key.F12)) f12Down = true;
            if (keyboard.IsKeyPressed(Key.B)) bDown = true;
            if (keyboard.IsKeyPressed(Key.LeftBracket)) leftBracketDown = true;
            if (keyboard.IsKeyPressed(Key.RightBracket)) rightBracketDown = true;
            if (keyboard.IsKeyPressed(Key.R)) rDown = true;
            if (keyboard.IsKeyPressed(Key.Z)) zDown = true;
            if (keyboard.IsKeyPressed(Key.Escape)) escDown = true;
            if (keyboard.IsKeyPressed(Key.Number0) || keyboard.IsKeyPressed(Key.Keypad0)) zeroDown = true;
            if (keyboard.IsKeyPressed(Key.T)) tDown = true;
        }

        // Space: play/pause
        if (spaceDown && !_spaceWasDown)
            _ui!.TogglePlayPause();
        _spaceWasDown = spaceDown;

        // F12: screenshot
        if (f12Down && !_f12WasDown)
            TakeScreenshot();
        _f12WasDown = f12Down;

        // B: open or close the drawing pad
        if (bDown && !_bWasDown)
            ToggleDrawingPad();
        _bWasDown = bDown;

        // [/]: brush size
        if (leftBracketDown && !_leftBracketWasDown && _editController is { IsActive: true })
            _editController.BrushSize = Math.Max(1, _editController.BrushSize - 1);
        _leftBracketWasDown = leftBracketDown;

        if (rightBracketDown && !_rightBracketWasDown && _editController is { IsActive: true })
            _editController.BrushSize = Math.Min(10, _editController.BrushSize + 1);
        _rightBracketWasDown = rightBracketDown;

        // R (without Ctrl) over the drawing pad: rotate the pattern
        if (rDown && !_rWasDown && !ctrlDown && _drawingPad is { IsHovered: true })
            _editController?.RotatePattern();
        _rWasDown = rDown;

        // Ctrl+Z: undo. Not with Shift, which is redo elsewhere.
        bool shiftDown = IsAnyKeyPressed(Key.ShiftLeft) || IsAnyKeyPressed(Key.ShiftRight);
        if (zDown && !_zWasDown && ctrlDown && !shiftDown)
            _editController?.Undo();
        _zWasDown = zDown;

        // Escape: close the drawing pad
        if (escDown && !_escWasDown)
            _editController?.Deactivate();
        _escWasDown = escDown;

        // 0: restart auto orbit camera
        if (zeroDown && !_zeroWasDown)
            _camera?.StartAutoOrbit();
        _zeroWasDown = zeroDown;

        // T: toggle timeline
        if (tDown && !_tWasDown)
            _ui!.ToggleTimeline();
        _tWasDown = tDown;

        // F: toggle flythrough
        bool fDown = false;
        foreach (var keyboard in _input!.Keyboards)
        {
            if (keyboard.IsKeyPressed(Key.F)) fDown = true;
        }

        if (fDown && !_fWasDown && _camera != null)
        {
            if (_camera.IsFlythroughActive)
            {
                _camera.StopFlythrough();
            }
            else
            {
                // Close the drawing pad if open
                if (_editController is { IsActive: true })
                    _editController.Deactivate();

                // Pause playback
                _ui!.Pause();

                // Generate and start flythrough with continuous looping
                var path = FlythroughPathGenerator.Generate(
                    _engine!.Generations,
                    _ui.DisplayStart, _ui.DisplayEnd,
                    _engine.GridSize,
                    _camera.Position,
                    _camera.Target);

                if (path != null)
                {
                    _camera.StartFlythrough(path, (pos, lookAt) =>
                        FlythroughPathGenerator.Generate(
                            _engine.Generations,
                            _ui.DisplayStart, _ui.DisplayEnd,
                            _engine.GridSize, pos, lookAt));
                }
            }
        }
        _fWasDown = fDown;
    }

    private bool IsAnyKeyPressed(Key key)
    {
        foreach (var keyboard in _input!.Keyboards)
        {
            if (keyboard.IsKeyPressed(key))
                return true;
        }
        return false;
    }

    private bool IsShortcutModifierDown()
    {
        foreach (var keyboard in _input!.Keyboards)
        {
            if (keyboard.IsKeyPressed(Key.ControlLeft) || keyboard.IsKeyPressed(Key.ControlRight) ||
                keyboard.IsKeyPressed(Key.SuperLeft) || keyboard.IsKeyPressed(Key.SuperRight))
                return true;
        }
        return false;
    }

    private void ToggleDrawingPad()
    {
        if (_editController == null) return;

        if (_editController.IsActive)
        {
            _editController.Deactivate();
        }
        else
        {
            _camera?.StopFlythrough();
            _editController.Activate();
        }
    }

    private void ToggleCinematicMode()
    {
        if (_cinematic == null || _window == null) return;

        double currentTime = _window.Time;
        if (_cinematic.IsActive)
        {
            _cinematic.Stop();
            _ui!.IsCinematicModeActive = false;
        }
        else
        {
            _ui!.IsCinematicModeActive = true;
            _ui.StartCinematicHint(currentTime);
            _cinematic.Start(currentTime);
        }
    }

    private void HandleCinematicShortcuts(double currentTime)
    {
        if (_cinematic == null || _input == null) return;

        bool pDown = false;
        bool escDown = false;
        foreach (var keyboard in _input.Keyboards)
        {
            if (keyboard.IsKeyPressed(Key.P)) pDown = true;
            if (keyboard.IsKeyPressed(Key.Escape)) escDown = true;
        }

        // P toggles cinematic mode on/off (always active, even during ImGui keyboard capture)
        if (pDown && !_pWasDown)
            ToggleCinematicMode();

        // Escape exits cinematic mode (if active)
        if (escDown && !_escCinematicWasDown && _cinematic.IsActive)
        {
            _cinematic.Stop();
            _ui!.IsCinematicModeActive = false;
        }

        _pWasDown = pDown;
        _escCinematicWasDown = escDown;
    }

    private void ExportModel(string path, string format)
    {
        if (_engine == null || _ui == null) return;

        try
        {
            long estimatedSize = ModelExporter.EstimateSTLSize(_engine.Generations,
                _ui.DisplayStart, _ui.DisplayEnd, _renderer!.Settings);

            if (estimatedSize > 100_000_000)
                Console.WriteLine($"Warning: Export will be ~{estimatedSize / 1_000_000}MB");

            if (format == "stl")
            {
                ModelExporter.ExportBinarySTL(path, _engine.Generations,
                    _ui.DisplayStart, _ui.DisplayEnd, _engine.GridSize, _renderer.Settings);
            }
            else
            {
                ModelExporter.ExportOBJ(path, _engine.Generations,
                    _ui.DisplayStart, _ui.DisplayEnd, _engine.GridSize, _renderer.Settings);
            }

            Console.WriteLine($"Exported to: {path}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Export failed: {ex.Message}");
        }
    }

    private void ExportRLE(string path)
    {
        if (_engine == null) return;

        try
        {
            var gen0 = _engine.GetGeneration(0);
            if (gen0 == null)
            {
                Console.Error.WriteLine("Export failed: no generation 0");
                return;
            }

            string rle = PatternLoader.ExportRLE(gen0.Cells, _engine.RuleString);
            File.WriteAllText(path, rle);
            Console.WriteLine($"Exported RLE to: {path}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"RLE export failed: {ex.Message}");
        }
    }

    private void StartRecording()
    {
        if (_recording == null || _ui == null || _renderer?.PostProcess == null) return;
        _ui.OpenRecordingWindow();
        if (_recording.IsActive) return;

        string? ffmpegPath = FfmpegEncoder.LocateBinary();
        if (ffmpegPath == null)
        {
            SetRecordingStatus(FfmpegEncoder.InstallInstructions(), 12.0);
            Console.Error.WriteLine(FfmpegEncoder.InstallInstructions());
            return;
        }

        VideoCodec codec = _ui.RecordingCodec;
        if (codec == VideoCodec.H264Mp4 && !FfmpegEncoder.SupportsLibx264(ffmpegPath))
        {
            const string msg = "Selected ffmpeg build doesn't include libx264 (H.264 MP4). Switch the codec to VP9 WebM in the recording panel, or install an ffmpeg build with libx264 support.";
            SetRecordingStatus(msg, 12.0);
            Console.Error.WriteLine(msg);
            return;
        }
        string ext = FfmpegEncoder.CodecExtension(codec);
        string tempPath = Path.Combine(
            Path.GetTempPath(),
            $"GameOfLife3D-recording-{DateTime.UtcNow:yyyyMMddHHmmssfff}{ext}");

        var settings = new RecordingSettings
        {
            Codec = codec,
            Fps = 30,
            Width = _renderer.PostProcess.Width,
            Height = _renderer.PostProcess.Height,
            OutputPath = tempPath,
            DurationSeconds = Math.Max(1, _ui.RecordingDurationSeconds),
        };

        try
        {
            _recording.Begin(settings);
            _pendingTempPath = tempPath;
            _pendingCodec = codec;
            _ui.IsRecording = true;
            _ui.RecordingProgress01 = 0.0;
            SetRecordingStatus($"Recording {settings.DurationSeconds:F0} s…", settings.DurationSeconds + 2.0);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to start recording: {ex.Message}");
            SetRecordingStatus($"Failed to start recording: {ex.Message}", 8.0);
            try { File.Delete(tempPath); } catch { }
        }
    }

    private void PromptSaveAndMove()
    {
        if (_pendingTempPath == null) return;
        string tempPath = _pendingTempPath;
        _pendingTempPath = null;

        string ext = FfmpegEncoder.CodecExtension(_pendingCodec).TrimStart('.');
        string? dest = null;
        try
        {
            dest = FileDialogHelper.SaveFile(ext);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Save dialog failed: {ex.Message}");
        }

        if (dest == null)
        {
            try { File.Delete(tempPath); } catch { }
            SetRecordingStatus("Recording discarded.", 4.0);
            return;
        }

        // Ensure correct extension on the destination.
        string expectedExt = "." + ext;
        if (!dest.EndsWith(expectedExt, StringComparison.OrdinalIgnoreCase))
            dest += expectedExt;

        try
        {
            File.Move(tempPath, dest, overwrite: true);
            Console.WriteLine($"Recording saved: {dest}");
            SetRecordingStatus($"Saved: {Path.GetFileName(dest)}", 6.0);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to save recording: {ex.Message}");
            SetRecordingStatus($"Save failed: {ex.Message}", 8.0);
            try { File.Delete(tempPath); } catch { }
        }
    }

    private void CleanupTempFile()
    {
        if (_pendingTempPath == null) return;
        try { File.Delete(_pendingTempPath); } catch { }
        _pendingTempPath = null;
    }

    private void SetRecordingStatus(string message, double ttlSeconds)
    {
        if (_ui == null) return;
        _ui.RecordingStatusMessage = message;
        // Anchor TTL to wall-clock; the recording clock starts at 0 each session and would cause
        // the message to expire immediately when the clock yields back to wall-clock at finish.
        _recordingStatusUntil = (_window?.Time ?? 0.0) + ttlSeconds;
    }

    public void TakeScreenshot()
    {
        if (_renderer?.PostProcess == null) return;

        byte[]? pixels = null;
        try
        {
            pixels = _renderer.PostProcess.ReadFinalPixels(out _);
            string path = ScreenshotCapture.SaveToDesktop(pixels, _renderer.PostProcess.Width, _renderer.PostProcess.Height);
            Console.WriteLine($"Screenshot saved: {path}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Screenshot failed: {ex.Message}");
        }
        finally
        {
            if (pixels != null) System.Buffers.ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    private void OnResize(Vector2D<int> size)
    {
        // Resizing the framebuffer mid-recording would change the encoder's expected dimensions.
        // Cancel cleanly rather than corrupt the stream.
        if (_recording?.IsActive == true)
        {
            Console.Error.WriteLine("Window resized during recording — cancelling.");
            _recording.Cancel();
            if (_ui != null) { _ui.IsRecording = false; _ui.RecordingProgress01 = 0.0; }
            _pendingTempPath = null;
            SetRecordingStatus("Recording cancelled (window resized).", 6.0);
        }

        _gl?.Viewport(size);
        if (_camera != null && size.X > 0 && size.Y > 0)
            _camera.AspectRatio = (float)size.X / size.Y;
        if (_renderer != null && size.X > 0 && size.Y > 0)
            _renderer.ResizePostProcess(size.X, size.Y);
    }

    private void OnClosing()
    {
        if (_recording?.IsActive == true) _recording.Cancel();
        CleanupTempFile();

        _renderer?.Dispose();
        _drawingPad?.Dispose();
        _imGuiController?.Dispose();
        _input?.Dispose();
        _gl?.Dispose();
    }

    private static unsafe void MergeIconFont(ImGuiIOPtr io, float fontSize)
    {
        byte[] fontData = LoadEmbeddedFont("fa-solid-900.ttf");
        // Allocate unmanaged memory — ImGui atlas takes ownership
        IntPtr fontPtr = Marshal.AllocHGlobal(fontData.Length);
        Marshal.Copy(fontData, 0, fontPtr, fontData.Length);

        var config = ImGuiNative.ImFontConfig_ImFontConfig();
        config->MergeMode = 1;
        config->OversampleH = 2;
        config->OversampleV = 2;
        config->GlyphMinAdvanceX = fontSize; // uniform icon width

        // Font Awesome uses the Unicode Private Use Area
        var builder = new ImFontGlyphRangesBuilderPtr(ImGuiNative.ImFontGlyphRangesBuilder_ImFontGlyphRangesBuilder());
        builder.AddRange(0xF000, 0xF900);
        builder.BuildRanges(out var ranges);

        io.Fonts.AddFontFromMemoryTTF(fontPtr, fontData.Length, fontSize, config, ranges.Data);
        builder.Destroy();
        ImGuiNative.ImFontConfig_destroy(config);
    }

    private static byte[] LoadEmbeddedFont(string name)
    {
        var assembly = Assembly.GetExecutingAssembly();
        string fullName = $"GameOfLife3D.NET.Fonts.{name.Replace('/', '.').Replace('\\', '.')}";
        using var stream = assembly.GetManifestResourceStream(fullName)
            ?? throw new FileNotFoundException($"Embedded font not found: {fullName}");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private static string? FindSystemFont()
    {
        // Prefer fonts with good Unicode symbol coverage
        string[] candidates =
        [
            // macOS
            "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
            "/System/Library/Fonts/SFNS.ttf",
            "/Library/Fonts/Arial Unicode.ttf",
            // Linux
            "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
            "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf",
            "/usr/share/fonts/TTF/DejaVuSans.ttf",         // Arch
            "/usr/share/fonts/dejavu/DejaVuSans.ttf",       // Fedora
            // Windows
            @"C:\Windows\Fonts\segoeui.ttf",
            @"C:\Windows\Fonts\arial.ttf",
        ];

        foreach (var path in candidates)
        {
            if (File.Exists(path))
                return path;
        }
        return null;
    }

    public void Dispose()
    {
        _window?.Dispose();
    }
}

static class ImFontGlyphRangesBuilderExtensions
{
    public static void AddRange(this ImFontGlyphRangesBuilderPtr builder, int start, int end)
    {
        for (int c = start; c <= end; c++)
            builder.AddChar((char)c);
    }
}
