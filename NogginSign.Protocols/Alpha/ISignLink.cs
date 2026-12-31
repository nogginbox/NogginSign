using System;

namespace NogginSign.Protocols.Alpha;

/// <summary>
/// Carries bytes to and from a sign. Its methods can throw an exception that <see cref="SignConversation.IsLinkException"/> knows.
/// </summary>
internal interface ISignLink : IDisposable
{
	/// <summary>
	/// What to call this in an error message, such as COM6
	/// </summary>
	string Name { get; }

	bool IsOpen { get; }

	/// <summary>
	/// Sends a packet as ASCII
	/// </summary>
	void Write(string packet);

	/// <summary>
	/// Forgets anything that has been received but not read
	/// </summary>
	void DiscardReceived();

	/// <summary>
	/// Waits for a byte. Throws a <see cref="TimeoutException"/> if none arrives in time.
	/// </summary>
	byte ReadByte(TimeSpan timeout);
}
