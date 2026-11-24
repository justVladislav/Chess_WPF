using Chess.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Learning_C_.Tests.Support
{
    // Настоящий Chess.Server внутри процесса тестов: Kestrel на свободном
    // порту 127.0.0.1, тот же хаб и тот же ChessRoomManager, что в Program.cs.
    // Через него проходят сквозные тесты «сервер — SignalR — клиент».
    public sealed class ChessServerFixture : IAsyncLifetime
    {
        private WebApplication? _app;

        public string HubUrl { get; private set; } = string.Empty;

        // Комнаты сервера: тест может удалить комнату, как это делает ClockWatcher
        public ChessRoomManager Rooms =>
            _app!.Services.GetRequiredService<ChessRoomManager>();

        public async Task InitializeAsync()
        {
            var builder = WebApplication.CreateBuilder();

            builder.Logging.ClearProviders();

            // В папке тестов лежит appsettings.json — серверный (Kestrel:Endpoints
            // на 0.0.0.0:7001) или клиентский, смотря какой скопировался последним.
            // Endpoints из конфигурации перекрывают UseUrls, поэтому тестовый сервер
            // конфигурацию из файлов не читает вовсе. Пустой источник в памяти
            // нужен, чтобы UseUrls было куда записать адрес.
            builder.Configuration.Sources.Clear();
            builder.Configuration.AddInMemoryCollection();

            // Порт 0 — система сама выдаст свободный. Обычный http: сертификат не нужен.
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            // Те же регистрации, что в Chess.Server/Program.cs
            builder.Services.AddSignalR();
            builder.Services.AddSingleton<ChessRoomManager>();

            _app = builder.Build();
            _app.MapHub<ChessHub>("/chess");

            await _app.StartAsync();

            HubUrl = _app.Urls.First() + "/chess";
        }

        public async Task DisposeAsync()
        {
            if (_app is null)
                return;

            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    // Все сквозные тесты — в одной коллекции: сервер поднимается один раз,
    // а сами тесты идут по очереди, а не параллельно.
    [CollectionDefinition(Name)]
    public sealed class OnlineCollection : ICollectionFixture<ChessServerFixture>
    {
        public const string Name = "Online: настоящий сервер в процессе тестов";
    }
}
