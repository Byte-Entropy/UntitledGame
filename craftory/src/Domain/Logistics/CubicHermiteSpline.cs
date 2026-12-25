using System;

namespace Craftory.Simulation;

/*
 * Immutable point-and-tangent sample along a CubicHermiteSpline in world space.
 * (X, Y, Z) is the world position and (Tx, Ty, Tz) is the unit forward tangent vector.
 */
public readonly struct SplineSample
{
    public readonly float X, Y, Z;
    public readonly float Tx, Ty, Tz;

    /*
     * Constructs a spline sample from a world position and unit tangent direction.
     */
    public SplineSample(float x, float y, float z, float tx, float ty, float tz)
    {
        X = x;
        Y = y;
        Z = z;
        Tx = tx;
        Ty = ty;
        Tz = tz;
    }
}

/*
 * 3D cubic Hermite spline with a precomputed arc-length lookup table (LUT).
 * Drives both belt item transport distances and pipe/belt visual mesh generation.
 */
public sealed class CubicHermiteSpline
{
    private const int LutSamples = 64;

    public readonly float P0x, P0y, P0z;
    public readonly float T0x, T0y, T0z;
    public readonly float P1x, P1y, P1z;
    public readonly float T1x, T1y, T1z;

    private readonly float[] _cumLen = new float[LutSamples + 1];
    public float TotalLength { get; }
    public float MaxSlopeAbs { get; }

    /*
     * Builds a cubic Hermite spline from endpoint positions and tangent vectors,
     * precomputing cumulative arc lengths and peak vertical slope across 64 LUT segments.
     */
    public CubicHermiteSpline(
        float p0x, float p0y, float p0z,
        float t0x, float t0y, float t0z,
        float p1x, float p1y, float p1z,
        float t1x, float t1y, float t1z)
    {
        P0x = p0x; P0y = p0y; P0z = p0z;
        T0x = t0x; T0y = t0y; T0z = t0z;
        P1x = p1x; P1y = p1y; P1z = p1z;
        T1x = t1x; T1y = t1y; T1z = t1z;

        _cumLen[0] = 0.0f;
        float prevX = p0x, prevY = p0y, prevZ = p0z;
        float maxSlope = 0.0f;

        // Precompute arc-length LUT and peak vertical slope for constant-speed sampling and validation.
        for (int i = 1; i <= LutSamples; i++)
        {
            float t = i / (float)LutSamples;
            SplineSample s = EvaluateAtT(t);
            float dx = s.X - prevX;
            float dy = s.Y - prevY;
            float dz = s.Z - prevZ;
            float segLen = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
            _cumLen[i] = _cumLen[i - 1] + segLen;

            float absTy = MathF.Abs(s.Ty);
            if (absTy > maxSlope) maxSlope = absTy;

            prevX = s.X;
            prevY = s.Y;
            prevZ = s.Z;
        }

        TotalLength = _cumLen[LutSamples];
        MaxSlopeAbs = maxSlope;
    }

    /*
     * Factory that builds a smooth spline from two world points and unit directions,
     * scaling endpoint tangents proportionally to chord distance (clamped to 1.5–15 m).
     */
    public static CubicHermiteSpline FromEndpoints(
        float p0x, float p0y, float p0z,
        float dir0x, float dir0y, float dir0z,
        float p1x, float p1y, float p1z,
        float dir1x, float dir1y, float dir1z)
    {
        float dx = p1x - p0x;
        float dy = p1y - p0y;
        float dz = p1z - p0z;
        float dist = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        // Scale tangents by ~48% of chord length to keep curves smooth without overshooting.
        float tangentScale = Math.Clamp(dist * 0.48f, 1.5f, 15.0f);

        return new CubicHermiteSpline(
            p0x, p0y, p0z,
            dir0x * tangentScale, dir0y * tangentScale, dir0z * tangentScale,
            p1x, p1y, p1z,
            dir1x * tangentScale, dir1y * tangentScale, dir1z * tangentScale
        );
    }

    /*
     * Checks whether the spline satisfies buildable length (1.2–56 m) and max slope (~41 deg) limits.
     */
    public bool IsValid()
    {
        return TotalLength >= 1.2f && TotalLength <= 56.0f && MaxSlopeAbs <= 0.66f;
    }

    /*
     * Evaluates world position and normalized tangent at parameter t in [0, 1] using Hermite basis polynomials.
     */
    public SplineSample EvaluateAtT(float t)
    {
        t = Math.Clamp(t, 0.0f, 1.0f);
        float t2 = t * t;
        float t3 = t2 * t;

        // Cubic Hermite position basis functions.
        float h00 = 2f * t3 - 3f * t2 + 1f;
        float h10 = t3 - 2f * t2 + t;
        float h01 = -2f * t3 + 3f * t2;
        float h11 = t3 - t2;

        float x = h00 * P0x + h10 * T0x + h01 * P1x + h11 * T1x;
        float y = h00 * P0y + h10 * T0y + h01 * P1y + h11 * T1y;
        float z = h00 * P0z + h10 * T0z + h01 * P1z + h11 * T1z;

        // First-derivative Hermite basis functions for the curve tangent.
        float d00 = 6f * t2 - 6f * t;
        float d10 = 3f * t2 - 4f * t + 1f;
        float d01 = -6f * t2 + 6f * t;
        float d11 = 3f * t2 - 2f * t;

        float tx = d00 * P0x + d10 * T0x + d01 * P1x + d11 * T1x;
        float ty = d00 * P0y + d10 * T0y + d01 * P1y + d11 * T1y;
        float tz = d00 * P0z + d10 * T0z + d01 * P1z + d11 * T1z;

        float tLen = MathF.Sqrt(tx * tx + ty * ty + tz * tz);
        if (tLen > 0.0001f)
        {
            tx /= tLen;
            ty /= tLen;
            tz /= tLen;
        }
        else
        {
            tz = -1.0f;
        }

        return new SplineSample(x, y, z, tx, ty, tz);
    }

    /*
     * Samples position and tangent at an arc-length distance (in meters) from the spline start.
     * Uses binary search over the cumulative-length LUT with linear interpolation between samples.
     */
    public SplineSample SampleAtDistance(float distanceMeters)
    {
        if (TotalLength <= 0.0001f) return EvaluateAtT(0.0f);

        float target = Math.Clamp(distanceMeters, 0.0f, TotalLength);
        int lo = 0;
        int hi = LutSamples;

        // Binary search LUT to locate the segment bracketing target distance.
        while (lo < hi - 1)
        {
            int mid = (lo + hi) >> 1;
            if (_cumLen[mid] <= target) lo = mid;
            else hi = mid;
        }

        float segStart = _cumLen[lo];
        float segEnd = _cumLen[hi];
        float segFrac = segEnd > segStart ? (target - segStart) / (segEnd - segStart) : 0.0f;
        float t = (lo + segFrac) / LutSamples;
        return EvaluateAtT(t);
    }

    /*
     * Returns a new spline tracing the exact same curve in reverse (swapping endpoints and negating tangents).
     */
    public CubicHermiteSpline Reversed()
    {
        return new CubicHermiteSpline(
            P1x, P1y, P1z,
            -T1x, -T1y, -T1z,
            P0x, P0y, P0z,
            -T0x, -T0y, -T0z
        );
    }
}
