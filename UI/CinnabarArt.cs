using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace KoklukBedrockModloader;

// Cinnabar's title and the landscape behind its menu belong to the Cinnabar project, so they are not shipped with the launcher.
// They are read from the Cinnabar copy installed on this PC, which carries them inside its program file.
internal static class CinnabarArt
{
    static readonly Lock Gate = new();
    static string? loadedFrom;

    internal static Bitmap? Hero { get; private set; }
    internal static Bitmap? Logo { get; private set; }

    internal static Task LoadAsync(Func<string?> findExecutable) => Task.Run(() =>
    {
        lock (Gate)
        {
            try
            {
                if (Hero != null && Logo != null || findExecutable() is not { } executable) return;
                string key = executable + File.GetLastWriteTimeUtc(executable).Ticks;
                if (key == loadedFrom) return;
                loadedFrom = key;
                var (landscape, title) = Read(executable);
                Hero ??= landscape;
                Logo ??= title;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or ExternalException or OutOfMemoryException) { }
        }
    });

    internal static (Bitmap? Landscape, Bitmap? Title) Read(string executable)
    {
        using var file = new FileStream(executable, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
        ReadOnlySpan<byte> jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];
        ReadOnlySpan<byte> png = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, (byte)'I', (byte)'H', (byte)'D', (byte)'R'];
        const int overlap = 32;
        var buffer = new byte[4 * 1024 * 1024 + overlap];
        var photos = new List<long>();
        long title = -1, start = 0;
        int kept = 0;
        while (true)
        {
            int read = file.ReadAtLeast(buffer.AsSpan(kept), buffer.Length - kept, throwOnEndOfStream: false), length = kept + read;
            var block = buffer.AsSpan(0, length);
            for (int at = 0; block[at..].IndexOf(jpeg) is var next && next >= 0; at += next + jpeg.Length)
                if (!photos.Contains(start + at + next)) photos.Add(start + at + next);
            for (int at = 0; title < 0 && block[at..].IndexOf(png) is var next && next >= 0; at += next + png.Length)
            {
                if (at + next + 24 > length) break;
                int width = BinaryPrimitives.ReadInt32BigEndian(block[(at + next + 16)..]), height = BinaryPrimitives.ReadInt32BigEndian(block[(at + next + 20)..]);
                if (width is >= 300 and <= 2048 && height > 0 && width / (double)height is > 3.5 and < 8) title = start + at + next;
            }
            if (read == 0 || length < buffer.Length) break;
            block[^overlap..].CopyTo(buffer);
            start += length - overlap;
            kept = overlap;
        }

        // The landscape is a cube: four sides in order, then the sky and the ground.
        var sides = new List<int[]>();
        int size = 0;
        foreach (long offset in photos.Take(3))
        {
            using var picture = Image.FromStream(Part(file, offset, 4 * 1024 * 1024));
            if (picture.Width != picture.Height || picture.Width is < 512 or > 2048 || size != 0 && size != picture.Width) break;
            size = picture.Width;
            sides.Add(Pixels(picture));
        }
        Bitmap? logo = null;
        if (title >= 0)
        {
            using var picture = Image.FromStream(Part(file, title, 1024 * 1024));
            logo = new Bitmap(picture);
        }
        return (photos.Count >= 6 && sides.Count == 3 ? Look(sides, size) : null, logo);
    }

    static MemoryStream Part(FileStream file, long offset, int limit)
    {
        file.Position = offset;
        var bytes = new byte[(int)Math.Min(limit, file.Length - offset)];
        file.ReadExactly(bytes);
        return new(bytes);
    }

    static int[] Pixels(Image picture)
    {
        using var copy = new Bitmap(picture.Width, picture.Height, PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(copy)) graphics.DrawImage(picture, 0, 0, picture.Width, picture.Height);
        var data = copy.LockBits(new Rectangle(Point.Empty, copy.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var pixels = new int[copy.Width * copy.Height];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        copy.UnlockBits(data);
        return pixels;
    }

    // A wide view into the cube, facing its second side with a part of both neighbours.
    static Bitmap Look(List<int[]> sides, int size)
    {
        const int width = 1920, height = 1080;
        double reach = Math.Tan(50 * Math.PI / 180);
        var result = new int[width * height];
        Parallel.For(0, height, row =>
        {
            double y = ((row + .5) / height * 2 - 1) * reach * height / width;
            for (int column = 0; column < width; column++)
            {
                double x = ((column + .5) / width * 2 - 1) * reach, depth = Math.Max(1, Math.Abs(x));
                var side = sides[x < -1 ? 0 : x > 1 ? 2 : 1];
                double across = x < -1 ? 1 / depth : x > 1 ? -1 / depth : x;
                result[row * width + column] = Sample(side, size, (across + 1) / 2 * size - .5, (y / depth + 1) / 2 * size - .5);
            }
        });
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(result, 0, data.Scan0, result.Length);
        bitmap.UnlockBits(data);
        return bitmap;
    }

    static int Sample(int[] pixels, int size, double x, double y)
    {
        x = Math.Clamp(x, 0, size - 1.001); y = Math.Clamp(y, 0, size - 1.001);
        int left = (int)x, top = (int)y, at = top * size + left;
        double right = x - left, bottom = y - top;
        int Mix(int shift)
        {
            double above = (pixels[at] >> shift & 255) * (1 - right) + (pixels[at + 1] >> shift & 255) * right;
            double below = (pixels[at + size] >> shift & 255) * (1 - right) + (pixels[at + size + 1] >> shift & 255) * right;
            return (int)(above * (1 - bottom) + below * bottom + .5) << shift;
        }
        return unchecked((int)0xFF000000) | Mix(16) | Mix(8) | Mix(0);
    }
}
