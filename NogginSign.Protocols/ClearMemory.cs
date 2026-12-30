using NogginSign.Protocols.Constants;

namespace NogginSign.Protocols
{
	/// <summary>
	/// Clears the sign's memory, which erases all the messages stored on it.
	/// The sign needs a second to do this, so <see cref="Sign.Send"/> waits before returning.
	/// </summary>
	public class ClearMemory : ISignCommand
	{
		private readonly Packet _packet = new Packet($"{CommandCodes.WRITE_SPECIAL}$");

		public override string ToString()
		{
			return _packet.ToString();
		}
	}
}
