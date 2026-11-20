
using Chess.Server;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();
builder.Services.AddSingleton<ChessRoomManager>();
builder.Services.AddHostedService<ClockWatcher>();

var app = builder.Build();

app.MapHub<ChessHub>("/chess");

app.Run();