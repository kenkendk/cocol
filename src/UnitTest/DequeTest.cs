using System;
using System.Collections.Generic;
using System.Linq;
using CoCoL;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTest
{
	/// <summary>
	/// Tests for the queue used to hold pending channel requests
	/// </summary>
	[TestClass]
	public class DequeTest
	{
		private static void AssertSame(List<int> expected, Deque<int> actual)
		{
			Assert.AreEqual(expected.Count, actual.Count, "Count differs");
			for (var i = 0; i < expected.Count; i++)
				Assert.AreEqual(expected[i], actual[i], $"Element {i} differs");

			CollectionAssert.AreEqual(expected, actual.ToList(), "Enumeration differs");
		}

		[TestMethod]
		public void TestFifoWrapsAround()
		{
			var d = new Deque<int>();
			var model = new List<int>();

			// Repeatedly adding and removing moves the head around the buffer
			for (var i = 0; i < 1000; i++)
			{
				d.Add(i);
				model.Add(i);
				if (i % 3 != 0)
				{
					d.RemoveAt(0);
					model.RemoveAt(0);
				}

				if (i % 50 == 0)
					AssertSame(model, d);
			}

			AssertSame(model, d);
		}

		[TestMethod]
		public void TestRandomOperationsMatchList()
		{
			var rnd = new Random(42);
			var d = new Deque<int>();
			var model = new List<int>();

			for (var i = 0; i < 20000; i++)
			{
				var op = rnd.Next(10);
				if (op < 4 || model.Count == 0)
				{
					d.Add(i);
					model.Add(i);
				}
				else if (op < 6)
				{
					d.RemoveAt(0);
					model.RemoveAt(0);
				}
				else if (op < 8)
				{
					var ix = rnd.Next(model.Count);
					d.RemoveAt(ix);
					model.RemoveAt(ix);
				}
				else if (op < 9)
				{
					var ix = rnd.Next(model.Count);
					d[ix] = -i;
					model[ix] = -i;
				}
				else
				{
					var n = rnd.Next(model.Count + 1);
					d.RemoveFromFront(n);
					model.RemoveRange(0, n);
				}

				if (i % 500 == 0)
					AssertSame(model, d);
			}

			AssertSame(model, d);
		}

		[TestMethod]
		public void TestRemoveLastAndClear()
		{
			var d = new Deque<int>(2);
			for (var i = 0; i < 10; i++)
				d.Add(i);

			d.RemoveAt(d.Count - 1);
			d.RemoveAt(d.Count - 2);
			CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 8 }, d.ToList());

			d.Clear();
			Assert.AreEqual(0, d.Count);

			d.Add(7);
			Assert.AreEqual(7, d[0]);
		}

		[TestMethod]
		public void TestInvalidIndexThrows()
		{
			var d = new Deque<int>();
			TestAssert.Throws<ArgumentOutOfRangeException>(() => d.RemoveAt(0));
			TestAssert.Throws<ArgumentOutOfRangeException>(() => { var x = d[0]; });

			d.Add(1);
			TestAssert.Throws<ArgumentOutOfRangeException>(() => d.RemoveAt(1));
			TestAssert.Throws<ArgumentOutOfRangeException>(() => d.RemoveAt(-1));
			TestAssert.Throws<ArgumentOutOfRangeException>(() => d.RemoveFromFront(2));
		}

		[TestMethod]
		public void TestModifyWhileEnumeratingThrows()
		{
			var d = new Deque<int>();
			d.Add(1);
			d.Add(2);

			TestAssert.Throws<InvalidOperationException>(() =>
			{
				foreach (var n in d)
					d.Add(n);
			});
		}
	}
}
