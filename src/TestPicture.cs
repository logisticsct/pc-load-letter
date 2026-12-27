namespace PCLoadMonitor;

/// <summary>
/// The small test picture that the 3D test draws a few times a second, out of sight, and what it must look like.
/// It is all whole numbers, so there is one right answer on every graphics chip, worked out here on the processor. See CheckPS in Printer.hlsl.
/// </summary>
public static class TestPicture
{
    public const int Size = 256, TextureSize = 512, Rounds = 256;

    /// <summary>A fixed pattern of noise that sits in video memory and is read for every point.</summary>
    public static readonly uint[] Texture = [.. Enumerable.Range(0, TextureSize * TextureSize).Select(i => { uint h = ((uint)i + 77) * 2654435761u; h = (h ^ (h >> 16)) * 2246822519u; return h ^ (h >> 13); })];

    static uint[]? _right;
    /// <summary>The right answer. Worked out until two tries agree, because the processor is being tested too.</summary>
    public static uint[] Right
    {
        get
        {
            if (_right is { } done) return done;
            for (var before = Work(); ;)
            {
                var again = Work();
                if (before.AsSpan().SequenceEqual(again)) return _right = again;
                before = again;
            }
        }
    }

    static uint[] Work()
    {
        var all = new uint[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + 1u, a = (uint)x, b = (uint)y, c = 7;
                for (uint i = 0; i < Rounds; i++)
                {
                    h = (h ^ (h >> 15)) * 2246822519u + i;
                    uint t = Texture[((h >> 9) & 511) * TextureSize + (h & 511)];
                    (a, b, c) = ((b * 4093 + a + (t & 255)) & 4095, (c * 4093 + b + ((t >> 8) & 255)) & 4095, (a * 4093 + c + ((t >> 16) & 255)) & 4095);
                    h ^= (a << 20) ^ (b << 10) ^ c ^ ((t >> 24) << 5);
                }
                all[y * Size + x] = h;
            }
        return all;
    }

    /// <summary>How many points of a drawn picture are wrong.</summary>
    public static int Wrong(ReadOnlySpan<byte> picture, int bytesPerRow)
    {
        int wrong = 0;
        for (int y = 0; y < Size; y++)
        {
            var row = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(picture.Slice(y * bytesPerRow, Size * 4));
            var right = Right.AsSpan(y * Size, Size);
            if (row.SequenceEqual(right)) continue;
            for (int x = 0; x < Size; x++) if (row[x] != right[x]) wrong++;
        }
        return wrong;
    }
}
