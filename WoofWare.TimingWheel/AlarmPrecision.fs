namespace WoofWare.TimingWheel

/// The log2 of a number of nanoseconds, used to specify the precision of a TimingWheel.
type AlarmPrecision = int

/// The log2 of a number of nanoseconds, used to specify the precision of a TimingWheel.
[<RequireQualifiedAccess>]
module AlarmPrecision =
    let private validate (t : AlarmPrecision) =
        if t < 0 || t >= NumKeyBits.maxValue then
            invalidArg "t" "expected an exponent between 0 and 62"

        t

    let internal numKeyBits (t : AlarmPrecision) : NumKeyBits = NumKeyBits.ofInt (validate t)

    let toSpan (t : AlarmPrecision) : TimeNs.Span =
        (1L <<< validate t) |> TimeNs.Span.ofInt64Ns

    let oneNanosecond : AlarmPrecision = 0
    let aboutOneMicrosecond : AlarmPrecision = 10
    let aboutOneMillisecond : AlarmPrecision = 20
    let aboutOneSecond : AlarmPrecision = 30
    let aboutOneDay : AlarmPrecision = 46

    let mul (t : AlarmPrecision) (pow2 : int) : AlarmPrecision =
        let t = validate t

        if pow2 < -t || pow2 > 62 - t then
            invalidArg "pow2" "resulting precision is out of range"

        t + pow2

    let div (t : AlarmPrecision) (pow2 : int) : AlarmPrecision =
        let t = validate t

        if pow2 > t || pow2 < t - 62 then
            invalidArg "pow2" "resulting precision is out of range"

        t - pow2

    let intervalNum (t : AlarmPrecision) (time : TimeNs) : int64 =
        TimeNs.toInt64NsSinceEpoch time >>> validate t

    /// The start of this signed interval. Raises OverflowException if the instant is unrepresentable.
    let intervalNumStart (p : AlarmPrecision) (intervalNum : int64) : TimeNs =
        Checked.(*) intervalNum (1L <<< validate p) |> TimeNs.ofInt64NsSinceEpoch

    let ofSpanFloorPow2Ns (span : TimeNs.Span) : AlarmPrecision =
        if span <= TimeNs.Span.zero then
            invalidArg "span" "expected positive span"

        span |> TimeNs.Span.toInt64Ns |> Int64.floorLog2
