using NogginSign.Protocols.Constants;

namespace NogginSign.Protocols
{
	/// <summary>
	/// Resets the sign without clearing its memory.
	/// </summary>
	public class SoftReset : ISignCommand
	{
		private readonly Packet _packet = new Packet($"{CommandCodes.WRITE_SPECIAL},");

		public override string ToString()
		{
			return _packet.ToString();
		}
	}
}
