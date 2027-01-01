# NogginSign.Emulator

Shows an LED sign in your browser, so that you can try out apps that use
[NogginSign.Protocols](https://www.nuget.org/packages/NogginSign.Protocols) without a real sign. It doesn't need any drivers.

This is unofficial, and isn't affiliated with any sign manufacturer.

Install it and start it:

```
dotnet tool install -g NogginSign.Emulator
nogginsign-emulator
```

Then connect to it from your app, using `EmulatorSign` in place of `Sign`:

```csharp
using NogginSign.Protocols.Alpha;

using var sign = new EmulatorSign();
sign.Connect();
sign.Send(new SignText("Hello", priority: true));
```

The sign is at `http://nogginsign-emulator.localhost:5210`, or on another port if that one is in use. The terminal shows the
address, and a plain one to use if your browser doesn't support `.localhost` names.

The page also lists everything that the sign receives, with what each part means, and says why if it doesn't accept
something. Turn on "Show as sent" to see the packets without the explanations.

The Settings button under the sign changes its size. The sign keeps its messages, but goes back to its first size the next time
it starts. Use the options below to start with another size.

## Options

| Option | Meaning |
|---|---|
| `--width <pixels>` | How wide the sign is, from 16 to 512. The default is 192. |
| `--height <pixels>` | How high the sign is, from 8 to 64. The default is 16, which fits two lines. Use 8 for a one-line sign. |
| `--no-browser` | Don't open the browser. The address is shown in the terminal. |
| `--help` | Show the options |

Press Ctrl+C in the terminal to stop it. The sign forgets its messages when it stops.

## How real is it?

It copies an Aspect TeleCaster, which is a two-line sign with red, green and amber LEDs.

- One app can connect at a time, and only from the same computer.
- The special effects and graphics, such as snow and fireworks, all use the same simple effect.
- The fancy fonts look like the normal one, and the letter shapes aren't exactly the same as a sign's.
- It is silent, so beeps are only listed.
- It isn't a serial port, so other sign software can't connect to it.

Check anything important on a real sign too.
