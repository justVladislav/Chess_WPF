# Chess

Шахматы для двоих: за одним компьютером или онлайн через свой сервер.
Клиент — WPF (.NET 10), сервер — ASP.NET Core SignalR. Партию ведёт сервер:
он проверяет ходы, считает время и решает, чем закончилась партия.

## Состав

| Папка | Что внутри |
|---|---|
| `Chess.Core` | Правила: ходы, шах, мат, пат, рокировка, взятие на проходе, превращение, ничьи по правилам |
| `Chess.Server` | Сервер: комнаты, часы, хаб `/chess` |
| `Learning_C#` | Клиент `ChessClient.exe` (WPF) |
| `Learning_C_.Tests` | Тесты: правила, сервер, ViewModel без окон, сквозные «клиент — сервер» |
| `docs` | План работ `remain_to_do.docx` |

## Требования

- **Игрокам:** Windows 10/11 x64. Ставить ничего не нужно — в архиве своя копия .NET.
- **Для сборки:** Windows, [.NET 10 SDK](https://dotnet.microsoft.com/download).

## Быстрый старт из архивов

Архивы собирает `publish.ps1` (см. ниже) или берутся из GitHub Releases:
`ChessServer-win-x64-<версия>.zip` и `ChessClient-win-x64-<версия>.zip`.

### Сервер

1. Распаковать архив сервера и запустить `Chess.Server.exe`. Окно консоли должно оставаться открытым.
2. Порт задаётся в `appsettings.json` рядом с exe, по умолчанию 7001:
   ```json
   "Kestrel": { "Endpoints": { "Http": { "Url": "http://0.0.0.0:7001" } } }
   ```
3. Чтобы к серверу подключались с других компьютеров, откройте порт в брандмауэре
   (PowerShell от администратора):
   ```powershell
   netsh advfirewall firewall add rule name="Chess Server" dir=in action=allow protocol=TCP localport=7001
   ```

**Как служба Windows** (не нужно держать окно открытым; PowerShell от администратора, путь — ваш):

```powershell
sc.exe create ChessServer binPath= "C:\Chess\Server\Chess.Server.exe" start= auto
sc.exe start ChessServer
# остановить и удалить:
sc.exe stop ChessServer
sc.exe delete ChessServer
```

**Linux:** `.\publish.ps1 -ServerRuntime linux-x64`, затем на сервере `./Chess.Server`.

### Клиент

1. Распаковать архив клиента.
2. В `appsettings.json` рядом с `ChessClient.exe` указать адрес сервера:
   ```json
   { "ServerUrl": "http://192.168.1.10:7001/chess" }
   ```
   Или передать его при запуске: `ChessClient.exe --server http://192.168.1.10:7001/chess`.
3. Запустить `ChessClient.exe`.

## Как сыграть

**За одним компьютером:** *Local* → выбрать время → партия начинается.

**Онлайн:**

1. Хост: *Online* → *Create Room* → *Create Room*. Появится **Room ID** — передайте его сопернику.
2. Гость: *Online* → *Join Room* → ввести Room ID → *Connect*.
3. Хост выбирает время и нажимает *Start Online Game*. Хост играет белыми.

Если клиент закрылся посреди партии: *Online* → *Join Room* → тот же Room ID →
*Rejoin White* или *Rejoin Black*. Позиция, история и часы вернутся с сервера.
Обрыв связи клиент переживает сам; если сервер не отвечает дольше ~40 секунд,
появится окно *Rejoin*.

Партия заканчивается матом, патом, сдачей, ничьей по согласию, по времени и
ничьими по правилам: троекратное повторение, 50 ходов без взятий и ходов пешкой,
недостаточный материал. Флаг при недостаточном материале соперника — ничья.

## Сборка и тесты

```powershell
dotnet build Learning_C#.slnx
dotnet test Learning_C_.Tests
```

Тесты поднимают настоящий сервер внутри процесса на свободном порту, отдельно
запускать сервер не нужно.

### Сборка для раздачи

```powershell
.\publish.ps1                       # версия 1.0.0, сервер под Windows
.\publish.ps1 -Version 1.0.1 -ServerRuntime linux-x64
```

Результат — в `artifacts\`: клиент одним `ChessClient.exe` (~67 МБ) с `appsettings.json`
и папка сервера, оба в zip.

## Файлы клиента

`%LOCALAPPDATA%\LearningChess\`:

- `Logs\client.log` — журнал ошибок клиента;
- `Sessions\` — токены для Rejoin (зашифрованы DPAPI, файлы старше суток удаляются при запуске).

## CI

`.github/workflows/ci.yml`: на каждый push и pull request — сборка и тесты на `windows-latest`.
Тег `v*` (например, `v1.0.0`) дополнительно собирает архивы через `publish.ps1` и
публикует их в GitHub Release.
