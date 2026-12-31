using GameOfLife3D.NET.Engine;

namespace GameOfLife3D.NET.Tests;

public class PatternTests
{
    private const string StillLifes = "still-lifes";
    private static readonly PatternLibrary Library = new(typeof(PatternLibrary).Assembly);

    public static TheoryData<string> BundledIds() => [.. Library.All.Select(p => p.Id)];

    public static TheoryData<string> PeriodicIds() =>
        [.. Library.All.Where(p => p.Category is "oscillators" or StillLifes).Select(p => p.Id)];

    [Fact]
    public void Parses_runs_blank_rows_and_metadata()
    {
        var (pattern, header) = PatternLoader.ParseRLEWithHeader(
            "#N Test\n#O Someone\n#C category: Guns\n#C period: 30\n#C Hello\nx = 4, y = 4, rule = B3/S23\r\nbo$2$\n3o!");

        Assert.Equal(TestData.Grid(".#..", "....", "....", "###."), pattern);
        Assert.Equal(("Test", "Someone", "guns", 30, "Hello"),
            (header.Name, header.Author, header.Category, header.Period, header.Description));
    }

    [Theory]
    [InlineData("rule = B36/S23", new[] { 3, 6 }, new[] { 2, 3 })]
    [InlineData("rule = b3/s23", new[] { 3 }, new[] { 2, 3 })]
    [InlineData("rule = B3/S23:T100,100", new[] { 3 }, new[] { 2, 3 })]
    [InlineData("rule = 23/36", new[] { 3, 6 }, new[] { 2, 3 })] // older survival/birth order
    [InlineData("rule = B2/S", new[] { 2 }, new int[0])]
    public void Reads_the_rule_from_the_header(string rule, int[] birth, int[] survival)
    {
        string rle = $"x = 1, y = 1, {rule}\no!";

        foreach (var header in new[] { PatternLoader.ParseRLEWithHeader(rle).Header, PatternLoader.ParseRleHeaderOnly(rle) })
        {
            Assert.Equal(birth, header.Rule!.Birth);
            Assert.Equal(survival, header.Rule.Survival);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(", rule = B2-a/S12")] // not a plain neighbor-count rule
    public void Missing_or_unsupported_rules_are_left_unset(string suffix)
    {
        Assert.Null(PatternLoader.ParseRLEWithHeader($"x = 1, y = 1{suffix}\no!").Header.Rule);
    }

    [Fact]
    public void Missing_dimensions_are_rejected() =>
        Assert.Throws<FormatException>(() => PatternLoader.ParseRLE("3o!"));

    [Fact]
    public void Exported_patterns_load_back_unchanged()
    {
        var grid = TestData.RandomGrid(60, density: 0.15);
        // Touch opposite corners so the export's bounding box is the whole grid,
        // and blank some rows to cover empty lines.
        for (int y = 0; y < 60; y++) grid[20, y] = grid[21, y] = false;
        grid[0, 0] = grid[59, 59] = true;

        var (pattern, header) = PatternLoader.ParseRLEWithHeader(PatternLoader.ExportRLE(grid, "B36/S23"));

        Assert.Equal(grid, pattern);
        Assert.Equal([3, 6], header.Rule!.Birth);
    }

    // The library skips files it can't read, which would also silently drop
    // them from the tests below.
    [Fact]
    public void Every_bundled_file_is_in_the_library()
    {
        var files = typeof(PatternLibrary).Assembly.GetManifestResourceNames().Where(n => n.EndsWith(".rle"));

        Assert.NotEmpty(files);
        Assert.Equal(files.Order(), Library.All.Select(p => p.ResourcePath).Order());
    }

    [Theory]
    [MemberData(nameof(BundledIds))]
    public void Bundled_patterns_match_their_headers(string id)
    {
        var metadata = Library.Get(id)!;
        var pattern = Library.GetPattern(id)!;

        Assert.Equal((metadata.Height, metadata.Width), (pattern.GetLength(0), pattern.GetLength(1)));
        Assert.Contains(true, pattern.Cast<bool>());
        Assert.NotNull(metadata.Rule);
    }

    [Theory]
    [MemberData(nameof(PeriodicIds))]
    public void Bundled_patterns_repeat_with_their_stated_period(string id)
    {
        var metadata = Library.Get(id)!;
        int period = metadata.Period!.Value;
        // Some oscillators need time to settle (pentadecathlon starts as a row),
        // but a still life must hold from the start.
        int settled = metadata.Category == StillLifes ? 0 : 60;
        var engine = TestData.Engine(Library.GetPattern(id)!, 50, settled + period + 1);

        Assert.NotEmpty(engine.LiveCells(settled));
        Assert.Equal(engine.LiveCells(settled), engine.LiveCells(settled + period));
        for (int shorter = 1; shorter < period; shorter++)
            Assert.NotEqual(engine.LiveCells(settled), engine.LiveCells(settled + shorter));
    }
}
