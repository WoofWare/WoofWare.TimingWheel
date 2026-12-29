namespace WoofWare.TimingWheel.Test

open FsUnitTyped
open NUnit.Framework
open WoofWare.Expect
open WoofWare.TimingWheel
open WoofWare.TimingWheel.Test.TestConfig
open WoofWare.TimingWheel.Test.TestTimingWheelHelpers

[<TestFixture>]
module TestTimingWheelConfiguration =

    [<Test>]
    let ``the invariant visits each alarm exactly once and checks pool accounting`` () =
        let w = create<int> None (Some [ 1 ; 1 ]) None (Some TimeNs.Span.nanosecond)

        for i in 0..7 do
            TimingWheel.addAtIntervalNum w (int64 (i % 4)) i |> ignore

        let visited = ResizeArray<int> ()
        TimingWheel.invariant visited.Add w
        visited |> Seq.sort |> Seq.toList |> shouldEqual [ 0..7 ]
        let pool = TimingWheel.pool w
        pool.Length <- pool.Length + 1
        Assert.Catch (fun () -> TimingWheel.invariant ignore w) |> ignore

    [<Test>]
    let ``the invariant visits alarms added on either side of a tick in overlapping levels`` () =
        let w = create<int> None (Some [ 1 ; 1 ]) None (Some TimeNs.Span.nanosecond)
        TimingWheel.addAtIntervalNum w 2L 1 |> ignore
        TimingWheel.advanceClock w (TimeNs.ofInt64NsSinceEpoch 1L) ignore
        TimingWheel.addAtIntervalNum w 2L 2 |> ignore

        let visited = ResizeArray<int> ()
        TimingWheel.invariant visited.Add w
        visited |> Seq.sort |> Seq.toList |> shouldEqual [ 1 ; 2 ]

    [<Test>]
    let ``the invariant rejects broken links away from the slot head`` () =
        let w = create<int> None (Some [ 2 ]) None (Some TimeNs.Span.nanosecond)

        for i in 0..3 do
            TimingWheel.add w TimeNs.epoch i |> ignore

        (TimingWheel.pool w).Elements.[2].Prev <- ValueNone
        Assert.Catch (fun () -> TimingWheel.invariant ignore w) |> ignore

    [<Test>]
    let ``the invariant rejects a cycle that excludes the slot head`` () =
        let w = createUnit None (Some [ 2 ]) None (Some TimeNs.Span.nanosecond)

        for _ in 0..3 do
            TimingWheel.add w TimeNs.epoch () |> ignore

        (TimingWheel.pool w).Elements.[3].Next <- ValueSome 1
        Assert.Catch (fun () -> TimingWheel.invariant ignore w) |> ignore

    [<Test>]
    let ``LevelBits, Config, and MaxAllowedAlarmTime`` () =
        // These times are different from those in the OCaml because we have int64 and not int63.
        (*
    ((level_bits (11 10 10 10 10 10 1))
     (config ((alarm_precision 1ns) (level_bits (11 10 10 10 10 10 1))))
     (max_allowed_alarm_time "2116-02-20 23:53:38.427387903Z"))
    ((level_bits (11 10 10 10 10 10 1))
     (config ((alarm_precision 1.024us) (level_bits (11 10 10 10 10 1))))
     (max_allowed_alarm_time "2116-02-20 23:53:38.427387903Z"))
    ((level_bits (11 10 10 10 10 10 1))
     (config ((alarm_precision 1.048576ms) (level_bits (11 10 10 10 1))))
     (max_allowed_alarm_time "2116-02-20 23:53:38.427387903Z"))
    ((level_bits (11 10 10 10 10 10 1))
     (config ((alarm_precision 1.073741824s) (level_bits (11 10 10 1))))
     (max_allowed_alarm_time "2116-02-20 23:53:38.427387903Z"))
    ((level_bits (11 10 10 10 10 10 1))
     (config ((alarm_precision 19h32m48.744177664s) (level_bits (11 5))))
     (max_allowed_alarm_time "2116-02-20 23:53:38.427387903Z"))
        *)
        expect {
            snapshotJson
                @"[
  ""2189-03-16T23:50:27.6410824Z"",
  ""2262-04-11T23:47:16.8547760Z"",
  ""2262-04-11T23:47:16.8547760Z"",
  ""2262-04-11T23:47:16.8547760Z"",
  ""2262-04-11T23:47:16.8547760Z""
]"

            return
                precisions
                |> List.map (fun alarmPrecision ->
                    let config = TimingWheelConfig.create None LevelBits.default' alarmPrecision
                    let wheel = TimingWheel.create<int> config TimeNs.epoch
                    TimeNs.display (TimingWheel.maxAllowedAlarmTime wheel)
                )
        }

        expect {
            snapshotJson
                @"[
  ""1970-01-01T00:00:00.0000000Z"",
  ""1970-01-01T00:00:00.0000020Z"",
  ""1970-01-01T00:00:00.0020971Z"",
  ""1970-01-01T00:00:02.1474836Z"",
  ""1970-01-02T15:05:37.4883553Z""
]"

            return
                precisions
                |> List.map (fun alarmPrecision ->
                    let config =
                        TimingWheelConfig.create None (LevelBits.createThrowing [ 1 ]) alarmPrecision

                    let wheel = TimingWheel.create<int> config TimeNs.epoch
                    TimeNs.display (TimingWheel.maxAllowedAlarmTime wheel)
                )
        }

        expect {
            snapshotJson
                @"[
  ""1970-01-01T00:00:00.0000010Z"",
  ""1970-01-01T00:00:00.0010485Z"",
  ""1970-01-01T00:00:01.0737418Z"",
  ""1970-01-01T00:18:19.5116277Z"",
  ""1972-04-13T23:59:54.0379279Z""
]"

            return
                precisions
                |> List.map (fun alarmPrecision ->
                    let config =
                        TimingWheelConfig.create None (LevelBits.createThrowing [ 10 ]) alarmPrecision

                    let wheel = TimingWheel.create<int> config TimeNs.epoch
                    TimeNs.display (TimingWheel.maxAllowedAlarmTime wheel)
                )
        }

    [<Test>]
    let ``LevelBits and MaxAllowedAlarmTime with ExtendToMaxNumBits true`` () =
        let messages = ResizeArray ()

        for s in [ 1E-9 ; 1E-6 ; 1E-3 ; 1.0 ; 10.0 ] do
            let alarmPrecision = gibiNanos s
            let config = createConfig (Some true) (Some [ 1 ]) alarmPrecision
            let wheel = TimingWheel.create<int> config TimeNs.epoch
            let maxAllowedAlarmTime = TimingWheel.maxAllowedAlarmTime wheel

            messages.Add
                $"{AlarmPrecision.display config.AlarmPrecision}, {LevelBits.numBits config.LevelBits}, {TimeNs.display maxAllowedAlarmTime}"

        expect {
            snapshotJson
                @"[
  ""00s.000000000 (1 ns), 63, 2262-04-11T23:47:16.8547760Z"",
  ""00s.000001000 (1024 ns), 53, 2262-04-11T23:47:16.8547760Z"",
  ""00s.001048500 (1048576 ns), 43, 2262-04-11T23:47:16.8547760Z"",
  ""01s.073741800 (1073741824 ns), 33, 2262-04-11T23:47:16.8547760Z"",
  ""08s.589934500 (8589934592 ns), 30, 2262-04-11T23:47:16.8547760Z""
]"

            return messages
        }

    [<Test>]
    let ``min and maxAllowedAlarmIntervalNum`` () =
        let mutable message = ""

        let test levelBits =
            message <- ""
            let t = createUnit None (Some levelBits) None None
            TimingWheel.minAllowedAlarmIntervalNum t |> shouldEqual IntervalNum.zero

            message <-
                $"{levelBits}: {TimingWheel.minAllowedAlarmIntervalNum t}, {TimingWheel.maxAllowedAlarmIntervalNum t}"

        test [ 1 ]

        expect {
            snapshot @"[1]: 0, 1"
            return message
        }

        test [ 1 ; 1 ]

        expect {
            snapshot @"[1; 1]: 0, 5"
            return message
        }

        test [ 1 ; 1 ; 1 ]

        expect {
            snapshot @"[1; 1; 1]: 0, 11"
            return message
        }

        test [ 2 ]

        expect {
            snapshot @"[2]: 0, 3"
            return message
        }

        test [ 3 ]

        expect {
            snapshot @"[3]: 0, 7"
            return message
        }

        test [ 3 ; 1 ]

        expect {
            snapshot @"[3; 1]: 0, 23"
            return message
        }

    [<Test>]
    let ``start after epoch`` () =
        let t = createUnit None None (Some (TimeNs.add TimeNs.epoch (gibiNanos 1.0))) None
        TimingWheel.invariant ignore t

    [<Test>]
    let ``invalid alarm precision`` () =
        let test alarmPrecision =
            expect {
                snapshotThrows @"System.ArgumentException: expected positive span (Parameter 'span')"
                return! fun () -> createUnit None None None (Some alarmPrecision)
            }

        test (gibiNanos -1.0)
        test (gibiNanos 0.0)

    [<Test>]
    let ``create with start before epoch throws`` () =
        let beforeEpoch = TimeNs.sub TimeNs.epoch (TimeNs.Span.ofInt64Ns 1L)
        let config = createConfig None (Some [ 10 ]) (gibiNanos 1.0)

        expect {
            snapshotThrows
                @"System.ArgumentException: TimingWheel.create got start -1 before the epoch (Parameter 'start')"

            return! fun () -> TimingWheel.create<unit> config beforeEpoch
        }

    [<Test>]
    let ``configuration validates raw widths and capacity before allocating`` () =
        let rejects capacity bits p =
            Assert.Throws<System.ArgumentException> (fun () -> TimingWheelConfig.create capacity bits p |> ignore)
            |> ignore

        for bits in
            [
                []
                [ 0 ]
                [ -1 ]
                [ 1 ; 0 ]
                [ 31 ]
                [ 2 ; 31 ]
                [ System.Int32.MaxValue ; 1 ]
            ] do
            rejects None bits 0

        rejects None [ 1 ; 0 ] 62
        rejects (Some 0) [ 1 ] 0
        rejects (Some -1) [ 1 ] 0

    [<Test>]
    let ``slot count limits apply to the effective widths`` () =
        TimingWheelConfig.create None [ 30 ] 0 |> ignore
        let config = TimingWheelConfig.create None [ 31 ] 60
        let wheel = TimingWheel.create<unit> config TimeNs.epoch
        TimingWheel.add wheel TimingWheel.maxTime () |> ignore
        TimingWheel.invariant ignore wheel

        PriorityQueue.computeDiffMaxMinAllowedKey 1 62
        |> shouldEqual System.Int64.MaxValue

    [<Test>]
    let ``the invariant requires the free list to contain exactly the unused slots once`` () =
        let random = System.Random 7161

        for capacity in 1..16 do
            for freeCount in 0..capacity do
                let config = TimingWheelConfig.create (Some capacity) [ 2 ] 0
                let w = TimingWheel.create<int> config TimeNs.epoch
                let handles = Array.init capacity (fun i -> TimingWheel.add w TimeNs.epoch i)
                let order = Array.init capacity id
                random.Shuffle order

                for i in 0 .. freeCount - 1 do
                    TimingWheel.remove w handles.[order.[i]]

                TimingWheel.invariant ignore w
                let pool = TimingWheel.pool w
                let head = pool.FirstFreeHeader

                let rejectsHead ptr =
                    pool.FirstFreeHeader <- ptr
                    Assert.Throws<exn> (fun () -> TimingWheel.invariant ignore w) |> ignore
                    pool.FirstFreeHeader <- head

                rejectsHead (ValueSome -1)
                rejectsHead (ValueSome capacity)

                if freeCount < capacity then
                    rejectsHead (ValueSome order.[freeCount])

                if freeCount > 0 then
                    rejectsHead ValueNone

                    // The first slot removed is the tail of this free list.
                    let tail = order.[0]
                    let original = pool.Headers.[tail]

                    for target in [ order.[freeCount - 1] ; tail ; -1 ; capacity ] do
                        pool.Headers.[tail] <- Header.Free target
                        Assert.Throws<exn> (fun () -> TimingWheel.invariant ignore w) |> ignore

                    pool.Headers.[tail] <- original

                TimingWheel.invariant ignore w
