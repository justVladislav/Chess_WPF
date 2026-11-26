
using Chess.Server;

var builder = WebApplication.CreateBuilder(args);

// Сервер можно зарегистрировать службой Windows (sc.exe create, см. README).
// Запущенный из консоли, он работает как раньше: вызов ничего не меняет.
builder.Host.UseWindowsService(options => options.ServiceName = "ChessServer");

builder.Services.AddSignalR();
builder.Services.AddSingleton<ChessRoomManager>();
builder.Services.AddHostedService<ClockWatcher>();

var app = builder.Build();

app.MapHub<ChessHub>("/chess");

app.Run();