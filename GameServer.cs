// ===========================================
// GameServer.cs - TCP server a obsluha klientu
// ===========================================

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MudGame;

public class GameServer
{
    private readonly GameWorld _world;
    private readonly PlayerManager _playerManager;
    private readonly CommandHandler _commandHandler;
    private readonly Logger _logger;
    private readonly ConcurrentDictionary<string, PlayerSession> _onlinePlayers = new();

    public GameServer(GameWorld world, PlayerManager playerManager, Logger logger)
    {
        _world = world;
        _playerManager = playerManager;
        _logger = logger;
        _commandHandler = new CommandHandler(
            world,
            logger,
            () => _onlinePlayers.Values.ToList(),
            data => _playerManager.SavePlayer(data),
            () => _playerManager.LoadAllPlayers());
    }

    public async Task Start(int port)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();

        _logger.Info($"Server spusten na portu {port}");
        Console.WriteLine($"Server bezi na portu {port}. Ceka na techniky...");

        while (true)
        {
            var client = await listener.AcceptTcpClientAsync();
            _ = Task.Run(() => HandleClient(client));
        }
    }

    private async Task HandleClient(TcpClient client)
    {
        var endpoint = client.Client.RemoteEndPoint?.ToString() ?? "neznamy klient";
        _logger.Info($"Nove pripojeni: {endpoint}");

        client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 10);
        client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 5);
        client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 2);

        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        using var writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true, NewLine = "\r\n" };

        PlayerSession? session = null;

        try
        {
            session = await Login(reader, writer);
            if (session == null)
            {
                client.Close();
                return;
            }

            if (!_world.Rooms.ContainsKey(session.Data.CurrentRoom))
            {
                session.Data.CurrentRoom = _world.Config.StartingRoom;
                _playerManager.SavePlayer(session.Data);
            }

            var writeLock = new SemaphoreSlim(1, 1);
            session.SendMessage = async message =>
            {
                await writeLock.WaitAsync();
                try
                {
                    message = message.Replace("\r\n", "\n").Replace("\n", "\r\n");
                    await writer.WriteLineAsync(message);
                }
                catch
                {
                }
                finally
                {
                    writeLock.Release();
                }
            };

            _onlinePlayers[session.Username.ToLowerInvariant()] = session;
            _logger.Info($"Hrac {session.Username} nastoupil do smeny");

            await writer.WriteLineAsync($"\r\nVitej, {session.Username}.");
            await writer.WriteLineAsync("Jsi prihlasen do servisni smeny. Napis 'pomoc' pro seznam prikazu.\r\n");

            var initialLook = await _commandHandler.HandleCommand(session, "rozhledni");
            initialLook = initialLook.Replace("\r\n", "\n").Replace("\n", "\r\n");
            await writer.WriteLineAsync(initialLook);

            await NotifyRoom(session.Data.CurrentRoom, $"{session.Username} nastoupil do smeny.", session.Username);

            while (client.Connected)
            {
                await writer.WriteAsync($"\r\n[{session.Username}]> ");

                string? line;
                using (var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
                {
                    try
                    {
                        line = await reader.ReadLineAsync(timeout.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        _logger.Info($"Hrac {session.Username} odpojen po timeoutu");
                        break;
                    }
                }

                if (line == null)
                    break;

                line = line.Trim();
                if (string.IsNullOrEmpty(line))
                    continue;

                var result = await _commandHandler.HandleCommand(session, line);
                if (result == "LOGOUT")
                {
                    await writer.WriteLineAsync("Ukladam stav. Sbohem.");
                    break;
                }

                if (!string.IsNullOrWhiteSpace(result))
                {
                    result = result.Replace("\r\n", "\n").Replace("\n", "\r\n");
                    await writer.WriteLineAsync(result);
                }
            }
        }
        catch (IOException)
        {
            _logger.Info($"Klient {endpoint} se odpojil nahle");
        }
        catch (Exception ex)
        {
            _logger.Error($"Chyba u klienta {endpoint}: {ex.Message}");
        }
        finally
        {
            if (session != null)
            {
                _playerManager.SavePlayer(session.Data);
                _onlinePlayers.TryRemove(session.Username.ToLowerInvariant(), out _);
                _logger.Info($"Hrac {session.Username} se odpojil");
                await NotifyRoom(session.Data.CurrentRoom, $"{session.Username} opustil smenu.", session.Username);
            }

            try
            {
                client.Close();
            }
            catch
            {
            }
        }
    }

    private async Task<PlayerSession?> Login(StreamReader reader, StreamWriter writer)
    {
        await writer.WriteLineAsync("\r\n=======================================");
        await writer.WriteLineAsync("  DataCenter Ops - servisni terminal  ");
        await writer.WriteLineAsync("=======================================\r\n");

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await writer.WriteLineAsync("1. Prihlasit se");
            await writer.WriteLineAsync("2. Novy ucet");
            await writer.WriteAsync("Volba (1/2): ");

            var choice = await reader.ReadLineAsync();
            if (choice == null)
                return null;

            await writer.WriteAsync("Jmeno: ");
            var username = await reader.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(username))
            {
                await writer.WriteLineAsync("Neplatne jmeno.");
                continue;
            }

            username = username.Trim();
            if (_onlinePlayers.ContainsKey(username.ToLowerInvariant()))
            {
                await writer.WriteLineAsync("Tento hrac uz je online.");
                continue;
            }

            await writer.WriteAsync("Heslo: ");
            var password = await reader.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(password))
            {
                await writer.WriteLineAsync("Neplatne heslo.");
                continue;
            }

            password = password.Trim();

            if (choice.Trim() == "2")
            {
                if (_playerManager.PlayerExists(username))
                {
                    await writer.WriteLineAsync("Tohle jmeno uz je obsazene.");
                    continue;
                }

                if (password.Length < 3)
                {
                    await writer.WriteLineAsync("Heslo musi mit aspon 3 znaky.");
                    continue;
                }

                _playerManager.Register(username, password);
                var data = _playerManager.LoadPlayer(username);
                if (data == null)
                    return null;

                return new PlayerSession { Username = username, Data = data };
            }

            var existingPlayer = _playerManager.Login(username, password);
            if (existingPlayer == null)
            {
                await writer.WriteLineAsync("Spatne jmeno nebo heslo.");
                continue;
            }

            return new PlayerSession { Username = username, Data = existingPlayer };
        }

        await writer.WriteLineAsync("Prilis mnoho pokusu. Odpojuji.");
        return null;
    }

    private async Task NotifyRoom(string roomId, string message, string exclude)
    {
        foreach (var player in _onlinePlayers.Values)
        {
            if (player.Username == exclude || player.Data.CurrentRoom != roomId || player.SendMessage == null)
                continue;

            try
            {
                await player.SendMessage($"\r\n{message}");
            }
            catch
            {
            }
        }
    }
}
