using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Threading;
using Xunit.Sdk;

namespace Learning_C_.Tests.Support
{
    // Поток UI для тестов клиента: отдельный STA-поток с настоящим Dispatcher,
    // как в приложении. Нужен по трём причинам:
    //  - ChessConnectionService запоминает SynchronizationContext потока,
    //    в котором создан, и поднимает события через него;
    //  - продолжения после await во ViewModel должны возвращаться в тот же поток;
    //  - часы на доске работают от DispatcherTimer.
    // Окон и Application при этом нет.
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

                // Исключение в обработчике события (например, внутри подписчика
                // на RoomUpdated) не должно ронять процесс тестов. Запоминаем его,
                // а WaitUntilAsync потом провалит тест с понятным текстом.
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

        // Выполнить тело теста целиком в потоке UI.
        public Task RunAsync(Func<Task> body) =>
            _dispatcher.InvokeAsync(body).Task.Unwrap();

        // Ждать выполнения условия. Вызывать только изнутри RunAsync:
        // условие проверяется в потоке UI, между обработкой событий.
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
                    throw new XunitException($"Не дождались: {what}");

                await Task.Delay(10);
            }
        }

        // Дать событиям время дойти, когда проверяется, что НИЧЕГО не изменилось.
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
                    "Обработчик события упал в потоке UI: " + error);
            }
        }

        public void Dispose()
        {
            _dispatcher.InvokeShutdown();
            _thread.Join(TimeSpan.FromSeconds(2));
        }
    }
}
