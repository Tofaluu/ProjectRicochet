using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace BackendServer.Services
{
    /// <summary>
    /// What one network (an address, or an IPv6 /64) may do (config section <c>Limits</c>). Far above a full classroom behind
    /// one address: only against scripts.
    /// </summary>
    public class LimitOptions
    {
        public int Connections { get; set; } = 100;
        public int CallsPerMinute { get; set; } = 600;

        /// <summary>Different guest ids a day: ids can be made up, and most calls store something for a new one.</summary>
        public int GuestsPerDay { get; set; } = 300;
        public int EventsPerHour { get; set; } = 3000;
        public int FeedbackPerDay { get; set; } = 10;
    }

    /// <summary>Counts what each network does, in memory. Every method returns false once it's too much.</summary>
    public sealed class ClientLimits
    {
        private const int MaxNetworks = 10_000;

        private sealed record Window(DateTime Ends)
        {
            public int Count { get; set; }
            public HashSet<string> Guests { get; } = new();
        }

        private readonly LimitOptions _options;
        private readonly bool _behindCaddy;
        private readonly TimeProvider _time;
        private readonly object _gate = new();
        private readonly Dictionary<(string What, string Network), Window> _windows = new();
        private readonly Dictionary<string, int> _connections = new();

        public ClientLimits(IOptions<LimitOptions> options, IOptions<AccountOptions> accounts, TimeProvider time)
        {
            _options = options.Value;
            _behindCaddy = accounts.Value.UseCaddyClientIp;
            _time = time;
        }

        public string NetworkOf(HttpContext? http)
        {
            if (_behindCaddy && http != null && IPAddress.TryParse(http.Request.Headers["X-Ricochet-Client-IP"], out IPAddress? forwarded))
                return NetworkOf(forwarded);
            return NetworkOf(http?.Connection.RemoteIpAddress);
        }

        /// <summary>One home gets a whole IPv6 /64, so that counts as one address.</summary>
        public static string NetworkOf(IPAddress? address)
        {
            if (address == null)
                return "unknown";
            if (address.IsIPv4MappedToIPv6)
                address = address.MapToIPv4();
            if (address.AddressFamily != AddressFamily.InterNetworkV6)
                return address.ToString();
            byte[] bytes = address.GetAddressBytes();
            Array.Clear(bytes, 8, 8);
            return new IPAddress(bytes) + "/64";
        }

        public bool Connect(string network)
        {
            lock (_gate)
            {
                int open = _connections.GetValueOrDefault(network);
                if (open >= _options.Connections)
                    return false;
                _connections[network] = open + 1;
                return true;
            }
        }

        public void Disconnect(string network)
        {
            lock (_gate)
            {
                if (_connections.GetValueOrDefault(network) <= 1)
                    _connections.Remove(network);
                else
                    _connections[network]--;
            }
        }

        public bool Call(string network) => Take("call", network, TimeSpan.FromMinutes(1), _options.CallsPerMinute);
        public bool Event(string network) => Take("event", network, TimeSpan.FromHours(1), _options.EventsPerHour);
        public bool Feedback(string network) => Take("feedback", network, TimeSpan.FromDays(1), _options.FeedbackPerDay);

        public bool Guest(string network, string? guestId)
        {
            if (guestId == null || guestId.Length > 64)
                return true; // refused by the call itself
            lock (_gate)
            {
                HashSet<string> guests = WindowLocked("guest", network, TimeSpan.FromDays(1)).Guests;
                return guests.Contains(guestId) || (guests.Count < _options.GuestsPerDay && guests.Add(guestId));
            }
        }

        private bool Take(string what, string network, TimeSpan length, int most)
        {
            lock (_gate)
                return ++WindowLocked(what, network, length).Count <= most;
        }

        private Window WindowLocked(string what, string network, TimeSpan length)
        {
            DateTime now = _time.GetUtcNow().UtcDateTime;
            if (_windows.TryGetValue((what, network), out Window? window) && window.Ends > now)
                return window;
            if (_windows.Count >= MaxNetworks)
            {
                foreach (var over in _windows.Where(w => w.Value.Ends <= now).Select(w => w.Key).ToArray())
                    _windows.Remove(over);
                if (_windows.Count >= MaxNetworks)
                    _windows.Clear(); // a crude bound on memory
            }
            return _windows[(what, network)] = new Window(now + length);
        }
    }

    /// <summary>Applies <see cref="ClientLimits"/> to every connection and hub call.</summary>
    public sealed class LimitFilter : IHubFilter
    {
        private readonly ClientLimits _limits;

        public LimitFilter(ClientLimits limits)
        {
            _limits = limits;
        }

        public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext call, Func<HubInvocationContext, ValueTask<object?>> next)
        {
            string network = _limits.NetworkOf(call.Context.GetHttpContext());
            if (!_limits.Call(network))
                throw new HubException("Too many requests. Try again in a minute.");
            if (call.HubMethod.GetParameters().FirstOrDefault()?.Name == "guestId" && !_limits.Guest(network, call.HubMethodArguments[0] as string))
                throw new HubException("Too many players on this network today.");
            return await next(call);
        }

        public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
        {
            string network = _limits.NetworkOf(context.Context.GetHttpContext());
            if (!_limits.Connect(network))
                throw new HubException("Too many connections from this network.");
            try
            {
                await next(context);
            }
            catch
            {
                _limits.Disconnect(network); // a refused connection never gets to OnDisconnectedAsync
                throw;
            }
            context.Context.Items[nameof(ClientLimits)] = network;
        }

        public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
        {
            if (context.Context.Items.Remove(nameof(ClientLimits), out object? network))
                _limits.Disconnect((string)network!);
            await next(context, exception);
        }
    }
}
