
using Chess.Server;

var builder = WebApplication.CreateBuilder(args);

// The server can be registered as a Windows service (sc.exe create, see README).
// Started from a console, it works as before: this call changes nothing.
builder.Host.UseWindowsService(options => options.ServiceName = "ChessServer");

builder.Services.AddSignalR();
builder.Services.AddSingleton<ChessRoomManager>();
builder.Services.AddHostedService<ClockWatcher>();

var app = builder.Build();

app.MapHub<ChessHub>("/chess");

app.Run();