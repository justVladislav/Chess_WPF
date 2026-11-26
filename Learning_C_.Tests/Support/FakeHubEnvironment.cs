using System.Reflection;
using System.Security.Claims;
using Chess.Core.Models;
using Chess.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;

namespace Learning_C_.Tests.Support
{
    // Одно сообщение, дошедшее до одного соединения.
    public sealed record Delivery(string ConnectionId, string Message, object? Payload);

    // Подставное окружение SignalR для модульных тестов хаба.
    // Сети нет: вместо неё ведётся список «кому что доставлено».
    // Группы работают как на настоящем сервере, поэтому тест проверяет
    // не способ адресации (Group, Client, OthersInGroup...), а результат:
    // какое соединение получило какое сообщение.
    public sealed class FakeHubEnvironment
    {
        private readonly Dictionary<string, HashSet<string>> _groups = new();
        private readonly HashSet<string> _connections = new();
        private readonly List<Delivery> _deliveries = new();

        public ChessRoomManager Rooms { get; }

        // time — часы для комнат; без него комнаты живут по системному времени
        public FakeHubEnvironment(TimeProvider? time = null)
        {
            Rooms = new ChessRoomManager(time);
        }

        public IReadOnlyList<Delivery> AllDeliveries => _deliveries;

        // Хаб «снаружи», как его видит ClockWatcher (IHubContext)
        public IHubContext<ChessHub, IChessClient> HubContext => new FakeHubContext(this);

        // Хаб «от имени» соединения. SignalR тоже создаёт новый экземпляр
        // хаба на каждый вызов, так что один хаб на вызов — это честно.
        public ChessHub HubFor(string connectionId)
        {
            _connections.Add(connectionId);

            return new ChessHub(Rooms, NullLogger<ChessHub>.Instance)
            {
                Context = new FakeCallerContext(connectionId),
                Clients = new FakeClients(this, connectionId),
                Groups = new FakeGroups(this)
            };
        }

        public IReadOnlyList<Delivery> ReceivedBy(string connectionId) =>
            _deliveries.Where(d => d.ConnectionId == connectionId).ToList();

        // Забыть всё доставленное до этого момента, чтобы дальше
        // проверять сообщения только одного действия.
        public void ForgetDeliveries() => _deliveries.Clear();

        private IEnumerable<string> Members(string groupName) =>
            _groups.TryGetValue(groupName, out var members) ? members : [];

        private IChessClient ProxyFor(IEnumerable<string> recipients)
        {
            // Получатели фиксируются в момент обращения к Clients.Xxx(...).
            string[] targets = recipients.Distinct().ToArray();

            return RecordingClientProxy.Create((message, payload) =>
            {
                foreach (string target in targets)
                    _deliveries.Add(new Delivery(target, message, payload));
            });
        }

        private sealed class FakeClients(FakeHubEnvironment env, string callerId)
            : IHubCallerClients<IChessClient>
        {
            public IChessClient All => env.ProxyFor(env._connections);

            public IChessClient Caller => env.ProxyFor([callerId]);

            public IChessClient Others =>
                env.ProxyFor(env._connections.Where(c => c != callerId));

            public IChessClient AllExcept(IReadOnlyList<string> excludedConnectionIds) =>
                env.ProxyFor(env._connections.Except(excludedConnectionIds));

            public IChessClient Client(string connectionId) =>
                env.ProxyFor([connectionId]);

            public IChessClient Clients(IReadOnlyList<string> connectionIds) =>
                env.ProxyFor(connectionIds);

            public IChessClient Group(string groupName) =>
                env.ProxyFor(env.Members(groupName));

            public IChessClient GroupExcept(
                string groupName, IReadOnlyList<string> excludedConnectionIds) =>
                env.ProxyFor(env.Members(groupName).Except(excludedConnectionIds));

            public IChessClient Groups(IReadOnlyList<string> groupNames) =>
                env.ProxyFor(groupNames.SelectMany(env.Members));

            public IChessClient OthersInGroup(string groupName) =>
                env.ProxyFor(env.Members(groupName).Where(c => c != callerId));

            // Пользователей (авторизации) в проекте нет — таким адресатам никто не соответствует.
            public IChessClient User(string userId) => env.ProxyFor([]);

            public IChessClient Users(IReadOnlyList<string> userIds) => env.ProxyFor([]);
        }

        private sealed class FakeHubContext(FakeHubEnvironment env)
            : IHubContext<ChessHub, IChessClient>
        {
            public IHubClients<IChessClient> Clients => new FakeHubClients(env);
            public IGroupManager Groups => new FakeGroups(env);
        }

        private sealed class FakeHubClients(FakeHubEnvironment env) : IHubClients<IChessClient>
        {
            public IChessClient All => env.ProxyFor(env._connections);
            public IChessClient AllExcept(IReadOnlyList<string> excludedConnectionIds) =>
                env.ProxyFor(env._connections.Except(excludedConnectionIds));
            public IChessClient Client(string connectionId) => env.ProxyFor([connectionId]);
            public IChessClient Clients(IReadOnlyList<string> connectionIds) => env.ProxyFor(connectionIds);
            public IChessClient Group(string groupName) => env.ProxyFor(env.Members(groupName));
            public IChessClient GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) =>
                env.ProxyFor(env.Members(groupName).Except(excludedConnectionIds));
            public IChessClient Groups(IReadOnlyList<string> groupNames) =>
                env.ProxyFor(groupNames.SelectMany(env.Members));
            public IChessClient User(string userId) => env.ProxyFor([]);
            public IChessClient Users(IReadOnlyList<string> userIds) => env.ProxyFor([]);
        }

        private sealed class FakeGroups(FakeHubEnvironment env) : IGroupManager
        {
            public Task AddToGroupAsync(
                string connectionId,
                string groupName,
                CancellationToken cancellationToken = default)
            {
                if (!env._groups.TryGetValue(groupName, out var members))
                    env._groups[groupName] = members = new HashSet<string>();

                members.Add(connectionId);
                return Task.CompletedTask;
            }

            public Task RemoveFromGroupAsync(
                string connectionId,
                string groupName,
                CancellationToken cancellationToken = default)
            {
                if (env._groups.TryGetValue(groupName, out var members))
                    members.Remove(connectionId);

                return Task.CompletedTask;
            }
        }

        private sealed class FakeCallerContext(string connectionId) : HubCallerContext
        {
            public override string ConnectionId { get; } = connectionId;
            public override string? UserIdentifier => null;
            public override ClaimsPrincipal? User => null;

            public override IDictionary<object, object?> Items { get; } =
                new Dictionary<object, object?>();

            public override IFeatureCollection Features { get; } = new FeatureCollection();
            public override CancellationToken ConnectionAborted => CancellationToken.None;

            public override void Abort() { }
        }
    }

    // Реализует IChessClient «на лету»: вызов любого метода интерфейса
    // записывается как отправленное сообщение. Благодаря этому подставной
    // клиент не нужно дописывать, когда в IChessClient появляются новые сообщения.
    public class RecordingClientProxy : DispatchProxy
    {
        private Action<string, object?>? _record;

        public static IChessClient Create(Action<string, object?> record)
        {
            IChessClient client = Create<IChessClient, RecordingClientProxy>();
            ((RecordingClientProxy)(object)client)._record = record;
            return client;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            // У сообщений IChessClient ноль или один аргумент.
            _record!(targetMethod!.Name, args is { Length: > 0 } ? args[0] : null);

            return Task.CompletedTask;
        }
    }
}
