namespace NogginSign.Emulator;

/// <summary>
/// The colour of an LED. The ones after amber change with time or place, so <see cref="SignDisplay"/> turns them into one
/// of the others when it draws them.
/// </summary>
internal static class Pixel
{
	public const byte Off = 0;
	public const byte Red = 1;
	public const byte Green = 2;
	public const byte Amber = 3;
	public const byte Auto = 4;
	public const byte Rainbow1 = 5;
	public const byte Rainbow2 = 6;
}
