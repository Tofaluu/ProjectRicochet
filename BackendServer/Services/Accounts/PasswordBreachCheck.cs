using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BackendServer.Services;

public interface IPasswordBreachCheck
{
    Task<bool> IsBreachedAsync(string password);
}

public sealed class PasswordBreachCheck(HttpClient client) : IPasswordBreachCheck
{
    public async Task<bool> IsBreachedAsync(string password)
    {
        // SHA-1 is the lookup format only. Account credentials are stored using PasswordHasher.
        string hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
        string suffix = hash[5..];
        using var request = new HttpRequestMessage(HttpMethod.Get, "range/" + hash[..5]);
        request.Headers.Add("Add-Padding", "true");
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        using var rows = new StringReader(await response.Content.ReadAsStringAsync());
        bool any = false;
        while (rows.ReadLine() is { } line)
        {
            if (line.Length <= 36 || line[35] != ':' ||
                !int.TryParse(line.AsSpan(36), NumberStyles.None, CultureInfo.InvariantCulture, out int count))
                throw new HttpRequestException("Unexpected password range response.");
            any = true;
            if (count > 0 && line.AsSpan(0, 35).Equals(suffix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        if (!any)
            throw new HttpRequestException("Empty password range response.");
        return false;
    }
}
