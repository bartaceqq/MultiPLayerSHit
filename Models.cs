// ===========================================
// Models.cs - Datove tridy pro cely projekt
// ===========================================

namespace MudGame;

public class GameConfig
{
    public int Port { get; set; } = 13820;
    public int MaxInventorySize { get; set; } = 8;
    public string StartingRoom { get; set; } = "recepce";
    public int StartingCredits { get; set; } = 40;
    public int StartingEnergy { get; set; } = 80;
    public int GoalCompletedOrders { get; set; } = 2;
}

public class WorldFile
{
    public GameConfig? Config { get; set; }
    public List<Room> Rooms { get; set; } = new();
}

public class Room
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public Dictionary<string, string> Exits { get; set; } = new();
    public List<string> Items { get; set; } = new();
    public List<string> Npcs { get; set; } = new();
    public Dictionary<string, string> LockedExits { get; set; } = new();
    public Dictionary<string, string> LockMessages { get; set; } = new();
}

public class Item
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int Value { get; set; }
    public bool Usable { get; set; }
    public int HealAmount { get; set; }
    public bool IsKey { get; set; }
}

public class Npc
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Dialog { get; set; } = "";
    public bool IsShopkeeper { get; set; }
    public string ShopId { get; set; } = "";
    public bool IsQuestGiver { get; set; }
}

public class Shop
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<ShopItem> Items { get; set; } = new();
}

public class ShopItem
{
    public string ItemId { get; set; } = "";
    public int BuyPrice { get; set; }
    public int SellPrice { get; set; }
}

public class QuestDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string IssuerNpcId { get; set; } = "";
    public string RackRoomId { get; set; } = "";
    public string RackLabel { get; set; } = "";
    public string RouterName { get; set; } = "Core router";
    public string SwitchName { get; set; } = "Top-of-rack switch";
    public string Gateway { get; set; } = "";
    public string SubnetMask { get; set; } = "";
    public int RewardCredits { get; set; }
    public string CompletionMessage { get; set; } = "";
    public List<QuestServer> Servers { get; set; } = new();
}

public class QuestServer
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
}

public class RecipeDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Ingredients { get; set; } = new();
    public string ResultItemId { get; set; } = "";
}

public class DialogueLine
{
    public string Id { get; set; } = "";
    public string NpcId { get; set; } = "";
    public string Text { get; set; } = "";
}

public class PlayerQuestState
{
    public string QuestId { get; set; } = "";
    public bool Accepted { get; set; }
    public bool Completed { get; set; }
    public List<string> ConnectedServers { get; set; } = new();
    public Dictionary<string, string> ServerIpAssignments { get; set; } = new();
    public List<string> PingedServers { get; set; } = new();
    public string AcceptedAtUtc { get; set; } = "";
    public string CompletedAtUtc { get; set; } = "";
}

public class PlayerData
{
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string PasswordSalt { get; set; } = "";
    public string CurrentRoom { get; set; } = "";
    public List<string> Inventory { get; set; } = new();
    public int Credits { get; set; }
    public int Energy { get; set; }
    public int MaxEnergy { get; set; }
    public string ActiveQuestId { get; set; } = "";
    public Dictionary<string, PlayerQuestState> QuestStates { get; set; } = new();
    public List<string> CompletedQuestIds { get; set; } = new();
    public int CompletedOrders { get; set; }
    public bool HasWon { get; set; }
    public string CompletedGameAtUtc { get; set; } = "";
}

public class PlayerSession
{
    public string Username { get; set; } = "";
    public PlayerData Data { get; set; } = new();
    public Func<string, Task>? SendMessage { get; set; }
}
