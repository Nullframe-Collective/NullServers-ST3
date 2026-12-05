using System.Buffers.Binary;

namespace NullServers.Additional;

internal sealed class GifImage
{
    internal const int MaxFrames = 128;
    internal const int MaxDecodedBytes = 32 * 1024 * 1024;
    internal const int MaxFileBytes = 16 * 1024 * 1024;
    private const long MaxSourcePixels = 128L * 1024 * 1024;

    internal sealed record Frame(byte[] Pixels, int Delay);

    internal int Width { get; }
    internal int Height { get; }
    internal Frame[] Frames { get; }
    internal int Loops { get; }
    internal int Bytes => Frames.Length * Width * Height * 4;

    private readonly int[] _ends;
    private readonly int _duration;

    private GifImage(int width, int height, Frame[] frames, int loops)
    {
        Width = width;
        Height = height;
        Frames = frames;
        Loops = loops;
        _ends = new int[frames.Length];

        for (int i = 0; i < frames.Length; i++)
        {
            _ends[i] = frames[i].Delay + (i == 0 ? 0 : _ends[i - 1]);
        }

        _duration = _ends[^1];
    }

    internal int FrameAt(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0d)
        {
            return 0;
        }

        if (Loops > 0 && seconds * 1000d >= (double)_duration * Loops)
        {
            return Frames.Length - 1;
        }

        int at = (int)(seconds * 1000d % _duration);
        int index = Array.BinarySearch(_ends, at + 1);
        return index >= 0 ? index : ~index;
    }

    internal static bool IsGif(ReadOnlySpan<byte> data) => data.Length >= 6 &&
        (data[..6].SequenceEqual("GIF87a"u8) || data[..6].SequenceEqual("GIF89a"u8));

    internal static GifImage Decode(byte[] data, CancellationToken cancellation = default)
    {
        if (!IsGif(data) || data.Length > MaxFileBytes)
        {
            throw new FormatException("Invalid GIF file.");
        }

        Reader reader = new(data, 6);
        int width = reader.Word();
        int height = reader.Word();
        if (width is < 1 or > 2048 || height is < 1 or > 2048)
        {
            throw new FormatException("GIF dimensions must not exceed 2048 × 2048.");
        }

        int count = CountFrames(data, width, height, cancellation);
        double scale = Math.Min(1d, Math.Sqrt((double)MaxDecodedBytes / (count * 4L * width * height)));
        int outputWidth = Math.Max(1, (int)(width * scale));
        int outputHeight = Math.Max(1, (int)(height * scale));
        int frameBytes = outputWidth * outputHeight * 4;
        int packed = reader.Byte();
        int background = reader.Byte();
        reader.Byte();
        byte[] global = (packed & 128) != 0 ? reader.Palette(2 << (packed & 7)) : null;
        byte[] canvas = new byte[width * height * 4];
        byte[] saved = null;
        List<Frame> frames = new();
        int delay = 100;
        int disposal = 0;
        int transparent = -1;
        int loops = 1;
        int previousDisposal = 0;
        int previousTransparent = -1;
        int left = 0;
        int top = 0;
        int frameWidth = 0;
        int frameHeight = 0;
        bool ended = false;

        while (reader.More)
        {
            cancellation.ThrowIfCancellationRequested();
            int marker = reader.Byte();
            if (marker == 0x3b)
            {
                ended = true;
                break;
            }

            if (marker == 0x21)
            {
                int extension = reader.Byte();
                if (extension == 0xf9)
                {
                    if (reader.Byte() != 4)
                    {
                        throw new FormatException("Invalid GIF graphic control block.");
                    }

                    int control = reader.Byte();
                    disposal = (control >> 2) & 7;
                    int rawDelay = reader.Word();
                    delay = rawDelay < 2 ? 100 : rawDelay * 10;
                    int index = reader.Byte();
                    transparent = (control & 1) != 0 ? index : -1;
                    if (reader.Byte() != 0)
                    {
                        throw new FormatException("Invalid GIF block terminator.");
                    }
                }
                else if (extension == 0xff)
                {
                    byte[] name = reader.Bytes(reader.Byte());
                    byte[] application = reader.Blocks();
                    string id = System.Text.Encoding.ASCII.GetString(name);

                    if (id is "NETSCAPE2.0" or "ANIMEXTS1.0" && application.Length >= 3 && application[0] == 1)
                    {
                        int repeat = BinaryPrimitives.ReadUInt16LittleEndian(application.AsSpan(1, 2));
                        loops = repeat == 0 ? 0 : repeat + 1;
                    }
                }
                else
                {
                    reader.Blocks();
                }

                continue;
            }

            if (marker != 0x2c)
            {
                throw new FormatException("Unsupported GIF block.");
            }

            if (frames.Count >= MaxFrames || (long)(frames.Count + 1) * frameBytes > MaxDecodedBytes)
            {
                throw new FormatException("GIF exceeds 128 frames or 32 MB of decoded animation. Use a smaller GIF.");
            }

            if (previousDisposal == 2)
            {
                Fill(canvas, width, left, top, frameWidth, frameHeight, global, background, previousTransparent >= 0);
            }
            else if (previousDisposal == 3 && saved != null)
            {
                Buffer.BlockCopy(saved, 0, canvas, 0, canvas.Length);
            }

            left = reader.Word();
            top = reader.Word();
            frameWidth = reader.Word();
            frameHeight = reader.Word();
            if (frameWidth < 1 || frameHeight < 1 || left + frameWidth > width || top + frameHeight > height)
            {
                throw new FormatException("GIF frame lies outside the image.");
            }

            int flags = reader.Byte();
            byte[] palette = (flags & 128) != 0 ? reader.Palette(2 << (flags & 7)) : global;
            if (palette == null)
            {
                throw new FormatException("GIF has no color palette.");
            }

            if (frames.Count == 0 && transparent < 0)
            {
                Fill(canvas, width, 0, 0, width, height, global, background, false);
            }

            saved = disposal == 3 ? (byte[])canvas.Clone() : null;
            int minimum = reader.Byte();
            byte[] indices = Expand(reader.Blocks(), minimum, frameWidth * frameHeight, cancellation);
            int row = 0;
            int pass = 0;
            int source = 0;
            int[] starts = [0, 4, 2, 1];
            int[] steps = [8, 8, 4, 2];
            bool interlaced = (flags & 64) != 0;

            for (int line = 0; line < frameHeight; line++)
            {
                int destination = ((top + row) * width + left) * 4;
                for (int x = 0; x < frameWidth; x++)
                {
                    int index = indices[source++];
                    if (index != transparent)
                    {
                        if (index * 3 + 2 >= palette.Length)
                        {
                            throw new FormatException("GIF references a missing color.");
                        }

                        canvas[destination] = palette[index * 3];
                        canvas[destination + 1] = palette[index * 3 + 1];
                        canvas[destination + 2] = palette[index * 3 + 2];
                        canvas[destination + 3] = 255;
                    }

                    destination += 4;
                }

                if (!interlaced)
                {
                    row++;
                    continue;
                }

                row += steps[pass];
                while (row >= frameHeight && pass < 3)
                {
                    row = starts[++pass];
                }
            }

            frames.Add(new Frame(Pixels(canvas, width, height, outputWidth, outputHeight), delay));
            previousDisposal = disposal;
            previousTransparent = transparent;
            disposal = 0;
            transparent = -1;
            delay = 100;
        }

        if (!ended || frames.Count == 0)
        {
            throw new FormatException("GIF is incomplete or has no frames.");
        }

        return new GifImage(outputWidth, outputHeight, frames.ToArray(), loops);
    }

    private static int CountFrames(byte[] data, int width, int height, CancellationToken cancellation)
    {
        Reader reader = new(data, 10);
        int packed = reader.Byte();
        reader.Skip(2);

        if ((packed & 128) != 0)
        {
            reader.Skip((2 << (packed & 7)) * 3);
        }

        int frames = 0;
        while (reader.More)
        {
            cancellation.ThrowIfCancellationRequested();
            int marker = reader.Byte();
            if (marker == 0x3b && frames > 0)
            {
                return frames;
            }

            if (marker == 0x21)
            {
                reader.Byte();
                reader.SkipBlocks();
                continue;
            }

            if (marker != 0x2c)
            {
                throw new FormatException("Invalid GIF frame table.");
            }

            reader.Skip(8);
            int flags = reader.Byte();

            if ((flags & 128) != 0)
            {
                reader.Skip((2 << (flags & 7)) * 3);
            }

            reader.Byte();
            reader.SkipBlocks();
            frames++;

            if (frames > MaxFrames || (long)frames * width * height > MaxSourcePixels)
            {
                throw new FormatException("GIF exceeds the frame count or decoding work limit. Use a smaller GIF.");
            }
        }

        throw new FormatException("GIF is incomplete or has no frames.");
    }

    private static byte[] Pixels(byte[] canvas, int width, int height, int outputWidth, int outputHeight)
    {
        byte[] pixels = new byte[outputWidth * outputHeight * 4];
        for (int y = 0; y < outputHeight; y++)
        {
            int destination = (outputHeight - 1 - y) * outputWidth * 4;
            if (width == outputWidth && height == outputHeight)
            {
                Buffer.BlockCopy(canvas, y * width * 4, pixels, destination, outputWidth * 4);
                continue;
            }

            int row = y * height / outputHeight * width;
            for (int x = 0; x < outputWidth; x++)
            {
                int source = (row + x * width / outputWidth) * 4;
                int target = destination + x * 4;
                pixels[target] = canvas[source];
                pixels[target + 1] = canvas[source + 1];
                pixels[target + 2] = canvas[source + 2];
                pixels[target + 3] = canvas[source + 3];
            }
        }

        return pixels;
    }

    private static void Fill(
        byte[] canvas,
        int width,
        int left,
        int top,
        int frameWidth,
        int frameHeight,
        byte[] palette,
        int background,
        bool transparent)
    {
        for (int y = top; y < top + frameHeight; y++)
        {
            for (int x = left; x < left + frameWidth; x++)
            {
                int at = (y * width + x) * 4;
                bool color = !transparent && palette != null && background * 3 + 2 < palette.Length;
                canvas[at] = color ? palette[background * 3] : (byte)0;
                canvas[at + 1] = color ? palette[background * 3 + 1] : (byte)0;
                canvas[at + 2] = color ? palette[background * 3 + 2] : (byte)0;
                canvas[at + 3] = color ? (byte)255 : (byte)0;
            }
        }
    }

    private static byte[] Expand(byte[] data, int minimum, int count, CancellationToken cancellation)
    {
        if (minimum is < 2 or > 8)
        {
            throw new FormatException("Invalid GIF LZW code size.");
        }

        byte[] output = new byte[count];
        byte[] suffix = new byte[4096];
        byte[] stack = new byte[4097];
        ushort[] prefix = new ushort[4096];
        int clear = 1 << minimum;
        int end = clear + 1;
        int next = end + 1;
        int size = minimum + 1;
        int previous = -1;
        int bits = 0;
        int at = 0;
        int first = 0;
        bool ended = false;

        for (int i = 0; i < clear; i++)
        {
            suffix[i] = (byte)i;
        }

        while (bits + size <= data.Length * 8)
        {
            if ((at & 4095) == 0)
            {
                cancellation.ThrowIfCancellationRequested();
            }

            int code = 0;
            for (int bit = 0; bit < size; bit++, bits++)
            {
                code |= ((data[bits >> 3] >> (bits & 7)) & 1) << bit;
            }

            if (code == clear)
            {
                next = end + 1;
                size = minimum + 1;
                previous = -1;
                continue;
            }

            if (code == end)
            {
                ended = true;
                break;
            }

            if (code > next || code == next && previous < 0)
            {
                throw new FormatException("Invalid GIF LZW reference.");
            }

            int original = code;
            int depth = 0;
            if (code == next)
            {
                stack[depth++] = (byte)first;
                code = previous;
            }

            while (code >= clear)
            {
                if (code >= next || depth >= 4096)
                {
                    throw new FormatException("Invalid GIF LZW dictionary.");
                }

                stack[depth++] = suffix[code];
                code = prefix[code];
            }

            first = suffix[code];
            stack[depth++] = (byte)first;
            while (depth > 0)
            {
                if (at >= output.Length)
                {
                    throw new FormatException("GIF expands beyond its frame size.");
                }

                output[at++] = stack[--depth];
            }

            if (previous >= 0 && next < 4096)
            {
                prefix[next] = (ushort)previous;
                suffix[next] = (byte)first;
                next++;
                if (next == 1 << size && size < 12)
                {
                    size++;
                }
            }

            previous = original;
        }

        if (!ended || at != output.Length)
        {
            throw new FormatException("GIF pixel data is incomplete.");
        }

        return output;
    }

    private sealed class Reader(byte[] data, int offset)
    {
        internal bool More => offset < data.Length;

        internal int Byte()
        {
            if (!More)
            {
                throw new FormatException("Truncated GIF file.");
            }

            return data[offset++];
        }

        internal int Word() => Byte() | Byte() << 8;

        internal byte[] Bytes(int count)
        {
            if (count < 0 || offset > data.Length - count)
            {
                throw new FormatException("Truncated GIF block.");
            }

            byte[] result = data.AsSpan(offset, count).ToArray();
            offset += count;
            return result;
        }

        internal void Skip(int count)
        {
            if (count < 0 || offset > data.Length - count)
            {
                throw new FormatException("Truncated GIF block.");
            }

            offset += count;
        }

        internal void SkipBlocks()
        {
            int count;
            while ((count = Byte()) != 0)
            {
                Skip(count);
            }
        }

        internal byte[] Palette(int count) => Bytes(count * 3);

        internal byte[] Blocks()
        {
            using MemoryStream output = new();
            int count;

            while ((count = Byte()) != 0)
            {
                if (offset > data.Length - count)
                {
                    throw new FormatException("Truncated GIF sub-block.");
                }

                output.Write(data, offset, count);
                offset += count;
            }

            return output.ToArray();
        }
    }
}
