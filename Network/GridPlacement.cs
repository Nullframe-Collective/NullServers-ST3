using System.Numerics;

namespace NullServers.Network;

internal static class GridPlacement
{
    internal static (Point3 Along, Point3 Across, Point3 Normal) Axes(Point3 normal)
    {
        Vector3 n = Vector(normal);
        n = n.LengthSquared() > 0.0001f ? Vector3.Normalize(n) : Vector3.UnitY;
        Vector3 a = Vector3.UnitX - n * Vector3.Dot(Vector3.UnitX, n);

        if (a.LengthSquared() < 0.0001f)
        {
            a = Vector3.UnitZ - n * Vector3.Dot(Vector3.UnitZ, n);
        }

        a = Vector3.Normalize(a);
        Vector3 b = Vector3.Normalize(Vector3.Cross(a, n));
        return (Point(a), Point(b), Point(n));
    }

    internal static Point3 AlignCenter(Point3 center, Point3 extents, Point3 normal, float step)
    {
        if (!float.IsFinite(step) || step <= 0f)
        {
            return center;
        }

        var axes = Axes(normal);
        Vector3 p = Vector(center);
        Vector3 size = Vector(extents);

        foreach (Point3 value in new[] { axes.Along, axes.Across })
        {
            Vector3 axis = Vector(value);
            float radius = Vector3.Dot(Vector3.Abs(axis), size);
            float coordinate = Vector3.Dot(p, axis);
            float snapped = MathF.Floor((coordinate - radius) / step + 0.5f) * step + radius;
            p += axis * (snapped - coordinate);
        }

        return Point(p);
    }

    internal static Point3 Anchor(Point3 point, Point3 normal, float step)
    {
        if (!float.IsFinite(step) || step <= 0f)
        {
            return point;
        }

        var axes = Axes(normal);
        Vector3 p = Vector(point);

        foreach (Point3 value in new[] { axes.Along, axes.Across })
        {
            Vector3 axis = Vector(value);
            float coordinate = Vector3.Dot(p, axis);
            p += axis * (MathF.Round(coordinate / step) * step - coordinate);
        }

        return Point(p);
    }

    private static Vector3 Vector(Point3 value) => new(value.X, value.Y, value.Z);

    private static Point3 Point(Vector3 value) => new(value.X, value.Y, value.Z);
}
