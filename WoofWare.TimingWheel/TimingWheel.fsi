namespace WoofWare.TimingWheel

type TimingWheel<'a> =
    internal
        {
            Config : TimingWheelConfig
            Start : TimeNs
            MaxIntervalNum : IntervalNum
            mutable Now : TimeNs
            mutable NowIntervalNumStart : TimeNs
            mutable MaxAllowedAlarmTime : TimeNs
            PriorityQueue : PriorityQueue<'a>
        }

[<RequireQualifiedAccess>]
module TimingWheel =
    /// A handle belongs to one wheel and remains valid across rescheduling.
    /// Removing, firing or clearing the alarm permanently invalidates its handle.
    type Alarm = Elt

    [<RequireQualifiedAccess>]
    module Alarm =
        /// <summary>
        /// An alarm which is not in any timing wheel.
        /// </summary>
        val null' : Alarm

        /// <summary>
        /// Look up the alarm's scheduled time. Delivery can happen later.
        /// </summary>
        /// <exception cref="Exception">Throws if <c>not (TimingWheel.mem t alarm)</c>.</exception>
        val atTime<'a> : ExternalEltValue<'a> TimingWheel -> Alarm -> TimeNs

        /// <summary>
        /// Look up the interval containing the alarm's scheduled time.
        /// </summary>
        /// <exception cref="Exception">Throws if <c>not (TimingWheel.mem t alarm)</c>.</exception>
        val intervalNum<'a> : ExternalEltValue<'a> TimingWheel -> Alarm -> IntervalNum

        /// <summary>
        /// The value that will be supplied to the alarm-firing handler when this alarm is fired.
        /// </summary>
        /// <exception cref="Exception">Throws if <c>not (TimingWheel.mem t alarm)</c>.</exception>
        val value<'a> : ExternalEltValue<'a> TimingWheel -> Alarm -> 'a

    /// <summary>
    /// <c>create config start</c> creates a new timing wheel with current time <c>start</c>.
    /// </summary>
    /// <remarks>
    /// For a fixed <c>levelBits</c>, a smaller (i.e. more precise) <c>alarmPrecision</c> decreases the representable
    /// range of times/keys and increases the constant factor for <c>advanceClock</c>.
    /// </remarks>
    /// <param name="config"></param>
    /// <param name="start">current time of the wheel</param>
    /// <exception cref="InvalidArgumentException"><c>start &lt; TimeNs.epoch</c></exception>
    val create<'a> : config : TimingWheelConfig -> start : TimeNs -> 'a ExternalEltValue TimingWheel

    /// <summary>
    /// Accessor: the length of the equally-sized intervals this wheel divides time into.
    /// </summary>
    val alarmPrecision<'a> : TimingWheel<'a> -> TimeNs.Span

    /// <summary>
    /// Accessor: the timing wheel's current time.
    /// </summary>
    /// <remarks>
    /// You can schedule an alarm as early as the start of the interval containing this time.
    /// </remarks>
    val now<'a> : 'a TimingWheel -> TimeNs

    /// <summary>
    /// Accessor: the time that it was when the TimingWheel was first created.
    /// </summary>
    val start<'a> : 'a TimingWheel -> TimeNs

    /// <summary>
    /// Whether any alarms are currently waiting in this TimingWheel.
    /// </summary>
    /// <remarks>
    /// Alarms which were present but have fired are considered no longer present; so a timing wheel in which all
    /// alarms have fired is considered "empty".
    /// </remarks>
    val isEmpty<'a> : 'a TimingWheel -> bool

    /// <summary>
    /// Total number of (not-yet-fired) alarms stored in the TimingWheel.
    /// </summary>
    val length<'a> : 'a TimingWheel -> int

    /// <summary>
    /// Visit each pending alarm. Read-only iterations can nest or overlap.
    /// Mutating the wheel from a visitor raises <c>InvalidOperationException</c>.
    /// Synchronize all other concurrent access to the wheel, including queries outside a visitor.
    /// </summary>
    val iter<'a> : 'a ExternalEltValue TimingWheel -> (Alarm -> unit) -> unit

    /// <summary>
    /// The number of the interval that <c>time</c> is in.
    /// </summary>
    /// <remarks>
    /// Interval <c>0</c> is the interval that starts at <c>TimeNs.epoch</c>.
    /// </remarks>
    /// <exception cref="InvalidArgumentException">The input time is less than <c>TimeNs.epoch</c>.</exception>
    val intervalNum<'a> : 'a TimingWheel -> time : TimeNs -> IntervalNum

    /// <summary>
    /// The interval num containing the timing wheel's current time.
    /// </summary>
    /// <remarks>
    /// This is by definition <c>intervalNum t (now t)</c>.
    /// </remarks>
    val nowIntervalNum<'a> : 'a TimingWheel -> IntervalNum

    /// <summary>
    /// The start of the <c>intervalNum</c>'th interval in the wheel.
    /// That is, <c>intervalNum * alarmPrecision t</c> after the epoch.
    /// </summary>
    val intervalNumStart<'a> : 'a TimingWheel -> intervalNum : IntervalNum -> TimeNs

    /// <summary>
    /// The start of the half-open interval containing <c>time</c>.
    /// </summary>
    /// <remarks>
    /// This is by definition <c>intervalNumStart t (intervalNum t time)</c>.
    /// </remarks>
    val intervalStart<'a> : 'a TimingWheel -> time : TimeNs -> TimeNs

    /// <summary>
    /// Advances the clock to the given time, firing and removing all alarms scheduled strictly before
    /// the start of the interval containing that time.
    /// </summary>
    /// <remarks>
    /// If <c>toTime &lt;= now t</c>, this call does nothing.
    ///
    /// Alarms in the same interval fire in insertion order. Rescheduling moves an alarm
    /// to the end of its destination interval. Advancing beyond the current scheduling limit updates that limit.
    ///
    /// If callbacks throw, delivery continues and all due alarms are removed. Afterwards one
    /// exception is rethrown directly, or several are raised in delivery order in an
    /// <c>AggregateException</c>. Failed callbacks are never retried.
    ///
    /// Use only <c>Alarm</c> functions on this wheel from the callback. Mutating the wheel,
    /// iterating, checking its invariant or querying the minimum during delivery raises
    /// <c>InvalidOperationException</c>. Other observations of the wheel are unspecified.
    /// </remarks>
    val advanceClock<'a> : 'a ExternalEltValue TimingWheel -> toTime : TimeNs -> (Alarm -> unit) -> unit

    /// <summary>
    /// Advance towards <c>toTime</c>, stopping at the earliest scheduled alarm if it comes first.
    /// </summary>
    /// <remarks>
    /// The clock never moves backwards. If an alarm is already due, the clock stays at <c>now t</c>.
    /// This call leaves all alarms pending and does not invoke the handler.
    /// Call <c>firePastAlarms</c> to deliver due alarms before continuing.
    /// </remarks>
    val advanceClockStopAtNextAlarm<'a> : 'a ExternalEltValue TimingWheel -> toTime : TimeNs -> (Alarm -> unit) -> unit

    /// <summary>
    /// Fires and removes all alarms in the timing wheel with <c>Alarm.atTime t a &lt;= now t</c>, triggering the
    /// callback for each such alarm.
    /// </summary>
    /// <remarks>
    /// Keeps the clock fixed and delivers due alarms in insertion order, including alarms
    /// scheduled earlier in the current interval. Alarms scheduled later remain pending.
    ///
    /// If callbacks throw, delivery continues and all due alarms are removed. Afterwards one
    /// exception is rethrown directly, or several are raised in delivery order in an
    /// <c>AggregateException</c>. Failed callbacks are never retried.
    ///
    /// Use only <c>Alarm</c> functions on this wheel from the callback. Mutating the wheel,
    /// iterating, checking its invariant or querying the minimum during delivery raises
    /// <c>InvalidOperationException</c>. Other observations of the wheel are unspecified.
    /// </remarks>
    val firePastAlarms : 'a ExternalEltValue TimingWheel -> (Alarm -> unit) -> unit

    /// <summary>
    /// The greatest time that can be supplied to <c>add</c>.
    /// </summary>
    /// <remarks>
    /// This is not constant; its value increases as <c>now</c> increases.
    /// </remarks>
    val maxAllowedAlarmTime : 'a TimingWheel -> TimeNs

    /// <summary>
    /// The smallest interval num that can be supplied to <c>addAtIntervalNum</c>.
    /// </summary>
    /// <remarks>
    /// This is by definition <c>nowIntervalNum</c>.
    /// </remarks>
    val minAllowedAlarmIntervalNum : 'a TimingWheel -> IntervalNum

    /// <summary>
    /// The largest interval num that can be supplied to <c>addAtIntervalNum</c>.
    /// </summary>
    /// <remarks>
    /// This is by definition <c>intervalNum t (maxAllowedAlarmTime t)</c>.
    /// </remarks>
    val maxAllowedAlarmIntervalNum : 'a TimingWheel -> IntervalNum

    /// <summary>
    /// Adds a new value to the timing wheel, returning an <c>Alarm</c> scheduled for the specified time.
    /// </summary>
    /// <remarks>
    /// The returned <c>Alarm</c> can be supplied to <c>remove</c> to unregister the alarm.
    /// </remarks>
    /// <param name="atTime"></param>
    /// <exception cref="Exception">Throws if <c>intervalNum t atTime &lt; nowIntervalNum t</c> or <c>atTime > maxAllowedAlarmTime t</c>.</exception>
    val add<'a> : 'a ExternalEltValue TimingWheel -> atTime : TimeNs -> 'a -> Alarm

    /// <summary>
    /// Adds a new value to the timing wheel, returning an <c>Alarm</c> scheduled for the start of the specified
    /// interval.
    /// </summary>
    /// <remarks>
    /// The returned <c>Alarm</c> can be supplied to <c>remove</c> to unregister the alarm.
    /// </remarks>
    val addAtIntervalNum<'a> : 'a ExternalEltValue TimingWheel -> atTime : IntervalNum -> 'a -> Alarm

    /// <summary>
    /// True if the supplied alarm is present and not-yet-fired in the wheel.
    /// </summary>
    val mem<'a> : 'a TimingWheel -> Alarm -> bool

    /// <summary>
    /// Removes the specified alarm from the timing wheel, so it won't fire when the wheel reaches its time.
    /// </summary>
    /// <exception cref="Exception">Throws if <c>not (mem t alarm)</c>.</exception>
    val remove<'a> : 'a ExternalEltValue TimingWheel -> Alarm -> unit

    /// <summary>
    /// Changes the alarm's scheduled time and moves it to the end of its destination interval,
    /// even when the interval stays the same. Its handle remains valid.
    /// </summary>
    /// <exception cref="Exception">Raises if <c>not (mem t alarm)</c>, or if <c>atTime</c> is an invalid time for the wheel (in the sense of the <c>add</c> function).</exception>
    val reschedule<'a> : ExternalEltValue<'a> TimingWheel -> Alarm -> atTime : TimeNs -> unit

    /// <summary>
    /// Changes the alarm's scheduled time to the start of the given interval.
    /// </summary>
    /// <remarks>
    /// Equivalent to <c>reschedule t alarm (intervalNumStart t at)</c>.
    /// </remarks>
    val rescheduleAtIntervalNum<'a> : ExternalEltValue<'a> TimingWheel -> Alarm -> at : IntervalNum -> unit

    /// <summary>
    /// Removes all alarms from the wheel.
    /// </summary>
    val clear<'a> : 'a ExternalEltValue TimingWheel -> unit

    /// <summary>
    /// The smallest <c>Alarm.intervalNum</c> of all alarms in the wheel.
    /// </summary>
    val minAlarmIntervalNum<'a> : 'a ExternalEltValue TimingWheel -> IntervalNum voption

    /// <summary>
    /// The smallest <c>Alarm.intervalNum</c> of all alarms in the wheel.
    /// </summary>
    /// <exception cref="Exception">Raises if there are no alarms in the wheel.</exception>
    val minAlarmIntervalNumThrowing<'a> : 'a ExternalEltValue TimingWheel -> IntervalNum

    /// <summary>
    /// The latest scheduled time among all alarms in the earliest occupied interval.
    /// </summary>
    /// <remarks>
    /// Returns <c>ValueNone</c> for an empty wheel.
    /// </remarks>
    val maxAlarmTimeInMinInterval<'a> : 'a ExternalEltValue TimingWheel -> TimeNs voption

    /// <summary>
    /// The earliest scheduled time among all pending alarms.
    /// </summary>
    /// <remarks>
    /// Returns <c>ValueNone</c> for an empty wheel.
    /// </remarks>
    val minAlarmTimeInMinInterval<'a> : 'a ExternalEltValue TimingWheel -> TimeNs voption

    /// <summary>
    /// The latest scheduled time among all alarms in the earliest occupied interval.
    /// </summary>
    /// <remarks>
    /// This is <c>maxAlarmTimeInMinInterval</c>, but throws if there are no alarms in the wheel.
    /// </remarks>
    /// <exception cref="Exception">Throws if there are no alarms in the wheel.</exception>
    val maxAlarmTimeInMinIntervalThrowing<'a> : 'a ExternalEltValue TimingWheel -> TimeNs

    /// <summary>
    /// The earliest scheduled time among all pending alarms.
    /// </summary>
    /// <remarks>
    /// This is <c>minAlarmTimeInMinInterval</c>, but throws if there are no alarms in the wheel.
    /// </remarks>
    /// <exception cref="Exception">Throws if there are no alarms in the wheel.</exception>
    val minAlarmTimeInMinIntervalThrowing<'a> : 'a ExternalEltValue TimingWheel -> TimeNs

    /// <summary>
    /// The first interval boundary at which <c>advanceClock</c> would fire an alarm.
    /// Returns <c>ValueNone</c> if the wheel is empty or all alarms are in the last
    /// representable interval. Calling <c>firePastAlarms</c> can deliver alarms sooner.
    /// </summary>
    val nextAlarmFiresAt<'a> : 'a ExternalEltValue TimingWheel -> TimeNs voption

    /// <summary>
    /// The first interval boundary at which <c>advanceClock</c> would fire an alarm.
    /// </summary>
    /// <exception cref="Exception">The wheel is empty or all alarms are in the last interval.</exception>
    val nextAlarmFiresAtThrowing<'a> : 'a ExternalEltValue TimingWheel -> TimeNs

    /// <summary>
    /// For debug use: assert that the internal structure of this TimingWheel is consistent.
    /// </summary>
    val invariant<'a> : ('a -> unit) -> ExternalEltValue<'a> TimingWheel -> unit

    val internal maxTime : TimeNs
    val internal maxIntervalNum<'a> : TimingWheel<'a> -> IntervalNum
    val internal pool<'a> : TimingWheel<'a> -> Pool<'a>
    val internal intervalNumInternal : TimeNs -> AlarmPrecision -> IntervalNum
