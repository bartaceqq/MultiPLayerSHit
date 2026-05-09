using System.Net.Sockets;
using System.Text;

var host = "127.0.0.1";
var port = 13820;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "-h" or "--host" when i + 1 < args.Length:
            host = args[++i];
            break;
        case "-p" or "--port" when i + 1 < args.Length && int.TryParse(args[i + 1], out var parsedPort):
            port = parsedPort;
            i++;
            break;
        case "--help":
            Console.WriteLine("DataCenter Ops klient");
            Console.WriteLine("Pouziti: MudClient [-h host] [-p port]");
            Console.WriteLine("  -h, --host   Adresa serveru (vychozi: 127.0.0.1)");
            Console.WriteLine("  -p, --port   Port serveru (vychozi: 13820)");
            return;
    }
}

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

Console.WriteLine("=======================================");
Console.WriteLine("  DataCenter Ops klient               ");
Console.WriteLine("=======================================");
Console.WriteLine($"Pripojuji se k {host}:{port}...\n");

TcpClient client;
try
{
    client = new TcpClient();
    await client.ConnectAsync(host, port);
}
catch (Exception ex)
{
    Console.WriteLine($"Nepodarilo se pripojit: {ex.Message}");
    return;
}

Console.WriteLine("Pripojeno.\n");

using var stream = client.GetStream();
using var reader = new StreamReader(stream, Encoding.UTF8);
using var writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

var cts = new CancellationTokenSource();

var readTask = Task.Run(async () =>
{
    try
    {
        var buffer = new char[4096];
        while (!cts.Token.IsCancellationRequested)
        {
            var bytesRead = await reader.ReadAsync(buffer, 0, buffer.Length);
            if (bytesRead == 0)
                break;

            Console.Write(new string(buffer, 0, bytesRead));
        }
    }
    catch (Exception) when (cts.Token.IsCancellationRequested)
    {
    }
    catch (Exception)
    {
        Console.WriteLine("\nSpojeni se serverem bylo preruseno.");
    }
    finally
    {
        cts.Cancel();
    }
});

var writeTask = Task.Run(async () =>
{
    try
    {
        while (!cts.Token.IsCancellationRequested)
        {
            var line = Console.ReadLine();
            if (line == null)
                break;

            await writer.WriteLineAsync(line);
        }
    }
    catch (Exception) when (cts.Token.IsCancellationRequested)
    {
    }
    catch (Exception)
    {
        Console.WriteLine("\nChyba pri odesilani.");
    }
    finally
    {
        cts.Cancel();
    }
});

await Task.WhenAny(readTask, writeTask);
cts.Cancel();

try
{
    client.Close();
}
catch
{
}

Console.WriteLine("\nOdpojeno.");
