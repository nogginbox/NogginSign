namespace NogginSign.Emulator;

/// <summary>
/// One part of a packet, for showing in the log
/// </summary>
/// <param name="Code">What was sent, with control codes shown like _1B. For <see cref="TokenKind.Text"/> it is the plain text.</param>
/// <param name="Meaning">What it means, or null if it doesn't need explaining</param>
/// <param name="Color">The LED colour that this changes to, which is red, green or amber, or null if it doesn't</param>
public record PacketToken(TokenKind Kind, string Code, string? Meaning = null, string? Color = null);

public enum TokenKind
{
	/// <summary>Which signs the packet is for</summary>
	Address,

	/// <summary>What to do</summary>
	Command,

	/// <summary>Which file a command is for</summary>
	Label,

	/// <summary>A code inside a text, such as a colour or mode</summary>
	Format,

	/// <summary>The characters to show</summary>
	Text,

	/// <summary>A setting or size</summary>
	Value,

	/// <summary>The rows of a picture, which can be very long</summary>
	Pixels,

	/// <summary>Something that the emulator doesn't know</summary>
	Unknown,
}
