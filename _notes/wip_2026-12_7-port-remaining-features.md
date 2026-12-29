# WIP: Port the remaining features from the Python alphasign library

Branch: `feature/7-port-remaining-features`
Issue: [#7](https://github.com/Nogginbox/NogginSign/issues/7) (has the full protocol details and expected packets)
Related: [WIP for issue #5](wip_2026-12_5-python-behaviour-differences.md)

## Introduction

NogginSign is a .NET port of the Python library alphasign, but so far it can only write text files. This branch ports the rest: basic commands (clear memory, soft reset, beep), strings with memory allocation and run sequences, date and time, and the remaining connection work.

Memory allocation matters most. Without it, only text files `A` (the sign's default) and `0` (priority) can be relied on, because the protocol manual (9708-8061E) says other files must be allocated before they are written.

## Context & Shared Knowledge

Decisions and findings that anyone picking this up needs to know:

- **DECIDED (2026-12-29):** This branch covers all four groups in the issue, in the issue's order, although the issue says each could be its own ticket.
- **DECIDED (2026-12-29):** New commands are classes passed to `Send`, such as `sign.Send(new Beep())`. This matches `SignText`, and works with `FakeSign` and `--dry-run` unchanged.
- **DECIDED (2026-12-29):** `Sign.Send` does the 1 second wait after clearing memory, so callers can't forget it and `FakeSign` stays instant.
- **DECIDED (2026-12-29):** If no size is given, the default (64 for text, 32 for strings) grows to fit the data. If a size is given and the data is longer, throw an exception. Strings over 125 also throw. This keeps existing `SignText` code working.
- **DECIDED (2026-12-29):** Direct USB is not part of this branch. It gets its own issue, so the sign's COM port is the only connection for now.
- **DECIDED (2026-12-29):** The example that updates a string inside a text file goes in both the command line tool and the WPF example app.

What the code looked like when this branch was created, from reading it on 2026-12-29:

- **The dependency is met.** `Packet` converts every control code to the 3-byte format (issue #4), so codes for strings, dates and times can go straight into a message.
- **Disconnect is already done.** `Sign` has `Disconnect()` and implements `IDisposable`. `ISign` doesn't include either. That leaves only direct USB in group 4.
- Commands implement `ISignCommand` and wrap a `Packet`, as `SignText` does. `ISign.Send` takes one command and returns the packet text. `FakeSign` returns the packet without a real sign.
- `CommandCodes` already has `WRITE_SPECIAL`, `WRITE_STRING`, `LOCKED` and `UNLOCKED`.
- `SignText` has no size yet. In Python, text and strings grow to fit their data, then the size is limited to between 1 and 125. The data itself is never shortened.
- The library targets .NET Standard 2.1.

Gotchas:

- **Clearing or allocating memory erases the messages stored on the sign.** Allocating replaces the whole memory table, so all files must be allocated together.
- After clearing memory, wait 1 second before sending anything else.
- C# `\x` escapes take up to four hex digits, so `"\x0B0"` is one wrong character. Use `\u000B` or join separate strings. This caused issue #3.
- Closing the port can discard data that is still being sent. The command line tool waits 500 ms before closing.
- Python bugs not to copy:
  - `Date.set_day()` sends Monday as 1, but the sign uses Sunday as 1.
  - `Time.set()` crashes because `datetime` isn't imported.
  - `allocate()` always adds counter target files `1` to `5`, which clash with the default string label `1`.
  - `beep()` rounds some durations down because of floating-point division (0.3 seconds becomes 0.2).
- `alphasign/` holds the original Python code: `interfaces/base.py`, `string.py`, `date.py`, `time.py` and `interfaces/local.py`.

## Plan

This follows the issue's order. For each group, add tests for the issue's expected packets and check it on a real sign.

1. **Basic commands:** clear memory, soft reset and beep.
2. **Strings, allocation and run sequence:**
   1. Write a string, and insert a string into text.
   2. Add a size to `SignText` (default 64) and strings (default 32).
   3. Allocate memory, and document that all files must be allocated together.
   4. Set the run sequence.
   5. Add an example that updates a string inside a text file, to both the command line tool and the WPF example app.
3. **Date and time:** set the date, day of week, time and time format, and insert the date and time into text.
4. **Connections:** nothing left to build. Disconnecting is done, and direct USB has moved to its own issue.

### Open questions

None at the moment.

### Possible future work (out of scope for this branch)

- Features Python doesn't have either: pictures, reading from the sign, and showing text after a special graphic such as Fireworks
- Direct USB connections (device `8765:1234`), in its own issue (not created yet)
- Issue #6: `COUNTER_5` and `NEWLINE` don't match the protocol manual
- Issue #10: Support colour tags in message text

---

## Work Log

*Add entries here as tasks are completed. Format: `[date] - What was done and why`*

- 2026-12-29 — Branch created, WIP file started. Checked the issue against the code and found that disconnecting, and the control code fix this depends on, are already done.
- 2026-12-29 — Settled all the open questions (see Context).
- 2026-12-29 — Group 1: added `ClearMemory`, `SoftReset` and `Beep`. `Sign.Send` waits 1 second after `ClearMemory`, which blocks the calling thread. `Beep` throws `ArgumentOutOfRangeException` for settings out of range, where Python silently changes them. All 38 tests pass. Nothing has been tried on a real sign.
- 2026-12-29 — Added `beep`, `reset` and `clear-memory` to the command line tool, so group 1 can be checked on a real sign.
- 2026-12-29 — Tested `beep` on a real sign (COM7, through a Prolific USB to serial adapter) and it works. Pitches 0 and 254 sound the same, so this sign ignores the pitch.
- 2026-12-29 — Sent `reset` to the same sign and it restarted. A later test showed that stored and priority messages both survive a reset. `clear-memory` works too: the stored message was gone afterwards, and the sign still accepted a new message.
- 2026-12-29 — Group 2: added `SignString`, `AllocateMemory` and `SetRunSequence`, and a size for `SignText`. Both kinds of file now share the base class `SignFile`. `Sign.Send` also waits 1 second after `AllocateMemory`, as a precaution, because it starts with the same code as clearing memory. Unusable or repeated labels, and allocating no files, throw an exception. All 53 tests pass.
- 2026-12-29 — Added the string example to the command line tool (`string-setup` and `string-update`) and the WPF example app.
- 2026-12-29 — Tested the command line string example on the real sign: allocation, the run sequence, and updating a string inside a text all work. The WPF buttons haven't been tried.
- 2026-12-29 — Group 3: added `SetDate`, `SetDayOfWeek`, `SetTime`, `SetTimeFormat` and `ClockCodes`. The date and time must be given, such as `DateTime.Now`, where Python uses the current ones by default. Added a `clock` command to the command line tool. Tested on the real sign: the day, time and date are correct. Not checked: whether the date moves on by itself at midnight.
- 2026-12-29 — Combined the WPF app's string example with its standard message. Text containing `{}` is sent with a value that can then be updated, and other text is sent as a priority message as before. The update button only works after the text has been sent from the same window, because the sign needs memory for the value. Tested on the real sign, and it works.

---

## TODO / Up Next

- [x] Group 1: basic commands
- [x] Check group 1 on a real sign, using the command line tool
- [x] Group 2: strings, allocation and run sequence
- [x] Group 3: date and time
- [ ] Create the issue for direct USB
- [x] Check group 3 on a real sign
- [x] Try the WPF string example on a real sign
- [ ] Tick off the items in issue #7
