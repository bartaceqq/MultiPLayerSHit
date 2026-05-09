// ===========================================
// CommandHandler.cs - Zpracovani hernich prikazu
// ===========================================

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MudGame;

public class CommandHandler
{
    private readonly GameWorld _world;
    private readonly Logger _logger;
    private readonly Func<List<PlayerSession>> _getOnlinePlayers;
    private readonly Action<PlayerData> _savePlayer;
    private readonly Func<List<PlayerData>> _loadAllPlayers;

    public CommandHandler(
        GameWorld world,
        Logger logger,
        Func<List<PlayerSession>> getOnlinePlayers,
        Action<PlayerData> savePlayer,
        Func<List<PlayerData>> loadAllPlayers)
    {
        _world = world;
        _logger = logger;
        _getOnlinePlayers = getOnlinePlayers;
        _savePlayer = savePlayer;
        _loadAllPlayers = loadAllPlayers;
    }

    public async Task<string> HandleCommand(PlayerSession session, string input)
    {
        input = input.Trim();
        if (string.IsNullOrEmpty(input))
            return "";

        _logger.Command(session.Username, input);

        var parts = input.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var command = GameWorld.RemoveDiacritics(parts[0].ToLowerInvariant());
        var argument = parts.Length > 1 ? parts[1].Trim() : "";

        return command switch
        {
            "rozhledni" or "prozkoumej" or "look" => Look(session),
            "jdi" => await Move(session, argument),
            "vezmi" or "seber" => PickUp(session, argument),
            "poloz" or "odloz" => Drop(session, argument),
            "inventar" or "inv" or "i" => ShowInventory(session),
            "pouzij" => UseItem(session, argument),
            "mluv" => TalkToNpc(session, argument),
            "zakazky" or "ukoly" => ShowQuests(session),
            "prijmi" => AcceptQuest(session, argument),
            "stavzakazky" or "zakazka" => ShowActiveQuest(session),
            "kabel" or "zapoj" => ConnectCable(session, argument),
            "nastavip" or "ip" => SetIp(session, argument),
            "ping" or "test" => PingServer(session, argument),
            "odevzdej" => await TurnInQuest(session),
            "nakup" or "kup" => Buy(session, argument),
            "prodej" => Sell(session, argument),
            "rekni" => await Say(session, argument),
            "krik" => await Shout(session, argument),
            "stav" or "stats" => ShowStats(session),
            "kdo" or "hraci" => ShowPlayers(),
            "vysledky" or "zebricek" => ShowResults(),
            "pomoc" or "help" => ShowHelp(),
            "odhlasit" or "quit" or "exit" => "LOGOUT",
            _ => $"Neznamy prikaz '{parts[0]}'. Napis 'pomoc' pro napovedu."
        };
    }

    private string Look(PlayerSession session)
    {
        if (!_world.Rooms.TryGetValue(session.Data.CurrentRoom, out var room))
            return "Jsi mimo znamou mapu. Prihlasil ses s neplatnou lokaci.";

        var sb = new StringBuilder();
        sb.AppendLine($"\n=== {room.Name} ===");
        sb.AppendLine(room.Description);

        sb.Append("\nVychody: ");
        if (room.Exits.Count == 0)
        {
            sb.AppendLine("zadne");
        }
        else
        {
            var exitNames = new List<string>();
            foreach (var exit in room.Exits.Keys)
            {
                exitNames.Add(room.LockedExits.ContainsKey(exit) ? $"{exit} [zamceno]" : exit);
            }

            sb.AppendLine(string.Join(", ", exitNames));
        }

        sb.Append("Predmety: ");
        if (_world.RoomItems.TryGetValue(room.Id, out var items) && items.Count > 0)
        {
            var itemNames = FormatItemCounts(items);
            sb.AppendLine(itemNames.Count > 0 ? string.Join(", ", itemNames) : "zadne");
        }
        else
        {
            sb.AppendLine("zadne");
        }

        sb.Append("NPC: ");
        if (room.Npcs.Count > 0)
        {
            var npcNames = room.Npcs
                .Where(npcId => _world.Npcs.ContainsKey(npcId))
                .Select(npcId => _world.Npcs[npcId].Name)
                .ToList();
            sb.AppendLine(npcNames.Count > 0 ? string.Join(", ", npcNames) : "zadne");
        }
        else
        {
            sb.AppendLine("zadne");
        }

        var activeQuest = GetActiveQuest(session);
        if (activeQuest != null && activeQuest.RackRoomId == room.Id)
        {
            var state = GetQuestState(session, activeQuest.Id);
            if (state != null)
            {
                sb.AppendLine();
                sb.Append(RenderRackStatus(activeQuest, state));
            }
        }

        var playersHere = _getOnlinePlayers()
            .Where(player => player.Username != session.Username && player.Data.CurrentRoom == room.Id)
            .Select(player => player.Username)
            .ToList();

        sb.Append("Hraci: ");
        sb.AppendLine(playersHere.Count > 0 ? string.Join(", ", playersHere) : "zadni dalsi");

        return sb.ToString();
    }

    private async Task<string> Move(PlayerSession session, string direction)
    {
        if (string.IsNullOrWhiteSpace(direction))
            return "Kam chces jit? Pouzij 'jdi <smer>'.";

        if (!_world.Rooms.TryGetValue(session.Data.CurrentRoom, out var room))
            return "Aktualni mistnost neexistuje.";

        string? targetRoomId = null;
        string? matchedExit = null;

        foreach (var exit in room.Exits)
        {
            if (GameWorld.RemoveDiacritics(exit.Key.ToLowerInvariant()) !=
                GameWorld.RemoveDiacritics(direction.ToLowerInvariant()))
                continue;

            matchedExit = exit.Key;
            targetRoomId = exit.Value;
            break;
        }

        if (targetRoomId == null || matchedExit == null)
            return $"Tim smerem jit nemuzes. Dostupne vychody: {string.Join(", ", room.Exits.Keys)}";

        if (room.LockedExits.TryGetValue(matchedExit, out var requiredItem) &&
            !session.Data.Inventory.Contains(requiredItem))
        {
            if (room.LockMessages.TryGetValue(matchedExit, out var lockMessage))
                return lockMessage;

            return "Tudy se ted nedostanes.";
        }

        if (!_world.Rooms.ContainsKey(targetRoomId))
            return "Cesta vede do neexistujici mistnosti.";

        var oldRoomId = session.Data.CurrentRoom;
        session.Data.CurrentRoom = targetRoomId;
        ChangeEnergy(session, -1);
        _savePlayer(session.Data);

        await SendToRoom(oldRoomId, $"{session.Username} odchazi smerem {matchedExit}.", session.Username);
        await SendToRoom(targetRoomId, $"{session.Username} prisel do mistnosti.", session.Username);

        return Look(session);
    }

    private string PickUp(PlayerSession session, string itemName)
    {
        if (string.IsNullOrWhiteSpace(itemName))
            return "Co chces vzit? Pouzij 'vezmi <predmet>'.";

        if (session.Data.Inventory.Count >= _world.Config.MaxInventorySize)
            return "Inventar je plny.";

        var roomId = session.Data.CurrentRoom;
        var itemId = _world.FindItemInRoom(roomId, itemName);
        if (itemId == null)
            return "Takovy predmet tu neni.";

        _world.RoomItems[roomId].Remove(itemId);
        session.Data.Inventory.Add(itemId);
        _savePlayer(session.Data);

        return $"Vzal jsi: {_world.Items[itemId].Name}";
    }

    private string Drop(PlayerSession session, string itemName)
    {
        if (string.IsNullOrWhiteSpace(itemName))
            return "Co chces odlozit? Pouzij 'poloz <predmet>'.";

        var itemId = _world.FindItemInInventory(session.Data.Inventory, itemName);
        if (itemId == null)
            return "Takovy predmet nemas.";

        session.Data.Inventory.Remove(itemId);
        if (!_world.RoomItems.ContainsKey(session.Data.CurrentRoom))
            _world.RoomItems[session.Data.CurrentRoom] = new List<string>();

        _world.RoomItems[session.Data.CurrentRoom].Add(itemId);
        _savePlayer(session.Data);

        return $"Odlozil jsi: {_world.Items[itemId].Name}";
    }

    private string ShowInventory(PlayerSession session)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"\n=== Inventar ({session.Data.Inventory.Count}/{_world.Config.MaxInventorySize}) ===");
        sb.AppendLine($"Kredity: {session.Data.Credits}");
        sb.AppendLine($"Energie: {session.Data.Energy}/{session.Data.MaxEnergy}");

        if (session.Data.Inventory.Count == 0)
        {
            sb.AppendLine("Inventar je prazdny.");
            return sb.ToString();
        }

        foreach (var entry in FormatItemCounts(session.Data.Inventory))
            sb.AppendLine($"  - {entry}");

        return sb.ToString();
    }

    private string UseItem(PlayerSession session, string itemName)
    {
        if (string.IsNullOrWhiteSpace(itemName))
            return "Co chces pouzit? Pouzij 'pouzij <predmet>'.";

        var itemId = _world.FindItemInInventory(session.Data.Inventory, itemName);
        if (itemId == null)
            return "Takovy predmet nemas.";

        var item = _world.Items[itemId];
        if (!item.Usable)
            return $"{item.Name} nejde takhle pouzit.";

        session.Data.Inventory.Remove(itemId);

        var sb = new StringBuilder();
        if (item.HealAmount > 0)
        {
            var before = session.Data.Energy;
            session.Data.Energy = Math.Min(session.Data.MaxEnergy, session.Data.Energy + item.HealAmount);
            sb.AppendLine(
                $"Pouzil jsi {item.Name}. Energie: {before} -> {session.Data.Energy}/{session.Data.MaxEnergy}");
        }
        else
        {
            sb.AppendLine($"Pouzil jsi {item.Name}.");
        }

        _savePlayer(session.Data);
        return sb.ToString();
    }

    private string TalkToNpc(PlayerSession session, string npcName)
    {
        if (string.IsNullOrWhiteSpace(npcName))
            return "S kym chces mluvit? Pouzij 'mluv <jmeno>'.";

        var npc = _world.FindNpcInRoom(session.Data.CurrentRoom, npcName);
        if (npc == null)
            return "Takova postava tu neni.";

        var sb = new StringBuilder();
        sb.AppendLine($"\n{npc.Name}: \"{npc.Dialog}\"");

        if (npc.IsQuestGiver)
        {
            if (!string.IsNullOrWhiteSpace(session.Data.ActiveQuestId))
                sb.AppendLine("Mas rozpracovanou zakazku. Pouzij 'stavzakazky' a po splneni 'odevzdej'.");
            else
                sb.AppendLine("Pouzij 'zakazky' pro seznam praci a 'prijmi <id>' pro prevzeti.");
        }

        if (npc.IsShopkeeper)
            sb.AppendLine("Pro nakup pouzij 'nakup' nebo 'nakup <predmet>'.");

        return sb.ToString();
    }

    private string ShowQuests(PlayerSession session)
    {
        var sb = new StringBuilder();
        sb.AppendLine("\n=== Servisni zakazky ===");

        foreach (var quest in _world.Quests.Values.OrderBy(quest => quest.Id))
        {
            var status = "k dispozici";
            if (session.Data.ActiveQuestId == quest.Id)
                status = "aktivni";
            else if (session.Data.CompletedQuestIds.Contains(quest.Id))
                status = "dokoncena";

            sb.AppendLine($"{quest.Id} - {quest.Name} [{status}]");
            sb.AppendLine(
                $"  Rack: {quest.RackLabel} | Gateway: {quest.Gateway} | Maska: {quest.SubnetMask} | Servery: {quest.Servers.Count} | Odmena: {quest.RewardCredits} kreditu");
        }

        sb.AppendLine("\nZakazku prevezmes prikazem 'prijmi <id>' u koordinatorky.");
        return sb.ToString();
    }

    private string AcceptQuest(PlayerSession session, string questName)
    {
        if (string.IsNullOrWhiteSpace(questName))
            return "Kterou zakazku chces prijmout? Pouzij 'prijmi <id>'.";

        if (!string.IsNullOrWhiteSpace(session.Data.ActiveQuestId))
            return "Uz mas aktivni zakazku. Nejdriv ji dokonc nebo odevzdej.";

        var quest = _world.FindQuest(questName);
        if (quest == null)
            return "Takova zakazka neexistuje.";

        if (session.Data.CompletedQuestIds.Contains(quest.Id))
            return "Tuto zakazku uz mas hotovou.";

        if (!_world.Rooms.TryGetValue(session.Data.CurrentRoom, out var room) || !room.Npcs.Contains(quest.IssuerNpcId))
            return "Zakazku muzes prevzit jen u prislusneho koordinacniho NPC.";

        var state = new PlayerQuestState
        {
            QuestId = quest.Id,
            Accepted = true,
            Completed = false,
            PingedServers = new List<string>(),
            AcceptedAtUtc = DateTime.UtcNow.ToString("O")
        };

        session.Data.QuestStates[quest.Id] = state;
        session.Data.ActiveQuestId = quest.Id;
        _savePlayer(session.Data);

        var sb = new StringBuilder();
        sb.AppendLine($"\nPrijal jsi zakazku: {quest.Name}");
        sb.AppendLine(quest.Description);
        sb.AppendLine($"Rack: {quest.RackLabel}");
        sb.AppendLine($"Gateway: {quest.Gateway}");
        sb.AppendLine($"Maska: {quest.SubnetMask}");
        sb.AppendLine($"Pocet serveru: {quest.Servers.Count}");
        sb.AppendLine("Switch je uz uplinkem pripojeny do routeru. Potrebujes jen zapojit servery a nastavit jim vhodne IP adresy.");
        sb.AppendLine("Pouzij 'stavzakazky', 'kabel <server>', 'nastavip <server> <ip>' a nakonec 'ping <server>'.");
        return sb.ToString();
    }

    private string ShowActiveQuest(PlayerSession session)
    {
        var quest = GetActiveQuest(session);
        if (quest == null)
            return "Nemas aktivni zakazku.";

        var state = GetQuestState(session, quest.Id);
        if (state == null)
            return "Aktivni zakazka nema ulozeny stav.";

        var sb = new StringBuilder();
        sb.AppendLine($"\n=== {quest.Name} ===");
        sb.AppendLine(quest.Description);
        sb.AppendLine($"Rack: {quest.RackLabel}");
        sb.AppendLine(
            $"Mistnost: {(_world.Rooms.TryGetValue(quest.RackRoomId, out var room) ? room.Name : quest.RackRoomId)}");
        sb.AppendLine($"Gateway: {quest.Gateway}");
        sb.AppendLine($"Maska: {quest.SubnetMask}");
        sb.AppendLine($"Odmena: {quest.RewardCredits} kreditu");
        sb.AppendLine();
        sb.Append(RenderRackStatus(quest, state));
        return sb.ToString();
    }

    private string ConnectCable(PlayerSession session, string serverName)
    {
        if (string.IsNullOrWhiteSpace(serverName))
            return "Ktery server chces zapojit? Pouzij 'kabel <server>'.";

        var quest = GetActiveQuest(session);
        if (quest == null)
            return "Nemas aktivni zakazku.";

        if (session.Data.CurrentRoom != quest.RackRoomId)
            return $"Tuto akci muzes delat jen v racku {quest.RackLabel}.";

        var state = GetQuestState(session, quest.Id);
        if (state == null)
            return "Stav zakazky se nepodarilo nacist.";

        var server = _world.FindQuestServer(quest, serverName);
        if (server == null)
            return "Takovy server v teto zakazce neni.";

        if (state.ConnectedServers.Contains(server.Id))
            return $"{server.Name} uz je do switchu zapojeny.";

        if (!session.Data.Inventory.Contains("patch_kabel"))
            return "Chybi ti patch kabel. Vezmi ho ve skladu nebo si ho kup u skladnika.";

        session.Data.Inventory.Remove("patch_kabel");
        state.ConnectedServers.Add(server.Id);
        ChangeEnergy(session, -1);
        _savePlayer(session.Data);

        var remainingPatchCables = session.Data.Inventory.Count(itemId => itemId == "patch_kabel");

        return
            $"{server.Name} je pripojen do {quest.SwitchName}. Uplink mezi {quest.SwitchName} a {quest.RouterName} byl pripraven predem. Zbyva ti {remainingPatchCables}x patch kabel.";
    }

    private string SetIp(PlayerSession session, string argument)
    {
        if (string.IsNullOrWhiteSpace(argument))
            return "Pouzij 'nastavip <server> <ipv4_adresa>'.";

        var parts = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
            return "Pouzij 'nastavip <server> <ipv4_adresa>'.";

        var serverName = parts[0];
        var ipAddress = parts[1];

        var quest = GetActiveQuest(session);
        if (quest == null)
            return "Nemas aktivni zakazku.";

        if (session.Data.CurrentRoom != quest.RackRoomId)
            return $"IP konfiguraci muzes delat jen v racku {quest.RackLabel}.";

        var state = GetQuestState(session, quest.Id);
        if (state == null)
            return "Stav zakazky se nepodarilo nacist.";

        var server = _world.FindQuestServer(quest, serverName);
        if (server == null)
            return "Takovy server v teto zakazce neni.";

        if (!state.ConnectedServers.Contains(server.Id))
            return $"{server.Name} nejdriv zapoj do switchu prikazem 'kabel {server.Id}'.";

        if (!TryValidateQuestIp(quest, state, server.Id, ipAddress, out var validationError))
            return validationError;

        state.ServerIpAssignments[server.Id] = ipAddress;
        state.PingedServers.Remove(server.Id);
        ChangeEnergy(session, -1);
        _savePlayer(session.Data);

        return $"{server.Name} ma nastavenou IP adresu {ipAddress}.";
    }

    private string PingServer(PlayerSession session, string serverName)
    {
        if (string.IsNullOrWhiteSpace(serverName))
            return "Ktery server chces otestovat? Pouzij 'ping <server>'.";

        var quest = GetActiveQuest(session);
        if (quest == null)
            return "Nemas aktivni zakazku.";

        if (session.Data.CurrentRoom != quest.RackRoomId)
            return $"Ping test muzes spustit jen v racku {quest.RackLabel}.";

        var state = GetQuestState(session, quest.Id);
        if (state == null)
            return "Stav zakazky se nepodarilo nacist.";

        var server = _world.FindQuestServer(quest, serverName);
        if (server == null)
            return "Takovy server v teto zakazce neni.";

        if (!state.ConnectedServers.Contains(server.Id))
            return $"{server.Name} neni pripojeny do switchu.";

        if (!state.ServerIpAssignments.TryGetValue(server.Id, out var ipAddress) || string.IsNullOrWhiteSpace(ipAddress))
            return $"{server.Name} nema nastavenou IP adresu.";

        if (!TryValidateQuestIp(quest, state, server.Id, ipAddress, out var validationError))
            return validationError;

        if (!state.PingedServers.Contains(server.Id))
            state.PingedServers.Add(server.Id);

        ChangeEnergy(session, -1);
        _savePlayer(session.Data);

        return $"PING {server.Name} ({ipAddress}) -> OK. NPC sitar rika: zkus ping.";
    }

    private async Task<string> TurnInQuest(PlayerSession session)
    {
        var quest = GetActiveQuest(session);
        if (quest == null)
            return "Nemas aktivni zakazku.";

        if (!_world.Rooms.TryGetValue(session.Data.CurrentRoom, out var room) || !room.Npcs.Contains(quest.IssuerNpcId))
            return "Zakazku odevzdas u NPC, ktere ji zadalo.";

        var state = GetQuestState(session, quest.Id);
        if (state == null)
            return "Stav zakazky se nepodarilo nacist.";

        var issues = GetQuestBlockingIssues(quest, state);
        if (issues.Count > 0)
        {
            var sbIssues = new StringBuilder();
            sbIssues.AppendLine("Zakazku zatim nelze odevzdat:");
            foreach (var issue in issues)
                sbIssues.AppendLine($"  - {issue}");
            return sbIssues.ToString();
        }

        state.Completed = true;
        state.CompletedAtUtc = DateTime.UtcNow.ToString("O");
        session.Data.ActiveQuestId = "";

        if (!session.Data.CompletedQuestIds.Contains(quest.Id))
            session.Data.CompletedQuestIds.Add(quest.Id);

        session.Data.CompletedOrders = session.Data.CompletedQuestIds.Count;
        session.Data.Credits += quest.RewardCredits;

        var justWon = false;
        if (!session.Data.HasWon && session.Data.CompletedOrders >= _world.Config.GoalCompletedOrders)
        {
            session.Data.HasWon = true;
            session.Data.CompletedGameAtUtc = DateTime.UtcNow.ToString("O");
            justWon = true;
        }

        _savePlayer(session.Data);

        if (justWon)
        {
            foreach (var player in _getOnlinePlayers())
            {
                if (player.Username == session.Username || player.SendMessage == null)
                    continue;

                await player.SendMessage(
                    $"\n{session.Username} dokoncil vsechny servisni zakazky smeny a uzavrel hru.");
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine($"\nZakazka '{quest.Name}' byla odevzdana.");
        sb.AppendLine(quest.CompletionMessage);
        sb.AppendLine($"Ziskavas {quest.RewardCredits} kreditu. Celkem mas {session.Data.Credits}.");

        if (justWon)
        {
            sb.AppendLine();
            sb.AppendLine("========================================");
            sb.AppendLine("  VSECHNY POVINNE ZAKAZKY JSOU HOTOVE");
            sb.AppendLine("  Smenu jsi uspesne uzavrel.");
            sb.AppendLine("  Vysledek se zapsal do prehledu 'vysledky'.");
            sb.AppendLine("========================================");
        }

        return sb.ToString();
    }

    private string Buy(PlayerSession session, string itemName)
    {
        var shopkeeper = FindShopkeeper(session);
        if (shopkeeper == null)
            return "Tady nikdo nic neprodava.";

        if (!_world.Shops.TryGetValue(shopkeeper.ShopId, out var shop))
            return "Obchodni data nejsou dostupna.";

        if (string.IsNullOrWhiteSpace(itemName))
        {
            var sb = new StringBuilder();
            sb.AppendLine($"\n=== {shop.Name} ===");
            sb.AppendLine($"Tve kredity: {session.Data.Credits}");
            foreach (var shopItem in shop.Items)
            {
                if (_world.Items.TryGetValue(shopItem.ItemId, out var item))
                    sb.AppendLine($"  {item.Name} - nakup {shopItem.BuyPrice} | prodej {shopItem.SellPrice}");
            }

            sb.AppendLine("\nPro nakup pouzij 'nakup <predmet>'.");
            return sb.ToString();
        }

        var selected = shop.Items.FirstOrDefault(shopItem =>
            _world.Items.TryGetValue(shopItem.ItemId, out var item) && GameWorld.MatchesName(item.Name, itemName));

        if (selected == null || !_world.Items.ContainsKey(selected.ItemId))
            return "Takovy predmet v nabidce neni.";

        if (session.Data.Credits < selected.BuyPrice)
            return $"Nemas dost kreditu. Potrebujes {selected.BuyPrice}, mas {session.Data.Credits}.";

        if (session.Data.Inventory.Count >= _world.Config.MaxInventorySize)
            return "Inventar je plny.";

        session.Data.Credits -= selected.BuyPrice;
        session.Data.Inventory.Add(selected.ItemId);
        _savePlayer(session.Data);

        return $"Koupil jsi {_world.Items[selected.ItemId].Name} za {selected.BuyPrice} kreditu.";
    }

    private string Sell(PlayerSession session, string itemName)
    {
        if (string.IsNullOrWhiteSpace(itemName))
            return "Co chces prodat? Pouzij 'prodej <predmet>'.";

        var shopkeeper = FindShopkeeper(session);
        if (shopkeeper == null)
            return "Tady nikdo nic nevykupuje.";

        var itemId = _world.FindItemInInventory(session.Data.Inventory, itemName);
        if (itemId == null)
            return "Takovy predmet nemas.";

        var price = _world.Items[itemId].Value / 2;
        if (_world.Shops.TryGetValue(shopkeeper.ShopId, out var shop))
        {
            var shopItem = shop.Items.FirstOrDefault(candidate => candidate.ItemId == itemId);
            if (shopItem != null)
                price = shopItem.SellPrice;
        }

        session.Data.Inventory.Remove(itemId);
        session.Data.Credits += price;
        _savePlayer(session.Data);

        return $"Prodal jsi {_world.Items[itemId].Name} za {price} kreditu.";
    }

    private async Task<string> Say(PlayerSession session, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return "Co chces rict?";

        await SendToRoom(session.Data.CurrentRoom, $"{session.Username} rika: \"{message}\"", session.Username);
        return $"Rikas: \"{message}\"";
    }

    private async Task<string> Shout(PlayerSession session, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return "Co chces vykricet?";

        foreach (var player in _getOnlinePlayers())
        {
            if (player.Username == session.Username || player.SendMessage == null)
                continue;

            await player.SendMessage($"\n{session.Username} krici: \"{message}\"");
        }

        return $"Kricis: \"{message}\"";
    }

    private string ShowStats(PlayerSession session)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"\n=== {session.Data.Username} ===");
        sb.AppendLine($"Energie: {session.Data.Energy}/{session.Data.MaxEnergy}");
        sb.AppendLine($"Kredity: {session.Data.Credits}");
        sb.AppendLine($"Dokoncene zakazky: {session.Data.CompletedOrders}/{_world.Config.GoalCompletedOrders}");

        if (_world.Rooms.TryGetValue(session.Data.CurrentRoom, out var room))
            sb.AppendLine($"Aktualni misto: {room.Name}");

        if (!string.IsNullOrWhiteSpace(session.Data.ActiveQuestId) &&
            _world.Quests.TryGetValue(session.Data.ActiveQuestId, out var quest))
            sb.AppendLine($"Aktivni zakazka: {quest.Name}");

        if (session.Data.HasWon)
            sb.AppendLine("Hra dokoncena: ano");

        return sb.ToString();
    }

    private string ShowPlayers()
    {
        var players = _getOnlinePlayers();
        var sb = new StringBuilder();
        sb.AppendLine($"\n=== Online hraci ({players.Count}) ===");

        foreach (var player in players.OrderBy(player => player.Username))
        {
            var roomName = _world.Rooms.TryGetValue(player.Data.CurrentRoom, out var room)
                ? room.Name
                : player.Data.CurrentRoom;
            sb.AppendLine($"  {player.Username} - {roomName}");
        }

        return sb.ToString();
    }

    private string ShowResults()
    {
        var players = _loadAllPlayers();
        if (players.Count == 0)
            return "Zatim nejsou k dispozici zadne vysledky.";

        var orderedPlayers = players
            .Where(player => !string.IsNullOrWhiteSpace(player.Username))
            .OrderByDescending(player => player.HasWon)
            .ThenBy(player => player.HasWon && DateTime.TryParse(player.CompletedGameAtUtc, out var completedAt)
                ? completedAt
                : DateTime.MaxValue)
            .ThenByDescending(player => player.CompletedOrders)
            .ThenBy(player => player.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine("\n=== Vysledky smeny ===");

        foreach (var player in orderedPlayers)
        {
            if (player.HasWon)
            {
                var completedAt = DateTime.TryParse(player.CompletedGameAtUtc, out var parsed)
                    ? parsed.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                    : "neznamy cas";
                sb.AppendLine($"  {player.Username} - dokoncil hru ({completedAt})");
            }
            else
            {
                sb.AppendLine($"  {player.Username} - {player.CompletedOrders} dokoncene zakazky");
            }
        }

        return sb.ToString();
    }

    private string ShowHelp()
    {
        return @"
=== Napoveda ===
  jdi <smer>             - presun do dalsi mistnosti
  rozhledni              - vypis mistnost a okoli
  vezmi <predmet>        - zvedni predmet do inventare
  poloz <predmet>        - odloz predmet zpet do mistnosti
  inventar               - obsah inventare a kapacita
  pouzij <predmet>       - pouzij predmet s efektem
  mluv <npc>             - promluv s NPC
  zakazky                - prehled vsech servisnich zakazek
  prijmi <id>            - prevzeti zakazky od koordinatorky
  stavzakazky            - detail aktivni zakazky
  kabel <server>         - zapoj server do switchu
  nastavip <server> <ip> - nastav serveru IPv4 adresu
  ping <server>          - otestuj pripojeni serveru
  odevzdej               - odevzdej hotovou zakazku
  nakup                  - vypis nabidku obchodu
  nakup <predmet>        - kup predmet
  prodej <predmet>       - prodej predmet
  rekni <zprava>         - zprava jen do aktualni mistnosti
  krik <zprava>          - zprava vsem pripojenym hracum
  kdo                    - seznam online hracu
  vysledky               - prehled dokonceni hry
  stav                   - tvoje energie, kredity a postup
  pomoc                  - tato napoveda
  odhlasit               - ulozit a odpojit se
";
    }

    private Npc? FindShopkeeper(PlayerSession session)
    {
        if (!_world.Rooms.TryGetValue(session.Data.CurrentRoom, out var room))
            return null;

        foreach (var npcId in room.Npcs)
        {
            if (_world.Npcs.TryGetValue(npcId, out var npc) && npc.IsShopkeeper)
                return npc;
        }

        return null;
    }

    private QuestDefinition? GetActiveQuest(PlayerSession session)
    {
        if (string.IsNullOrWhiteSpace(session.Data.ActiveQuestId))
            return null;

        return _world.Quests.GetValueOrDefault(session.Data.ActiveQuestId);
    }

    private PlayerQuestState? GetQuestState(PlayerSession session, string questId)
    {
        return session.Data.QuestStates.GetValueOrDefault(questId);
    }

    private string RenderRackStatus(QuestDefinition quest, PlayerQuestState state)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Pripravena infrastruktura:");
        sb.AppendLine($"  Router: {quest.RouterName} ({quest.Gateway})");
        sb.AppendLine($"  Switch: {quest.SwitchName} [uplink hotovy]");
        sb.AppendLine("Servery:");

        foreach (var server in quest.Servers)
        {
            var cableStatus = state.ConnectedServers.Contains(server.Id) ? "zapojen" : "chybi kabel";
            var ipStatus = state.ServerIpAssignments.TryGetValue(server.Id, out var ip) ? ip : "nenastaveno";
            var pingStatus = state.PingedServers.Contains(server.Id) ? "ok" : "neotestovano";
            sb.AppendLine($"  - {server.Name} | kabel: {cableStatus} | ip: {ipStatus} | ping: {pingStatus}");
        }

        return sb.ToString();
    }

    private List<string> GetQuestBlockingIssues(QuestDefinition quest, PlayerQuestState state)
    {
        var issues = new List<string>();

        foreach (var server in quest.Servers)
        {
            if (!state.ConnectedServers.Contains(server.Id))
                issues.Add($"{server.Name} neni pripojeny do switchu.");

            if (!state.ServerIpAssignments.TryGetValue(server.Id, out var ip) || string.IsNullOrWhiteSpace(ip))
            {
                issues.Add($"{server.Name} nema nastavenou IP adresu.");
                continue;
            }

            if (!TryValidateQuestIp(quest, state, server.Id, ip, out var validationError))
                issues.Add($"{server.Name}: {validationError}");

            if (!state.PingedServers.Contains(server.Id))
                issues.Add($"{server.Name} nema uspesny ping test.");
        }

        return issues.Distinct().ToList();
    }

    private bool TryValidateQuestIp(
        QuestDefinition quest,
        PlayerQuestState state,
        string serverId,
        string ipAddress,
        out string validationError)
    {
        validationError = "";

        if (!TryParseIpv4(ipAddress, out var ip))
        {
            validationError = "Zadej platnou IPv4 adresu.";
            return false;
        }

        if (!TryParseIpv4(quest.Gateway, out var gateway) || !TryParseIpv4(quest.SubnetMask, out var mask))
        {
            validationError = "Zakazka ma neplatne sitove parametry v datech serveru.";
            return false;
        }

        var network = gateway & mask;
        var broadcast = network | ~mask;

        if ((ip & mask) != network)
        {
            validationError = $"Adresa {ipAddress} nelezi ve stejne siti jako gateway {quest.Gateway}/{quest.SubnetMask}.";
            return false;
        }

        if (ip == network)
        {
            validationError = $"{ipAddress} je sitova adresa.";
            return false;
        }

        if (ip == broadcast)
        {
            validationError = $"{ipAddress} je broadcast adresa.";
            return false;
        }

        if (ip == gateway)
        {
            validationError = $"{ipAddress} je gateway. Tu nelze pridelit serveru.";
            return false;
        }

        foreach (var assignment in state.ServerIpAssignments)
        {
            if (assignment.Key == serverId)
                continue;

            if (assignment.Value.Equals(ipAddress, StringComparison.OrdinalIgnoreCase))
            {
                validationError = $"Adresu {ipAddress} uz pouziva jiny server v tehle zakazce.";
                return false;
            }
        }

        return true;
    }

    private static bool TryParseIpv4(string value, out uint parsed)
    {
        parsed = 0;

        if (!IPAddress.TryParse(value, out var ipAddress) || ipAddress.AddressFamily != AddressFamily.InterNetwork)
            return false;

        var bytes = ipAddress.GetAddressBytes();
        if (BitConverter.IsLittleEndian)
            Array.Reverse(bytes);

        parsed = BitConverter.ToUInt32(bytes, 0);
        return true;
    }

    private void ChangeEnergy(PlayerSession session, int delta)
    {
        session.Data.Energy = Math.Clamp(session.Data.Energy + delta, 0, session.Data.MaxEnergy);
    }

    private List<string> FormatItemCounts(IEnumerable<string> itemIds)
    {
        return itemIds
            .Where(itemId => _world.Items.ContainsKey(itemId))
            .GroupBy(itemId => itemId)
            .Select(group =>
            {
                var item = _world.Items[group.Key];
                var suffix = item.Usable ? " [pouzitelne]" : "";
                return group.Count() > 1
                    ? $"{item.Name} x{group.Count()}{suffix}"
                    : $"{item.Name}{suffix}";
            })
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task SendToRoom(string roomId, string message, string exclude)
    {
        foreach (var player in _getOnlinePlayers())
        {
            if (player.Username == exclude || player.Data.CurrentRoom != roomId || player.SendMessage == null)
                continue;

            await player.SendMessage($"\n{message}");
        }
    }
}
