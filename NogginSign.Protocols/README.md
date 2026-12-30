# NogginSign.Protocols

Send messages to [Alpha American](http://www.alpha-american.com/) LED signs from .NET, over a serial port. It
implements the Alpha Communications Protocol.

```csharp
using NogginSign.Protocols;
using NogginSign.Protocols.Alpha;
using NogginSign.Protocols.Alpha.Constants;

using var sign = new Sign("COM6");
sign.Connect();
sign.Send(new SignText($"{Colours.RED}Hello", priority: true));
```

To see what would be sent without a sign, use `new FakeSign()`. Its `Send` returns the packet and doesn't send
anything.

## More information

- [Connecting the sign, two line messages, strings and the clock](https://github.com/nogginbox/NogginSign#readme)
- [Notes on the Alpha protocol, with examples](https://github.com/nogginbox/NogginSign/blob/main/docs/protocol.md)
