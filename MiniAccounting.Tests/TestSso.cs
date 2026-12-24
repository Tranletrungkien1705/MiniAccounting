using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiniAccounting.Tests;

/// <summary>MiniSSO giả trên máy: phát khóa công khai và ký token để test có phiên đăng nhập thật.</summary>
internal sealed class TestSso : IDisposable
{
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    public string BaseUrl { get; }

    public TestSso()
    {
        _listener.Start();
        BaseUrl = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        var p = _rsa.ExportParameters(false);
        var config = JsonSerializer.Serialize(new { issuer = BaseUrl, jwks_uri = BaseUrl + "/jwks" });
        var jwks = JsonSerializer.Serialize(new { keys = new[] { new { kty = "RSA", use = "sig", alg = "RS256", kid = "t", n = B64(p.Modulus!), e = B64(p.Exponent!) } } });
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    await using var stream = client.GetStream();
                    var buf = new byte[4096];
                    var n = await stream.ReadAsync(buf);
                    var body = Encoding.ASCII.GetString(buf, 0, n).Contains("jwks") ? jwks : config;
                    await stream.WriteAsync(Encoding.UTF8.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"));
                }
                catch (Exception e) when (e is ObjectDisposedException or SocketException) { return; }
                catch (IOException) { }
            }
        });
    }

    public string Token(string sub, string role)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var data = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT", kid = "t" })) + "." +
                   B64(JsonSerializer.SerializeToUtf8Bytes(new { iss = BaseUrl, sub, name = sub, email = sub + "@x.vn", role, tenant = "VinaCore", nbf = now - 10, exp = now + 600 }));
        return data + "." + B64(_rsa.SignData(Encoding.ASCII.GetBytes(data), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public void Dispose() { _listener.Stop(); _rsa.Dispose(); }
}
