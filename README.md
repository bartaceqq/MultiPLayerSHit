# DataCenter Ops MUD

Textovy MUD pro skolni projekt. Hrac je technik datacentra, prihlasuje se pres TCP klienta, bere servisni zakazky a v jednotlivych racich zapojuje servery do switchu a nastavuje jim IPv4 adresy podle zadane gateway a masky.

## Co je hotove

- Async TCP server s obsluhou vice klientu.
- Vlastni konzolovy klient v `Client/MudClient`.
- Nacitani sveta, predmetu, NPC, obchodu a zakazek z externich JSON souboru (`resources/`).
- Prihlaseni, registrace, hashovana hesla a persistence hrace.
- Logovani dulezitych udalosti do souboru.
- Sitovy test `ping <server>` jako soucast splneni kazde zakazky.
- Jasny cil hry: dokoncit vsechny povinne zakazky smeny.
- Prehled vysledku pres prikaz `vysledky`.

## Zvolene mechaniky

Projekt pouziva techto 5 mechanik ze zadani:

1. `M1` komunikace mezi hraci: `rekni`, `krik`, oznameni o prichodu/odchodu z mistnosti.
2. `M4` obchodovani: skladnik prodava kabely, servisni kartu a energetaky.
3. `M8` pouzivani predmetu: `pouzij energetak` doplni energii.
4. `M10` ukoly/questy: servisni zakazky s vlastnim stavem a odmenou.
5. `M11` zamcene mistnosti a klice: secure zona vyzaduje servisni kartu.

## Spusteni

Server:

```bash
dotnet run --project MultiPLayerSHit.csproj
```

Klient:

```bash
dotnet run --project Client/MudClient/MudClient.csproj
```

Volitelne parametry klienta:

```bash
dotnet run --project Client/MudClient/MudClient.csproj -- --host 127.0.0.1 --port 13820
```

## Zakladni prikazy

- `rozhledni`
- `jdi <smer>`
- `vezmi <predmet>`
- `poloz <predmet>`
- `inventar`
- `pouzij <predmet>`
- `mluv <npc>`
- `zakazky`
- `prijmi <id>`
- `stavzakazky`
- `kabel <server>`
- `nastavip <server> <ip>`
- `ping <server>`
- `odevzdej`
- `nakup`, `nakup <predmet>`, `prodej <predmet>`
- `rekni <zprava>`, `krik <zprava>`
- `kdo`
- `vysledky`
- `stav`
- `pomoc`

## Format resource souboru

Pouzite externi soubory:

- `resources/world.json`
  - hlavni definice sveta (mistnosti) a volitelne i `Config`
- `resources/config.json`
  - port serveru, startovni mistnost, velikost inventare, startovni kredity/energie a pocet zakazek pro dokonceni hry
- `resources/rooms.json`
  - seznam mistnosti, jejich popisy, vychody, predmety, NPC a pripadne zamcene pruchody
- `resources/items.json`
  - definice predmetu, jejich popisu, ceny a pripadneho efektu po pouziti
- `resources/npcs.json`
  - definice NPC, pevne dialogy a pripadna role obchodnika nebo zadavatele zakazek
- `resources/shops.json`
  - obchodni nabidka pro shopkeeper NPC
- `resources/quests.json`
  - zadani zakazek: cilovy rack, gateway, subnet maska, seznam serveru, ping check a odmena
- `resources/dialogues.json`
  - volitelne dialogove radky pro NPC
- `resources/recipes.json`
  - volitelne recepty (rezerva pro dalsi rozsireni)

Server umi nacitat i puvodni slozku `Data/` jako fallback.

## Herni cil

Technik musi dokoncit obe povinne zakazky:

- `a1` - Backup uzly v racku A1
- `b2` - Secure aplikacni cluster v racku B2

Po odevzdani vsech povinnych zakazek se hra oznaci jako dokoncena a vysledek se ulozi do prehledu `vysledky`.
