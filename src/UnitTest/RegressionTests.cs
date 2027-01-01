using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using CoCoL;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ThreadPool = CoCoL.ThreadPool;
using Timeout = CoCoL.Timeout;

namespace UnitTest
{
	/// <summary>
	/// Tests that cover defects found during a review of the library.
	/// Each test fails on the code as it was before the matching fix.
	/// </summary>
	[TestClass]
	public class RegressionTests
	{
		/// <summary>
		/// The time to wait for something that is expected to complete
		/// </summary>
		private const int WAIT_MS = 5000;

		/// <summary>
		/// A two-phase offer where the test decides the answer
		/// </summary>
		private class ToggleOffer : ITwoPhaseOffer
		{
			public volatile bool Accept = true;
			public int Commits;
			public int Withdraws;

			public Task<bool> OfferAsync(object caller)
			{
				return Task.FromResult(Accept);
			}

			public Task CommitAsync(object caller)
			{
				Interlocked.Increment(ref Commits);
				return Task.FromResult(true);
			}

			public Task WithdrawAsync(object caller)
			{
				Interlocked.Increment(ref Withdraws);
				return Task.FromResult(true);
			}
		}

		private static async Task<bool> Within(Task task, int ms = WAIT_MS)
		{
			return await Task.WhenAny(task, Task.Delay(ms)) == task;
		}

		private static async Task<Exception> Catch(Task task, int ms = WAIT_MS)
		{
			if (!await Within(task, ms))
				throw new UnittestException("The task did not complete in time");

			try
			{
				await task;
				return null;
			}
			catch (Exception ex)
			{
				return ex;
			}
		}

		#region Channel buffer handling

		[TestMethod]
		public async Task DeclinedBufferedWriteDoesNotOccupyBufferSlot()
		{
			var c = ChannelManager.CreateChannel<int>(buffersize: 1);
			var offer = new ToggleOffer() { Accept = false };

			var declined = await Catch(c.WriteAsync(1, offer));
			TestAssert.IsInstanceOf<OperationCanceledException>(declined);

			// The buffer is empty, so this write must complete without a reader
			Assert.IsTrue(await Within(c.WriteAsync(2)), "The declined write is still occupying the buffer");
			Assert.AreEqual(2, await c.ReadAsync(TimeSpan.FromSeconds(5)));
			Assert.AreEqual(0, offer.Commits);
		}

		[TestMethod]
		public async Task WriterDeclinedWhenBufferSlotIsReleasedIsSignalled()
		{
			var c = ChannelManager.CreateChannel<int>(buffersize: 1);
			var offer = new ToggleOffer();

			await c.WriteAsync(1);
			var waiting = c.WriteAsync(2, offer);
			var last = c.WriteAsync(3);
			Assert.IsFalse(waiting.IsCompleted);

			// The waiting writer gives up, and is asked when the slot becomes free
			offer.Accept = false;
			Assert.AreEqual(1, await c.ReadAsync(TimeSpan.FromSeconds(5)));

			TestAssert.IsInstanceOf<OperationCanceledException>(await Catch(waiting));

			// The writer behind the one that gave up gets the slot instead
			Assert.IsTrue(await Within(last), "The next writer was not moved into the buffer");
			Assert.AreEqual(3, await c.ReadAsync(TimeSpan.FromSeconds(5)));
		}

		[TestMethod]
		public async Task LargeBufferKeepsOrder()
		{
			const int SIZE = 5000;
			var c = ChannelManager.CreateChannel<int>(buffersize: SIZE);

			for (var i = 0; i < SIZE; i++)
				await c.WriteAsync(i);

			// Writers beyond the buffer are released one by one
			var extra = Enumerable.Range(SIZE, 100).Select(x => c.WriteAsync(x)).ToArray();
			Assert.IsFalse(extra[0].IsCompleted);

			for (var i = 0; i < SIZE + 100; i++)
				Assert.AreEqual(i, await c.ReadAsync(TimeSpan.FromSeconds(5)));

			Assert.IsTrue(await Within(Task.WhenAll(extra)));
			Assert.IsFalse((await c.TryReadAsync()).Key);
		}

		#endregion

		#region Timeouts and cancellation

		[TestMethod]
		public async Task CompletedTimedRequestsDoNotAccumulateExpirationCallbacks()
		{
			var c = ChannelManager.CreateChannel<int>();
			var before = ExpirationManager.PendingExpirationCount;

			for (var i = 0; i < 200; i++)
			{
				var r = c.ReadAsync(TimeSpan.FromMinutes(10));
				await c.WriteAsync(i);
				Assert.AreEqual(i, await r);
			}

			var added = ExpirationManager.PendingExpirationCount - before;
			Assert.IsTrue(added <= 5, $"{added} expiration callbacks were left behind by 200 completed reads");
		}

		[TestMethod]
		public async Task CompletedMultiChannelRequestsRemoveTheirExpirationCallback()
		{
			var c1 = ChannelManager.CreateChannel<int>();
			var c2 = ChannelManager.CreateChannel<int>();
			var before = ExpirationManager.PendingExpirationCount;

			for (var i = 0; i < 200; i++)
			{
				var r = MultiChannelAccess.ReadFromAnyAsync(TimeSpan.FromMinutes(10), c1, c2);
				await (i % 2 == 0 ? c1 : c2).WriteAsync(i);
				Assert.AreEqual(i, (await r).Value);
			}

			var added = ExpirationManager.PendingExpirationCount - before;
			Assert.IsTrue(added <= 5, $"{added} expiration callbacks were left behind by 200 completed reads");
		}

		[TestMethod]
		public async Task VeryLongTimeoutsAreAccepted()
		{
			var c = ChannelManager.CreateChannel<int>();

			// Longer than a single timer can wait
			var r = c.ReadAsync(TimeSpan.FromDays(100));
			await c.WriteAsync(1);
			Assert.AreEqual(1, await r);

			// Longer than a date can represent
			r = c.ReadAsync(TimeSpan.MaxValue);
			await c.WriteAsync(2);
			Assert.AreEqual(2, await r);

			var w = c.WriteAsync(3, TimeSpan.MaxValue);
			Assert.AreEqual(3, await c.ReadAsync());
			await w;
		}

		[TestMethod]
		public async Task ExpirationInThePastFiresEvenIfALaterTimerIsPending()
		{
			Action later = () => { };
			var laterTime = DateTime.Now.AddSeconds(30);
			ExpirationManager.AddExpirationCallback(laterTime, later);

			var fired = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			ExpirationManager.AddExpirationCallback(DateTime.Now.AddSeconds(-1), () => fired.TrySetResult(true));

			Assert.IsTrue(await Within(fired.Task, 2000), "The expired callback was held back by the pending timer");

			// Callbacks can be removed again, but only once
			Assert.IsTrue(ExpirationManager.RemoveExpirationCallback(laterTime, later));
			Assert.IsFalse(ExpirationManager.RemoveExpirationCallback(laterTime, later));
		}

		[TestMethod]
		public async Task AbsoluteTimeoutGivenInUtcIsRespected()
		{
			var c = ChannelManager.CreateChannel<int>();

			var sw = Stopwatch.StartNew();
			var ex = await Catch(c.ReadAsync(new TimeoutOffer(DateTime.UtcNow.AddMilliseconds(300))));
			sw.Stop();

			TestAssert.IsInstanceOf<TimeoutException>(ex);
			Assert.IsTrue(sw.ElapsedMilliseconds >= 200, $"Timed out after only {sw.ElapsedMilliseconds} ms");
		}

		[TestMethod]
		public void RelativeTimeoutIsReportedInLocalTime()
		{
			var offer = new TimeoutOffer(TimeSpan.FromMinutes(5));
			var diff = offer.Expires - DateTime.Now.AddMinutes(5);
			Assert.IsTrue(Math.Abs(diff.TotalSeconds) < 5, $"Expiration is off by {diff}");

			Assert.AreEqual(Timeout.InfiniteDateTime, new TimeoutOffer(Timeout.Infinite).Expires);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		private static WeakReference UseChannelWithToken(CancellationToken token)
		{
			var c = ChannelManager.CreateChannel<int>();
			var r = c.ReadAsync(token);
			var w = c.WriteAsync(1, TimeSpan.FromMinutes(1), token);
			Assert.IsTrue(Task.WhenAll(r, w).Wait(WAIT_MS));

			// A request that is still waiting when the channel retires is also cleaned up
			var pending = c.ReadAsync(token);
			c.Retire();
			try { pending.Wait(WAIT_MS); } catch { }

			return new WeakReference(c);
		}

		[TestMethod]
		public async Task CompletedRequestsDoNotStayRegisteredOnTheCancellationToken()
		{
			using (var cts = new CancellationTokenSource())
			{
				var reference = UseChannelWithToken(cts.Token);

				// The registration is removed right after the request completes
				for (var i = 0; i < 100 && reference.IsAlive; i++)
				{
					await Task.Delay(20);
					GC.Collect();
					GC.WaitForPendingFinalizers();
					GC.Collect();
				}

				Assert.IsFalse(reference.IsAlive, "The channel is kept alive by the cancellation token");
				GC.KeepAlive(cts);
			}
		}

		[TestMethod]
		public async Task TryReadAndTryWriteReportTimeoutAndCancellation()
		{
			var c = ChannelManager.CreateChannel<int>();

			Assert.IsFalse((await c.TryReadAsync()).Key);
			Assert.IsFalse(await c.TryWriteAsync(1));
			Assert.IsFalse((await c.TryReadAsync(TimeSpan.FromMilliseconds(50))).Key);
			Assert.IsFalse(await c.TryWriteAsync(1, TimeSpan.FromMilliseconds(50)));

			using (var cts = new CancellationTokenSource())
			{
				var r = c.TryReadAsync(TimeSpan.FromMinutes(1), cts.Token);
				var w = ChannelManager.CreateChannel<int>().TryWriteAsync(1, TimeSpan.FromMinutes(1), cts.Token);
				cts.Cancel();

				TestAssert.IsInstanceOf<OperationCanceledException>(await Catch(r));
				TestAssert.IsInstanceOf<OperationCanceledException>(await Catch(w));
			}

			var pending = c.TryReadAsync(TimeSpan.FromSeconds(30));
			Assert.IsTrue(await c.TryWriteAsync(7, TimeSpan.FromSeconds(5)));
			var res = await pending;
			Assert.IsTrue(res.Key);
			Assert.AreEqual(7, res.Value);

			await c.RetireAsync();
			TestAssert.IsInstanceOf<RetiredException>(await Catch(c.TryReadAsync()));
		}

		#endregion

		#region Multi channel access

		[TestMethod]
		public async Task TimeoutDoesNotOverruleAnOfferThatIsBeingCommitted()
		{
			var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			var offer = new SingleOffer<int>(tcs, DateTime.UtcNow.AddMilliseconds(50));
			var channel = new object();

			// A channel starts the two-phase sequence, and then the timeout occurs
			Assert.IsTrue(await offer.OfferAsync(channel));
			offer.ProbePhaseComplete();
			await Task.Delay(300);

			Assert.IsFalse(tcs.Task.IsCompleted, "The timeout was reported while the offer was outstanding");

			// The channel completes the operation, so the timeout must not be reported
			await offer.CommitAsync(channel);
			await Task.Delay(100);
			Assert.IsFalse(tcs.Task.IsCompleted, "The timeout was reported for a committed offer");
			Assert.IsTrue(offer.IsTaken);
			Assert.IsFalse(await offer.OfferAsync(new object()));
		}

		[TestMethod]
		public async Task TimeoutDuringAnOfferIsReportedWhenTheOfferIsWithdrawn()
		{
			var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			var offer = new SingleOffer<int>(tcs, DateTime.UtcNow.AddMilliseconds(50));
			var channel = new object();

			Assert.IsTrue(await offer.OfferAsync(channel));
			offer.ProbePhaseComplete();
			await Task.Delay(300);
			Assert.IsFalse(tcs.Task.IsCompleted);

			// Another channel asks while the first offer is outstanding
			var queued = offer.OfferAsync(new object());
			Assert.IsFalse(await queued, "No new offers can be made once the timeout has occurred");

			await offer.WithdrawAsync(channel);
			TestAssert.IsInstanceOf<TimeoutException>(await Catch(tcs.Task));
			Assert.IsFalse(await offer.OfferAsync(new object()));
		}

		[TestMethod]
		public async Task FailingCommitCallbackReleasesTheOffer()
		{
			var offer = new SingleOffer<int>();
			offer.SetCommitCallback(_ => throw new InvalidOperationException("callback"));

			var first = new object();
			Assert.IsTrue(await offer.OfferAsync(first));
			var queued = offer.OfferAsync(new object());
			Assert.IsFalse(queued.IsCompleted);

			TestAssert.Throws<InvalidOperationException>(() => { offer.CommitAsync(first); });

			// The queued offer is answered instead of waiting forever
			Assert.IsTrue(await Within(queued));
			Assert.IsFalse(await queued);
		}

		[TestMethod]
		public void TryWriteToAnyReportsTheResult()
		{
			var unbuffered = ChannelManager.CreateChannel<int>();
			var buffered = ChannelManager.CreateChannel<int>(buffersize: 1);
			var set = new MultiChannelSetWrite<int>(unbuffered, buffered);

			IWriteChannel<int> used;
			Assert.IsTrue(set.TryWriteToAny(5, out used));
			Assert.AreSame(buffered, used);
			Assert.AreEqual(5, buffered.Read(TimeSpan.FromSeconds(5)));

			// Fill the buffer, so nobody can accept the write
			buffered.Write(6);
			Assert.IsFalse(set.TryWriteToAny(7, out used));
			Assert.IsNull(used);
			Assert.IsFalse(set.TryWriteToAny(7));
		}

		[TestMethod]
		public async Task FairSetWorksWithChannelEnds()
		{
			var c1 = ChannelManager.CreateChannel<int>(buffersize: 10);
			var c2 = ChannelManager.CreateChannel<int>(buffersize: 10);
			for (var i = 0; i < 10; i++)
			{
				await c1.WriteAsync(1);
				await c2.WriteAsync(2);
			}

			// The set holds wrappers, which are not the instances the channels report
			var set = new MultiChannelSetRead<int>(MultiChannelPriority.Fair, c1.AsReadOnly(), c2.AsReadOnly());

			var counts = new int[3];
			for (var i = 0; i < 10; i++)
			{
				var t = set.ReadFromAnyAsync(TimeSpan.FromSeconds(5));
				Assert.IsTrue(await Within(t), "The fair read did not complete");
				counts[(await t).Value]++;
			}

			Assert.AreEqual(5, counts[1], "The fair set did not balance the reads");
			Assert.AreEqual(5, counts[2], "The fair set did not balance the reads");
		}

		[TestMethod]
		public async Task FairWriteSetBalancesAndKeepsCallerOrder()
		{
			var channels = new IWriteChannel<int>[] { ChannelManager.CreateChannel<int>(buffersize: 10), ChannelManager.CreateChannel<int>(buffersize: 10) };
			var original = (IWriteChannel<int>[])channels.Clone();
			var set = new MultiChannelSetWrite<int>(MultiChannelPriority.Fair, channels);

			var counts = new Dictionary<IWriteChannel<int>, int>() { { channels[0], 0 }, { channels[1], 0 } };
			for (var i = 0; i < 10; i++)
				counts[await set.WriteToAnyAsync(i, TimeSpan.FromSeconds(5))]++;

			Assert.AreEqual(5, counts[original[0]]);
			Assert.AreEqual(5, counts[original[1]]);

			// The set keeps its own order, and leaves the array it was given alone
			CollectionAssert.AreEqual(original, channels);
		}

		[TestMethod]
		public async Task WhenAnyNonCancelledLeavesTheInputAlone()
		{
			var cancelled = new TaskCompletionSource<bool>();
			cancelled.SetCanceled();
			var completed = Task.FromResult(true);

			var list = new List<Task>() { cancelled.Task, completed };
			var res = await list.WhenAnyNonCancelled();

			Assert.AreSame(completed, res);
			Assert.AreEqual(2, list.Count, "The list passed in was modified");

			TestAssert.IsInstanceOf<OperationCanceledException>(await Catch(new List<Task>() { cancelled.Task }.WhenAnyNonCancelled()));
			TestAssert.IsInstanceOf<OperationCanceledException>(await Catch(new List<Task>().WhenAnyNonCancelled()));
		}

		#endregion

		#region Broadcast channels

		[TestMethod]
		public async Task BroadcastCommitsTheTwoPhaseOffers()
		{
			var broadcast = ChannelManager.CreateChannel<int>(broadcast: true);
			var other = ChannelManager.CreateChannel<int>();
			var end = broadcast.AsReadOnly();

			var commits = 0;
			var read = MultiChannelAccess.ReadFromAnyAsync<int>(
				_ => Interlocked.Increment(ref commits),
				new IReadChannel<int>[] { end, other },
				TimeSpan.FromSeconds(30),
				MultiChannelPriority.First);

			var writeoffer = new ToggleOffer();
			var write = broadcast.WriteAsync(7, writeoffer);

			Assert.IsTrue(await Within(Task.WhenAll(read, write)));
			Assert.AreEqual(7, (await read).Value);
			Assert.AreSame(end, (await read).Channel);

			Assert.AreEqual(1, commits, "The reader offer was not committed");
			Assert.AreEqual(1, writeoffer.Commits, "The writer offer was not committed");

			// The other channel is not blocked by the completed request
			Assert.IsFalse(await other.TryWriteAsync(1, TimeSpan.FromMilliseconds(100)));
		}

		[TestMethod]
		public async Task BroadcastDoesNotDeliverToReadersThatDecline()
		{
			var broadcast = ChannelManager.CreateChannel<int>(broadcast: true);
			var end1 = broadcast.AsReadOnly();
			var end2 = broadcast.AsReadOnly();

			var declining = end1.ReadAsync(new ToggleOffer() { Accept = false });
			var waiting = end2.ReadAsync();
			var write = broadcast.WriteAsync(42);

			// The declining reader is removed, and does not get the value
			TestAssert.IsInstanceOf<OperationCanceledException>(await Catch(declining));

			// With only one of two readers left, the broadcast has to wait
			await Task.Delay(100);
			Assert.IsFalse(write.IsCompleted, "The broadcast completed without all readers");
			Assert.IsFalse(waiting.IsCompleted);

			var retry = end1.ReadAsync();
			Assert.IsTrue(await Within(Task.WhenAll(write, waiting, retry)));
			Assert.AreEqual(42, await waiting);
			Assert.AreEqual(42, await retry);
		}

		[TestMethod]
		public async Task BroadcastMinimumAndBarrierCanBeChanged()
		{
			var broadcast = (BroadcastingChannel<int>)ChannelManager.CreateChannel<int>(broadcast: true, broadcastMinimum: 2, initialBroadcastBarrier: 2);

			await broadcast.SetMinimumReadersAsync(3);
			Assert.AreEqual(3, broadcast.MinimumReaders);

			await broadcast.SetNextBarrierCountAsync(3);
			Assert.AreEqual(3, broadcast.NextBarrierCount);

			// The limit on waiting readers is still enforced, using the new value
			var limited = (BroadcastingChannel<int>)ChannelManager.CreateChannel<int>(broadcast: true, maxPendingReaders: 2);
			TestAssert.IsInstanceOf<ArgumentOutOfRangeException>(await Catch(limited.SetMinimumReadersAsync(3)));
			TestAssert.IsInstanceOf<ArgumentOutOfRangeException>(await Catch(limited.SetNextBarrierCountAsync(3)));
			await limited.SetMinimumReadersAsync(2);
		}

		[TestMethod]
		public async Task BufferedBroadcastChannelCompletesRetirement()
		{
			var broadcast = ChannelManager.CreateChannel<int>(broadcast: true, buffersize: 2);
			var end = broadcast.AsReadOnly();

			await broadcast.WriteAsync(1);
			await broadcast.WriteAsync(2);
			await broadcast.RetireAsync();

			// The buffered values are still delivered, and then the channel is retired
			Assert.AreEqual(1, await end.ReadAsync(TimeSpan.FromSeconds(5)));
			Assert.AreEqual(2, await end.ReadAsync(TimeSpan.FromSeconds(5)));
			Assert.IsTrue(await broadcast.IsRetiredAsync);
			TestAssert.IsInstanceOf<RetiredException>(await Catch(end.ReadAsync(TimeSpan.FromSeconds(5))));
		}

		#endregion

		#region Wrapping channels

		[TestMethod]
		public async Task RateLimitingChannelLimitsTheRate()
		{
			var c = new RateLimitingChannel<int>(ChannelManager.CreateChannel<int>(buffersize: 100), 5, 5);

			var sw = Stopwatch.StartNew();
			for (var i = 0; i < 5; i++)
				await c.WriteAsync(i);
			Assert.IsTrue(sw.ElapsedMilliseconds < 800, "The writes within the limit were delayed");

			await c.WriteAsync(5);
			Assert.IsTrue(sw.ElapsedMilliseconds >= 800, $"Six writes with a limit of five per second took only {sw.ElapsedMilliseconds} ms");

			sw.Restart();
			for (var i = 0; i < 6; i++)
				Assert.AreEqual(i, await c.ReadAsync());
			Assert.IsTrue(sw.ElapsedMilliseconds >= 800, $"Six reads with a limit of five per second took only {sw.ElapsedMilliseconds} ms");
		}

		[TestMethod]
		public async Task ProfilingChannelReportsMinimumDelay()
		{
			var c = new ProfilingChannel<int>(ChannelManager.CreateChannel<int>());
			Assert.IsTrue(c.ReportStats().Contains("Read : 0, 0 /"), "An unused channel should report a zero minimum");

			var r = c.ReadAsync();
			await Task.Delay(50);
			await c.WriteAsync(1);
			await r;

			var line = c.ReportStats().Split('\n').First(x => x.Contains("Read :"));
			var min = long.Parse(line.Split(':')[1].Split(',')[1].Split('/')[0].Trim());
			Assert.IsTrue(min >= TimeSpan.FromMilliseconds(20).Ticks, $"The minimum read delay was reported as {min} ticks");
		}

		#endregion

		#region Skeletons and task pools

		[TestMethod]
		public async Task CollectRespectsTheParallelLimit()
		{
			foreach (var limit in new[] { 1, 3 })
			{
				var c = ChannelManager.CreateChannel<int>(buffersize: 12);
				for (var i = 0; i < 12; i++)
					await c.WriteAsync(i);
				await c.RetireAsync();

				int current = 0, max = 0, handled = 0;
				var sync = new object();
				var order = new List<int>();

				var t = Skeletons.CollectAsync(c, async x =>
				{
					lock (sync)
					{
						current++;
						max = Math.Max(max, current);
						order.Add(x);
					}

					await Task.Delay(20);

					lock (sync)
					{
						current--;
						handled++;
					}
				}, limit);

				Assert.IsTrue(await Within(t, 20000));
				await t;

				Assert.AreEqual(12, handled);
				Assert.AreEqual(limit, max, $"Limit {limit} was not respected");
				if (limit == 1)
					CollectionAssert.AreEqual(Enumerable.Range(0, 12).ToList(), order, "Sequential handling must keep the order");
			}

			TestAssert.Throws<ArgumentOutOfRangeException>(() => { Skeletons.CollectAsync(ChannelManager.CreateChannel<int>(), x => Task.FromResult(true), 0); });
		}

		[TestMethod]
		public async Task CollectReportsHandlerFailures()
		{
			var c = ChannelManager.CreateChannel<int>(buffersize: 2);
			await c.WriteAsync(1);

			var t = Skeletons.CollectAsync(c, async x =>
			{
				await Task.Yield();
				throw new InvalidOperationException("handler failed");
			});

			TestAssert.IsInstanceOf<InvalidOperationException>(await Catch(t));
		}

		[TestMethod]
		public async Task TransformStopsWhenTheOutputIsRetired()
		{
			var input = ChannelManager.CreateChannel<int>();
			var output = ChannelManager.CreateChannel<int>();

			var t = Skeletons.TransformAsync(input, output, x => x * 2);

			await input.WriteAsync(1);
			Assert.AreEqual(2, await output.ReadAsync(TimeSpan.FromSeconds(5)));

			// Retiring the output stops the process, which in turn leaves the input
			await output.RetireAsync();
			input.WriteNoWait(2);

			Assert.IsTrue(await Within(t), "The transform kept running after the output was retired");
			await t;
		}

		[TestMethod]
		public async Task GatherKeepsRunningWhenOneInputRetires()
		{
			var a = ChannelManager.CreateChannel<int>();
			var b = ChannelManager.CreateChannel<int>();
			var c = ChannelManager.CreateChannel<int>();
			var output = ChannelManager.CreateChannel<int>();

			var t = Skeletons.GatherAsync(new IReadChannel<int>[] { a, b, c }, output);

			await a.WriteAsync(1, TimeSpan.FromSeconds(5));
			Assert.AreEqual(1, await output.ReadAsync(TimeSpan.FromSeconds(5)));

			// Only the retired input is dropped
			await c.RetireAsync();
			await Task.Delay(100);

			await b.WriteAsync(2, TimeSpan.FromSeconds(5));
			Assert.AreEqual(2, await output.ReadAsync(TimeSpan.FromSeconds(5)));
			await a.WriteAsync(3, TimeSpan.FromSeconds(5));
			Assert.AreEqual(3, await output.ReadAsync(TimeSpan.FromSeconds(5)));

			await a.RetireAsync();
			await b.RetireAsync();
			Assert.IsTrue(await Within(t));
			await t;
		}

		[TestMethod]
		public async Task TaskPoolReportsErrorsFromTheLastTasks()
		{
			var failed = new List<int>();

			// All tasks fit in the pool, so none are inspected before the shutdown
			await TaskPool.RunParallelAsync(
				new[] { 1, 2, 3 },
				async x =>
				{
					await Task.Yield();
					if (x != 2)
						throw new InvalidOperationException("failed");
				},
				(x, ex) =>
				{
					lock (failed)
						failed.Add(x);
				},
				maxparallel: 10);

			CollectionAssert.AreEquivalent(new[] { 1, 3 }, failed);
		}

		[TestMethod]
		public async Task TaskPoolFromChannelWaitsForRunningHandlers()
		{
			var c = ChannelManager.CreateChannel<int>(buffersize: 3);
			for (var i = 0; i < 3; i++)
				await c.WriteAsync(i);
			await c.RetireAsync();

			var done = 0;
			var failed = 0;
			await TaskPool.RunParallelAsync(
				c,
				async x =>
				{
					await Task.Delay(200);
					Interlocked.Increment(ref done);
					if (x == 0)
						throw new InvalidOperationException("failed");
				},
				10,
				(x, ex) =>
				{
					Interlocked.Increment(ref failed);
					return Task.FromResult(true);
				});

			Assert.AreEqual(3, done, "The pool reported completion while handlers were running");
			Assert.AreEqual(1, failed, "The failure of a handler was not reported");
		}

		[TestMethod]
		public async Task TaskPoolValidatesAndTerminates()
		{
			TestAssert.Throws<ArgumentOutOfRangeException>(() => new TaskPool<int>(0));

			var pool = new TaskPool<int>(2);
			var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			await pool.Run(1, () => gate.Task);
			Assert.AreEqual(1, pool.ActiveCount);

			var shutdown = pool.ShutdownAsync();
			Assert.IsFalse(shutdown.IsCompleted);
			TestAssert.IsInstanceOf<ObjectDisposedException>(await Catch(pool.Run(2, () => Task.FromResult(true))));

			gate.SetResult(true);
			Assert.IsTrue(await Within(shutdown));

			// Disposing again is harmless
			pool.Dispose();
			await pool.FinishedAsync();
		}

		#endregion

		#region Scopes and helpers

		private class Holder
		{
			[ChannelName("regression-autowire")]
			public IChannel<int> Channel = null;
		}

		[TestMethod]
		public void AutoWireUsesTheSuppliedScope()
		{
			using (var target = new IsolatedChannelScope())
			{
				var expected = target.GetOrCreate<int>("regression-autowire");

				using (new IsolatedChannelScope())
				{
					var item = new Holder();
					AutomationExtensions.AutoWireChannels<Holder>(item, target);
					Assert.AreSame(expected, item.Channel, "The channel was not created in the supplied scope");
				}
			}
		}

		[TestMethod]
		public async Task ScopesCanBeReadFromContextsThatOutliveThem()
		{
			var channelParent = ChannelScope.Current;
			var executionParent = ExecutionScope.Current;
			var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

			Task<ChannelScope> channelScope;
			Task<ExecutionScope> executionScope;

			using (new ChannelScope())
			using (new ExecutionScope(ThreadPool.DEFAULT_THREADPOOL))
			{
				Assert.AreNotSame(channelParent, ChannelScope.Current);
				Assert.AreNotSame(executionParent, ExecutionScope.Current);

				// These tasks capture the scopes, but read them after the scopes are disposed
				channelScope = Task.Run(async () => { await gate.Task; return ChannelScope.Current; });
				executionScope = Task.Run(async () => { await gate.Task; return ExecutionScope.Current; });
			}

			Assert.AreSame(channelParent, ChannelScope.Current);
			Assert.AreSame(executionParent, ExecutionScope.Current);

			gate.SetResult(true);
			Assert.AreSame(channelParent, await channelScope);
			Assert.AreSame(executionParent, await executionScope);
		}

		[TestMethod]
		public void DisposedChannelScopeRejectsNewChannels()
		{
			var scope = new ChannelScope();
			scope.Dispose();

			// Disposing twice is harmless
			scope.Dispose();

			TestAssert.Throws<ObjectDisposedException>(() => scope.GetOrCreate<int>("regression-disposed"));
		}

		[TestMethod]
		public void ExceptionClassificationHelpers()
		{
			Assert.IsTrue(new TimeoutException().IsTimeoutException());
			Assert.IsTrue(new AggregateException(new TimeoutException()).IsTimeoutException());
			Assert.IsFalse(new RetiredException("x").IsTimeoutException());
			Assert.IsFalse(new AggregateException().IsTimeoutException());

			Assert.IsTrue(new RetiredException("x").IsRetiredException());
			Assert.IsTrue(new AggregateException(new RetiredException("x")).IsRetiredException());
			Assert.IsFalse(new TimeoutException().IsRetiredException());
			Assert.IsFalse(new AggregateException().IsRetiredException());
		}

		[TestMethod]
		public async Task SystemThreadPoolRunsItems()
		{
			TestAssert.Throws<ArgumentNullException>(() => ThreadPool.DEFAULT_THREADPOOL.QueueItem((Action)null));

			var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			ThreadPool.DEFAULT_THREADPOOL.QueueItem(() => tcs.TrySetResult(true));
			Assert.IsTrue(await Within(tcs.Task));

			await ThreadPool.DEFAULT_THREADPOOL.QueueTask(() => { });
			TestAssert.IsInstanceOf<InvalidOperationException>(await Catch(ThreadPool.DEFAULT_THREADPOOL.QueueTask(() => throw new InvalidOperationException())));
		}

		[TestMethod]
		public async Task AsyncLockIsExclusive()
		{
			var lck = new AsyncLock();
			var inside = 0;
			var max = 0;
			var total = 0;

			await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
			{
				for (var i = 0; i < 100; i++)
					using (await lck.LockAsync())
					{
						max = Math.Max(max, Interlocked.Increment(ref inside));
						total++;
						if (i % 25 == 0)
							await Task.Yield();
						Interlocked.Decrement(ref inside);
					}
			})));

			Assert.AreEqual(1, max);
			Assert.AreEqual(2000, total);
		}

		[TestMethod]
		public async Task UntypedAccessWorksForMultipleTypes()
		{
			var ints = (IUntypedChannel)ChannelManager.CreateChannel<int>(buffersize: 1);
			var strings = (IUntypedChannel)ChannelManager.CreateChannel<string>(buffersize: 1);

			// The accessors are cached by type, so use each type more than once
			for (var i = 0; i < 3; i++)
			{
				await ints.WriteAsync(i);
				await strings.WriteAsync("v" + i);
				Assert.AreEqual(i, await ints.ReadAsync());
				Assert.AreEqual("v" + i, await strings.ReadAsync());
			}
		}

		#endregion
	}
}
