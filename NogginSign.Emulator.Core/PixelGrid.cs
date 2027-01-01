using System;

namespace NogginSign.Emulator;

/// <summary>
/// A rectangle of pixels. Reading outside it gives <see cref="Pixel.Off"/>, and writing outside it does nothing.
/// </summary>
internal class PixelGrid(int width, int height)
{
	private readonly byte[] _pixels = new byte[width * height];

	public int Width { get; } = width;

	public int Height { get; } = height;

	public byte this[int x, int y]
	{
		get => Contains(x, y) ? _pixels[(y * Width) + x] : Pixel.Off;
		set
		{
			if (Contains(x, y))
			{
				_pixels[(y * Width) + x] = value;
			}
		}
	}

	public void Clear()
	{
		Array.Clear(_pixels);
	}

	private bool Contains(int x, int y)
	{
		return x >= 0 && x < Width && y >= 0 && y < Height;
	}
}
