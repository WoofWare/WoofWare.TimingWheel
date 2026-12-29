namespace WoofWare.TimingWheel.Test

open NUnit.Framework
open WoofWare.Expect
open WoofWare.TimingWheel
open FsUnitTyped

[<TestFixture>]
module TestAlarmPrecision =
    [<OneTimeSetUp>]
    let oneTimeSetUp () =
        // GlobalBuilderConfig.enterBulkUpdateMode ()
        ()

    [<OneTimeTearDown>]
    let oneTimeTearDown () =
        GlobalBuilderConfig.updateAllSnapshots ()

    [<Test>]
    let ``constant values`` () =
        expect {
            snapshot @"19h32m48s.744177600 (70368744177664 ns)"
            return AlarmPrecision.aboutOneDay |> AlarmPrecision.display
        }

        expect {
            snapshot @"01s.073741800 (1073741824 ns)"
            return AlarmPrecision.aboutOneSecond |> AlarmPrecision.display
        }

        expect {
            snapshot @"00s.000001000 (1024 ns)"
            return AlarmPrecision.aboutOneMicrosecond |> AlarmPrecision.display
        }

        expect {
            snapshot @"00s.001048500 (1048576 ns)"
            return AlarmPrecision.aboutOneMillisecond |> AlarmPrecision.display
        }

        expect {
            snapshot @"00s.000000000 (1 ns)"
            return AlarmPrecision.oneNanosecond |> AlarmPrecision.display
        }

    [<Test>]
    let ``test div`` () =
        expect {
            snapshotJson
                @"[
  ""08s.589934500 (8589934592 ns)"",
  ""04s.294967200 (4294967296 ns)"",
  ""02s.147483600 (2147483648 ns)"",
  ""01s.073741800 (1073741824 ns)"",
  ""00s.536870900 (536870912 ns)"",
  ""00s.268435400 (268435456 ns)"",
  ""00s.134217700 (134217728 ns)""
]"

            return
                [ -3 .. 3 ]
                |> List.map (AlarmPrecision.div AlarmPrecision.aboutOneSecond >> AlarmPrecision.display)
        }

    [<Test>]
    let ``test mul`` () =
        expect {
            snapshotJson
                @"[
  ""00s.134217700 (134217728 ns)"",
  ""00s.268435400 (268435456 ns)"",
  ""00s.536870900 (536870912 ns)"",
  ""01s.073741800 (1073741824 ns)"",
  ""02s.147483600 (2147483648 ns)"",
  ""04s.294967200 (4294967296 ns)"",
  ""08s.589934500 (8589934592 ns)""
]"

            return
                [ -3 .. 3 ]
                |> List.map (AlarmPrecision.mul AlarmPrecision.aboutOneSecond >> AlarmPrecision.display)
        }

    [<Test>]
    let ``test ofSpanFloorPow2Ns`` () : unit =
        for t in
            [
                AlarmPrecision.aboutOneDay
                AlarmPrecision.aboutOneSecond
                AlarmPrecision.aboutOneMillisecond
                AlarmPrecision.aboutOneMicrosecond
                AlarmPrecision.oneNanosecond
            ] do
            t
            |> shouldEqual (t |> AlarmPrecision.toSpan |> AlarmPrecision.ofSpanFloorPow2Ns)

            if AlarmPrecision.toSpan t > TimeNs.Span.nanosecond then
                t
                |> shouldEqual (
                    (AlarmPrecision.toSpan t + TimeNs.Span.nanosecond)
                    |> AlarmPrecision.ofSpanFloorPow2Ns
                )

        expect {
            snapshotJson
                @"[
  [
    ""01s.000000000"",
    ""00s.536870900 (536870912 ns)""
  ],
  [
    ""00s.001000000"",
    ""00s.000524200 (524288 ns)""
  ],
  [
    ""00s.000001000"",
    ""00s.000000500 (512 ns)""
  ]
]"

            return
                [ 1.0 ; 1e-3 ; 1e-6 ]
                |> List.map (fun s ->
                    let span = TimeNs.Span.ofSec s
                    TimeNs.Span.display span, AlarmPrecision.display (AlarmPrecision.ofSpanFloorPow2Ns span)
                )
        }

    [<Test>]
    let ``invalid exponents never reach a shift or configuration`` () =
        let rejects f =
            Assert.Throws<System.ArgumentException> (fun () -> f () |> ignore) |> ignore

        for p in [ System.Int32.MinValue ; -1 ; 63 ; 64 ; System.Int32.MaxValue ] do
            rejects (fun () -> TimingWheelConfig.create None [ 1 ] p)
            rejects (fun () -> AlarmPrecision.toSpan p)
            rejects (fun () -> AlarmPrecision.intervalNum p TimeNs.epoch)
            rejects (fun () -> AlarmPrecision.intervalNumStart p 1L)

        rejects (fun () -> AlarmPrecision.div AlarmPrecision.oneNanosecond 1)
        rejects (fun () -> AlarmPrecision.mul 62 1)
        rejects (fun () -> AlarmPrecision.div 0 System.Int32.MinValue)
        rejects (fun () -> AlarmPrecision.mul 62 System.Int32.MaxValue)

    [<Test>]
    let ``all representable precisions distinguish the first tick`` () =
        for p in 0..62 do
            let config = TimingWheelConfig.create None [ 1 ] p
            let wheel = TimingWheel.create<unit> config TimeNs.epoch
            let tick = TimeNs.ofInt64NsSinceEpoch (1L <<< p)
            TimingWheel.intervalNumStart wheel 1L |> shouldEqual tick

            TimingWheel.intervalNum wheel (TimeNs.sub tick TimeNs.Span.nanosecond)
            |> shouldEqual 0L

            TimingWheel.intervalNum wheel tick |> shouldEqual 1L
            TimingWheel.invariant ignore wheel

    [<Test>]
    let ``interval starts fit exactly or fail across the signed range`` () =
        let random = System.Random 16283
        let minTime = System.Int64.MinValue
        let maxTime = System.Int64.MaxValue

        for p in 0..62 do
            let width = 1I <<< p
            let lower = int64 (bigint minTime / width)
            let upper = int64 (bigint maxTime / width)

            let cases =
                [
                    minTime
                    maxTime
                    if p > 0 then
                        lower - 1L
                        upper + 1L
                    lower
                    upper
                    0L
                    for _ in 1..32 do
                        random.NextInt64 (lower, upper)
                        random.NextInt64 (minTime, maxTime)
                ]

            for k in cases do
                let expected = bigint k * width
                let start () = AlarmPrecision.intervalNumStart p k

                if expected < bigint minTime || expected > bigint maxTime then
                    Assert.Throws<System.OverflowException> (fun () -> start () |> ignore) |> ignore
                else
                    let time = start ()
                    time |> shouldEqual (TimeNs.ofInt64NsSinceEpoch (int64 expected))
                    AlarmPrecision.intervalNum p time |> shouldEqual k

    [<Test>]
    let ``a distant interval cannot wrap to the epoch`` () =
        Assert.Throws<System.OverflowException> (fun () -> AlarmPrecision.intervalNumStart 62 4L |> ignore)
        |> ignore
