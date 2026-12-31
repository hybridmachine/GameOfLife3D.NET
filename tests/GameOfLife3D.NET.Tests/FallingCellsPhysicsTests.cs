using System.Numerics;
using GameOfLife3D.NET.Engine;
using GameOfLife3D.NET.Rendering;

namespace GameOfLife3D.NET.Tests;

public class FallingCellsPhysicsTests
{
    private const float Substep = 1f / 120f;

    // Scattered pairs give a few cells in a huge volume, which makes the
    // collision grid use large buckets; packed pairs keep the buckets small.
    [Theory]
    [InlineData(200, 300)]
    [InlineData(24, 300)]
    public void Overlapping_cells_are_pushed_apart_wherever_they_are(int extent, int pairCount)
    {
        var random = new Random(1);
        var positions = new List<Vector3>();
        // Pairs sit on a coarse lattice so that they can't touch each other.
        var sites = Enumerable.Range(0, extent / 3 * (extent / 3) * (extent / 3)).ToArray();
        random.Shuffle(sites);
        foreach (int site in sites.Take(pairCount))
        {
            int n = extent / 3;
            var center = new Vector3(site % n, site / n % n, site / n / n) * 3f
                + new Vector3(random.NextSingle(), random.NextSingle() + 5f, random.NextSingle())
                - new Vector3(extent / 2f, 0, extent / 2f);
            var direction = Vector3.Normalize(new Vector3(
                random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f));
            positions.Add(center);
            positions.Add(center + direction * 0.6f);
        }

        var after = Step(positions, Substep);

        Assert.Equal(positions.Count, after.Length);
        for (int i = 0; i < after.Length; i += 2)
            Assert.InRange(Vector3.Distance(after[i], after[i + 1]), 0.999f, 1.1f);
    }

    [Fact]
    public void Every_cell_eventually_lands()
    {
        var engine = TestData.Engine(TestData.RandomGrid(25), 25, 30);
        var physics = new FallingCellsPhysics();
        Vector3[] cells = [.. engine.Generations.SelectMany(g => g.LiveCells.Select(c => new Vector3(c.X, g.Index, c.Y)))];
        physics.Initialize(cells, new float[cells.Length]);
        Assert.Equal(cells.Length, physics.ActiveCount);

        for (int frame = 0; frame < 600 && physics.ActiveCount > 0; frame++)
            physics.Step(1f / 60f);

        Assert.Equal(0, physics.ActiveCount);
    }

    [Fact]
    public void A_slow_frame_does_not_add_work_to_the_next_one()
    {
        // The slow frame is capped at 4 substeps; the normal one after it runs 2.
        Vector3[] cell = [new(0, 500, 0)];

        float afterHitch = Step(cell, 0.1f, 1f / 60f)[0].Y;

        Assert.Equal(Step(cell, Substep, Substep, Substep, Substep, Substep, Substep)[0].Y, afterHitch, 0.0001f);
    }

    private static Vector3[] Step(IReadOnlyCollection<Vector3> positions, params float[] frames)
    {
        var physics = new FallingCellsPhysics();
        physics.Initialize(positions.ToArray(), new float[positions.Count]);
        foreach (float frame in frames)
            physics.Step(frame);

        var buffer = new InstanceData[positions.Count];
        int count = physics.WriteInstanceData(buffer, buffer.Length);
        return [.. buffer.Take(count).Select(i => i.Position)];
    }
}
