// ===========================================
// PlayerManager.cs - Ucty, prihlaseni a persistence
// ===========================================

using System.Security.Cryptography;
using System.Text.Json;

namespace MudGame;

public class PlayerManager
{
    private readonly string _saveFolder;
    private readonly GameConfig _config;
    private readonly Logger _logger;
    private readonly object _lock = new();

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public PlayerManager(GameConfig config, Logger logger)
    {
        _config = config;
        _logger = logger;
        _saveFolder = "SaveData";
        Directory.CreateDirectory(_saveFolder);
    }

    public bool PlayerExists(string username)
    {
        return File.Exists(GetFilePath(username));
    }

    public bool Register(string username, string password)
    {
        if (PlayerExists(username))
            return false;

        var saltBytes = new byte[32];
        using (var rng = RandomNumberGenerator.Create())
            rng.GetBytes(saltBytes);

        var salt = Convert.ToBase64String(saltBytes);
        var hash = HashPassword(password, salt);

        var player = new PlayerData
        {
            Username = username,
            PasswordHash = hash,
            PasswordSalt = salt,
            CurrentRoom = _config.StartingRoom,
            Credits = _config.StartingCredits,
            Energy = _config.StartingEnergy,
            MaxEnergy = _config.StartingEnergy
        };

        SavePlayer(player);
        _logger.Info($"Novy hrac registrovan: {username}");
        return true;
    }

    public PlayerData? Login(string username, string password)
    {
        var player = LoadPlayer(username);
        if (player == null)
            return null;

        var hash = HashPassword(password, player.PasswordSalt);
        if (hash != player.PasswordHash)
            return null;

        _logger.Info($"Hrac prihlasen: {username}");
        return player;
    }

    public void SavePlayer(PlayerData player)
    {
        NormalizePlayer(player);
        var json = JsonSerializer.Serialize(player, JsonOptions);
        lock (_lock)
        {
            File.WriteAllText(GetFilePath(player.Username), json);
        }
    }

    public PlayerData? LoadPlayer(string username)
    {
        var path = GetFilePath(username);
        if (!File.Exists(path))
            return null;

        lock (_lock)
        {
            var json = File.ReadAllText(path);
            var player = JsonSerializer.Deserialize<PlayerData>(json);
            if (player == null)
                return null;

            NormalizePlayer(player);
            return player;
        }
    }

    public List<PlayerData> LoadAllPlayers()
    {
        var result = new List<PlayerData>();

        lock (_lock)
        {
            foreach (var path in Directory.EnumerateFiles(_saveFolder, "*.json"))
            {
                try
                {
                    var json = File.ReadAllText(path);
                    var player = JsonSerializer.Deserialize<PlayerData>(json);
                    if (player == null)
                        continue;

                    NormalizePlayer(player);
                    result.Add(player);
                }
                catch (Exception ex)
                {
                    _logger.Error($"Nepodarilo se nacist save {path}: {ex.Message}");
                }
            }
        }

        return result;
    }

    private string GetFilePath(string username)
    {
        return Path.Combine(_saveFolder, username.ToLowerInvariant() + ".json");
    }

    private void NormalizePlayer(PlayerData player)
    {
        player.Inventory ??= new List<string>();
        player.QuestStates ??= new Dictionary<string, PlayerQuestState>();
        player.CompletedQuestIds ??= new List<string>();
        player.ActiveQuestId ??= "";
        player.CompletedGameAtUtc ??= "";

        if (string.IsNullOrWhiteSpace(player.CurrentRoom))
            player.CurrentRoom = _config.StartingRoom;

        if (player.MaxEnergy <= 0)
            player.MaxEnergy = _config.StartingEnergy;

        if (player.Energy <= 0)
            player.Energy = player.MaxEnergy;

        if (player.Credits < 0)
            player.Credits = 0;

        foreach (var state in player.QuestStates.Values)
        {
            state.ConnectedServers ??= new List<string>();
            state.ServerIpAssignments ??= new Dictionary<string, string>();
            state.PingedServers ??= new List<string>();
            state.AcceptedAtUtc ??= "";
            state.CompletedAtUtc ??= "";
        }
    }

    private static string HashPassword(string password, string salt)
    {
        using var pbkdf2 = new Rfc2898DeriveBytes(
            password,
            Convert.FromBase64String(salt),
            100000,
            HashAlgorithmName.SHA256);

        return Convert.ToBase64String(pbkdf2.GetBytes(32));
    }
}
