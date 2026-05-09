// ===========================================
// Program.cs - Vstupni bod serveru
// ===========================================

using System.Text;
using MudGame;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

var dataPath = ResolveDataPath();

Console.WriteLine("=======================================");
Console.WriteLine("  DataCenter Ops MUD Server v1.0      ");
Console.WriteLine("=======================================\n");

using var logger = new Logger();
logger.Info("Server se spousti...");

var world = new GameWorld(logger);
try
{
    world.LoadAll(dataPath);
    Console.WriteLine(
        $"Nacteno: {world.Rooms.Count} mistnosti, {world.Items.Count} predmetu, {world.Npcs.Count} NPC, {world.Quests.Count} zakazek");
}
catch (Exception ex)
{
    Console.WriteLine($"Chyba pri nacitani dat: {ex.Message}");
    return;
}

var playerManager = new PlayerManager(world.Config, logger);
var server = new GameServer(world, playerManager, logger);
await server.Start(world.Config.Port);

static string ResolveDataPath()
{
    var candidates = new[]
    {
        "resources",
        "Data",
        Path.Combine(AppContext.BaseDirectory, "resources"),
        Path.Combine(AppContext.BaseDirectory, "Data")
    };

    foreach (var candidate in candidates)
    {
        if (Directory.Exists(candidate))
            return candidate;
    }

    throw new DirectoryNotFoundException("Nenalezen adresar resources/ ani Data/.");
}
