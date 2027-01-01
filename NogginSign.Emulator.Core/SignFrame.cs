using System;

namespace NogginSign.Emulator;

/// <summary>
/// What the sign shows at one moment
/// </summary>
/// <param name="Width">How many pixels are in each row</param>
/// <param name="Height">How many rows there are</param>
/// <param name="Pixels">The rows, from the top left. Each pixel is 0 for off, 1 for red, 2 for green or 3 for amber.</param>
public record SignFrame(int Width, int Height, byte[] Pixels)
{
	public bool IsSameSize(SignFrame? other)
	{
		return Width == other?.Width && Height == other.Height;
	}

	public bool LooksLike(SignFrame? other)
	{
		return IsSameSize(other) && Pixels.AsSpan().SequenceEqual(other!.Pixels);
	}
}
