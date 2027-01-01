# WIP: Sign emulator that runs in the browser

Branch: `feature/24-sign-emulator`
Issue: [#24 Add a sign emulator that runs in the browser](https://github.com/nogginbox/NogginSign/issues/24)
Protocol notes: [docs/protocol.md](../docs/protocol.md)

## Introduction

A sign emulator, so that you can develop and test with NogginSign without a real sign. It should be as easy to use as a
phone simulator: start it, connect to it and see your message, with no drivers or other software to install.

A new `EmulatorSign` class (an `ISign`) sends the same bytes as `Sign`, but through a named pipe. The emulator is a Blazor
Server app on the same computer. It handles the messages and shows the sign's LEDs in the browser. It will be installed as a
.NET tool.

## Context & Shared Knowledge

Decisions and findings that anyone picking this up needs to know:

- **DECIDED (2026-12-31): no virtual COM port.** Windows needs a driver to add a COM port, and users shouldn't have to
  install one. This means that only apps that use NogginSign can connect to the emulator.
- **DECIDED (2026-12-31): connect with a named pipe**, not TCP, so there are no port numbers to choose. .NET supports named
  pipes on Windows, macOS and Linux.
  - On macOS and Linux they are Unix domain sockets in the temp folder. Both apps must see the same temp folder, and the
    path has a limit of about 100 characters, so keep the pipe name short.
  - Use byte mode. Message mode only works on Windows.
- **DECIDED (2026-12-31): Blazor Server, run locally.** Blazor WebAssembly can't open named pipes. WinUI only runs on
  Windows, and MAUI doesn't officially support Linux.
- **DECIDED (2026-12-31): the UI goes in its own Razor component library**, so that a desktop app could use it later.
- **DECIDED (2026-12-31): the emulator doesn't use the protocol code in `NogginSign.Protocols`.** If they shared it, a
  mistake could be in both and the emulator wouldn't show it.
- **DECIDED (2026-12-31): copy the TeleCaster** described in `docs/protocol.md`, including what it rejects. Special effects
  and graphics use a simple stand-in instead of the real animations.
- **DECIDED (2026-12-31): the sign's size is configurable**, with `--width` and `--height` options. The default is 192 x 16.
  Since 2027-01-01, the Settings button on the page changes it too, for every page that is open. That isn't saved.
  The TeleCaster's width hasn't been measured, but the photo in the README suggests around 180 to 192.
- **DECIDED (2026-12-31): three projects.** `NogginSign.Emulator` is the .NET tool, `NogginSign.Emulator.Core` is the sign's
  behaviour and `NogginSign.Emulator.UI` is the Razor components.
- **DECIDED (2026-12-31): `EmulatorSign` goes in `NogginSign.Protocols`, next to `FakeSign`**, and is part of its NuGet
  package. It is only a small connection class. Everything else stays in the .NET tool, so that it doesn't bloat people's
  projects.
- **DECIDED (2026-12-31): one app can connect at a time**, like a real COM port. A second one gets a clear error.
- `SignConversation` has the pauses and reply handling that `Sign` and `EmulatorSign` share. Each has its own `ISignLink` to
  carry the bytes, such as `SerialLink`.
- Pipe streams don't support read timeouts. `PipeLink` leaves the read running after a timeout, and the next read uses it.
- When an app connects, the emulator sends one byte first: `06` if it is free or `15` if another app is using it. It waits a
  second before it says that it's in use, because the last app may have only just finished.
- The pipe's name is in both `EmulatorSign` and `EmulatorServer`, because they don't share code. `EmulatorServer` only lets
  the same user connect.
- The TeleCaster doesn't reply to `F-`, so the CLI's `info` command waits a few seconds and then shows "Not reported by this
  sign". The emulator should do the same.

### The emulator core

`NogginSign.Emulator.Core` handles packets, the sign's memory, its clock and replies. `EmulatedSign.Receive` takes the bytes
that arrive, and returns each packet with its error and reply.

- `EmulatedSignTests` sends it the library's own commands and reads its replies with the library.
- `SignDisplay.Draw` gives the colour of every LED at a time. `TextLayout` turns the stored text into characters, and
  `Transition` has the modes. The page is laid out again for each frame, so strings and the clock change straight away.
- `Font.cs` has a 5 x 7 pixel font, and a 5 high one with only capitals. Every character has been checked by eye. The fancy
  fonts look the same as the normal one, and the 10 high and full height fonts are stretched from it.
- `EmulatedSign.Version` changes when the display should start again. Changing a string doesn't change it, because a sign
  updates those without a restart.
- It doesn't check the checksum if a packet has one, support the 2-byte format, or check the pause that a real sign needs
  before a picture's rows.

### The web app

- `NogginSign.Emulator.UI` has the page's components. `SignScreen` draws 30 frames a second on a canvas, and only sends a
  frame if it has changed. `NogginSign.Emulator` is the app that hosts them.
- **DECIDED (2026-12-31): the address is `http://nogginsign-emulator.localhost:5210`.** It uses any free port if 5210 is
  taken. Safari may not support `.localhost` names, so the terminal also shows the `127.0.0.1` address.
- It only listens on this computer, and rejects requests for other host names. Only one emulator can run
  at a time, because the pipe has one name.

- The log shows each packet as tokens from `PacketTokenizer`, with the code and its meaning. `TextPart` splits the codes in a
  text, and the display uses it too, so that the log and the sign always agree.

Some of the sign's behaviour is a guess, because the notes don't cover it:

- The size of text `A` before any memory is allocated
- Which messages survive clearing or allocating memory. Here, clearing removes the priority message and allocating
  keeps it.
- A priority message longer than 125 bytes is rejected and left empty, like a text that is too long
- After allocating memory, all the texts are shown in order until a run sequence is sent
- How long pages are held for, and how fast text moves, at each speed
- Automatic mode rolls text up if it fits, and rotates it if it doesn't
- The shapes of the 5 high letters, and that they line up with the bottom of 7 high ones

## Plan

This is a suggested order. The full task list is in the issue.

1. **Done:** get the draft emulator code compiling, and test it with the library's own commands and read requests.
2. **Done, but not yet tried on a real sign:** move the sending, pauses and reply handling out of `Sign`, without changing how it behaves.
3. **Done:** add `EmulatorSign` and the emulator's named pipe server, and test them together.
4. **Done:** draw the sign: layout, fonts, colours, pictures and two lines, then the animated modes.
5. **Done:** build the Blazor UI, with the sign and a log of packets.
6. **Done:** package it as a .NET tool that uses a free port, opens the browser and only accepts connections from the same computer.
7. **Done:** add it to the WinUI app and the CLI, and write the README section.
8. **Done:** split the packets in the log into tokens, with what each one means.

### Open questions

None at the moment.

### Possible future work (out of scope for this branch)

- A desktop app that uses the same Razor components
- A TCP connection, so that apps in other languages can use the emulator
- The real animations for special effects and graphics

---

## Work Log

*Add entries here as tasks are completed. Format: `[date] - What was done and why`*

- 2026-12-31 — Branch created, WIP file started. The design was agreed and written up in issue #24. The draft code in
  `NogginSign.Emulator/` was uncommitted.
- 2026-12-31 — Moved the draft code to `NogginSign.Emulator.Core`, added it to the solution and wrote tests for it. Fixed a
  packet that ended in an underscore never finishing. Removed `SignPort.cs`, because a named pipe replaces the serial port.
- 2026-12-31 — Moved the pauses and reply handling out of `Sign` into `SignConversation`, and the serial port into
  `SerialLink`.
- 2026-12-31 — Added `EmulatorSign` and `EmulatorServer`, with tests that connect them through a real pipe.
- 2026-12-31 — Added the drawing code, with fonts, colours, pictures, two lines and all the modes.
- 2026-12-31 — Added the web app and its page. Checked in Edge, with messages from the CLI.
- 2026-12-31 — Packaged the app as a .NET tool. Installed it from a local package, ran it from another folder, and checked
  that Ctrl+C stops it. It isn't on NuGet yet.
- 2026-12-31 — Added the emulator to the WinUI app's port list and the CLI (`--port emulator`), and wrote the docs. Checked
  both apps with the emulator.
- 2026-12-31 — Gave the page a `.localhost` address and a port that is usually the same.
- 2027-01-01 — The WinUI app only lists the emulator if it's running when the app opens or Refresh is pressed.
- 2027-01-01 — Split the packets in the log into tokens. An underscore that isn't part of a code is now kept in the log, so
  that you can see where the mistake is.
- 2027-01-01 — Added a button that clears the log and keeps the sign's messages.
- 2027-01-01 — The 5 high fonts are now 5 pixels high and show all text in capitals, like the real sign.
- 2027-01-01 — Rebased onto `main`, which now converts colour tags in all text.
- 2027-01-01 — Added a Settings button and popup for changing the sign's size while it's running.

---

## TODO / Up Next

- [ ] Check that sending and reading still work on a real sign, because the code in `Sign` was moved. The sign wasn't
  available when this was done.
- [ ] Publish `NogginSign.Emulator` to NuGet, with a new version of `NogginSign.Protocols` that has `EmulatorSign`
- [ ] Try the named pipe on macOS and Linux. It has only been tested on Windows.
