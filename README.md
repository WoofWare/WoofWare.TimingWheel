# WoofWare.TimingWheel

[![NuGet version](https://img.shields.io/nuget/v/WoofWare.TimingWheel.svg?style=flat-square)](https://www.nuget.org/packages/WoofWare.TimingWheel)
[![GitHub Actions status](https://github.com/WoofWare/WoofWare.TimingWheel/actions/workflows/ci.yaml/badge.svg)](https://github.com/WoofWare/WoofWare.TimingWheel/actions?query=branch%3Amain)
[![License file](https://img.shields.io/github/license/WoofWare/WoofWare.TimingWheel)](./LICENCE.md)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="logos/dark.svg">
  <source media="(prefers-color-scheme: light)" srcset="logos/light.svg">
  <img alt="Project logo: minimalistic face of a cartoon Shiba Inu. Its outline suggests a clock face, and its tongue is a large minute hand, while one eyebrow is a severe minute hand." src="logos/light.svg" width="300">
</picture>

This is the timing wheel from [janestreet/core_kernel](https://github.com/janestreet/core_kernel/tree/774a6821b14cbcdcde02cbbca1984ea32bf06184/timing_wheel).

# Description

To quote the original documentation:

> A timing wheel is a specialized priority queue for a set of time-based alarms.

More completely, again quoted from the original documentation:

## A specialized priority queue for a set of time-based alarms.

A timing wheel maintains a clock and a set of alarms. The caller moves the clock
and receives alarms synchronously. Each wheel divides time from the epoch into
intervals of length `alarmPrecision`. Each interval includes its start and excludes
its end.

- `advanceClock` moves the clock forward and fires all alarms in completed
  intervals. An alarm scheduled exactly at the new clock time remains pending.
- `firePastAlarms` keeps the clock fixed and fires alarms scheduled at or before
  the current time, including alarms in the current interval.
- `advanceClockStopAtNextAlarm` limits the advance to the time returned by
  `minAlarmTimeInMinInterval`. The alarm stays pending. Call `firePastAlarms`
  to deliver due alarms before trying to advance again.

For example, with 8 ns intervals and alarms at 6 ns and 8 ns, advancing from
0 ns to 8 ns delivers only the first alarm. Calling `firePastAlarms` at 8 ns
delivers the second. A jump directly from 0 ns to 16 ns delivers both.

Alarms never fire early. A large jump may deliver an alarm long after its
scheduled time. After an advance, all remaining alarms belong to the current
interval or a later one.

### Implementation

The priority queue uses interval numbers as keys. The minimum and maximum time
queries select a slot containing the earliest interval and inspect alarms for
that interval in that slot. If an interval spans multiple levels, these queries
can miss alarms in other slots. In that case, `advanceClockStopAtNextAlarm`
can pass the earliest scheduled time within the interval.

Alarms added to the same slot for the same interval keep their insertion order
when delivered together. Rescheduling appends an alarm to its destination slot.
There is no ordering guarantee across separate slots.

The priority queue is implemented with an array of levels of decreasing precision,
with the lowest level having the most precision and storing the closest upcoming
alarms, while the highest level has the least precision and stores the alarms farthest
in the future. As time increases, the timing wheel does a lazy radix sort of the alarm
keys.

For a fixed layout, `remove` takes constant time and `add` takes amortized
constant time because the pool occasionally grows. The cost of an advance
depends on the slots scanned, the alarms moved between levels, the alarms
delivered and the work done by their handlers.

### Representable times

The scheduling range includes both endpoints. It starts at the beginning of
the current interval, which can be earlier than `now`, and ends at
`maxAllowedAlarmTime`. With the default level widths, 1 ns precision and the
clock at the epoch, the latest allowed alarm is 6,917,529,027,641,081,855 ns
after the epoch (about 219 years). Query the wheel for its current limit.

The last representable interval has no following boundary. Use `firePastAlarms`
to deliver alarms there once their scheduled times have arrived.

# Status

This was my first pass at porting the library.

I have ported all its tests, but I have *not* used the library in prod, so I have very little guarantee that the
semantics of WoofWare.TimingWheel are even remotely similar to those of `timing_wheel`.
I draw your attention specifically to these words from the MIT licence:

> WITHOUT WARRANTY OF ANY KIND... INCLUDING... FITNESS FOR A PARTICULAR PURPOSE

# To-do list

* Tighten the API surface so that specifically only the useful methods are exposed.
* Perhaps pull out the `tuple_pool` implementation which I have inlined; OCaml is operating under very different constraints to F# for that.
* Document the API surface.

# Licence

This is a derivative work of [core_kernel](https://github.com/janestreet/core_kernel/tree/774a6821b14cbcdcde02cbbca1984ea32bf06184), used under the MIT licence.
A copy of that licence is at [LICENCE_janestreet.md](LICENCE_janestreet.md).
All glory to Jane Street.

WoofWare.TimingWheel is licenced to you under the MIT licence.
A copy of that licence is at [LICENCE.md](LICENCE.md).
