namespace WoofWare.TimingWheel

// https://github.com/janestreet/core/blob/1a1290e5789200e2dd50a87a17774f4eb75e82c6/core/src/time_ns.ml#L34

/// The tag indicating that a number represents an absolute instant in time since some epoch.
[<Measure>]
type timeNs

/// An instant in time, expressed as nanoseconds since the epoch.
type TimeNs = int64<timeNs>

/// An instant in time, expressed as nanoseconds since the epoch.
[<RequireQualifiedAccess>]
module TimeNs =
    /// The tag indicating that a number represents a length of time.
    [<Measure>]
    type span

    /// A length of time, expressed as an integer number of nanoseconds.
    type Span = int64<span>

    /// A length of time, expressed as an integer number of nanoseconds.
    [<RequireQualifiedAccess>]
    module Span =
        /// The span of this many nanoseconds.
        let ofInt64Ns (i : int64) : Span = i * 1L<span>
        /// The number of nanoseconds contained by this length of time.
        let toInt64Ns (s : Span) : int64 = s / 1L<span>
        /// A span of no time at all.
        let zero : Span = 0L<span>

        let private roundedProduct (parameter : string) (nanos : int64) (factor : float) : Span =
            if not (System.Double.IsFinite factor) then
                invalidArg parameter "expected a finite number"

            if nanos = 0L || factor = 0.0 then
                zero
            elif abs factor <= float (1L <<< 53) && System.Math.Truncate factor = factor then
                Checked.(*) nanos (int64 factor) |> ofInt64Ns
            else
                // Write the exact double as a signed 53-bit integer times a power of two.
                // Converting nanos to double first can change the tick even for a factor of 1.
                let exponent = System.Math.ILogB factor - 52
                let significand = System.Math.ScaleB (factor, -exponent) |> int64<float>
                let product = bigint nanos * bigint significand

                let rounded =
                    if exponent >= 0 then
                        product <<< exponent
                    else
                        let divisor = 1I <<< -exponent
                        let whole, remainder = bigint.DivRem (product, divisor)
                        let twice = 2I * abs remainder

                        if twice > divisor || (twice = divisor && not whole.IsEven) then
                            whole + bigint product.Sign
                        else
                            whole

                int64<bigint> rounded |> ofInt64Ns

        /// Multiply by a finite factor, rounding to the nearest nanosecond (ties to even).
        /// Raises OverflowException if the rounded result is unrepresentable.
        let scale (s : Span) (f : float) : Span = roundedProduct "f" (toInt64Ns s) f

        /// Multiplicatively scale the span by this multiplicand.
        let scaleInt64 (s : Span) (i : int64) : Span = s * i

        /// Multiplicatively scale the span by this multiplicand.
        let scaleInt (s : Span) (i : int) : Span = scaleInt64 s (int64<int> i)

        /// One nanosecond.
        [<Literal>]
        let nanosecond : Span = 1L<span>

        /// One microsecond.
        [<Literal>]
        let microsecond : Span = 1000L * nanosecond

        /// One millisecond.
        [<Literal>]
        let millisecond : Span = 1000L * microsecond

        /// One second.
        [<Literal>]
        let second : Span = 1000L * millisecond

        /// One minute (60s).
        [<Literal>]
        let minute : Span = 60L * second

        /// One hour (60min).
        [<Literal>]
        let hour : Span = 60L * minute

        /// One day (24hr).
        [<Literal>]
        let day : Span = 24L * hour

        /// The largest length of time this type can represent.
        [<Literal>]
        let maxValueRepresentable : Span = System.Int64.MaxValue * 1L<span>

        [<Literal>]
        let maxValueFor1usRounding : Span = 135L * 135L * day

        [<Literal>]
        let minValueFor1usRounding : Span = -maxValueFor1usRounding

        /// Convert finite seconds to the nearest nanosecond (ties to even).
        /// Raises OverflowException if the rounded result is unrepresentable.
        let ofSec (secs : float) : Span =
            roundedProduct "secs" (toInt64Ns second) secs

        let isPositive (s : Span) : bool = s > 0L<span>

        let div (a : Span) (b : Span) : int64 = a / b

        /// Display whole .NET ticks, truncating any sub-tick remainder towards zero.
        let display (t : Span) : string =
            // Divide before taking the magnitude so Int64.MinValue is representable.
            let ticks = toInt64Ns t / 100L
            let ts = System.TimeSpan (abs ticks)
            let sign = if ticks < 0L then "-" else ""
            let nanos = ts.Ticks % System.TimeSpan.TicksPerSecond * 100L
            let seconds = $"%02d{ts.Seconds}s.%09d{nanos}"

            let minutes =
                if ts.TotalMinutes >= 1.0 then
                    $"%02d{ts.Minutes}m%s{seconds}"
                else
                    seconds

            let hours =
                if ts.TotalHours >= 1.0 then
                    $"%02d{ts.Hours}h%s{minutes}"
                else
                    minutes

            if ts.Days > 0 then
                $"%s{sign}%02d{ts.Days}d%s{hours}"
            else
                sign + hours

    [<Literal>]
    let maxValueFor1usRounding : TimeNs =
        Span.maxValueFor1usRounding * 1L<timeNs / span>

    [<Literal>]
    let minValueFor1usRounding : TimeNs =
        Span.minValueFor1usRounding * 1L<timeNs / span>

    /// Interpret this instant as a length of time since the epoch.
    let toSpanSinceEpoch (t : TimeNs) : Span = t * 1L<span / timeNs>
    /// Construct an instant from a length of time since the epoch.
    let ofSpanSinceEpoch (t : Span) : TimeNs = t * 1L<timeNs / span>
    /// How many nanoseconds passed since the epoch before this instant was reached.
    let toInt64NsSinceEpoch (t : TimeNs) = toSpanSinceEpoch t |> Span.toInt64Ns
    /// Construct an instant from a number of nanoseconds that passed since the epoch.
    let ofInt64NsSinceEpoch (i : int64) : TimeNs = ofSpanSinceEpoch (Span.ofInt64Ns i)

    /// The most futuristic instant representable.
    let maxValueRepresentable = ofSpanSinceEpoch Span.maxValueRepresentable

    /// The epoch; conventionally this is the Unix epoch, but this library doesn't actually know about a correspondence
    /// with real time.
    let epoch : TimeNs = Span.zero * 1L<timeNs / span>

    /// Overflows silently.
    let add (t : TimeNs) (s : Span) : TimeNs = t + (s * 1L<timeNs / span>)
    let sub (t : TimeNs) (s : Span) : TimeNs = t - (s * 1L<timeNs / span>)

    let diff (t : TimeNs) (t2 : TimeNs) : Span =
        toInt64NsSinceEpoch t - toInt64NsSinceEpoch t2 |> Span.ofInt64Ns

    let maxValue : TimeNs = System.Int64.MaxValue * 1L<timeNs>

    let private nextMultipleInternal (name : string) (canEqualAfter : bool) base_ after interval =
        if interval <= Span.zero then
            failwith $"%s{name} got nonpositive interval"

        if after < base_ then
            base_
        else
            // The nonnegative distance can require all 64 bits. Unsigned subtraction
            // modulo 2^64 gives the exact distance even across the epoch.
            let distance =
                uint64 (toInt64NsSinceEpoch after) - uint64 (toInt64NsSinceEpoch base_)

            let remainder =
                distance % uint64 (Span.toInt64Ns interval) |> int64 |> Span.ofInt64Ns

            if canEqualAfter && remainder = Span.zero then
                after
            else
                Checked.(+) after (ofSpanSinceEpoch (interval - remainder))

    /// Find the first nonnegative multiple of the interval from the base that lies
    /// after the threshold. Raises OverflowException if the result is unrepresentable.
    /// Default `canEqualAfter` is `false`.
    let nextMultiple (canEqualAfter : bool option) (base_ : TimeNs) (after : TimeNs) (interval : Span) : TimeNs =
        let canEqualAfter = defaultArg canEqualAfter false
        nextMultipleInternal "nextMultiple" canEqualAfter base_ after interval

    /// Display this instant relative to the Unix epoch, rounded to the nearest .NET tick (100 ns).
    /// Midpoints round to the even tick.
    let display (t : TimeNs) : string =
        let nanos = toInt64NsSinceEpoch t
        let ticks = nanos / 100L
        let remainder = abs (nanos % 100L)

        let rounded =
            if remainder > 50L || (remainder = 50L && ticks % 2L <> 0L) then
                ticks + int64 (sign nanos)
            else
                ticks

        System.DateTime.UnixEpoch.AddTicks(rounded).ToString "O"
