using System.IO.Compression;
using System.Runtime.InteropServices;

namespace PCLoadMonitor;

/// <summary>The cut-out pictures for a 3D scene: colour, and in the fourth channel the distance to the edge.</summary>
public static class Cutouts
{
    /// <summary>Which picture file and shader a skin's 3D test uses, and nothing for skins that have no pictures in it.</summary>
    public static string? FileOf(Skin s) => s.Pepe ? "Pepe.cut" : s.Soyjak ? "Soyjak.cut" : s.Retro ? "Boomer.cut" : null;
    public static string SceneOf(Skin s) => s.Pepe ? "PepePS" : s.Soyjak ? "SoyjakPS" : s.Retro ? "BoomerPS" : s.Louie ? "LouiePS" : s.Raccoon ? "RaccoonPS" : "ScenePS";
    /// <summary>Seconds for the scene. Those with pictures start over every hour, which keeps their movements exact on long runs.</summary>
    public static float Clock(Skin s, float seconds) => FileOf(s) is null ? seconds : seconds % 3600;

    public static (int Wide, int High, byte[] Points) Load(string file)
    {
        using var s = typeof(Cutouts).Assembly.GetManifestResourceStream(file)!;
        Span<int> size = stackalloc int[2];
        s.ReadExactly(MemoryMarshal.AsBytes(size));
        int w = size[0], h = size[1];
        using var z = new ZLibStream(s, CompressionMode.Decompress);
        byte[] row = new byte[w * 4], all = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            z.ReadExactly(row); // the row as four planes, each point as the difference from the one to its left
            for (int c = 0; c < 4; c++)
            {
                byte v = 0;
                for (int x = 0, at = y * w * 4 + c, from = c * w; x < w; x++, at += 4) all[at] = v += row[from + x];
            }
        }
        return (w, h, all);
    }
}
