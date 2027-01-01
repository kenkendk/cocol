using System;

namespace CoCoL
{
	/// <summary>
	/// Helper class for providing standard timeouts
	/// </summary>
    public static class Timeout
    {
        /// <summary>
        /// The timespan used to signal infinite waiting
        /// </summary>
        public static readonly TimeSpan Infinite = TimeSpan.FromMilliseconds(System.Threading.Timeout.Infinite);

        /// <summary>
        /// The timespan used to signal no waiting
        /// </summary>
        public static readonly TimeSpan Immediate = new TimeSpan(0);

		/// <summary>
		/// A marker instance for a wait forever
		/// </summary>
		public static readonly DateTime InfiniteDateTime = new DateTime(0);

		/// <summary>
		/// Converts an expiration time to UTC, which is what all internal comparisons use.
		/// The infinite marker is returned unchanged, and values with an unspecified kind are treated as local time.
		/// </summary>
		/// <param name="value">The value to convert.</param>
		/// <returns>The UTC value.</returns>
		internal static DateTime ToUtc(DateTime value)
		{
			if (value.Kind == DateTimeKind.Utc || value.Ticks == 0)
				return value;

			return value.ToUniversalTime();
		}

		/// <summary>
		/// Gets the UTC time at which a timeout starting now expires
		/// </summary>
		/// <param name="timeout">The timeout to apply.</param>
		/// <returns>The UTC expiration time, or <see cref="InfiniteDateTime"/> if the timeout is infinite.</returns>
		internal static DateTime GetUtcExpiration(TimeSpan timeout)
		{
			if (timeout == Infinite)
				return InfiniteDateTime;

			var now = DateTime.UtcNow;

			// A timeout that cannot be represented is the same as waiting forever
			if (timeout > DateTime.MaxValue - now)
				return InfiniteDateTime;

			return now + timeout;
		}

    }
}

