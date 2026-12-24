using System.Runtime.InteropServices;
using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Broad soft noise for fog, clouds, sky and rough sea (DD-117), painted once into a texture that repeats without a seam.
/// The shaders read it with <c>soft_noise</c> (painterly.gdshaderinc). One lookup replaces a dozen hashes per pixel, and the fog
/// covers every pixel of the picture. Same three octaves and the same range as <c>fbm</c>.</summary>
internal static class AirNoise
{
    /// <summary>Cells of the broadest octave across the texture. Must equal SOFT_CELLS in painterly.gdshaderinc.</summary>
    private const int Cells = 32;
    private const int Size = 512;

    private static ImageTexture? _texture;

    public static void Publish()
    {
        _texture ??= Paint();
        RenderingServer.GlobalShaderParameterSet("air_noise", _texture);
    }

    private static ImageTexture Paint()
    {
        var random = new RandomNumberGenerator { Seed = 1602 };
        var values = new Half[Size * Size];
        var sum = new float[Size * Size];
        var octave = 1;
        foreach (var weight in new[] { 0.55f, 0.29f, 0.16f })
        {
            var cells = Cells * octave;
            var points = new float[cells * cells];
            for (var i = 0; i < points.Length; i++) points[i] = random.Randf();
            for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                var (px, py) = ((x + 0.5f) * cells / Size, (y + 0.5f) * cells / Size);
                var (ix, iy) = ((int)px, (int)py);
                var (fx, fy) = (px - ix, py - iy);
                fx = fx * fx * (3f - 2f * fx);
                fy = fy * fy * (3f - 2f * fy);
                float At(int cx, int cy) => points[cy % cells * cells + cx % cells];
                sum[y * Size + x] += weight * Mathf.Lerp(Mathf.Lerp(At(ix, iy), At(ix + 1, iy), fx), Mathf.Lerp(At(ix, iy + 1), At(ix + 1, iy + 1), fx), fy);
            }
            octave *= 2;
        }
        for (var i = 0; i < values.Length; i++) values[i] = (Half)sum[i];
        using var image = Image.CreateFromData(Size, Size, false, Image.Format.Rh, MemoryMarshal.AsBytes(values.AsSpan()).ToArray());
        return ImageTexture.CreateFromImage(image);
    }
}
