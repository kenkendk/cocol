using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace CoCoL
{
    /// <summary>
    /// A cancel-able two-phase offer
    /// </summary>
    public class CancellationOffer : ICancelAbleOffer
    {
        /// <summary>
        /// A task that is completed
        /// </summary>
        private static readonly Task NO_OP = Task.FromResult(true);

        /// <summary>
        /// The cancellation token
        /// </summary>
        public CancellationToken CancelToken { get; private set; }

        /// <summary>
        /// Initializes a new instance of the <see cref="T:CoCoL.TimeoutOffer"/> class.
        /// </summary>
        /// <param name="cancelToken">The cancellation token</param>
        public CancellationOffer(CancellationToken cancelToken)
        {
            CancelToken = cancelToken;
        }

        /// <inheritdoc />
        public Task CommitAsync(object caller)
        {
            return NO_OP;
        }

        /// <inheritdoc />
        public Task<bool> OfferAsync(object caller)
        {
            return Task.FromResult(!CancelToken.IsCancellationRequested);
        }

        /// <inheritdoc />
        public Task WithdrawAsync(object caller)
        {
            return NO_OP;
        }
    }

    /// <summary>
    /// A two-phase offer that expires
    /// </summary>
    public class TimeoutOffer : IExpiringOffer, ICancelAbleOffer
    {
        /// <summary>
        /// A task that is completed
        /// </summary>
        private static readonly Task NO_OP = Task.FromResult(true);

        /// <summary>
        /// The time the offer expires
        /// </summary>
        public DateTime Expires { get; private set; }

        /// <summary>
        /// The time the offer expires in UTC, which is what the offer is evaluated against
        /// </summary>
        internal DateTime ExpiresUtc { get; private set; }

        /// <summary>
        /// The cancellation token
        /// </summary>
        public CancellationToken CancelToken { get; private set; }

        /// <summary>
        /// Flag to track if the probe phase is complete.
        /// </summary>
        private volatile bool m_probeComplete = false;

        /// <summary>
        /// Initializes a new instance of the <see cref="T:CoCoL.TimeoutOffer"/> class.
        /// </summary>
        /// <param name="expires">The time when the offer expires.</param>
        public TimeoutOffer(TimeSpan expires)
            : this(expires, default(CancellationToken))
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="T:CoCoL.TimeoutOffer"/> class.
        /// </summary>
        /// <param name="expires">The time when the offer expires.</param>
        /// <param name="cancelToken">The cancellation token</param>
        public TimeoutOffer(TimeSpan expires, CancellationToken cancelToken)
        {
            CancelToken = cancelToken;

            // The deadline is computed in UTC, so it is not affected by daylight saving changes
            ExpiresUtc = Timeout.GetUtcExpiration(expires);
            Expires = ExpiresUtc.Ticks == 0 ? Timeout.InfiniteDateTime : ExpiresUtc.ToLocalTime();
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="T:CoCoL.TimeoutOffer"/> class.
        /// </summary>
        /// <param name="expires">The time when the offer expires.</param>
        public TimeoutOffer(DateTime expires)
            : this(expires, default(CancellationToken))
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="T:CoCoL.TimeoutOffer"/> class.
        /// </summary>
        /// <param name="expires">The time when the offer expires.</param>
        /// <param name="cancelToken">The cancellation token</param>
        public TimeoutOffer(DateTime expires, CancellationToken cancelToken)
        {
            CancelToken = cancelToken;
            Expires = expires;
            ExpiresUtc = Timeout.ToUtc(expires);
        }


        /// <inheritdoc />
        public Task CommitAsync(object caller)
        {
            return NO_OP;
        }

        /// <inheritdoc />
        public Task<bool> OfferAsync(object caller)
        {
            return Task.FromResult(!CancelToken.IsCancellationRequested && !IsExpired);
        }

        /// <inheritdoc />
        public Task WithdrawAsync(object caller)
        {
            return NO_OP;
        }

        /// <inheritdoc />
        public void ProbeComplete()
        {
            m_probeComplete = true;
        }

        /// <inheritdoc />
        public bool IsExpired => m_probeComplete && ExpiresUtc.Ticks != 0 && DateTime.UtcNow > ExpiresUtc;

    }

    /// <summary>
    /// A helper for ensuring we only offer to a single recipient
    /// </summary>
    public class SingleOffer<T> : ICancelAbleOffer
	{
		/// <summary>
		/// Workaround to use System.Thread.Interlocked.Increment,
		/// which does not work on booleans
		/// </summary>
		private const int TRUE = 1;

		/// <summary>
		/// A completed task
		/// </summary>
		private static readonly Task s_done = Task.FromResult(true);
		/// <summary>
		/// A completed task signalling an accepted offer
		/// </summary>
		private static readonly Task<bool> s_accept = Task.FromResult(true);
		/// <summary>
		/// A completed task signalling a declined offer
		/// </summary>
		private static readonly Task<bool> s_decline = Task.FromResult(false);

		/// <summary>
		/// True if this item is already taken, false otherwise
		/// </summary>
		private volatile bool m_taken = false;
		/// <summary>
		/// The lock for providing exclusive access
		/// </summary>
		private readonly object m_lock = new object();
		/// <summary>
		/// An optional callback for reporting if the offer was taken
		/// </summary>
		private Action<object> m_commitCallback = null;
		/// <summary>
		/// The completion source to signal on completio
		/// </summary>
		private readonly TaskCompletionSource<T> m_tcs;
        /// <summary>
        /// The time the offer expires, in UTC
        /// </summary>
        private readonly DateTime m_expires;
		/// <summary>
		/// A value indicating if the request is the first to set the TaskCompletionSource
		/// </summary>
		private int m_isFirst = TRUE;
		/// <summary>
		/// Keeping track of the lock state
		/// </summary>
		private bool m_isLocked = false;
		/// <summary>
		/// The offer caller instance
		/// </summary>
		private object m_offerCaller = null;
		/// <summary>
		/// A failure that was reported while an offer was outstanding,
		/// and which is delivered if that offer ends up being withdrawn
		/// </summary>
		private Action m_pendingFailure = null;
		/// <summary>
		/// The callback registered with the expiration manager, if any
		/// </summary>
		private Action m_expirationCallback = null;
        /// <summary>
        /// The cancellation token
        /// </summary>
        public CancellationToken CancelToken { get; private set; }
		/// <summary>
		/// The list of offers
		/// </summary>
		private readonly Queue<KeyValuePair<TaskCompletionSource<bool>, object>> m_offers = new Queue<KeyValuePair<TaskCompletionSource<bool>, object>>();

		/// <summary>
		/// Creates a new SingleOffer instance with no expiration date
		/// </summary>
		public SingleOffer()
			: this(null, Timeout.InfiniteDateTime)
		{
		}

		/// <summary>
		/// Creates a new SingleOffer instance
		/// </summary>
		/// <param name="tcs">The task completion source</param>
		/// <param name="timeout">The timeout value</param>
        /// <param name="cancelToken">The cancellation token</param>
        public SingleOffer(TaskCompletionSource<T> tcs, DateTime timeout, CancellationToken cancelToken = default(CancellationToken)) 
		{
			m_tcs = tcs;
			m_expires = Timeout.ToUtc(timeout);
            CancelToken = cancelToken;
		}

		/// <summary>
		/// Register a callback method, which is invoked if the two-phase sequence is committed
		/// </summary>
		/// <param name="cb">The callback method.</param>
		public void SetCommitCallback(Action<object> cb) 
		{
			m_commitCallback = cb;
		}

		/// <summary>
		/// Gets a value indicating whether this instance is taken.
		/// </summary>
		/// <value><c>true</c> if this instance is taken; otherwise, <c>false</c>.</value>
		public bool IsTaken { get { return m_taken; } }

		/// <summary>
		/// Starts the two-phase sequence
		/// </summary>
		/// <param name="caller">The offer initiator.</param>
		/// <returns>The awaitable result.</returns>
		public Task<bool> OfferAsync(object caller)
		{
			if (m_taken || m_isFirst != TRUE)
				return s_decline;

            lock (m_lock)
            {
                // Re-check under the lock, as a timeout or failure may have claimed the offer
                if (m_taken || m_isFirst != TRUE || m_pendingFailure != null || CancelToken.IsCancellationRequested)
                    return s_decline;

                if (m_isLocked)
                {
                    if (caller == m_offerCaller)
                        throw new InvalidOperationException("Cannot issue multiple operations on the same channel");

                    var tcs = new TaskCompletionSource<bool>();
                    m_offers.Enqueue(new KeyValuePair<TaskCompletionSource<bool>, object>(tcs, caller));
                    return tcs.Task;
                }
                else
                {
                    System.Diagnostics.Debug.Assert(m_offers.Count == 0, "Two-Phase instance was unlocked but with pending offers?");

                    m_isLocked = true;
                    m_offerCaller = caller;
                    return s_accept;
                }
            }
		}

		/// <summary>
		/// Declines all offers that are waiting for the current offer to complete.
		/// Must be called while holding the lock.
		/// </summary>
		private void DeclineQueuedOffers()
		{
			while (m_offers.Count > 0)
			{
				var offer = m_offers.Dequeue();
				ThreadPool.QueueItem(() => offer.Key.TrySetResult(false));
			}
		}

		/// <summary>
		/// Commits the two-phase sequence
		/// </summary>
		/// <param name="caller">The offer initiator.</param>
		public Task CommitAsync(object caller)
		{
			System.Diagnostics.Debug.Assert(m_taken == false, "Item was taken before commit");

			m_taken = true;

			try
			{
				if (m_commitCallback != null)
					m_commitCallback(caller);
			}
			finally
			{
				// Even if the callback fails, the offer must be released,
				// otherwise other channels wait forever on this offer
				lock (m_lock)
				{
					m_isLocked = false;
					m_offerCaller = null;

					// The commit wins over any timeout or failure that arrived during the offer
					m_pendingFailure = null;
					DeclineQueuedOffers();

					// The timeout is no longer needed, so avoid keeping this instance alive until it expires
					if (m_expirationCallback != null)
					{
						ExpirationManager.RemoveExpirationCallback(m_expires, m_expirationCallback);
						m_expirationCallback = null;
					}
				}
			}

			return s_done;
		}

		/// <summary>
		/// Cancels the two-phase sequence
		/// </summary>
		/// <param name="caller">The offer initiator.</param>
		public Task WithdrawAsync(object caller)
		{
			System.Diagnostics.Debug.Assert(m_taken == false, "Item was taken before withdraw");

			Action failure = null;

			lock (m_lock)
			{
				if (m_pendingFailure != null)
				{
					// A timeout or failure arrived while the offer was outstanding,
					// now that the offer did not succeed, the failure is the result
					if (AtomicIsFirst())
						failure = m_pendingFailure;

					m_pendingFailure = null;
					m_isLocked = false;
					m_offerCaller = null;
					DeclineQueuedOffers();
				}
				else if (m_offers.Count > 0)
				{
					var offer = m_offers.Dequeue();
					m_offerCaller = offer.Value;

					ThreadPool.QueueItem(() => offer.Key.TrySetResult(true));
				}
				else
				{
					m_isLocked = false;
					m_offerCaller = null;
				}
			}

			if (failure != null)
				failure();

			return s_done;
		}

		/// <summary>
		/// Gets a value indicating if this call is the first to set the TaskCompletionSource,
		/// and atomically updates the flag to return false to all subsequent callers
		/// </summary>
		/// <returns><c>true</c>, if the call is the first, <c>false</c> otherwise.</returns>
		public bool AtomicIsFirst()
		{
			return System.Threading.Interlocked.Exchange(ref m_isFirst, 0) == TRUE;
		}

		/// <summary>
		/// Attempts to complete the request with a failure, such as a timeout.
		/// If the offer is already committed the failure is ignored, as the committed
		/// operation has consumed or delivered a value, and must be the result.
		/// If an offer is outstanding, the failure is delivered only if that offer is withdrawn.
		/// </summary>
		/// <param name="setFailure">The method that signals the failure.</param>
		internal void TryFail(Action setFailure)
		{
			lock (m_lock)
			{
				if (m_taken)
					return;

				if (m_isLocked)
				{
					// The outcome depends on the outstanding offer
					if (m_pendingFailure == null)
						m_pendingFailure = setFailure;
					return;
				}

				if (!AtomicIsFirst())
					return;
			}

			setFailure();
		}

		/// <summary>
		/// Callback method that activates expiration
		/// </summary>
		private void ExpirationCallback()
		{
			if (m_tcs != null)
				TryFail(() => m_tcs.TrySetException(new TimeoutException()));
		}

		/// <summary>
		/// The caller indicates that the offer is now registered in all places
		/// </summary>
		public void ProbePhaseComplete()
		{
			// If there is no timeout, do nothing
			// If we are already completed, do nothing
			if (m_expires.Ticks == 0 || IsTaken)
				return;

			// If the timeout has occurred, set the timeout
			if (m_expires < DateTime.UtcNow)
			{
				ExpirationCallback();
				return;
			}

			// Register the timeout callback
			lock (m_lock)
			{
				if (m_taken || m_isFirst != TRUE || m_expirationCallback != null)
					return;

				m_expirationCallback = ExpirationCallback;
				ExpirationManager.AddExpirationCallback(m_expires, m_expirationCallback);
			}
		}
	}
}
