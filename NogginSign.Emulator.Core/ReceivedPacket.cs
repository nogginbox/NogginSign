namespace NogginSign.Emulator;

/// <summary>
/// A packet that the emulator received, and what it did with it
/// </summary>
/// <param name="Contents">The packet, with control codes shown like _1B</param>
/// <param name="Error">Why the sign didn't accept it, or null if it did</param>
/// <param name="Reply">The bytes to send back, or null if there is no reply</param>
public record ReceivedPacket(string Contents, string? Error, byte[]? Reply);
