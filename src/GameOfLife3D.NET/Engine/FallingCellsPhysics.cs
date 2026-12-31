using System.Numerics;
using GameOfLife3D.NET.Rendering;

namespace GameOfLife3D.NET.Engine;

/// <summary>
/// CPU-side rigid-body physics simulation for the cinematic falling-cells
/// transition. Each live cell is treated as a sphere of <see cref="CellRadius"/>
/// for collision purposes (visually they remain cubes). Gravity, floor
/// contact, and cell-to-cell impulse collisions with friction &amp; restitution
/// are integrated at a fixed substep rate so the result is frame-rate
/// independent and recording-stable.
/// </summary>
public sealed class FallingCellsPhysics
{
    // ── Tunable constants ──────────────────────────────────────────────

    private const float Gravity = -6.0f;
    private const float Restitution = 0.3f;
    private const float Friction = 0.5f;
    private const float AirDrag = 0.02f;
    private const float CellRadius = 0.5f;
    private const float FloorY = -0.5f;
    private const float FixedDt = 1.0f / 120.0f;
    private const int MaxSubsteps = 4;
    private const int SolverIterations = 4;
    public const int MaxCells = 100_000;
    private const float InitialJitter = 0.5f;

    private static readonly float MinDist = CellRadius * 2f;
    private static readonly float MinDistSq = MinDist * MinDist;
    private static readonly float RestY = FloorY + CellRadius;

    // Pairs are gathered once per substep and reused by every solver iteration.
    // The margin keeps pairs that only touch after an earlier iteration's push.
    private const float ContactMargin = 0.1f;
    private static readonly float ContactDist = MinDist + ContactMargin;
    private static readonly float ContactDistSq = ContactDist * ContactDist;

    // ── Simulation state ───────────────────────────────────────────────

    private Vector3[] _positions = [];
    private Vector3[] _velocities = [];
    private float[] _generationT = [];
    private bool[] _alive = [];
    private int _count;
    private int _activeCount;
    private float _accumulator;

    // Uniform collision grid over the live cells' bounding box, rebuilt every
    // substep with a counting sort. Bucket b holds the particles
    // _bucketItems[_bucketStart[b] .. _bucketStart[b + 1]], in ascending order.
    // Z is the innermost axis, so the three buckets along Z are one range.
    private const int MaxGridCells = 1 << 22;
    private const int MinGridCells = 1 << 12;
    // Clearing and summing empty buckets costs more than testing a few extra
    // neighbors, so sparse scenes get fewer, larger buckets.
    private const int GridCellsPerParticle = 16;
    private int[] _bucketStart = [];
    private int[] _bucketItems = [];
    private int[] _bucketOf = [];
    private Vector3[] _bucketPositions = []; // parallel to _bucketItems
    private (int I, int J)[] _pairs = [];
    private int _pairCount;
    private int _originX, _originY, _originZ;
    private int _sizeX, _sizeY, _sizeZ;
    private int _shiftX, _shiftY, _shiftZ; // log2 of the bucket size along each axis

    public int Count => _count;
    public int ActiveCount => _activeCount;

    public void Initialize(ReadOnlySpan<Vector3> positions, ReadOnlySpan<float> generationT)
    {
        int count = Math.Min(positions.Length, MaxCells);
        count = Math.Min(count, generationT.Length);

        if (_positions.Length < count)
        {
            int cap = Math.Max(count, _positions.Length * 2);
            _positions = new Vector3[cap];
            _velocities = new Vector3[cap];
            _generationT = new float[cap];
            _alive = new bool[cap];
            _bucketItems = new int[cap];
            _bucketOf = new int[cap];
            _bucketPositions = new Vector3[cap];
        }

        _count = count;
        _activeCount = count;
        _accumulator = 0f;

        for (int i = 0; i < count; i++)
        {
            _positions[i] = positions[i];
            _generationT[i] = generationT[i];
            _alive[i] = true;

            // Small random horizontal velocity breaks perfect symmetry so
            // vertically-aligned cells don't jitter on each other forever.
            _velocities[i] = new Vector3(
                (Random.Shared.NextSingle() * 2f - 1f) * InitialJitter,
                0f,
                (Random.Shared.NextSingle() * 2f - 1f) * InitialJitter);
        }
    }

    public void Step(float frameDelta)
    {
        if (_count == 0) return;

        _accumulator += Math.Min(frameDelta, 0.05f);
        int substeps = 0;
        while (_accumulator >= FixedDt && substeps < MaxSubsteps)
        {
            StepFixed(FixedDt);
            _accumulator -= FixedDt;
            substeps++;
        }

        // When frames are too slow to keep up, drop the backlog rather than
        // carrying it over, which would add substeps to later frames.
        if (_accumulator >= FixedDt)
            _accumulator = 0f;
    }

    private void StepFixed(float dt)
    {
        Integrate(dt);
        ResolveFloor();
        FindContactPairs();
        for (int i = 0; i < SolverIterations; i++)
            ResolveCollisions();
    }

    private void Integrate(float dt)
    {
        float drag = 1.0f - AirDrag * dt;
        for (int i = 0; i < _count; i++)
        {
            if (!_alive[i]) continue;
            _velocities[i].Y += Gravity * dt;
            _velocities[i] *= drag;
            _positions[i] += _velocities[i] * dt;
        }
    }

    private void ResolveFloor()
    {
        for (int i = 0; i < _count; i++)
        {
            if (!_alive[i]) continue;
            if (_positions[i].Y < RestY)
            {
                _alive[i] = false;
                _activeCount--;
            }
        }
    }

    private void ResolveCollisions()
    {
        for (int p = 0; p < _pairCount; p++)
            ResolvePair(_pairs[p].I, _pairs[p].J);
    }

    private void FindContactPairs()
    {
        _pairCount = 0;
        if (_activeCount == 0) return;
        BuildCollisionGrid();

        for (int i = 0; i < _count; i++)
        {
            if (!_alive[i]) continue;
            var pi = _positions[i];
            var (cx, cy, cz) = GridCoords(pi);

            int minX = Math.Max(cx - 1, 0), maxX = Math.Min(cx + 1, _sizeX - 1);
            int minY = Math.Max(cy - 1, 0), maxY = Math.Min(cy + 1, _sizeY - 1);
            int minZ = Math.Max(cz - 1, 0), maxZ = Math.Min(cz + 1, _sizeZ - 1);

            for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
            {
                int row = (x * _sizeY + y) * _sizeZ;
                int end = _bucketStart[row + maxZ + 1];
                for (int b = _bucketStart[row + minZ]; b < end; b++)
                {
                    int j = _bucketItems[b];
                    if (j <= i || Vector3.DistanceSquared(pi, _bucketPositions[b]) >= ContactDistSq)
                        continue;

                    if (_pairCount == _pairs.Length)
                        Array.Resize(ref _pairs, Math.Max(1024, _pairs.Length * 2));
                    _pairs[_pairCount++] = (i, j);
                }
            }
        }
    }

    private void ResolvePair(int i, int j)
    {
        ref var pi = ref _positions[i];
        ref var pj = ref _positions[j];

        float dx = pj.X - pi.X;
        float dy = pj.Y - pi.Y;
        float dz = pj.Z - pi.Z;
        float distSq = dx * dx + dy * dy + dz * dz;

        if (distSq >= MinDistSq || distSq < 1e-8f) return;

        float dist = MathF.Sqrt(distSq);
        float invDist = 1.0f / dist;
        float nx = dx * invDist;
        float ny = dy * invDist;
        float nz = dz * invDist;

        // Positional correction — split the penetration equally.
        float halfPen = (MinDist - dist) * 0.5f;
        pi.X -= nx * halfPen; pi.Y -= ny * halfPen; pi.Z -= nz * halfPen;
        pj.X += nx * halfPen; pj.Y += ny * halfPen; pj.Z += nz * halfPen;

        // Impulse along the contact normal (equal masses).
        ref var vi = ref _velocities[i];
        ref var vj = ref _velocities[j];

        float rvx = vj.X - vi.X;
        float rvy = vj.Y - vi.Y;
        float rvz = vj.Z - vi.Z;

        float velAlongNormal = rvx * nx + rvy * ny + rvz * nz;
        if (velAlongNormal > 0f) return; // already separating

        float impulse = -(1.0f + Restitution) * velAlongNormal * 0.5f;
        vi.X -= impulse * nx; vi.Y -= impulse * ny; vi.Z -= impulse * nz;
        vj.X += impulse * nx; vj.Y += impulse * ny; vj.Z += impulse * nz;

        // Tangential friction.
        float tx = rvx - velAlongNormal * nx;
        float ty = rvy - velAlongNormal * ny;
        float tz = rvz - velAlongNormal * nz;
        float tLenSq = tx * tx + ty * ty + tz * tz;
        if (tLenSq < 1e-8f) return;

        float invTLen = 1.0f / MathF.Sqrt(tLenSq);
        tx *= invTLen; ty *= invTLen; tz *= invTLen;
        float frictionImpulse = (rvx * tx + rvy * ty + rvz * tz) * Friction * 0.5f;
        vi.X += frictionImpulse * tx; vi.Y += frictionImpulse * ty; vi.Z += frictionImpulse * tz;
        vj.X -= frictionImpulse * tx; vj.Y -= frictionImpulse * ty; vj.Z -= frictionImpulse * tz;
    }

    private void BuildCollisionGrid()
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (int i = 0; i < _count; i++)
        {
            if (!_alive[i]) continue;
            min = Vector3.Min(min, _positions[i]);
            max = Vector3.Max(max, _positions[i]);
        }

        _originX = (int)MathF.Floor(min.X / ContactDist);
        _originY = (int)MathF.Floor(min.Y / ContactDist);
        _originZ = (int)MathF.Floor(min.Z / ContactDist);
        _sizeX = (int)MathF.Floor(max.X / ContactDist) - _originX + 1;
        _sizeY = (int)MathF.Floor(max.Y / ContactDist) - _originY + 1;
        _sizeZ = (int)MathF.Floor(max.Z / ContactDist) - _originZ + 1;

        // Bound the bucket count by doubling the bucket size along the longest
        // axis. Buckets never get smaller than ContactDist, so searching the
        // adjacent ones still finds every contact.
        _shiftX = _shiftY = _shiftZ = 0;
        long budget = Math.Clamp((long)_activeCount * GridCellsPerParticle, MinGridCells, MaxGridCells);
        while ((long)_sizeX * _sizeY * _sizeZ > budget)
        {
            if (_sizeY >= _sizeX && _sizeY >= _sizeZ) { _sizeY = (_sizeY + 1) / 2; _shiftY++; }
            else if (_sizeX >= _sizeZ) { _sizeX = (_sizeX + 1) / 2; _shiftX++; }
            else { _sizeZ = (_sizeZ + 1) / 2; _shiftZ++; }
        }

        int buckets = _sizeX * _sizeY * _sizeZ;
        if (_bucketStart.Length < buckets + 1)
            _bucketStart = new int[buckets + 1];
        Array.Clear(_bucketStart, 0, buckets + 1);

        for (int i = 0; i < _count; i++)
        {
            if (!_alive[i]) continue;
            var (x, y, z) = GridCoords(_positions[i]);
            int bucket = (x * _sizeY + y) * _sizeZ + z;
            _bucketOf[i] = bucket;
            _bucketStart[bucket]++;
        }

        // Turn counts into end offsets, then fill backwards so that each
        // bucket's start offset is left behind and items stay ascending.
        int total = 0;
        for (int b = 0; b < buckets; b++)
        {
            total += _bucketStart[b];
            _bucketStart[b] = total;
        }
        _bucketStart[buckets] = total;

        for (int i = _count - 1; i >= 0; i--)
        {
            if (!_alive[i]) continue;
            int slot = --_bucketStart[_bucketOf[i]];
            _bucketItems[slot] = i;
            _bucketPositions[slot] = _positions[i];
        }
    }

    private (int X, int Y, int Z) GridCoords(Vector3 p) => (
        ((int)MathF.Floor(p.X / ContactDist) - _originX) >> _shiftX,
        ((int)MathF.Floor(p.Y / ContactDist) - _originY) >> _shiftY,
        ((int)MathF.Floor(p.Z / ContactDist) - _originZ) >> _shiftZ);

    /// <summary>
    /// Writes current positions (with the original generation index for colour)
    /// into the supplied instance buffer. Returns the number of instances
    /// written, clamped to <paramref name="maxCount"/>.
    /// </summary>
    public int WriteInstanceData(InstanceData[] buffer, int maxCount)
    {
        int written = 0;
        for (int i = 0; i < _count && written < maxCount; i++)
        {
            if (!_alive[i]) continue;
            buffer[written] = new InstanceData
            {
                Position = _positions[i],
                GenerationT = _generationT[i],
            };
            written++;
        }
        return written;
    }

    public void Clear()
    {
        _count = 0;
        _activeCount = 0;
        _accumulator = 0f;
    }
}
