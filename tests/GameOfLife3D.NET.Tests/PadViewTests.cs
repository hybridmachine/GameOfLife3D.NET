using System.Numerics;
using GameOfLife3D.NET.Engine;
using GameOfLife3D.NET.UI;

namespace GameOfLife3D.NET.Tests;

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
    public void One_wheel_step_zooms_by_a_fifth()
    {
        _view.ZoomAt(new(0.5f, 0.5f), 1);
        Assert.Equal(50 / 1.2f, _view.VisibleCells, 0.001f);
    }

    [Fact]
    public void A_grid_smaller_than_the_zoom_limit_stays_whole()
    {
        var view = new PadView { GridSize = 8 };
        view.ZoomAt(new(0.5f, 0.5f), 5);
        Assert.Equal((8f, Vector2.Zero), (view.VisibleCells, view.Origin));
    }

    [Fact]
    public void Panning_by_half_the_pad_moves_by_half_the_visible_cells()
    {
        _view.ZoomAt(new(0.5f, 0.5f), 100); // 10 cells, starting at 20
        _view.Pan(new(-0.5f, 0.5f));
        Assert.Equal(25f, _view.Origin.X, 0.001f);
        Assert.Equal(15f, _view.Origin.Y, 0.001f);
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

    [Fact]
    public void A_view_without_a_grid_stays_finite()
    {
        var view = new PadView();

        view.ZoomAt(new(0.5f, 0.5f), 1);
        view.Pan(new(0.1f, 0.1f));

        Assert.Equal(Vector2.Zero, view.ToCells(new(0.5f, 0.5f)));
        Assert.Equal(Vector2.Zero, view.ToPad(new(3, 4)));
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
