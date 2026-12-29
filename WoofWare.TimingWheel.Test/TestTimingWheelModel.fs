namespace WoofWare.TimingWheel.Test

open System
open NUnit.Framework
open WoofWare.TimingWheel
open WoofWare.TimingWheel.Test.TestTimingWheelHelpers

[<TestFixture>]
module TestTimingWheelModel =
    type private Entry =
        {
            Id : int
            Handle : TimingWheel.Alarm
            At : int64
        }

    type private Schedule =
        | AtTime of int64
        | AtInterval of int64

    type private Operation =
        | Add of id : int * Schedule
        | Reschedule of id : int * Schedule
        | Remove of id : int
        | Clear
        | FirePast
        | StopAtNext of int64
        | Advance of int64

    type private Scenario =
        | SharedInterval
        | RescheduledAmongPeers
        | PartialDelivery
        | StoppedBeforeTarget
        | LastInterval

    let private check name expected actual =
        if expected <> actual then
            failwithf "%s expected %A, got %A" name expected actual

    let private last = Int64.MaxValue

    let private cappedAdd a b = if a > last - b then last else a + b

    let private runTrace seed bits precision start =
        let ns = TimeNs.ofInt64NsSinceEpoch
        let raw = TimeNs.toInt64NsSinceEpoch
        let random = Random seed
        let capacity = random.Next (1, 5)
        let config = TimingWheelConfig.create (Some capacity) bits precision
        let wheel = TimingWheel.create<int> config (ns start)
        let history = ResizeArray<Operation> ()
        let width = 1L <<< precision
        let interval time = time / width
        let floor time = interval time * width
        let mutable now = start
        let mutable coverage = Set.empty
        let cover scenario = coverage <- Set.add scenario coverage

        // The list is in insertion order. Rescheduling removes an entry and appends it again.
        let mutable pending : Entry list = []
        let earliest () = (List.minBy _.At pending).At
        let pick () = pending.[random.Next pending.Length]
        let timeIn key = key * width + random.NextInt64 width

        // Use the advertised horizon only to generate valid inputs. All expected times
        // come from the list and the model clock, including stops within a tick.
        let randomTime () =
            let low = interval now
            let high = TimingWheel.maxAllowedAlarmTime wheel |> raw |> interval

            let key =
                match random.Next 8 with
                | 0 -> low
                | 1 -> high
                | 2 when not pending.IsEmpty -> interval (pick ()).At
                | 3
                | 4 -> min high (cappedAdd low (random.NextInt64 (1L <<< bits.Head)))
                | _ -> low + random.NextInt64 (high - low + 1L)

            timeIn key

        let schedule () =
            let time = randomTime ()

            if random.Next 2 = 0 then
                AtInterval (interval time)
            else
                AtTime time

        let target () =
            match random.Next 6 with
            | 0 -> timeIn (interval now)
            | 1 -> randomTime ()
            | 2 -> floor (earliest ())
            | 3 -> cappedAdd (floor (earliest ())) width
            | _ -> cappedAdd (floor now) width

        let generate step =
            match random.Next 100 with
            | n when pending.IsEmpty || n < 36 -> Add (step, schedule ())
            | n when n < 48 -> Reschedule ((pick ()).Id, schedule ())
            | n when n < 57 -> Remove (pick ()).Id
            | n when n < 59 -> Clear
            | n when n < 71 -> FirePast
            | n when n < 85 -> StopAtNext (target ())
            | _ -> Advance (target ())

        let scheduledTime =
            function
            | AtTime time -> time
            | AtInterval key -> key * width

        let append id handle time =
            let entry =
                {
                    Id = id
                    Handle = handle
                    At = time
                }

            pending <- pending @ [ entry ]

        let take id =
            let entry = List.find (fun e -> e.Id = id) pending
            pending <- List.filter (fun e -> e.Id <> id) pending
            entry

        let checkRemoved e =
            check "removed handle" false (TimingWheel.mem wheel e.Handle)

        let drain due deliver =
            let expected, kept = List.partition due pending
            let seen = ResizeArray<int> ()
            deliver (fun alarm -> seen.Add (TimingWheel.Alarm.value wheel alarm))
            let actual = List.ofSeq seen
            check "delivered IDs" (expected |> List.map _.Id |> List.sort) (List.sort actual)

            // Delivery order is specified only within each interval.
            for _, group in List.groupBy (fun e -> interval e.At) expected do
                if group.Length > 1 then
                    cover SharedInterval
                    let ids = List.map _.Id group
                    let members = Set.ofList ids
                    check "same-interval FIFO" ids (List.filter members.Contains actual)

            List.iter checkRemoved expected
            pending <- kept

        let apply =
            function
            | Add (id, at) ->
                let handle =
                    match at with
                    | AtTime time -> TimingWheel.add wheel (ns time) id
                    | AtInterval key -> TimingWheel.addAtIntervalNum wheel key id

                append id handle (scheduledTime at)
            | Reschedule (id, at) ->
                let entry = take id

                match at with
                | AtTime time -> TimingWheel.reschedule wheel entry.Handle (ns time)
                | AtInterval key -> TimingWheel.rescheduleAtIntervalNum wheel entry.Handle key

                let time = scheduledTime at

                if List.exists (fun e -> interval e.At = interval time) pending then
                    cover RescheduledAmongPeers

                append id entry.Handle time
            | Remove id ->
                let entry = take id
                TimingWheel.remove wheel entry.Handle
                checkRemoved entry
            | Clear ->
                TimingWheel.clear wheel
                List.iter checkRemoved pending
                pending <- []
            | FirePast ->
                if
                    List.exists (fun e -> e.At <= now) pending
                    && List.exists (fun e -> e.At > now && interval e.At = interval now) pending
                then
                    cover PartialDelivery

                drain (fun e -> e.At <= now) (TimingWheel.firePastAlarms wheel)
            | StopAtNext target ->
                let stop = max now (min target (earliest ()))

                if now < stop && stop < target then
                    cover StoppedBeforeTarget

                now <- stop
                TimingWheel.advanceClockStopAtNextAlarm wheel (ns target) (fun _ -> failwith "Alarm fired on stop")
            | Advance target ->
                now <- max now target
                drain (fun e -> e.At < floor now) (TimingWheel.advanceClock wheel (ns target))

        let verify () =
            check "now" now (raw (TimingWheel.now wheel))
            check "current interval" (interval now) (TimingWheel.nowIntervalNum wheel)
            check "length" pending.Length (TimingWheel.length wheel)
            check "empty" pending.IsEmpty (TimingWheel.isEmpty wheel)

            let first =
                if pending.IsEmpty then
                    ValueNone
                else
                    ValueSome (earliest ())

            let next =
                match first with
                | ValueSome time when interval time < interval last -> ValueSome (ns (floor time + width))
                | ValueSome _ ->
                    cover LastInterval
                    ValueNone
                | ValueNone -> ValueNone

            let latest =
                first
                |> ValueOption.map (fun time ->
                    pending
                    |> List.map _.At
                    |> List.filter (fun t -> interval t = interval time)
                    |> List.max
                    |> ns
                )

            check "next firing boundary" next (TimingWheel.nextAlarmFiresAt wheel)
            check "first interval" (ValueOption.map interval first) (TimingWheel.minAlarmIntervalNum wheel)
            check "minimum time" (ValueOption.map ns first) (TimingWheel.minAlarmTimeInMinInterval wheel)
            check "maximum in first interval" latest (TimingWheel.maxAlarmTimeInMinInterval wheel)

            let found = ResizeArray<int> ()
            TimingWheel.iter wheel (fun alarm -> found.Add (TimingWheel.Alarm.value wheel alarm))
            check "iteration" (pending |> List.map _.Id |> List.sort) (found |> List.ofSeq |> List.sort)

            for entry in pending do
                check "live handle" true (TimingWheel.mem wheel entry.Handle)
                check "value" entry.Id (TimingWheel.Alarm.value wheel entry.Handle)
                check "scheduled time" entry.At (raw (TimingWheel.Alarm.atTime wheel entry.Handle))
                check "alarm interval" (interval entry.At) (TimingWheel.Alarm.intervalNum wheel entry.Handle)

            TimingWheel.invariant ignore wheel

        for step in 1..250 do
            try
                let op = generate step
                history.Add op
                apply op
                verify ()
            with ex ->
                let trace =
                    history
                    |> Seq.mapi (fun i op -> sprintf "%d. %A" (i + 1) op)
                    |> String.concat "\n"

                let config =
                    $"Seed {seed}, levels %A{bits}, precision {precision}, start {start}, capacity {capacity}"

                raise (Exception ($"{config}, step {step}\n{ex.Message}\n{trace}", ex))

        coverage

    [<Test>]
    let ``mixed alarm operations agree with a list in insertion order`` () =
        let traces =
            [
                for bits in allSums 6 do
                    for precision in [ 0 ; 1 ; 3 ; 10 ; 30 ; 46 ; 57 ; 60 ; 62 ] do
                        for start in [ 0L ; 123456789L ; last - 500000L ; last - 20L ] do
                            yield bits, precision, start
            ]
            |> List.mapi (fun i (bits, precision, start) -> runTrace (i + 1) bits precision start)

        check "trace count" 1152 traces.Length

        // Count distinct traces so a single long-lived state cannot satisfy the threshold.
        for scenario in
            [
                SharedInterval
                RescheduledAmongPeers
                PartialDelivery
                StoppedBeforeTarget
                LastInterval
            ] do
            let count = traces |> List.filter (Set.contains scenario) |> List.length

            if count < 100 then
                failwithf "Insufficient coverage of %A (%d traces)" scenario count
