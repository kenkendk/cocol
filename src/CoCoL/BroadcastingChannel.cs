using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CoCoL
{
	/// <summary>
	/// Implements a broadcasting channel
	/// </summary>
	public class BroadcastingChannel<T> : Channel<T>
	{
		/// <summary>
		/// The minimum number of readers required for a broadcast to be performed
		/// </summary>
		private int m_minimumReaders;
		/// <summary>
		/// The minimum number of readers required for the first broadcast to be performed
		/// </summary>
		private int m_initialBarrierSize;

		/// <summary>
		/// Initializes a new instance of the <see cref="T:CoCoL.BroadcastingChannel&lt;1&gt;"/> class.
		/// </summary>
		/// <param name="attr">The channel name attributes.</param>
		internal BroadcastingChannel(ChannelNameAttribute attr)
			: base(attr)
		{
			if (attr is BroadcastChannelNameAttribute)
			{
				m_initialBarrierSize = ((BroadcastChannelNameAttribute)attr).InitialBarrierSize;
				m_minimumReaders = ((BroadcastChannelNameAttribute)attr).MinimumReaders;
			}

			if (m_minimumReaders > 0 && m_maxPendingReaders > 0 && m_maxPendingReaders < m_minimumReaders)
				throw new ArgumentOutOfRangeException(string.Format("The setup requires {0} readers waiting, but the channel only allows {1} waiting readers", m_minimumReaders, m_maxPendingReaders));
			if (m_initialBarrierSize > 0 && m_maxPendingReaders > 0 && m_maxPendingReaders < m_initialBarrierSize)
				throw new ArgumentOutOfRangeException(string.Format("The setup requires {0} readers waiting, but the channel only allows {1} waiting readers", m_initialBarrierSize, m_maxPendingReaders));
		}

		/// <summary>
		/// Method that examines the queues and matches readers with writers
		/// </summary>
		/// <returns>An awaitable that signals if the caller has been accepted or rejected.</returns>
		/// <param name="asReader"><c>True</c> if the caller method is a reader, <c>false</c> otherwise.</param>
		/// <param name="caller">The caller task.</param>
		protected override async Task<bool> MatchReadersAndWriters(bool asReader, Task caller)
		{
			var processed = false;

			while (m_writerQueue != null && m_readerQueue != null && m_writerQueue.Count > 0 && m_joinedReaderCount >= Math.Max(m_minimumReaders, m_initialBarrierSize))
			{
				var requiredreaders = m_joinedReaderCount;

				// If there are not enough readers waiting, there is no reason to start the two-phase sequence
				if (m_readerQueue.Count < requiredreaders)
					break;

				// Start with the writer, a declined offer removes the writer from the queue
				var wr = m_writerQueue[0];
				if (!await Offer(wr).ConfigureAwait(false))
				{
					processed |= wr.Source != null && caller == wr.Source.Task;
					continue;
				}

				// Collect the readers, the accepted readers are kept at the front of the queue
				var acceptedreaders = 0;
				while (acceptedreaders < requiredreaders && acceptedreaders < m_readerQueue.Count)
				{
					var rd = m_readerQueue[acceptedreaders];

					Exception offerError = null;
					var accepted = false;
					try
					{
						accepted =
							rd.Source.Task.Status == TaskStatus.WaitingForActivation
							&& (rd.Offer == null || await rd.Offer.OfferAsync(this).ConfigureAwait(false));
					}
					catch (Exception ex)
					{
						offerError = ex;
					}

					if (accepted)
					{
						acceptedreaders++;
					}
					else
					{
						// The reader has timed out, is cancelled, or was served elsewhere
						m_readerQueue.RemoveAt(acceptedreaders);
						if (offerError != null)
							TrySetException(rd, offerError);
						else
							TrySetCancelled(rd);

						processed |= caller == rd.Source.Task;
					}
				}

				// If we cannot satisfy the constraint, withdraw all offers and wait for more readers
				if (acceptedreaders < requiredreaders)
				{
					for (var i = 0; i < acceptedreaders; i++)
						if (m_readerQueue[i].Offer != null)
							await m_readerQueue[i].Offer.WithdrawAsync(this).ConfigureAwait(false);

					if (wr.Offer != null)
						await wr.Offer.WithdrawAsync(this).ConfigureAwait(false);

					break;
				}

				// We have all the readers and a writer
				m_initialBarrierSize = -1;

				var readers = new ReaderEntry[acceptedreaders];
				for (var i = 0; i < acceptedreaders; i++)
					readers[i] = m_readerQueue[i];

				m_writerQueue.RemoveAt(0);
				m_readerQueue.RemoveFromFront(acceptedreaders);

				// Complete the two-phase sequence for all parties
				if (wr.Offer != null)
					await wr.Offer.CommitAsync(this).ConfigureAwait(false);

				foreach (var rd in readers)
					if (rd.Offer != null)
						await rd.Offer.CommitAsync(this).ConfigureAwait(false);

				// The results are signalled through the shared FIFO work queue, and not inline.
				// Inline signalling puts the continuations on the current thread's local queue,
				// where the readers and the next writer can keep each other busy and starve
				// the writer that was just released, breaking the ordering between writers.
				var value = wr.Value;
				foreach (var rd in readers)
				{
					processed |= caller == rd.Source.Task;
					var source = rd.Source;
					ThreadPool.QueueItem(() => source.TrySetResult(value));
				}

				if (wr.Source != null)
				{
					processed |= caller == wr.Source.Task;
					var source = wr.Source;
					ThreadPool.QueueItem(() => source.TrySetResult(true));
				}

				// Release a waiting writer if there is now space in the buffer
				await ProcessWriteQueueBufferAfterReadAsync(true).ConfigureAwait(false);

				// If this was the last item before the retirement, 
				// flush all following and set the retired flag
				await EmptyQueueIfRetiredAsync(true).ConfigureAwait(false);
			}

			return processed || m_isRetired || (caller != null && caller.Status != TaskStatus.WaitingForActivation);
		}

		/// <summary>
		/// Leave the channel.
		/// </summary>
		/// <param name="asReader"><c>true</c> if leaving as a reader, <c>false</c> otherwise</param>
		public override async Task LeaveAsync(bool asReader)
		{
			await base.LeaveAsync(asReader).ConfigureAwait(false);
			if (asReader)
				using (await m_asynclock.LockAsync().ConfigureAwait(false))
					if (m_joinedReaderCount >= Math.Max(m_initialBarrierSize, m_minimumReaders))
						await MatchReadersAndWriters(true, null).ConfigureAwait(false);
				
		}

		/// <summary>
		/// Gets the minimum number of readers allowed before a broadcast can be performed.
		/// </summary>
		/// <value>The minimum number of readers.</value>
		public int MinimumReaders { get { return m_minimumReaders; } }

		/// <summary>
		/// Sets the minimum number of readers required before a broadcast can be performed.
		/// </summary>
		/// <returns>The awaitable task.</returns>
		/// <param name="value">The minimum number of readers.</param>
		public async Task SetMinimumReadersAsync(int value)
		{
			using (await m_asynclock.LockAsync().ConfigureAwait(false))
				if (m_minimumReaders != value)
				{
					if (value > 0 && m_maxPendingReaders > 0 && m_maxPendingReaders < value)
						throw new ArgumentOutOfRangeException(nameof(value), string.Format("The value requests {0} readers waiting, but the channel only allows {1} waiting readers", value, m_maxPendingReaders));
				
					m_minimumReaders = value;
					await MatchReadersAndWriters(true, null).ConfigureAwait(false);
				}
		}

		/// <summary>
		/// Gets the number of processes required before the next broadcast is performed
		/// </summary>
		public int NextBarrierCount { get { return m_initialBarrierSize; } }

		/// <summary>
		/// Sets the number of processes required before the next broadcast is performed
		/// </summary>
		/// <returns>The awaitable task.</returns>
		/// <param name="value">The minimum number of processes reqquired before the next broadcast.</param>
		public async Task SetNextBarrierCountAsync(int value)
		{
			using (await m_asynclock.LockAsync().ConfigureAwait(false))
				if (m_initialBarrierSize != value)
				{
					if (value > 0 && m_maxPendingReaders > 0 && m_maxPendingReaders < value)
						throw new ArgumentOutOfRangeException(nameof(value), string.Format("The value requests {0} readers waiting, but the channel only allows {1} waiting readers", value, m_maxPendingReaders));
				
					m_initialBarrierSize = value;
					await MatchReadersAndWriters(true, null).ConfigureAwait(false);
				}
		}
	}
}

