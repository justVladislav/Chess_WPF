using System.Reflection;
using System.Security.Claims;
using Chess.Core.Models;
using Chess.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;

namespace Chess.Tests.Support
{
    // One message delivered to one connection.
    public sealed record Delivery(string ConnectionId, string Message, object? Payload);

    // A fake SignalR environment for hub unit tests.
    // No network: instead there is a list of "who got what".
    // Groups work as on a real server, so a test checks
    // not the addressing method (Group, Client, OthersInGroup...) but the result:
    // which connection received which message.
    public sealed class FakeHubEnvironment
    {
        private readonly Dictionary<string, HashSet<string>> _groups = new();
        private readonly HashSet<string> _connections = new();
        private readonly List<Delivery> _deliveries = new();

        public ChessRoomManager Rooms { get; }

        // time: the rooms' clock; without it rooms use the system time
        public FakeHubEnvironment(TimeProvider? time = null)
        {
            Rooms = new ChessRoomManager(time);
        }

        public IReadOnlyList<Delivery> AllDeliveries => _deliveries;

        // The hub "from outside", as ClockWatcher sees it (IHubContext)
        public IHubContext<ChessHub, IChessClient> HubContext => new FakeHubContext(this);

        // The hub "on behalf of" a connection. SignalR also creates a new hub
        // instance per call, so one hub per call is fair.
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

        // Forget everything delivered so far, so that from here on
        // only the messages of one action are checked.
        public void ForgetDeliveries() => _deliveries.Clear();

        private IEnumerable<string> Members(string groupName) =>
            _groups.TryGetValue(groupName, out var members) ? members : [];

        private IChessClient ProxyFor(IEnumerable<string> recipients)
        {
            // Recipients are fixed at the moment Clients.Xxx(...) is called.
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

            // The project has no users (authentication): no recipient matches.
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

    // Implements IChessClient on the fly: a call to any interface method
    // is recorded as a sent message. Thanks to this the fake client
    // needs no changes when IChessClient gets new messages.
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
            // IChessClient messages have zero or one argument.
            _record!(targetMethod!.Name, args is { Length: > 0 } ? args[0] : null);

            return Task.CompletedTask;
        }
    }
}
