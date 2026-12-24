using System.Buffers.Binary;
using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace BackendServer.Services
{
    public enum PushResult { Sent, Gone, Failed }

    /// <summary>Sends one notification to one browser (faked in tests).</summary>
    public interface IPushSender
    {
        /// <summary>The public key browsers subscribe with; null = notifications are off.</summary>
        string? PublicKey { get; }

        Task<PushResult> SendAsync(ReminderDeviceRecord device, string title, string body, TimeSpan expires, CancellationToken stopping = default);
    }

    /// <summary>
    /// Web Push: the message is encrypted for the browser (RFC 8291) and handed to its push service, signed with this
    /// server's key (VAPID, RFC 8292).
    /// </summary>
    public sealed class WebPushSender : IPushSender
    {
        // Browsers' own push services: the address comes from the player, and the server must not post anywhere else.
        private static readonly string[] Services =
            { "fcm.googleapis.com", ".push.services.mozilla.com", ".notify.windows.com", ".push.apple.com" };

        private readonly IHttpClientFactory _clients;
        private readonly TimeProvider _time;
        private readonly ILogger<WebPushSender> _log;
        private readonly string _contact;
        private readonly ECDsa? _key;

        public string? PublicKey { get; }

        public WebPushSender(IHttpClientFactory clients, IOptions<ReminderOptions> options, IHostEnvironment environment,
            TimeProvider time, ILogger<WebPushSender> log)
        {
            _clients = clients;
            _time = time;
            _log = log;
            _contact = options.Value.SiteUrl;
            string? publicKey = options.Value.PushPublicKey, privateKey = options.Value.PushPrivateKey;
            if (string.IsNullOrWhiteSpace(publicKey) || string.IsNullOrWhiteSpace(privateKey))
            {
                if (!environment.IsDevelopment())
                    return;
                (publicKey, privateKey) = MakeKeys();
            }
            try
            {
                _key = ECDsa.Create(KeyFrom(Base64Url.DecodeFromChars(publicKey), Base64Url.DecodeFromChars(privateKey)));
                PublicKey = publicKey;
            }
            catch (Exception e) when (e is FormatException or CryptographicException or ArgumentException)
            {
                _log.LogError("The push keys aren't a valid pair: notifications are off");
            }
        }

        public static (string Public, string Private) MakeKeys()
        {
            using ECDiffieHellman pair = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            ECParameters key = pair.ExportParameters(true);
            return (Base64Url.EncodeToString(Point(key)), Base64Url.EncodeToString(key.D));
        }

        public static bool IsPushService(string endpoint) =>
            Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
            && uri.UserInfo.Length == 0
            && Services.Any(s => s[0] == '.' ? uri.Host.EndsWith(s, StringComparison.OrdinalIgnoreCase) : uri.Host.Equals(s, StringComparison.OrdinalIgnoreCase));

        public async Task<PushResult> SendAsync(ReminderDeviceRecord device, string title, string body, TimeSpan expires, CancellationToken stopping = default)
        {
            if (_key == null)
                return PushResult.Failed;
            if (!IsPushService(device.Endpoint))
                return PushResult.Gone;
            try
            {
                byte[] message = JsonSerializer.SerializeToUtf8Bytes(new { title, body });
                using ECDiffieHellman ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
                using var request = new HttpRequestMessage(HttpMethod.Post, device.Endpoint);
                request.Content = new ByteArrayContent(Encrypt(message, Base64Url.DecodeFromChars(device.P256dh),
                    Base64Url.DecodeFromChars(device.Auth), ephemeral, RandomNumberGenerator.GetBytes(16)));
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                request.Content.Headers.ContentEncoding.Add("aes128gcm");
                request.Headers.TryAddWithoutValidation("Authorization", $"vapid t={Token(new Uri(device.Endpoint))}, k={PublicKey}");
                request.Headers.Add("TTL", ((int)Math.Max(60, expires.TotalSeconds)).ToString());
                request.Headers.Add("Topic", "daily"); // a newer reminder replaces one still waiting for the device
                using HttpClient client = _clients.CreateClient(nameof(WebPushSender));
                using HttpResponseMessage response = await client.SendAsync(request, stopping);
                if (response.IsSuccessStatusCode)
                    return PushResult.Sent;
                if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                    return PushResult.Gone;
                _log.LogWarning("A push service returned HTTP {Status}", (int)response.StatusCode);
            }
            catch (Exception e) when (!stopping.IsCancellationRequested)
            {
                _log.LogWarning("A push failed: {ErrorType}", e.GetType().Name); // the address stays out of the log
            }
            return PushResult.Failed;
        }

        private string Token(Uri endpoint)
        {
            string Part(object value) => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(value));
            string content = Part(new { typ = "JWT", alg = "ES256" }) + "." + Part(new
            {
                aud = endpoint.GetLeftPart(UriPartial.Authority),
                exp = _time.GetUtcNow().AddHours(12).ToUnixTimeSeconds(),
                sub = _contact,
            });
            lock (_key!)
                return content + "." + Base64Url.EncodeToString(_key.SignData(Encoding.ASCII.GetBytes(content), HashAlgorithmName.SHA256));
        }

        /// <summary>RFC 8291: the message as one aes128gcm record only the browser can read.</summary>
        public static byte[] Encrypt(byte[] message, byte[] browserKey, byte[] auth, ECDiffieHellman sender, byte[] salt)
        {
            using ECDiffieHellman browser = ECDiffieHellman.Create(KeyFrom(browserKey, null));
            byte[] senderKey = Point(sender.ExportParameters(false));
            byte[] shared = sender.DeriveRawSecretAgreement(browser.PublicKey);
            byte[] secret = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, auth, [.. "WebPush: info\0"u8, .. browserKey, .. senderKey]);
            byte[] key = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 16, salt, "Content-Encoding: aes128gcm\0"u8.ToArray());
            byte[] nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 12, salt, "Content-Encoding: nonce\0"u8.ToArray());

            byte[] plain = [.. message, 2]; // 2 = the last record
            byte[] cipher = new byte[plain.Length], tag = new byte[16], size = new byte[4];
            using (var aes = new AesGcm(key, tag.Length))
                aes.Encrypt(nonce, plain, cipher, tag);
            BinaryPrimitives.WriteUInt32BigEndian(size, 4096);
            return [.. salt, .. size, (byte)senderKey.Length, .. senderKey, .. cipher, .. tag];
        }

        private static ECParameters KeyFrom(byte[] point, byte[]? secret)
        {
            if (point.Length != 65 || point[0] != 4)
                throw new FormatException("Not a P-256 public key.");
            return new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = point[1..33], Y = point[33..] }, D = secret };
        }

        /// <summary>Whether a subscription's keys have the right shape.</summary>
        public static bool AreKeys(string p256dh, string auth)
        {
            try
            {
                using ECDiffieHellman _ = ECDiffieHellman.Create(KeyFrom(Base64Url.DecodeFromChars(p256dh), null));
                return Base64Url.DecodeFromChars(auth).Length == 16;
            }
            catch (Exception e) when (e is FormatException or CryptographicException)
            {
                return false;
            }
        }

        private static byte[] Point(ECParameters key) => [4, .. key.Q.X!, .. key.Q.Y!];
    }
}
