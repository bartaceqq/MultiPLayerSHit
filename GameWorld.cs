// ===========================================
// GameWorld.cs - Nacitani herniho sveta z JSON
// ===========================================

using System.Text.Json;

namespace MudGame;

public class GameWorld
{
    public GameConfig Config { get; private set; } = new();
    public Dictionary<string, Room> Rooms { get; } = new();
    public Dictionary<string, Item> Items { get; } = new();
    public Dictionary<string, Npc> Npcs { get; } = new();
    public Dictionary<string, Shop> Shops { get; } = new();
    public Dictionary<string, QuestDefinition> Quests { get; } = new();
    public Dictionary<string, RecipeDefinition> Recipes { get; } = new();
    public Dictionary<string, DialogueLine> Dialogues { get; } = new();
    public Dictionary<string, List<string>> RoomItems { get; } = new();

    private readonly Logger _logger;

    public GameWorld(Logger logger)
    {
        _logger = logger;
    }

    public void LoadAll(string dataPath)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        Config = new GameConfig();

        Rooms.Clear();
        Items.Clear();
        Npcs.Clear();
        Shops.Clear();
        Quests.Clear();
        Recipes.Clear();
        Dialogues.Clear();
        RoomItems.Clear();

        LoadRooms(dataPath, options);

        var configPath = Path.Combine(dataPath, "config.json");
        if (File.Exists(configPath))
            Config = LoadFile<GameConfig>(configPath, options);

        if (Rooms.Count == 0)
        {
            foreach (var room in LoadFile<List<Room>>(Path.Combine(dataPath, "rooms.json"), options))
                Rooms[room.Id] = room;
        }

        foreach (var item in LoadFile<List<Item>>(Path.Combine(dataPath, "items.json"), options))
            Items[item.Id] = item;

        foreach (var npc in LoadFile<List<Npc>>(Path.Combine(dataPath, "npcs.json"), options))
            Npcs[npc.Id] = npc;

        foreach (var shop in LoadFile<List<Shop>>(Path.Combine(dataPath, "shops.json"), options))
            Shops[shop.Id] = shop;

        foreach (var quest in LoadFile<List<QuestDefinition>>(Path.Combine(dataPath, "quests.json"), options))
            Quests[quest.Id] = quest;

        foreach (var recipe in LoadFile<List<RecipeDefinition>>(Path.Combine(dataPath, "recipes.json"), options))
            Recipes[recipe.Id] = recipe;

        foreach (var dialogue in LoadFile<List<DialogueLine>>(Path.Combine(dataPath, "dialogues.json"), options))
            Dialogues[dialogue.Id] = dialogue;

        foreach (var dialogue in LoadFile<List<DialogueLine>>(Path.Combine(dataPath, "dialogs.json"), options))
        {
            if (!Dialogues.ContainsKey(dialogue.Id))
                Dialogues[dialogue.Id] = dialogue;
        }

        if (string.IsNullOrWhiteSpace(Config.StartingRoom) && Rooms.Count > 0)
            Config.StartingRoom = Rooms.Keys.First();

        if (!Rooms.ContainsKey(Config.StartingRoom) && Rooms.Count > 0)
            Config.StartingRoom = Rooms.Keys.First();

        foreach (var room in Rooms.Values)
            RoomItems[room.Id] = new List<string>(room.Items);

        _logger.Info(
            $"Svet nacten: {Rooms.Count} mistnosti, {Items.Count} predmetu, {Npcs.Count} NPC, {Quests.Count} zakazek, {Recipes.Count} receptu, {Dialogues.Count} dialogu");
    }

    private void LoadRooms(string dataPath, JsonSerializerOptions options)
    {
        var worldPath = Path.Combine(dataPath, "world.json");
        if (!File.Exists(worldPath))
            return;

        var json = File.ReadAllText(worldPath);
        var trimmed = json.TrimStart();

        if (trimmed.StartsWith("{"))
        {
            var worldFile = JsonSerializer.Deserialize<WorldFile>(json, options);
            if (worldFile == null)
                return;

            if (worldFile.Config != null)
                Config = worldFile.Config;

            foreach (var room in worldFile.Rooms)
                Rooms[room.Id] = room;

            return;
        }

        try
        {
            var directRooms = JsonSerializer.Deserialize<List<Room>>(json, options) ?? new List<Room>();
            foreach (var room in directRooms)
                Rooms[room.Id] = room;

            return;
        }
        catch
        {
            var roomsFromLegacyWorld = ParseLegacyRooms(json);
            foreach (var room in roomsFromLegacyWorld)
                Rooms[room.Id] = room;
        }
    }

    private static List<Room> ParseLegacyRooms(string json)
    {
        var result = new List<Room>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var node in doc.RootElement.EnumerateArray())
        {
            var room = new Room
            {
                Id = ReadString(node, "Id"),
                Name = ReadString(node, "Name"),
                Description = ReadString(node, "Description"),
                Items = ReadStringList(node, "Items"),
                Npcs = ReadStringList(node, "Npcs")
            };

            if (node.TryGetProperty("Exits", out var exitsNode) && exitsNode.ValueKind == JsonValueKind.Object)
            {
                foreach (var exitNode in exitsNode.EnumerateObject())
                {
                    var exitName = exitNode.Name;
                    if (exitNode.Value.ValueKind == JsonValueKind.String)
                    {
                        room.Exits[exitName] = exitNode.Value.GetString() ?? "";
                        continue;
                    }

                    if (exitNode.Value.ValueKind != JsonValueKind.Object)
                        continue;

                    var target = ReadString(exitNode.Value, "Target");
                    if (!string.IsNullOrWhiteSpace(target))
                        room.Exits[exitName] = target;

                    var requiredItem = ReadString(exitNode.Value, "RequiredItem");
                    if (!string.IsNullOrWhiteSpace(requiredItem))
                        room.LockedExits[exitName] = requiredItem;

                    var lockMessage = ReadString(exitNode.Value, "LockMessage");
                    if (!string.IsNullOrWhiteSpace(lockMessage))
                        room.LockMessages[exitName] = lockMessage;
                }
            }

            result.Add(room);
        }

        return result;
    }

    private static string ReadString(JsonElement node, string propertyName)
    {
        if (!node.TryGetProperty(propertyName, out var property) || property.ValueKind != JsonValueKind.String)
            return "";

        return property.GetString() ?? "";
    }

    private static List<string> ReadStringList(JsonElement node, string propertyName)
    {
        if (!node.TryGetProperty(propertyName, out var property) || property.ValueKind != JsonValueKind.Array)
            return new List<string>();

        var result = new List<string>();
        foreach (var item in property.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                result.Add(item.GetString() ?? "");
        }

        return result;
    }

    public string? FindItemInRoom(string roomId, string search)
    {
        if (!RoomItems.TryGetValue(roomId, out var itemsInRoom))
            return null;

        foreach (var itemId in itemsInRoom)
        {
            if (!Items.TryGetValue(itemId, out var item))
                continue;

            if (MatchesName(item.Name, search) || itemId.Equals(search, StringComparison.OrdinalIgnoreCase))
                return itemId;
        }

        return null;
    }

    public string? FindItemInInventory(List<string> inventory, string search)
    {
        foreach (var itemId in inventory)
        {
            if (!Items.TryGetValue(itemId, out var item))
                continue;

            if (MatchesName(item.Name, search) || itemId.Equals(search, StringComparison.OrdinalIgnoreCase))
                return itemId;
        }

        return null;
    }

    public Npc? FindNpcInRoom(string roomId, string search)
    {
        if (!Rooms.TryGetValue(roomId, out var room))
            return null;

        foreach (var npcId in room.Npcs)
        {
            if (!Npcs.TryGetValue(npcId, out var npc))
                continue;

            if (MatchesName(npc.Name, search) || npcId.Equals(search, StringComparison.OrdinalIgnoreCase))
                return npc;
        }

        return null;
    }

    public QuestDefinition? FindQuest(string search)
    {
        foreach (var quest in Quests.Values)
        {
            if (MatchesName(quest.Name, search) || quest.Id.Equals(search, StringComparison.OrdinalIgnoreCase))
                return quest;
        }

        return null;
    }

    public QuestServer? FindQuestServer(QuestDefinition quest, string search)
    {
        foreach (var server in quest.Servers)
        {
            if (MatchesName(server.Name, search) || server.Id.Equals(search, StringComparison.OrdinalIgnoreCase))
                return server;
        }

        return null;
    }

    public static bool MatchesName(string name, string search)
    {
        var normalizedName = RemoveDiacritics(name.ToLowerInvariant());
        var normalizedSearch = RemoveDiacritics(search.ToLowerInvariant().Trim());
        return normalizedName.Contains(normalizedSearch);
    }

    public static string RemoveDiacritics(string text)
    {
        var map = new Dictionary<char, char>
        {
            ['á'] = 'a', ['č'] = 'c', ['ď'] = 'd', ['é'] = 'e', ['ě'] = 'e',
            ['í'] = 'i', ['ň'] = 'n', ['ó'] = 'o', ['ř'] = 'r', ['š'] = 's',
            ['ť'] = 't', ['ú'] = 'u', ['ů'] = 'u', ['ý'] = 'y', ['ž'] = 'z'
        };

        var result = new char[text.Length];
        for (var i = 0; i < text.Length; i++)
            result[i] = map.GetValueOrDefault(text[i], text[i]);

        return new string(result);
    }

    private static T LoadFile<T>(string path, JsonSerializerOptions options) where T : new()
    {
        if (!File.Exists(path))
            return new T();

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<T>(json, options) ?? new T();
    }
}
