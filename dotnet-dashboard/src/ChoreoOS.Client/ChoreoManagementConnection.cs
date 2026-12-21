using System.Security.Cryptography.X509Certificates;
using Grpc.Net.Client;
using Choreoos.Management.V1;

namespace ChoreoOS.Client;

/// <summary>Loopback transport. Never retry a TLS connection over plaintext.</summary>
public sealed class ChoreoManagementConnection : IDisposable
{
    private readonly GrpcChannel _channel;
    private readonly X509Certificate2? _identity;
    private readonly X509Certificate2? _authority;

    public ChoreoManagementConnection(int port)
    {
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));

        var tls = Environment.GetEnvironmentVariable("CHOREO_CLIENT_TLS_DIR");
        var handler = new SocketsHttpHandler { UseCookies = false, UseProxy = false };
        if (tls != null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(tls);
            _identity = X509Certificate2.CreateFromPemFile(
                Path.Combine(tls, "client.pem"), Path.Combine(tls, "client.key"));
            _authority = X509Certificate2.CreateFromPem(
                File.ReadAllText(Path.Combine(tls, "server-ca.pem")));
            handler.SslOptions.ClientCertificates = new X509CertificateCollection { _identity };
            handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy
            {
                TrustMode = X509ChainTrustMode.CustomRootTrust,
                CustomTrustStore = { _authority },
                ApplicationPolicy = { new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.1") },
                DisableCertificateDownloads = true,
                RevocationMode = X509RevocationMode.NoCheck
            };
        }
        var scheme = tls == null ? "http" : "https";
        _channel = GrpcChannel.ForAddress($"{scheme}://127.0.0.1:{port}", new GrpcChannelOptions
        {
            HttpHandler = handler,
            DisposeHttpClient = true
        });
        Client = new ChoreoManagement.ChoreoManagementClient(_channel);
    }

    public ChoreoManagement.ChoreoManagementClient Client { get; }

    public void Dispose()
    {
        _channel.Dispose();
        _authority?.Dispose();
        _identity?.Dispose();
    }
}
