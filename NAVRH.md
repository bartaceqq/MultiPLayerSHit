# Navrhovy dokument

## Rozdeleni prace ve dvojici

Do dokumentu si uz jen doplnte skutecna jmena:

- `Student A`
  - serverova logika, TCP komunikace, prihlaseni a persistence hrace
- `Student B`
  - navrh herniho sveta, resource JSON soubory, testovaci scenare a klient

Pokud jste si role menili v prubehu vyvoje, staci tu dopsat realny stav a kratkou poznamku.

## Navrh architektury

```text
+------------------+        TCP         +----------------------+
| MudClient        | <---------------> | GameServer           |
| konzolovy klient |                    | login + session loop |
+------------------+                    +----------+-----------+
                                                   |
                                                   v
                                        +----------+-----------+
                                        | CommandHandler       |
                                        | prikazy a herni logika|
                                        +-----+-----------+----+
                                              |           |
                                              v           v
                                    +---------+--+   +---+-------------+
                                    | GameWorld   |   | PlayerManager   |
                                    | JSON data   |   | ucty + save     |
                                    +-------------+   +-----------------+
                                              |
                                              v
                                     Data/*.json resource soubory
```

## Popis komunikace klient-server

Komunikace je textova po TCP. Kazdy prikaz je jeden radek ukonceny `\n`.

Prubeh:

1. klient se pripoji
2. server zobrazi prihlasovaci menu
3. hrac zada jmeno a heslo
4. po prihlaseni server vypise aktualni mistnost
5. hrac posila prikazy jako text
6. server vraci textovou odpoved

Priklady prikazu:

```text
zakazky
prijmi a1
jdi vychod
jdi sever
kabel srv_a1_01
nastavip srv_a1_01 10.20.30.2
odevzdej
```

## Nacrt herniho sveta

Tema hry:

- hraci jsou technici datacentra
- misto zabijeni nepratel resi servisni zakazky
- v racku musi zapojit servery do switchu a nastavit spravne IPv4 adresy

Mistnosti:

- recepce datacentra
- sklad materialu
- hlavni servisni chodba
- rack A1
- predsin secure zony
- rack B2

NPC:

- koordinatorka Nora
- skladnik Milan
- auditorka Petra

Predmety:

- patch kabel
- servisni karta
- energetak
- sitovy tahak

## Volba hernich mechanik

Vybrane mechaniky:

1. `M1` komunikace mezi hraci
   - hodi se i tematicky, protoze technici muzou koordinovat zasahy
2. `M4` obchodovani
   - skladnik vydava material a pristupove pomucky
3. `M8` pouzivani predmetu
   - energetak doplnuje energii
4. `M10` ukoly / questy
   - jadro cele hry, zakazky jsou hlavni herni smycka
5. `M11` zamcene mistnosti a klice
   - secure zona je pristupna jen se servisni kartou

## Poznamka k dalsimu vyvoji

Navrh je udelany jako MVP. Pokud by se projekt pozdeji rozsiroval, nejprirozenejsi navazujici mechaniky jsou:

- promenne dialogy s NPC
- dalsi typy sitovych ukolu
- slozitejsi validace adresace nebo VLAN
