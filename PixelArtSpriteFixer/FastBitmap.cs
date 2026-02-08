using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PixelArtSpriteFixer;

public sealed class FastBitmap : IDisposable
{
    private readonly Bitmap _bitmap;
    private readonly bool _ownsBitmap;
    private BitmapData? _data;
    private byte[]? _pixels;
    private bool _locked;

    public int Width => _bitmap.Width;
    public int Height => _bitmap.Height;

    public FastBitmap(Bitmap bitmap)
    {
        _bitmap = bitmap ?? throw new ArgumentNullException(nameof(bitmap));
        _ownsBitmap = false;
    }

    public FastBitmap(int width, int height)
    {
        _bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        _ownsBitmap = true;
    }

    public void Lock()
    {
        if (_locked) return;
        var rect = new Rectangle(0, 0, Width, Height);
        _data = _bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int byteCount = Math.Abs(_data.Stride) * Height;
        _pixels = new byte[byteCount];
        Marshal.Copy(_data.Scan0, _pixels, 0, byteCount);
        _locked = true;
    }

    public void Unlock()
    {
        if (!_locked || _data == null || _pixels == null) return;
        Marshal.Copy(_pixels, 0, _data.Scan0, _pixels.Length);
        _bitmap.UnlockBits(_data);
        _data = null;
        _locked = false;
    }

    public (byte R, byte G, byte B, byte A) GetPixel(int x, int y)
    {
        if (_pixels == null || _data == null) throw new InvalidOperationException("Bitmap not locked.");
        int idx = y * _data.Stride + x * 4;
        return (_pixels[idx + 2], _pixels[idx + 1], _pixels[idx], _pixels[idx + 3]);
    }

    public void SetPixel(int x, int y, byte r, byte g, byte b, byte a)
    {
        if (_pixels == null || _data == null) throw new InvalidOperationException("Bitmap not locked.");
        int idx = y * _data.Stride + x * 4;
        _pixels[idx] = b;
        _pixels[idx + 1] = g;
        _pixels[idx + 2] = r;
        _pixels[idx + 3] = a;
    }

    public Bitmap GetBitmap()
    {
        if (_locked) Unlock();
        return _bitmap;
    }

    public void Dispose()
    {
        if (_locked) Unlock();
        if (_ownsBitmap) _bitmap.Dispose();
    }
}
