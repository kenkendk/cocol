using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CoCoL
{
	/// <summary>
	/// Helper class for optimized storage of a fair-priority sorted list
	/// </summary>
	internal class SortedChannelList<T>
	{
		/// <summary>
		/// The index where the arrays are split, such that
		/// any index &lt; split is in the top half, where
		/// all values are the same
		/// </summary>
		private int m_split;

		/// <summary>
		/// The total number of usages
		/// </summary>
		private long m_totalUsage = 0;

		/// <summary>
		/// The count for the number of times each channel has been used
		/// </summary>
		private readonly long[] m_usageCounts;
		/// <summary>
		/// The sorted list of channels, such that the index in
		/// m_channels and m_usageCounts match
		/// </summary>
		private readonly T[] m_channels;

		/// <summary>
		/// A channel lookup for constant time mapping a channel to the index
		/// </summary>
		private readonly Dictionary<object, int> m_channelLookup;

		/// <summary>
		/// The lock protecting the order, as channels can complete on any thread
		/// </summary>
		private readonly object m_lock = new object();

		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.SortedChannelList&lt;T&gt;"/> class.
		/// </summary>
		/// <param name="channels">The channels to keep sorted</param>
		public SortedChannelList(T[] channels)
		{
			// The order is changed by this instance, so the caller's array is left alone
			m_channels = (T[])channels.Clone();
			m_usageCounts = new long[m_channels.Length];
			m_split = m_channels.Length;
			m_channelLookup = new Dictionary<object, int>(m_channels.Length);
			for (var i = 0; i < m_channels.Length; i++)
				m_channelLookup[m_channels[i]] = i;
		}

		/// <summary>
		/// Callback method invoked when a channel has been used
		/// </summary>
		/// <param name="item">The channel that was used</param>
		public void NotifyUsed(object item)
		{
			lock (m_lock)
				NotifyUsedInner(item);
		}

		/// <summary>
		/// Updates the order after an item was used. Must be called while holding the lock.
		/// </summary>
		/// <param name="item">The item that was used.</param>
		private void NotifyUsedInner(object item)
		{
			// Items that are not part of the set do not influence the order
			if (item == null || !m_channelLookup.TryGetValue(item, out var ix))
				return;

			m_usageCounts[ix]++;
			m_totalUsage++;

			// If we were in the upper part, move to the lower part
			if (ix < m_split)
			{
				// Move to right after the split
				Swap(ix, m_split - 1);

				// Update the split, and reset the split 
				// if all items are now in the lower part
				if (--m_split == 0)
				{
					var min = m_usageCounts[0];
					m_split = m_channels.Length;
					while (m_usageCounts[m_split - 1] > min)
						m_split--;
				}
			}
			else
			{
				// If we are the last in the list, don't care
				while (ix < m_channels.Length - 1)
				{
					// Partially bubble-sort the list
					if (m_usageCounts[ix] > m_usageCounts[ix + 1])
					{
						Swap(ix, ix + 1);
						ix++;
					}
					else
						break;
				}
			}
		}

		/// <summary>
		/// Swaps the elements with index a and b
		/// </summary>
		/// <param name="a">One index</param>
		/// <param name="b">Another index</param>
		private void Swap(int a, int b)
		{
			// Update the lookup table
			m_channelLookup[m_channels[a]] = b;
			m_channelLookup[m_channels[b]] = a;

			//... and no, it is NOT faster to use XOR
			var t0 = m_channels[a];
			var t1 = m_usageCounts[a];

			m_channels[a] = m_channels[b];
			m_usageCounts[a] = m_usageCounts[b];
			m_channels[b] = t0;
			m_usageCounts[b] = t1;
		}

		/// <summary>
		/// Gets the channels in sorted order
		/// </summary>
		/// <value>The channels.</value>
		public T[] Channels
		{
			get
			{
				// The order is changed whenever a channel is used,
				// so the caller needs a stable copy to work with
				lock (m_lock)
					return (T[])m_channels.Clone();
			}
		}
	}

	/// <summary>
	/// A collection of channels that can be read or written
	/// </summary>
	public class MultiChannelSetRead<T>
	{
		/// <summary>
		/// The channels to consider
		/// </summary>
		private readonly IReadChannel<T>[] m_channels;
		/// <summary>
		/// The usage of the channels, used for tracking fair usage
		/// </summary>
		private readonly SortedChannelList<IReadChannel<T>> m_sortedChannels;
		/// <summary>
		/// The order in which the channels are picked
		/// </summary>
		private readonly MultiChannelPriority m_priority;

		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.MultiChannelSetRead&lt;T&gt;"/> class.
		/// </summary>
		/// <param name="priority">The priority to use when selecting a channel.</param>
		/// <param name="channels">The channels to consider.</param>
		public MultiChannelSetRead(MultiChannelPriority priority, params IReadChannel<T>[] channels)
		{
			
			m_channels = channels;
			m_sortedChannels = priority == MultiChannelPriority.Fair ? new SortedChannelList<IReadChannel<T>>(channels) : null;
			m_priority = priority;
		}


		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.MultiChannelSetRead&lt;T&gt;"/> class.
		/// </summary>
		/// <param name="channels">The channels to consider.</param>
		public MultiChannelSetRead(params IReadChannel<T>[] channels)
			: this(MultiChannelPriority.Any, channels) 
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.MultiChannelSetRead&lt;T&gt;"/> class.
		/// </summary>
		/// <param name="priority">The priority to use when selecting a channel.</param>
		/// <param name="channels">The channels to consider.</param>
		public MultiChannelSetRead(IEnumerable<IReadChannel<T>> channels, MultiChannelPriority priority)
			: this(priority, channels.ToArray())
		{
		}


		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.MultiChannelSetRead&lt;T&gt;"/> class.
		/// </summary>
		/// <param name="channels">The channels to consider.</param>
		public MultiChannelSetRead(IEnumerable<IReadChannel<T>> channels)
			: this(MultiChannelPriority.Any, channels.ToArray())
		{
		}

		/// <summary>
		/// Reads from any channel
		/// </summary>
		public Task<MultisetResult<T>> ReadFromAnyAsync()
		{
			return ReadFromAnyAsync(Timeout.Infinite);
		}

		/// <summary>
		/// Reads from any channel
		/// </summary>
		/// <param name="timeout">The maximum time to wait for a result.</param>
		public Task<MultisetResult<T>> ReadFromAnyAsync(TimeSpan timeout)
		{
			if (m_priority == MultiChannelPriority.Fair)
				return ReadFromAnyFairAsync(timeout);
			else
				return MultiChannelAccess.ReadFromAnyAsync(
					null,
					m_channels, 
					timeout,
					m_priority
				);
		}

		/// <summary>
		/// Reads from the least used channel that has data, and records the use.
		/// The use is recorded with the channel instance from the set,
		/// so it also works when the set contains wrapped channels.
		/// </summary>
		/// <param name="timeout">The maximum time to wait for a result.</param>
		/// <returns>The value read and the channel it was read from.</returns>
		private async Task<MultisetResult<T>> ReadFromAnyFairAsync(TimeSpan timeout)
		{
			var res = await MultiChannelAccess.ReadFromAnyAsync(
				null,
				m_sortedChannels.Channels,
				timeout,
				MultiChannelPriority.First
			).ConfigureAwait(false);

			m_sortedChannels.NotifyUsed(res.Channel);
			return res;
		}

		/// <summary>
		/// Retires all channels in the set
		/// </summary>
		/// <param name="immediate">Retires the channel without processing the queue, which may cause lost messages</param>
		/// <returns>An awaitable task</returns>
		public async Task RetireAsync(bool immediate = false)
		{
			foreach (var c in m_channels)
				await c.RetireAsync(immediate).ConfigureAwait(false);
		}

		/// <summary>
		/// Gets all channels in the set
		/// </summary>
		/// <value>The channels in the set</value>
		public IEnumerable<IReadChannel<T>> Channels
		{
			get { return m_channels; }
		}
	}

	/// <summary>
	/// A collection of channels that can be read or written
	/// </summary>
	public class MultiChannelSetWrite<T>
	{
		/// <summary>
		/// The channels to consider
		/// </summary>
		private readonly IWriteChannel<T>[] m_channels;
		/// <summary>
		/// The usage of the channels, used for tracking fair usage
		/// </summary>
		private readonly SortedChannelList<IWriteChannel<T>> m_sortedChannels;
		/// <summary>
		/// The order in which the channels are picked
		/// </summary>
		private readonly MultiChannelPriority m_priority;

		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.MultiChannelSetWrite&lt;T&gt;"/> class.
		/// </summary>
		/// <param name="priority">The priority to use when selecting a channel.</param>
		/// <param name="channels">The channels to consider.</param>
		public MultiChannelSetWrite(MultiChannelPriority priority, params IWriteChannel<T>[] channels)
		{

			m_channels = channels;
			m_sortedChannels = priority == MultiChannelPriority.Fair ? new SortedChannelList<IWriteChannel<T>>(channels) : null;
			m_priority = priority;
		}


		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.MultiChannelSetWrite&lt;T&gt;"/> class.
		/// </summary>
		/// <param name="channels">The channels to consider.</param>
		public MultiChannelSetWrite(params IWriteChannel<T>[] channels)
			: this(MultiChannelPriority.Any, channels) 
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.MultiChannelSetWrite&lt;T&gt;"/> class.
		/// </summary>
		/// <param name="priority">The priority to use when selecting a channel.</param>
		/// <param name="channels">The channels to consider.</param>
		public MultiChannelSetWrite(IEnumerable<IWriteChannel<T>> channels, MultiChannelPriority priority)
			: this(priority, channels.ToArray())
		{
		}


		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.MultiChannelSetWrite&lt;T&gt;"/> class.
		/// </summary>
		/// <param name="channels">The channels to consider.</param>
		public MultiChannelSetWrite(IEnumerable<IWriteChannel<T>> channels)
			: this(MultiChannelPriority.Any, channels.ToArray())
		{
		}
			
		/// <summary>
		/// Writes to any of the channels.
		/// </summary>
		/// <param name="value">The value to write into the channel.</param>
		public Task<IWriteChannel<T>> WriteToAnyAsync(T value)
		{
			return WriteToAnyAsync(value, Timeout.Infinite);
		}

		/// <summary>
		/// Writes to any of the channels.
		/// </summary>
		/// <param name="value">The value to write into the channel.</param>
		/// <param name="timeout">The maximum time to wait for any channel to become ready.</param>
		public Task<IWriteChannel<T>> WriteToAnyAsync(T value, TimeSpan timeout)
		{
			if (m_priority == MultiChannelPriority.Fair)
				return WriteToAnyFairAsync(value, timeout);
			else
				return MultiChannelAccess.WriteToAnyAsync(
					null,
					value, 
					m_channels, 
					timeout,
					m_priority
				);
		}

		/// <summary>
		/// Writes to the least used channel that is ready, and records the use.
		/// The use is recorded with the channel instance from the set,
		/// so it also works when the set contains wrapped channels.
		/// </summary>
		/// <param name="value">The value to write.</param>
		/// <param name="timeout">The maximum time to wait for a result.</param>
		/// <returns>The channel written to.</returns>
		private async Task<IWriteChannel<T>> WriteToAnyFairAsync(T value, TimeSpan timeout)
		{
			var res = await MultiChannelAccess.WriteToAnyAsync(
				null,
				value,
				m_sortedChannels.Channels,
				timeout,
				MultiChannelPriority.First
			).ConfigureAwait(false);

			m_sortedChannels.NotifyUsed(res);
			return res;
		}

		/// <summary>
		/// Retires all channels in the set
		/// </summary>
		/// <param name="immediate">Retires the channel without processing the queue, which may cause lost messages</param>
		/// <returns>An awaitable task</returns>
		public async Task RetireAsync(bool immediate = false)
		{
			foreach (var c in m_channels)
				await c.RetireAsync(immediate).ConfigureAwait(false);
		}

		/// <summary>
		/// Gets all channels in the set
		/// </summary>
		/// <value>The channels in the set</value>
		public IEnumerable<IWriteChannel<T>> Channels
		{
			get { return m_channels; }
		}
	}
}

