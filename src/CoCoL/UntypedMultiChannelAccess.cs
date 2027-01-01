using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;

namespace CoCoL
{
	/// <summary>
	/// A request in an untyped (or multi-type) multi-channel operation
	/// </summary>
	public interface IMultisetRequestUntyped
	{
		/// <summary>
		/// The result value
		/// </summary>
		object Value { get; set; }
		/// <summary>
		/// The channel being read from
		/// </summary>
		IUntypedChannel Channel { get; }
		/// <summary>
		/// Gets a value indicating if this is a read operation
		/// </summary>
		bool IsRead { get; }
	}

	public static partial class MultiChannelAccess
	{
		#region Overloads for setting default parameters in the untyped read method
		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="channels">The list of channels to call.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		/// <param name="priority">The priority used to select channels, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(TimeSpan timeout, MultiChannelPriority priority, params IUntypedChannel[] channels)
		{
			return ReadFromAnyAsync(null, channels.AsEnumerable(), timeout, priority);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="channels">The list of channels to call.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(TimeSpan timeout, params IUntypedChannel[] channels)
		{
			return ReadFromAnyAsync(null, channels.AsEnumerable(), timeout, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="channels">The list of channels to call.</param>
		/// <param name="priority">The priority used to select channels, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(MultiChannelPriority priority, params IUntypedChannel[] channels)
		{
			return ReadFromAnyAsync(null, channels.AsEnumerable(), Timeout.Infinite, priority);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="channels">The list of channels to call.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(params IUntypedChannel[] channels)
		{
			return ReadFromAnyAsync(null, channels.AsEnumerable(), Timeout.Infinite, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="channels">The list of channels to call.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(this IEnumerable<IUntypedChannel> channels, TimeSpan timeout)
		{
			return ReadFromAnyAsync(null, channels, timeout, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="channels">The list of channels to call.</param>
		/// <param name="priority">The priority used to select channels, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(this IEnumerable<IUntypedChannel> channels, MultiChannelPriority priority)
		{
			return ReadFromAnyAsync(null, channels, Timeout.Infinite, priority);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="channels">The list of channels to attempt to read from.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		/// <param name="priority">The priority used to select a channel, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(this IEnumerable<IUntypedChannel> channels, TimeSpan timeout, MultiChannelPriority priority)
		{
			return ReadFromAnyAsync(null, channels, timeout, priority);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="callback">The method to call after the read completes.</param>
		/// <param name="channels">The list of channels to attempt to read from.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		/// <param name="priority">The priority used to select a channel, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(Action<object> callback, IEnumerable<IUntypedChannel> channels, TimeSpan timeout, MultiChannelPriority priority)
		{
			return ReadFromAnyAsync(callback, channels.Select(x => x.RequestRead()), timeout, priority);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="requests">The list of requests.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		/// <param name="priority">The priority used to select channels, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(TimeSpan timeout, MultiChannelPriority priority, params IMultisetRequestUntyped[] requests)
		{
			return ReadFromAnyAsync(null, requests.AsEnumerable(), timeout, priority);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="requests">The list of requests.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(TimeSpan timeout, params IMultisetRequestUntyped[] requests)
		{
			return ReadFromAnyAsync(null, requests.AsEnumerable(), timeout, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="requests">The list of requests.</param>
		/// <param name="priority">The priority used to select channels, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(MultiChannelPriority priority, params IMultisetRequestUntyped[] requests)
		{
			return ReadFromAnyAsync(null, requests.AsEnumerable(), Timeout.Infinite, priority);
		}
			
		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="requests">The list of requests.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(params IMultisetRequestUntyped[] requests)
		{
			return ReadFromAnyAsync(null, requests.AsEnumerable(), Timeout.Infinite, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="requests">The list of requests.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests)
		{
			return ReadFromAnyAsync(null, requests, Timeout.Infinite, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="requests">The list of requests.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests, TimeSpan timeout)
		{
			return ReadFromAnyAsync(null, requests, timeout, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="requests">The list of requests.</param>
		/// <param name="priority">The priority used to select channels, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests, MultiChannelPriority priority)
		{
			return ReadFromAnyAsync(null, requests, Timeout.Infinite, priority);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="requests">The list of requests.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		/// <param name="priority">The priority used to select a channel, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests, TimeSpan timeout, MultiChannelPriority priority)
		{
			return ReadFromAnyAsync(null, requests, timeout, priority);
		}

		/// <summary>
		/// Reads from any of the specified channels
		/// </summary>
		/// <param name="callback">The method to call when the read completes, or null.</param>
		/// <param name="requests">The list of requests.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		/// <param name="priority">The priority used to select a channel, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadFromAnyAsync(Action<object> callback, IEnumerable<IMultisetRequestUntyped> requests, TimeSpan timeout, MultiChannelPriority priority)
		{
			return ReadOrWriteAnyAsync(callback, requests, timeout, priority);
		}
		#endregion

		#region Overloads for setting default parameters in the untyped write method
		/// <summary>
		/// Writes to any of the specified channels
		/// </summary>
		/// <param name="requests">The list of channels to attempt to write.</param>
		/// <param name="timeout">The maximum time to wait for a channel to become ready for writing.</param>
		/// <param name="priority">The priority used to select a channel, if multiple channels have a value that can be written.</param>
		public static Task<IUntypedChannel> WriteToAnyAsync(TimeSpan timeout, MultiChannelPriority priority, params IMultisetRequestUntyped[] requests)
		{
			return WriteToAnyAsync(requests.AsEnumerable(), timeout, priority);
		}

		/// <summary>
		/// Writes to any of the specified channels
		/// </summary>
		/// <param name="requests">The list of channels to attempt to write.</param>
		/// <param name="timeout">The maximum time to wait for a channel to become ready for writing.</param>
		public static Task<IUntypedChannel> WriteToAnyAsync(TimeSpan timeout, params IMultisetRequestUntyped[] requests)
		{
			return WriteToAnyAsync(requests.AsEnumerable(), timeout, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Writes to any of the specified channels
		/// </summary>
		/// <param name="requests">The list of channels to attempt to write.</param>
		/// <param name="priority">The priority used to select a channel, if multiple channels have a value that can be written.</param>
		public static Task<IUntypedChannel> WriteToAnyAsync(MultiChannelPriority priority, params IMultisetRequestUntyped[] requests)
		{
			return WriteToAnyAsync(requests.AsEnumerable(), Timeout.Infinite, priority);
		}
			
		/// <summary>
		/// Writes to any of the specified channels
		/// </summary>
		/// <param name="requests">The list of channels to attempt to write.</param>
		public static Task<IUntypedChannel> WriteToAnyAsync(params IMultisetRequestUntyped[] requests)
		{
			return WriteToAnyAsync(requests.AsEnumerable(), Timeout.Infinite, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Writes to any of the specified channels
		/// </summary>
		/// <param name="requests">The list of channels to attempt to write.</param>
		public static Task<IUntypedChannel> WriteToAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests)
		{
			return WriteToAnyAsync(requests, Timeout.Infinite, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Writes to any of the specified channels
		/// </summary>
		/// <param name="requests">The list of channels to attempt to write.</param>
		/// <param name="timeout">The maximum time to wait for a channel to become ready for writing.</param>
		public static Task<IUntypedChannel> WriteToAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests, TimeSpan timeout)
		{
			return WriteToAnyAsync(requests, timeout, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Writes to any of the specified channels
		/// </summary>
		/// <param name="requests">The list of channels to attempt to write.</param>
		/// <param name="priority">The priority used to select a channel, if multiple channels have a value that can be written.</param>
		public static Task<IUntypedChannel> WriteToAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests, MultiChannelPriority priority)
		{
			return WriteToAnyAsync(requests, Timeout.Infinite, priority);
		}

		/// <summary>
		/// Writes to any of the specified channels
		/// </summary>
		/// <param name="requests">The list of channels to attempt to write.</param>
		/// <param name="timeout">The maximum time to wait for a channel to become ready for writing.</param>
		/// <param name="priority">The priority used to select a channel, if multiple channels have a value that can be written.</param>
		public static async Task<IUntypedChannel> WriteToAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests, TimeSpan timeout, MultiChannelPriority priority)
		{
			return (await ReadOrWriteAnyAsync(null, requests, timeout, priority).ConfigureAwait(false)).Channel;
		}
		#endregion

		#region Overloads for setting default parameters in the untyped readorwrite method
		/// <summary>
		/// Reads or writes any of the specified requests
		/// </summary>
		/// <param name="requests">The list of channels to call.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		/// <param name="priority">The priority used to select channels, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadOrWriteAnyAsync(TimeSpan timeout, MultiChannelPriority priority, params IMultisetRequestUntyped[] requests)
		{
			return ReadOrWriteAnyAsync(null, requests.AsEnumerable(), timeout, priority);
		}

		/// <summary>
		/// Reads or writes any of the specified requests
		/// </summary>
		/// <param name="requests">The list of channels to call.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		public static Task<IMultisetRequestUntyped> ReadOrWriteAnyAsync(TimeSpan timeout, params IMultisetRequestUntyped[] requests)
		{
			return ReadOrWriteAnyAsync(null, requests.AsEnumerable(), timeout, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads or writes any of the specified requests
		/// </summary>
		/// <param name="requests">The list of channels to call.</param>
		/// <param name="priority">The priority used to select channels, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadOrWriteAnyAsync(MultiChannelPriority priority, params IMultisetRequestUntyped[] requests)
		{
			return ReadOrWriteAnyAsync(null, requests.AsEnumerable(), Timeout.Infinite, priority);
		}
			
		/// <summary>
		/// Reads or writes any of the specified requests
		/// </summary>
		/// <param name="requests">The list of channels to call.</param>
		public static Task<IMultisetRequestUntyped> ReadOrWriteAnyAsync(params IMultisetRequestUntyped[] requests)
		{
			return ReadOrWriteAnyAsync(null, requests.AsEnumerable(), Timeout.Infinite, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads or writes any of the specified requests
		/// </summary>
		/// <param name="requests">The list of channels to call.</param>
		public static Task<IMultisetRequestUntyped> ReadOrWriteAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests)
		{
			return ReadOrWriteAnyAsync(null, requests, Timeout.Infinite, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads or writes any of the specified requests
		/// </summary>
		/// <param name="requests">The list of channels to call.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		public static Task<IMultisetRequestUntyped> ReadOrWriteAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests, TimeSpan timeout)
		{
			return ReadOrWriteAnyAsync(null, requests, timeout, MultiChannelPriority.Any);
		}

		/// <summary>
		/// Reads or writes any of the specified requests
		/// </summary>
		/// <param name="requests">The list of channels to call.</param>
		/// <param name="priority">The priority used to select channels, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadOrWriteAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests, MultiChannelPriority priority)
		{
			return ReadOrWriteAnyAsync(null, requests, Timeout.Infinite, priority);
		}

		/// <summary>
		/// Reads or writes any of the specified requests
		/// </summary>
		/// <param name="requests">The list of requests.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		/// <param name="priority">The priority used to select a channel, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadOrWriteAnyAsync(this IEnumerable<IMultisetRequestUntyped> requests, TimeSpan timeout, MultiChannelPriority priority)
		{
			return ReadOrWriteAnyAsync(null, requests, timeout, priority);
		}
		#endregion

		/// <summary>
		/// Reads or writes any of the specified requests
		/// </summary>
		/// <param name="callback">The method to call when the read completes, or null.</param>
		/// <param name="requests">The list of requests.</param>
		/// <param name="timeout">The maximum time to wait for a value to read.</param>
		/// <param name="priority">The priority used to select a channel, if multiple channels have a value that can be read.</param>
		public static Task<IMultisetRequestUntyped> ReadOrWriteAnyAsync(Action<object> callback, IEnumerable<IMultisetRequestUntyped> requests, TimeSpan timeout, MultiChannelPriority priority)
		{
			// The continuations must not run inline, as the source can be signalled from inside a channel
			var tcs = new TaskCompletionSource<IMultisetRequestUntyped>(TaskCreationOptions.RunContinuationsAsynchronously);

			// We only accept the first offer
			var offer = new SingleOffer<IMultisetRequestUntyped>(tcs, Timeout.GetUtcExpiration(timeout));
			offer.SetCommitCallback(callback);

			switch (priority)
			{
				case MultiChannelPriority.Fair:
					throw new InvalidOperationException(string.Format("Construct a {0} or {1} object to use fair multichannel operations", typeof(MultiChannelSetRead<>).Name, typeof(MultiChannelSetWrite<>).Name));
				case MultiChannelPriority.Random:
					requests = MultiChannelAccess.Shuffle(requests);
					break;
				default:
					// Use the order the input has
					break;
			}

			// Keep a list of awaitable items
			var tasks = new List<KeyValuePair<Task, IMultisetRequestUntyped>>();

			// Then we register the intent to read from a channel in order
			foreach (var c in requests)
			{
				// Timeout is handled by offer instance
				if (c.IsRead)
					tasks.Add(new KeyValuePair<Task, IMultisetRequestUntyped>(c.Channel.ReadAsync(offer), c));
				else
					tasks.Add(new KeyValuePair<Task, IMultisetRequestUntyped>(c.Channel.WriteAsync(c.Value, offer), c));

				// Fast exit to avoid littering the channels if we are done
				if (offer.IsTaken)
					break;
			}

			offer.ProbePhaseComplete();

			if (tasks.Count == 0)
			{
				tcs.TrySetException(new InvalidOperationException("List of channels was empty"));
				return tcs.Task;
			}

			// Every request is monitored, as a failure on one channel can be superseded
			// by another channel that is in the middle of completing the operation
			var remaining = tasks.Count;
			foreach (var entry in tasks)
			{
				var orig = entry.Value;
				entry.Key.ContinueWith(n =>
				{
					if (n.IsCanceled)
					{
						// The request was declined, if that goes for all of them, the operation is cancelled
						if (System.Threading.Interlocked.Decrement(ref remaining) == 0)
							tcs.TrySetCanceled();
					}
					else if (n.IsFaulted)
					{
						// Unwrap aggregate exceptions
						Exception ex = n.Exception;
						if (n.Exception.Flatten().InnerExceptions.Count == 1)
							ex = n.Exception.InnerException;

						// The failure only counts if no channel has completed the operation
						offer.TryFail(() => tcs.TrySetException(ex));
					}
					else if (offer.AtomicIsFirst())
					{
						orig.Value = orig.IsRead ? ((Task<object>)n).Result : null;
						tcs.TrySetResult(orig);
					}
				}, System.Threading.CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
			}

			return tcs.Task;
		}
	}
}

