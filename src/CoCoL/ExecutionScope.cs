using System;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace CoCoL
{
	/// <summary>
	/// A scope that defines how to execute tasks that await a channel
	/// </summary>
	public class ExecutionScope : IDisposable, IFinishAbleThreadPool
	{
		/// <summary>
		/// The root scope, where all other scopes descend from
		/// </summary>
		public static readonly ExecutionScope Root;

		/// <summary>
		/// The lock object
		/// </summary>
		protected static readonly object __lock;

		/// <summary>
		/// Lookup table for scopes
		/// </summary>
		protected static readonly Dictionary<string, ExecutionScope> __scopes = new Dictionary<string, ExecutionScope>();

		/// <summary>
		/// The key used to assign the current scope into the current call-context
		/// </summary>
		protected const string LOGICAL_CONTEXT_KEY = "CoCoL:ExecutionScope";

		/// <summary>
		/// The thread pool used to execute requests
		/// </summary>
		protected IThreadPool m_threadPool;

		/// <summary>
		/// True if this instance is disposed, false otherwise
		/// </summary>
		protected volatile bool m_isDisposed = false;

		/// <summary>
		/// The key for this instance
		/// </summary>
		private readonly string m_instancekey = Guid.NewGuid().ToString("N");

		/// <summary>
		/// The parent scope, or null if this is the root scope
		/// </summary>
		/// <value>The parent scope.</value>
		public ExecutionScope ParentScope { get; private set; }

		/// <summary>
		/// A flag indicating if the currently active thread pool is a limiting thread pool
		/// </summary>
		public bool IsLimitingPool { get; private set; }

		/// <summary>
		/// Static initializer to control the creation order
		/// </summary>
		static ExecutionScope()
		{
			__lock = new object();
			Root = new ExecutionScope(null, ThreadPool.DEFAULT_THREADPOOL);
			__scopes[Root.m_instancekey] = Root;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.ExecutionScope"/> class.
		/// </summary>
		/// <param name="threadPool">The thread pool to use.</param>
		public ExecutionScope(IThreadPool threadPool)
			: this(Current, threadPool)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="CoCoL.ExecutionScope"/> class.
		/// </summary>
		/// <param name="parent">The parent scope.</param>
		/// <param name="threadPool">The thread pool implementation.</param>
		private ExecutionScope(ExecutionScope parent, IThreadPool threadPool)
		{
			if (threadPool == null)
				throw new ArgumentNullException(nameof(threadPool));

			ParentScope = parent;
			m_threadPool = threadPool;
			IsLimitingPool = threadPool is ILimitingThreadPool;
			lock (__lock)
				__scopes[m_instancekey] = this;
			Current = this;
		}


		/// <summary>
		/// Puts an item into the work queue
		/// </summary>
		/// <param name="a">The work item.</param>
		public void QueueItem(Action a)
		{
			m_threadPool.QueueItem(a);
		}

		/// <summary>
		/// Puts an item into the work queue
		/// </summary>
		/// <param name="a">The work item.</param>
		/// <param name="item">An optional callback parameter.</param>
		public void QueueItem(System.Threading.WaitCallback a, object item = null)
		{
			m_threadPool.QueueItem(a, item);
		}

		/// <summary>
		/// Puts an item into the work queue
		/// </summary>
		/// <param name="a">The work item.</param>
		/// <returns>The awaitable task.</returns>
		public Task QueueTask(Action a)
		{
			return m_threadPool.QueueTask(a);
		}

		/// <summary>
		/// Ensures that the threadpool is finished or throws an exception.
		/// If the underlying threadpool does not support finishing, this call does nothing
		/// </summary>
		/// <param name="waittime">The maximum time to wait for completion.</param>
		public Task EnsureFinishedAsync(TimeSpan waittime = default(TimeSpan))
		{
			if (m_threadPool is IFinishAbleThreadPool)
				return ((IFinishAbleThreadPool)m_threadPool).EnsureFinishedAsync(waittime);

			return Task.FromResult(true);
		}


		#region IDisposable implementation

		/// <summary>
		/// Releases all resource used by the <see cref="CoCoL.ChannelScope"/> object.
		/// </summary>
		/// <remarks>Call <see cref="Dispose"/> when you are finished using the <see cref="CoCoL.ChannelScope"/>. The
		/// <see cref="Dispose"/> method leaves the <see cref="CoCoL.ChannelScope"/> in an unusable state. After calling
		/// <see cref="Dispose"/>, you must release all references to the <see cref="CoCoL.ChannelScope"/> so the garbage
		/// collector can reclaim the memory that the <see cref="CoCoL.ChannelScope"/> was occupying.</remarks>
		public void Dispose()
		{
			lock (__lock)
			{
				if (this == Root)
					throw new InvalidOperationException("Cannot dispose the root scope");

				if (m_isDisposed)
					return;

				var isCurrent = local_state.Value == this;

				__scopes.Remove(this.m_instancekey);
				m_isDisposed = true;

				// Reading the current scope walks the chain to the closest live scope
				if (isCurrent)
					Current = Current;
			}
		}

		#endregion

		/// <summary>
		/// The scope for the current logical call context
		/// </summary>
		private static readonly System.Threading.AsyncLocal<ExecutionScope> local_state = new System.Threading.AsyncLocal<ExecutionScope>();

		/// <summary>
		/// Gets the current execution scope
		/// </summary>
		/// <value>The current scope.</value>
		public static ExecutionScope Current
		{
			get
			{
				// This is read for every channel operation, so it must not take a lock
				var cur = local_state.Value;
				if (cur == null)
					return Root;

				// Disposal can be non-deterministic, and a call context can outlive
				// the scope it was started in, so we walk the chain to a live scope
				while (cur.m_isDisposed && cur.ParentScope != null)
					cur = cur.ParentScope;

				return cur;
			}
			private set
			{
				local_state.Value = value;
			}
		}
	}
}
