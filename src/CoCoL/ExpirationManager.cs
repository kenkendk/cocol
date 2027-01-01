using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;

namespace CoCoL
{
	/// <summary>
	/// Expiration manager, keeps track of all channels with pending expirations
	/// </summary>
	public static class ExpirationManager
	{
		/// <summary>
		/// The maximum number of ticks we allow the events to be scheduled in advance of the desired expiry time.
		/// Setting this to zero gives more accurate channel timeouts in exchange for a few repeated calls
		/// </summary>
		public static readonly long ALLOWED_ADVANCE_EXPIRE_TICKS = TimeSpan.FromMilliseconds(1).Ticks;
		/// <summary>
		/// The minimum number of ticks we allow time to wait, this reduces repeated re-schedules
		/// if the Task.Delay() calls arrive in advance.
		/// This usually only has an effect when ALLOWED_ADVANCE_EXPIRE_TICKS is less than 10000.
		/// 
		/// If ALLOWED_ADVANCE_EXPIRE_TICKS and MIN_ALLOWED_WAIT are set to zero,
		/// expiration events have less extra delay, but occasionally cause extra CPU load
		/// </summary>
		public static readonly long MIN_ALLOWED_WAIT = TimeSpan.FromMilliseconds(1).Ticks;

		/// <summary>
		/// The implementation of an expiration manager, for easy replacement
		/// </summary>
		private static readonly ExpirationManagerImpl _ex = new ExpirationManagerImpl();

		/// <summary>
		/// The longest time a single timer is allowed to wait, longer waits are re-armed
		/// </summary>
		private static readonly long MAX_TIMER_WAIT = TimeSpan.FromDays(1).Ticks;

		/// <summary>
		/// Registers a method for callback
		/// </summary>
		/// <param name="expires">The time when the expiration occurs</param>
		/// <param name="callback">The method to call on expiration</param>
		public static void AddExpirationCallback(DateTime expires, Action callback)
		{
			if (callback == null)
				throw new ArgumentNullException(nameof(callback));

			_ex.AddExpirationCallbackImpl(Timeout.ToUtc(expires), callback);
		}

		/// <summary>
		/// Removes a callback that has not yet been invoked
		/// </summary>
		/// <param name="expires">The time the callback was registered for</param>
		/// <param name="callback">The callback to remove</param>
		/// <returns><c>true</c> if the callback was removed, <c>false</c> otherwise</returns>
		internal static bool RemoveExpirationCallback(DateTime expires, Action callback)
		{
			return _ex.RemoveExpirationCallbackImpl(Timeout.ToUtc(expires), callback);
		}

		/// <summary>
		/// Gets the number of distinct expiration times with pending callbacks
		/// </summary>
		internal static int PendingExpirationCount => _ex.PendingCount;

		/// <summary>
		/// Implementation of an expiration manager
		/// </summary>
		private class ExpirationManagerImpl : IDisposable
		{
			/// <summary>
			/// The lock that provides exclusive access to the lookup table
			/// </summary>
			private readonly object m_lock = new object();
			/// <summary>
			/// The UTC time at which the timer should trigger next
			/// </summary>
			private DateTime m_nextInvoke;
			/// <summary>
			/// The table of registered callbacks for timeouts, keyed by UTC time
			/// </summary>
			private readonly CoCoL.SortedList<DateTime, List<Action>> m_expiryTable = new CoCoL.SortedList<DateTime, List<Action>>();
			/// <summary>
			/// The token that controls the timer
			/// </summary>
			private CancellationTokenSource m_timerToken;
			/// <summary>
			/// The task that represents the running timer, or null if no timer is active
			/// </summary>
			private Task m_timerTask;

			/// <summary>
			/// Gets the number of distinct expiration times with pending callbacks
			/// </summary>
			public int PendingCount
			{
				get
				{
					lock (m_lock)
						return m_expiryTable.Count;
				}
			}

			/// <summary>
			/// Registers a method for callback
			/// </summary>
			/// <param name="expires">The UTC time when the expiration occurs</param>
			/// <param name="callback">The method to call on expiration</param>
			public void AddExpirationCallbackImpl(DateTime expires, Action callback)
			{
				List<Action> expired = null;

				lock (m_lock)
				{
					if (!m_expiryTable.TryGetValue(expires, out var prev))
					{
						prev = new List<Action>(1);
						m_expiryTable.Add(expires, prev);
					}
					prev.Add(callback);

					// If there is no timer, or the timer fires too late, set up a new one
					if (m_timerTask == null || expires < m_nextInvoke)
					{
						StopTimer();
						expired = CollectExpiredAndStartTimer();
					}
				}

				Dispatch(expired);
			}

			/// <summary>
			/// Removes a callback that has not yet been invoked
			/// </summary>
			/// <param name="expires">The UTC time the callback was registered for</param>
			/// <param name="callback">The callback to remove</param>
			/// <returns><c>true</c> if the callback was removed, <c>false</c> otherwise</returns>
			public bool RemoveExpirationCallbackImpl(DateTime expires, Action callback)
			{
				lock (m_lock)
				{
					if (!m_expiryTable.TryGetValue(expires, out var list))
						return false;

					if (!list.Remove(callback))
						return false;

					// The timer is left running, it will find nothing to do and re-arm itself
					if (list.Count == 0)
						m_expiryTable.Remove(expires);

					return true;
				}
			}

			/// <summary>
			/// Disposes all resources allocated
			/// </summary>
			public void Dispose()
			{
				lock (m_lock)
					StopTimer();
			}

			/// <summary>
			/// Stops the current timer, if any. Must be called while holding the lock.
			/// </summary>
			private void StopTimer()
			{
				if (m_timerToken != null)
				{
					m_timerToken.Cancel();
					m_timerToken.Dispose();
					m_timerToken = null;
				}

				m_timerTask = null;
			}

			/// <summary>
			/// Removes all expired entries from the table and starts a timer for the next entry.
			/// Must be called while holding the lock, and with no timer active.
			/// </summary>
			/// <returns>The callbacks that have expired, or null if there are none</returns>
			private List<Action> CollectExpiredAndStartTimer()
			{
				List<Action> expired = null;
				var now = DateTime.UtcNow;

				while (m_expiryTable.Count > 0)
				{
					var e = m_expiryTable.First;

					// If ALLOWED_ADVANCE_EXPIRE_TICKS == 0, there can be a few
					// extra timer invocations, as it is repeatedly rescheduled
					if ((e.Key - now).Ticks >= ALLOWED_ADVANCE_EXPIRE_TICKS)
					{
						m_nextInvoke = e.Key;

						var duration = Math.Min(MAX_TIMER_WAIT, Math.Max((e.Key - now).Ticks, Math.Max(1, MIN_ALLOWED_WAIT)));
						m_timerToken = new CancellationTokenSource();
						m_timerTask = Task.Delay(TimeSpan.FromTicks(duration), m_timerToken.Token);
						m_timerTask.ContinueWith(RunTimer, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
						break;
					}

					m_expiryTable.RemoveAt(0);
					if (expired == null)
						expired = e.Value;
					else
						expired.AddRange(e.Value);
				}

				return expired;
			}

			/// <summary>
			/// Callback method for handling a timer event
			/// </summary>
			/// <param name="task">The timer task that completed</param>
			private void RunTimer(Task task)
			{
				List<Action> expired;

				lock (m_lock)
				{
					// Avoid races with a timer that has been replaced
					if (m_timerTask != task)
						return;

					StopTimer();
					expired = CollectExpiredAndStartTimer();
				}

				Dispatch(expired);
			}

			/// <summary>
			/// Invokes the expired callbacks on the thread pool
			/// </summary>
			/// <param name="expired">The callbacks to invoke</param>
			private static void Dispatch(List<Action> expired)
			{
				if (expired == null)
					return;

				foreach (var x in expired)
				{
					try
					{
						ThreadPool.QueueItem(x);
					}
					catch
					{
						// The current execution scope is shut down or unusable,
						// but the timeout still needs to be delivered
						ThreadPool.DEFAULT_THREADPOOL.QueueItem(x);
					}
				}
			}
		}
	}
}
