namespace NogginSign.Emulator;

/// <summary>
/// A text, string or picture in the sign's memory
/// </summary>
internal class SignFile
{
	public const char Text = 'A';
	public const char String = 'B';
	public const char Picture = 'D';

	public required char Label { get; init; }

	public required char Type { get; init; }

	public required bool Locked { get; init; }

	/// <summary>The bytes allocated, or for a picture the height x 256 plus the width</summary>
	public required int Size { get; init; }

	/// <summary>The times to show a text, or the colours of a picture</summary>
	public required string Times { get; init; }

	/// <summary>What is in a text or string</summary>
	public string Data { get; set; } = "";

	/// <summary>The rows of a picture, from top to bottom</summary>
	public string[] Rows { get; set; } = [];
}
