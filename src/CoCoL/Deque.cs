using System;
using System.Collections;
using System.Collections.Generic;

namespace CoCoL
{
	/// <summary>
	/// A double-ended queue backed by a circular buffer.
	/// Adding to the end and removing from the front are O(1) operations,
	/// which is what the channel queues do for every message.
	/// Removing from the middle moves the shorter side of the buffer.
	/// </summary>
	/// <typeparam name="T">The type of element in the queue</typeparam>
	internal sealed class Deque<T> : IEnumerable<T>
	{
		/// <summary>
		/// The storage, the length is always a power of two or zero
		/// </summary>
		private T[] m_buffer;
		/// <summary>
		/// The index of the first element in the buffer
		/// </summary>
		private int m_head;
		/// <summary>
		/// The number of elements in the queue
		/// </summary>
		private int m_count;
		/// <summary>
		/// The version, used to detect changes while enumerating
		/// </summary>
		private int m_version;

		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.Deque&lt;T&gt;"/> class.
		/// </summary>
		/// <param name="capacity">The initial capacity.</param>
		public Deque(int capacity = 0)
		{
			if (capacity < 0)
				throw new ArgumentOutOfRangeException(nameof(capacity));

			m_buffer = capacity == 0 ? Array.Empty<T>() : new T[RoundUp(capacity)];
		}

		/// <summary>
		/// Gets the number of elements in the queue
		/// </summary>
		public int Count => m_count;

		/// <summary>
		/// Rounds the value up to the nearest power of two
		/// </summary>
		/// <param name="value">The value to round up.</param>
		/// <returns>The rounded value.</returns>
		private static int RoundUp(int value)
		{
			var res = 4;
			while (res < value)
				res <<= 1;
			return res;
		}

		/// <summary>
		/// Maps a logical index to the position in the buffer
		/// </summary>
		/// <param name="index">The logical index.</param>
		/// <returns>The buffer position.</returns>
		private int Map(int index)
		{
			return (m_head + index) & (m_buffer.Length - 1);
		}

		/// <summary>
		/// Gets or sets the element at the specified index.
		/// </summary>
		/// <param name="index">The index of the element.</param>
		public T this[int index]
		{
			get
			{
				if ((uint)index >= (uint)m_count)
					throw new ArgumentOutOfRangeException(nameof(index));
				return m_buffer[Map(index)];
			}
			set
			{
				if ((uint)index >= (uint)m_count)
					throw new ArgumentOutOfRangeException(nameof(index));
				m_buffer[Map(index)] = value;
				m_version++;
			}
		}

		/// <summary>
		/// Adds an element to the end of the queue
		/// </summary>
		/// <param name="item">The item to add.</param>
		public void Add(T item)
		{
			if (m_count == m_buffer.Length)
				Grow();

			m_buffer[Map(m_count)] = item;
			m_count++;
			m_version++;
		}

		/// <summary>
		/// Doubles the capacity of the buffer
		/// </summary>
		private void Grow()
		{
			var next = new T[m_buffer.Length == 0 ? 4 : m_buffer.Length * 2];
			CopyTo(next);
			m_buffer = next;
			m_head = 0;
		}

		/// <summary>
		/// Copies the elements to the start of the target array
		/// </summary>
		/// <param name="target">The array to copy into.</param>
		private void CopyTo(T[] target)
		{
			if (m_count == 0)
				return;

			var firstpart = Math.Min(m_count, m_buffer.Length - m_head);
			Array.Copy(m_buffer, m_head, target, 0, firstpart);
			if (firstpart < m_count)
				Array.Copy(m_buffer, 0, target, firstpart, m_count - firstpart);
		}

		/// <summary>
		/// Removes the element at the given index
		/// </summary>
		/// <param name="index">The index of the element to remove.</param>
		public void RemoveAt(int index)
		{
			if ((uint)index >= (uint)m_count)
				throw new ArgumentOutOfRangeException(nameof(index));

			var mask = m_buffer.Length - 1;

			if (index < m_count - index - 1)
			{
				// Closest to the front, shift the leading elements one step back
				for (var i = index; i > 0; i--)
					m_buffer[(m_head + i) & mask] = m_buffer[(m_head + i - 1) & mask];

				m_buffer[m_head] = default(T);
				m_head = (m_head + 1) & mask;
			}
			else
			{
				// Closest to the end, shift the trailing elements one step forward
				for (var i = index; i < m_count - 1; i++)
					m_buffer[(m_head + i) & mask] = m_buffer[(m_head + i + 1) & mask];

				m_buffer[(m_head + m_count - 1) & mask] = default(T);
			}

			m_count--;
			if (m_count == 0)
				m_head = 0;
			m_version++;
		}

		/// <summary>
		/// Removes a number of elements from the front of the queue
		/// </summary>
		/// <param name="count">The number of elements to remove.</param>
		public void RemoveFromFront(int count)
		{
			if (count < 0 || count > m_count)
				throw new ArgumentOutOfRangeException(nameof(count));

			var mask = m_buffer.Length - 1;
			for (var i = 0; i < count; i++)
				m_buffer[(m_head + i) & mask] = default(T);

			m_count -= count;
			m_head = m_count == 0 ? 0 : (m_head + count) & mask;
			m_version++;
		}

		/// <summary>
		/// Removes all elements from the queue
		/// </summary>
		public void Clear()
		{
			RemoveFromFront(m_count);
		}

		/// <summary>
		/// Gets the enumerator.
		/// </summary>
		/// <returns>The enumerator.</returns>
		public IEnumerator<T> GetEnumerator()
		{
			var version = m_version;
			for (var i = 0; i < m_count; i++)
			{
				yield return m_buffer[Map(i)];
				if (version != m_version)
					throw new InvalidOperationException("The queue was modified while enumerating");
			}
		}

		/// <summary>
		/// Gets the enumerator.
		/// </summary>
		/// <returns>The enumerator.</returns>
		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}
	}
}
