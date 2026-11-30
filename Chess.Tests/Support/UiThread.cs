using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Threading;
using Xunit.Sdk;

namespace Chess.Tests.Support
{
    // UI thread for client tests: a separate STA thread with a real Dispatcher,
    // as in the app. Needed for three reasons:
    //  - ChessConnectionService captures the SynchronizationContext of the thread
    //    it was created on and raises events through it;
    //  - continuations after await in ViewModels must return to the same thread;
    //  - the board clocks run on a DispatcherTimer.
    // There are no windows and no Application.
    public sealed class UiThread : IDisposable
    {
        private readonly Thread _thread;
        private readonly Dispatcher _dispatcher;
        private readonly ConcurrentQueue<Exception> _handlerErrors = new();

        public UiThread()
        {
            var ready = new TaskCompletionSource<Dispatcher>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            _thread = new Thread(() =>
            {
                Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));

                // An exception in an event handler (for example, inside a RoomUpdated
                // subscriber) must not crash the test process. Store it,
                // and WaitUntilAsync then fails the test with a clear message.
                dispatcher.UnhandledException += (_, e) =>
                {
                    _handlerErrors.Enqueue(e.Exception);
                    e.Handled = true;
                };

                ready.SetResult(dispatcher);
                Dispatcher.Run();
            })
            {
                IsBackground = true,
                Name = "Test UI thread"
            };

            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();

            _dispatcher = ready.Task.GetAwaiter().GetResult();
        }

        public int ThreadId => _thread.ManagedThreadId;

        // Run the whole test body on the UI thread.
        public Task RunAsync(Func<Task> body) =>
            _dispatcher.InvokeAsync(body).Task.Unwrap();

        // Wait for a condition. Call only from inside RunAsync:
        // the condition is checked on the UI thread, between event handling.
        public async Task WaitUntilAsync(
            Func<bool> condition,
            string what,
            int timeoutMilliseconds = 5000)
        {
            var stopwatch = Stopwatch.StartNew();

            while (true)
            {
                ThrowIfHandlerFailed();

                if (condition())
                    return;

                if (stopwatch.ElapsedMilliseconds > timeoutMilliseconds)
                    throw new XunitException($"Condition not met in time: {what}");

                await Task.Delay(10);
            }
        }

        // Give events time to arrive when checking that NOTHING changed.
        public async Task SettleAsync(int milliseconds = 150)
        {
            await Task.Delay(milliseconds);
            ThrowIfHandlerFailed();
        }

        public void ThrowIfHandlerFailed()
        {
            if (_handlerErrors.TryPeek(out Exception? error))
            {
                throw new XunitException(
                    "An event handler failed on the UI thread: " + error);
            }
        }

        public void Dispose()
        {
            _dispatcher.InvokeShutdown();
            _thread.Join(TimeSpan.FromSeconds(2));
        }
    }
}
