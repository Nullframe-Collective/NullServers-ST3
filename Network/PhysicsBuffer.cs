using System.Numerics;

namespace NullServers.Network;

internal static class PhysicsLimits
{
    internal const int PeerRate = 65536;
    internal const int PeerBurst = 24576;
    internal const int TotalRate = 524288;
    internal const int TotalBurst = 163840;
    internal const float FastSpeed = 2f;

    internal static float SendInterval(float distanceSquared, bool unchanged, float speed)
    {
        if (distanceSquared > 900f || unchanged)
        {
            return 0.5f;
        }

        return speed >= FastSpeed ? 0.045f : 0.1f;
    }
}

internal readonly record struct BufferedPose(Vector3 Position, Quaternion Rotation);

internal sealed class PhysicsClock
{
    private bool _ready;
    private double _offset;
    private double _sent;
    private double _arrived;
    private double _jitter;
    private double _render = double.NegativeInfinity;
    private double _renderedAt;

    internal double Delay => Math.Clamp(0.15d + _jitter * 2d, 0.15d, 0.45d);

    internal double Observe(double sent, double arrived)
    {
        if (sent <= 0d)
        {
            sent = arrived;
        }

        if (!_ready)
        {
            _ready = true;
            _offset = arrived - sent;
        }
        else if (sent > _sent)
        {
            _jitter += (Math.Abs((arrived - _arrived) - (sent - _sent)) - _jitter) * 0.1d;
            _offset = Math.Min(_offset, arrived - sent);
        }

        if (sent >= _sent)
        {
            _sent = sent;
            _arrived = arrived;
        }

        return sent;
    }

    internal double RenderTime(double now)
    {
        if (!_ready)
        {
            return now - Delay;
        }

        double desired = now - _offset - Delay;
        _render = double.IsNegativeInfinity(_render) ? desired :
            Math.Clamp(desired, _render, _render + Math.Max(0d, now - _renderedAt) * 1.15d);
        _renderedAt = now;
        return _render;
    }
}

internal sealed class PhysicsBuffer
{
    private readonly record struct Frame(double Time, BufferedPose Pose);

    private const double ExtrapolationFade = 0.2d;
    private const double CorrectionFade = 0.1d;
    private const float MaxCorrection = 2f;

    private readonly List<Frame> _frames = new(8);
    private int _sequence;
    private bool _extrapolating;
    private bool _hasOutput;
    private BufferedPose _output;
    private Vector3 _positionError;
    private Quaternion _rotationError = Quaternion.Identity;
    private double _errorTime;

    internal int Count => _frames.Count;

    internal bool Add(double time, int sequence, Point3 position, Rotation4 rotation)
    {
        if (!double.IsFinite(time) || sequence <= _sequence || position?.Valid() != true || rotation?.Valid != true)
        {
            return false;
        }

        BufferedPose pose = new(new Vector3(position.X, position.Y, position.Z),
            Quaternion.Normalize(new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W)));
        if (_frames.Count > 0)
        {
            Frame previous = _frames[^1];
            if (time <= previous.Time)
            {
                return false;
            }

            if (time - previous.Time > 1d || Vector3.DistanceSquared(previous.Pose.Position, pose.Position) > 64f)
            {
                _frames.Clear();
                ResetSmoothing();
            }
        }

        _sequence = sequence;
        if (_frames.Count == 8)
        {
            _frames.RemoveAt(0);
        }

        _frames.Add(new Frame(time, pose));
        return true;
    }

    internal bool Sample(double time, out BufferedPose pose)
    {
        pose = default;
        if (_frames.Count == 0 || !double.IsFinite(time))
        {
            return false;
        }

        bool extrapolating = Raw(time, out BufferedPose raw);
        if (_hasOutput && _extrapolating && !extrapolating)
        {
            Vector3 error = _output.Position - raw.Position;
            if (error.LengthSquared() <= MaxCorrection * MaxCorrection)
            {
                _positionError = error;
                _rotationError = Quaternion.Normalize(_output.Rotation * Quaternion.Inverse(raw.Rotation));
                _errorTime = time;
            }
        }

        _extrapolating = extrapolating;
        float fade = (float)Math.Exp(-Math.Max(0d, time - _errorTime) / CorrectionFade);
        if (_positionError != Vector3.Zero && fade > 0.001f)
        {
            pose = new BufferedPose(
                raw.Position + _positionError * fade,
                Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, _rotationError, fade) * raw.Rotation));
        }
        else
        {
            _positionError = Vector3.Zero;
            _rotationError = Quaternion.Identity;
            pose = raw;
        }

        _output = pose;
        _hasOutput = true;
        return true;
    }

    private bool Raw(double time, out BufferedPose pose)
    {
        Frame first = _frames[0];
        if (time <= first.Time || _frames.Count == 1)
        {
            pose = first.Pose;
            return false;
        }

        for (int index = 1; index < _frames.Count; index++)
        {
            Frame next = _frames[index];
            if (time > next.Time)
            {
                continue;
            }

            Frame previous = _frames[index - 1];
            float amount = (float)((time - previous.Time) / (next.Time - previous.Time));
            pose = new BufferedPose(Vector3.Lerp(previous.Pose.Position, next.Pose.Position, amount),
                Quaternion.Normalize(Quaternion.Slerp(previous.Pose.Rotation, next.Pose.Rotation, amount)));
            return false;
        }

        Frame last = _frames[^1];
        TryVelocity(out Vector3 velocity);
        if (velocity.LengthSquared() > 2500f)
        {
            velocity = Vector3.Normalize(velocity) * 50f;
        }

        double late = time - last.Time;
        float travel = (float)(ExtrapolationFade * (1d - Math.Exp(-late / ExtrapolationFade)));
        pose = last.Pose with
        {
            Position = last.Pose.Position + velocity * travel
        };
        return true;
    }

    internal bool TryVelocity(out Vector3 velocity)
    {
        velocity = Vector3.Zero;
        if (_frames.Count < 2)
        {
            return false;
        }

        Frame last = _frames[^1];
        Frame before = _frames[^2];
        velocity = (last.Pose.Position - before.Pose.Position) / (float)(last.Time - before.Time);
        return float.IsFinite(velocity.LengthSquared());
    }

    internal void Clear()
    {
        _frames.Clear();
        _sequence = 0;
        ResetSmoothing();
    }

    private void ResetSmoothing()
    {
        _extrapolating = false;
        _hasOutput = false;
        _positionError = Vector3.Zero;
        _rotationError = Quaternion.Identity;
    }
}
