namespace NullServers.Network;

internal sealed class FootstepMotion
{
    private Point3 _position;
    private double _at;
    private double _lastStep;
    private float _distance;

    internal bool Sample(Point3 position, double at, bool grounded, float stride = 0.85f, double interval = 0.45d)
    {
        if (position?.Valid() != true
            || !double.IsFinite(at)
            || !float.IsFinite(stride)
            || stride is < 0.2f or > 8f
            || !double.IsFinite(interval)
            || interval <= 0d)
        {
            return false;
        }

        Point3 previous = _position;
        double elapsed = at - _at;
        _position = position;
        _at = at;

        if (previous == null || elapsed is <= 0d or > 0.6d || !grounded)
        {
            _distance = 0f;
            return false;
        }

        float x = position.X - previous.X;
        float z = position.Z - previous.Z;
        float distance = MathF.Sqrt(x * x + z * z);

        if (distance > MathF.Max(3f, stride * 3f) || MathF.Abs(position.Y - previous.Y) > 0.75f)
        {
            _distance = 0f;
            return false;
        }

        if (distance < 0.025f)
        {
            return false;
        }

        _distance += distance;
        if (_distance < stride || at - _lastStep < interval)
        {
            return false;
        }

        _distance %= stride;
        _lastStep = at;
        return true;
    }
}
