using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Wcf.Core;

namespace Wcf.Infrastructure;

public sealed class NoOpFileScanner : IFileScanner
{
    public Task<FileScanResult> ScanAsync(Stream content, CancellationToken cancellationToken) =>
        Task.FromResult(new FileScanResult(true));
}

public sealed class ClamAvFileScanner(string host, int port) : IFileScanner
{
    public async Task<FileScanResult> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(host, port, cancellationToken);
        await using var network = client.GetStream();
        await network.WriteAsync(Encoding.ASCII.GetBytes("zINSTREAM\0"), cancellationToken);

        var buffer = new byte[64 * 1024];
        var length = new byte[4];
        int read;
        while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
        {
            BinaryPrimitives.WriteInt32BigEndian(length, read);
            await network.WriteAsync(length, cancellationToken);
            await network.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        Array.Clear(length);
        await network.WriteAsync(length, cancellationToken);
        await network.FlushAsync(cancellationToken);

        var responseBuffer = new byte[1024];
        var responseLength = await network.ReadAsync(responseBuffer, cancellationToken);
        var response = Encoding.UTF8.GetString(responseBuffer, 0, responseLength).TrimEnd('\0', '\r', '\n');
        if (response.EndsWith("OK", StringComparison.OrdinalIgnoreCase))
            return new FileScanResult(true);
        if (response.Contains("FOUND", StringComparison.OrdinalIgnoreCase))
        {
            var threat = response.Split(':', 2).ElementAtOrDefault(1)?.Replace("FOUND", "", StringComparison.OrdinalIgnoreCase).Trim();
            return new FileScanResult(false, threat);
        }
        throw new InvalidOperationException($"Antivirus scan failed: {response}");
    }
}
