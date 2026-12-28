using System;
using System.Diagnostics;
using System.Threading;

namespace OfficeLib
{
	/// <summary>How a group of PowerPoint calls is limited (fix-ppt-show-call-timeout P2).</summary>
	public enum PowerPointCallWeight
	{
		/// <summary>Slide movement, counts, state lookups, window moves: no probe, given up after LightStallMs without a completed call.</summary>
		Light,
		/// <summary>Opening files, starting PowerPoint, running a slide show, exporting slide images: probe first, then HeavyStallMs.</summary>
		Heavy
	}

	/// <summary>
	/// The one gate every group of PowerPoint calls made on the UI thread passes (fix-ppt-show-call-timeout P1-P3).
	/// The wrapper's public methods enter it; a caller that makes several calls as one piece of work (the pre-load,
	/// an item run) enters it around them, and the calls inside then belong to that group (a nested Enter returns a
	/// scope that does nothing, or null once the group was given up). The show-end and app-exit groups of
	/// fix-ppt-show-end-timeout begin their PowerPointCallLimit themselves; calls inside them are nested here and
	/// keep that behaviour.
	///
	/// - UI thread only: the gate works on an STA thread (the UI thread, the only STA thread that calls PowerPoint).
	///   On any other thread (the start-up Init on a worker thread) Enter is a pass-through: no probe, no limit, no
	///   state change, as before this gate. So the gate's static state is read and written by the UI thread only.
	/// - Light group: no probe; PowerPointCallLimit with LightStallMs without a completed call.
	/// - Heavy group: ProbePowerPoint (HeavyProbeMs) first, unless a group completed or a probe answered within
	///   RecentAnswerMs; then HeavyStallMs. When the probe finds no PowerPoint process, the call starts PowerPoint:
	///   StartStallMs. The whole-group cap (HeavyCapMs) is long enough not to be a factor: heavy groups are limited
	///   by the stall time.
	/// - Short read (a light group with a cap of its own: the timer's read of the live slide). A PowerPoint that plays a
	///   video or a transition serves each call, but slowly: such a read cannot finish in its cap. It is stopped, and
	///   PowerPoint is "Busy", not "not responding": short reads rest for ReprobeIntervalMs, commands run. That needs the
	///   proof that PowerPoint serves calls: the first calls of the same read were answered (Served) (a136). A read given up
	///   before that is "Busy" the first time, as a healthy PowerPoint can be late once, and "not responding" the second
	///   time in a row, also when PowerPoint's window answers then: a window can answer while no call is served. In a
	///   row: no group completed in between. An answer of the window alone does not end the row, nor does it after "not
	///   responding": the next read without an answer is then "not responding" at once. Until a group completes, a
	///   heavy group is always probed (a139).
	/// - Every other group that is given up, or a failed probe, puts PowerPoint in the "not responding" state (also set from
	///   the show-end package, NoteNotResponding). While it is set, a group asks again (ReprobeMs) at most every
	///   ReprobeIntervalMs and is skipped at once otherwise (Enter returns null: the caller returns its existing
	///   "could not reach PowerPoint" result). An answer clears the state: the presentations a given-up group left
	///   open are closed first (PowerPoint.CloseLeftOpenPresentations), then the proxies kept unreleased are
	///   released. Every change raises StateChanged.
	/// </summary>
	public sealed class PowerPointGate : IDisposable
	{
		public const int LightStallMs = 5000;
		public const int LightCapMs = 30000;
		public const int HeavyProbeMs = 2000;
		public const int HeavyStallMs = 30000;
		public const int HeavyCapMs = 30 * 60 * 1000;
		public const int StartStallMs = 60000;
		public const int ReprobeMs = 300;
		public const int ReprobeIntervalMs = 2000;
		// A heavy group within this time of the last answer is not probed first.
		public const int RecentAnswerMs = 1000;
		// A group that takes longer than this is logged (Trace) with its time, also when it completed.
		public const int SlowGroupLogMs = 2000;

		private static readonly PowerPointGate Nested = new PowerPointGate(null, null, PowerPointCallWeight.Light);
		private static readonly Stopwatch Clock = Stopwatch.StartNew();
		// Replaced by the tests only.
		internal static Func<long> Now = () => Clock.ElapsedMilliseconds;
		internal static Func<int, (PowerPoint.PowerPointAnswer Answer, string Detail)> Ask =
			timeoutMs => (PowerPoint.ProbePowerPoint(timeoutMs, out string detail), detail);
		private static long lastProbeMs = long.MinValue / 2;
		// When a group last completed without being given up, or a probe last answered.
		private static long lastAnswerMs = long.MinValue / 2;
		// When a short read was last stopped by a PowerPoint that serves calls, or was the first in a row without an answer.
		private static long busySinceMs = long.MinValue / 2;
		// The last short read had no answer, or PowerPoint was "not responding", and no group has completed since.
		private static bool unanswered;
		// Called by the tests only: the times above were read from their clock and mean nothing on the real one.
		internal static void ForgetTimes()
		{
			busySinceMs = lastAnswerMs = lastProbeMs = long.MinValue / 2;
			unanswered = false;
		}

		/// <summary>True while PowerPoint is believed not to answer (see the class remarks).</summary>
		public static bool NotResponding { get; private set; }

		/// <summary>
		/// True for ReprobeIntervalMs after a short read was stopped by a PowerPoint that serves calls, but slowly (it plays
		/// a video or a transition), or after a first one had no answer (a139). The timers ask it nothing then; the
		/// operator's commands still run (a136).
		/// </summary>
		public static bool Busy => Now() - busySinceMs < ReprobeIntervalMs;

		/// <summary>The state changed: (notResponding, reason). Raised on the UI thread.</summary>
		public static event Action<bool, string> StateChanged;

		/// <summary>Log lines of the gate (skips, slow groups).</summary>
		public static event Action<string> Trace;

		private readonly PowerPointCallLimit limit;
		private readonly string what;
		private readonly PowerPointCallWeight weight;
		private readonly int capMs;
		private bool served;
		private bool tooSlow;

		private PowerPointGate(PowerPointCallLimit limit, string what, PowerPointCallWeight weight, int capMs = 0)
		{
			this.capMs = capMs;
			this.limit = limit;
			this.what = what;
			this.weight = weight;
		}

		private static bool OnUiThread => Thread.CurrentThread.GetApartmentState() == ApartmentState.STA;

		/// <summary>
		/// Enters the gate for a group of calls. Returns null when the group must not run (PowerPoint is not
		/// responding, or the group this call belongs to was given up): the caller then makes no PowerPoint call and
		/// returns its "could not reach PowerPoint" result. Dispose the returned scope when the group ends.
		/// capMs: the most the whole group may take (0: the weight's default). A light group with it is a
		/// short read: it makes a call or two first and reports them with Served.
		/// </summary>
		public static PowerPointGate Enter(PowerPointCallWeight weight, string what, int capMs = 0)
		{
			if (!OnUiThread)
			{
				return Nested;
			}
			PowerPointCallLimit current = PowerPointCallLimit.Current;
			if (current != null)
			{
				return current.Abandoned ? null : Nested;
			}
			bool shortRead = capMs > 0 && weight == PowerPointCallWeight.Light;
			if (shortRead && Busy)
			{
				return null;
			}
			if (NotResponding)
			{
				if (Now() - lastProbeMs < ReprobeIntervalMs)
				{
					OnTrace("PowerPoint gate: '" + what + "' skipped (PowerPoint is not responding)");
					return null;
				}
				(PowerPoint.PowerPointAnswer again, string againDetail) = Ask(ReprobeMs);
				lastProbeMs = Now();
				if (again == PowerPoint.PowerPointAnswer.NotResponding || again == PowerPoint.PowerPointAnswer.NoWindow)
				{
					// Not answered, or not known (NoWindow): nothing is released or closed on that.
					OnTrace("PowerPoint gate: '" + what + "' skipped (asked again: " + againDetail + ")");
					return null;
				}
				if (!Recover("PowerPoint answers again (" + againDetail + ")"))
				{
					OnTrace("PowerPoint gate: '" + what + "' skipped (PowerPoint stopped answering again)");
					return null;
				}
			}
			int stallMs;
			if (weight == PowerPointCallWeight.Heavy)
			{
				if (!unanswered && Now() - lastAnswerMs < RecentAnswerMs)
				{
					// A group completed (or a probe answered) a moment ago: not asked again; the stall limit applies.
					stallMs = HeavyStallMs;
				}
				else
				{
					(PowerPoint.PowerPointAnswer answer, string detail) = Ask(HeavyProbeMs);
					lastProbeMs = Now();
					if (answer == PowerPoint.PowerPointAnswer.NotResponding)
					{
						SetState(true, "'" + what + "' not started: PowerPoint did not answer (" + detail + ")");
						return null;
					}
					// No PowerPoint process: the group starts PowerPoint, which can take long.
					stallMs = answer == PowerPoint.PowerPointAnswer.NotRunning ? StartStallMs : HeavyStallMs;
					if (answer == PowerPoint.PowerPointAnswer.Answers)
					{
						lastAnswerMs = lastProbeMs;
					}
				}
			}
			else
			{
				stallMs = LightStallMs;
			}
			int cap = capMs > 0 ? capMs : Math.Max(stallMs, weight == PowerPointCallWeight.Heavy ? HeavyCapMs : LightCapMs);
			PowerPointCallLimit begun = PowerPointCallLimit.Begin(Math.Min(stallMs, cap), cap);
			return begun == null ? Nested : new PowerPointGate(begun, what, weight, capMs);
		}

		/// <summary>
		/// The first calls of a short read were answered: PowerPoint serves calls. False when they took so long that
		/// callsLeft more of them cannot end within the cap: the caller stops there, and PowerPoint is Busy.
		/// </summary>
		public bool Served(int calls, int callsLeft)
		{
			if (limit == null)
			{
				return true;
			}
			served = true;
			tooSlow = limit.ElapsedMilliseconds * (calls + callsLeft) >= capMs * calls;
			return !tooSlow;
		}

		/// <summary>
		/// The show-end package (fix-ppt-show-end-timeout) found PowerPoint not answering or gave its calls up: the
		/// state is set as if a group had been given up, so the next group is skipped by the ReprobeIntervalMs rule
		/// instead of probing again at once. UI thread only.
		/// </summary>
		public static void NoteNotResponding(string reason)
		{
			if (!OnUiThread)
			{
				return;
			}
			lastProbeMs = Now();
			SetState(true, reason);
		}

		/// <summary>The next group asks PowerPoint, however short ago it did not answer. UI thread only.</summary>
		public static void AskAtOnce()
		{
			if (OnUiThread)
			{
				lastProbeMs = long.MinValue / 2;
			}
		}

		public void Dispose()
		{
			if (limit == null)
			{
				return;
			}
			bool abandoned = limit.Abandoned;
			long elapsed = limit.ElapsedMilliseconds;
			long sinceProgress = limit.SinceProgressMilliseconds;
			limit.Dispose();
			if (abandoned)
			{
				if (served && Ask(ReprobeMs).Answer == PowerPoint.PowerPointAnswer.Answers && Recover(""))
				{
					busySinceMs = Now();
					unanswered = false;
					return;
				}
				if (!served && capMs > 0 && weight == PowerPointCallWeight.Light && !unanswered)
				{
					unanswered = true;
					busySinceMs = Now();
					OnTrace("PowerPoint gate: '" + what + "' had no answer in " + elapsed + " ms (not responding if the next one has none)");
					return;
				}
				lastProbeMs = Now();
				SetState(true, "'" + what + "' given up after " + elapsed + " ms (" + sinceProgress + " ms after the last completed call)");
				return;
			}
			lastAnswerMs = Now();
			unanswered = false;
			if (tooSlow)
			{
				busySinceMs = lastAnswerMs;
			}
			if (elapsed >= SlowGroupLogMs)
			{
				OnTrace("PowerPoint gate: '" + what + "' (" + weight + ") took " + elapsed + " ms");
			}
		}

		/// <summary>
		/// PowerPoint answered again: closes the presentations given-up groups left open (one light group), releases
		/// the proxies kept unreleased, and clears the state. Returns false (state kept) when the closing was given
		/// up: PowerPoint stopped answering again.
		/// </summary>
		private static bool Recover(string reason)
		{
			bool closed;
			using (PowerPointCallLimit group = PowerPointCallLimit.Begin(LightStallMs, LightCapMs))
			{
				int count = PowerPoint.CloseLeftOpenPresentations();
				closed = group == null || !group.Abandoned;
				if (count > 0)
				{
					OnTrace("PowerPoint gate: " + count + " presentation(s) left open by given-up groups were closed");
				}
			}
			lastProbeMs = Now();
			if (!closed)
			{
				return false;
			}
			lastAnswerMs = lastProbeMs;
			PowerPoint.ReleaseHeldProxies();
			SetState(false, reason);
			return true;
		}

		private static void SetState(bool notResponding, string reason)
		{
			unanswered |= notResponding;
			if (NotResponding == notResponding)
			{
				return;
			}
			NotResponding = notResponding;
			try
			{
				StateChanged?.Invoke(notResponding, reason);
			}
			catch (Exception ex)
			{
				Console.WriteLine($"PowerPointGate: state change handler failed: {ex.Message}");
			}
		}

		private static void OnTrace(string text)
		{
			try
			{
				Trace?.Invoke(text);
			}
			catch
			{
			}
		}
	}
}
