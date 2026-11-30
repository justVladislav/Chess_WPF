using Chess.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Chess.Tests.Support
{
    // A real Chess.Server inside the test process: Kestrel on a free
    // 127.0.0.1 port, the same hub and ChessRoomManager as in Program.cs.
    // The end-to-end "server – SignalR – client" tests go through it.
    public sealed class ChessServerFixture : IAsyncLifetime
    {
        private WebApplication? _app;

        public string HubUrl { get; private set; } = string.Empty;

        // Server rooms: a test can delete a room, as ClockWatcher does
        public ChessRoomManager Rooms =>
            _app!.Services.GetRequiredService<ChessRoomManager>();

        public async Task InitializeAsync()
        {
            var builder = WebApplication.CreateBuilder();

            builder.Logging.ClearProviders();

            // The test folder holds an appsettings.json: the server one (Kestrel:Endpoints
            // on 0.0.0.0:7001) or the client one, whichever was copied last.
            // Endpoints from configuration override UseUrls, so the test server
            // does not read configuration files at all. The empty in-memory source
            // gives UseUrls a place to write the address.
            builder.Configuration.Sources.Clear();
            builder.Configuration.AddInMemoryCollection();

            // Port 0: the OS picks a free one. Plain http, no certificate needed.
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            // The same registrations as in Chess.Server/Program.cs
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

    // All end-to-end tests are in one collection: the server starts once,
    // and the tests run one after another, not in parallel.
    [CollectionDefinition(Name)]
    public sealed class OnlineCollection : ICollectionFixture<ChessServerFixture>
    {
        public const string Name = "Online: real server inside the test process";
    }
}
