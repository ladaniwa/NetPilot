# Сборка в Windows x64

[English](BUILD.md) · [Главная](../README.ru.md)

Установите [SDK .NET 10 LTS](https://dotnet.microsoft.com/download/dotnet/10.0) или распакуйте ZIP Windows x64 локально. Откройте PowerShell в корне проекта. Для локального SDK замените dotnet на `.\.sdk\dotnet.exe` и задайте `$env:DOTNET_ROOT="$PWD\.sdk"` для текущего сеанса. При первом восстановлении нужен доступ к NuGet для пакетов тестирования и среды выполнения.

```powershell
dotnet build -c Release
dotnet test -c Release --no-build
dotnet publish App -c Release -r win-x64 --self-contained true -o artifacts/release
```

Запустите `artifacts\release\NetPilot.exe`. Распространяйте каталог целиком вместе с LICENSE и обеими версиями руководства. Сторонних пакетов в приложении нет. Тесты используют xUnit и .NET Test SDK. В Windows CI выполняются те же проверки.

## Обновление значка и скриншотов

Векторные контуры находятся в `tools/Icon/Program.cs`. Из корня репозитория выполните `dotnet run --project tools/Icon -c Release`, чтобы пересобрать PNG и значок Windows во всех размерах. Для обновления шести скриншотов задайте `$env:NETPILOT_SCREENSHOTS="$PWD\docs"` во временном сеансе PowerShell и выполните `dotnet test -c Release --filter FullyQualifiedName~WindowTests`. Оконные тесты используют демонстрационные данные.

## Архитектура

`MonitorService` опрашивает `INetwork` вне потока WPF и передаёт снимки в App/UI. `Metrics` вычисляет скорость трафика по разности счётчиков и ведёт отдельные скользящие окна для двух IPv4-целей. `LinkJournal` записывает наблюдаемые переходы и измеряет длительность обрыва монотонными часами в пределах непрерывного сеанса. Сбой замеров или слишком большой интервал сбрасывает точку отсчёта. Скрытие и закрепление адаптеров применяются при отображении. Графики сравнения используют общий интервал в 60 секунд и шкалу Мбит/с. В тестах подставляются имитированные подключения.

`History` сериализует запись в суточные CSV замеров и файлы событий по датам UTC. Запросы и экспорт читают снимки файлов параллельно с замерами. Хранилище читает строки прежнего и текущего формата из того же каталога. Для отсутствующих новых полей настроек используются значения по умолчанию. Запрос событий и фильтрованный экспорт принимают `HistoryFilter` с включённым началом, исключённым концом и необязательным ID адаптера. Интерфейс переводит выбранные местные календарные даты в границы UTC. См. [API Core](../Core/README.md) и [процедуру ручной проверки ADSL + 4G](USER.ru.md#ручная-проверка-adsl--4g).

WindowsNetwork читает байтовые счётчики каждого адаптера через .NET. Альтернатива GetIfTable2 возвращает таблицу с 64-битными счётчиками, требует учёта выравнивания строк и вызова FreeMibTable. Для нескольких адаптеров API .NET сокращает объём нативного кода. Структуры x64 используются только для IPv4-проб. GetBestRoute2 ограничен индексом. Выбранный адрес должен принадлежать только этому активному интерфейсу. IcmpSendEcho2Ex использует этот источник. При WeakHostSend, изменении идентификатора интерфейса, источника или следующего узла проба недостоверна. Проверки до и после отправки не исключают кратковременной смены пути и не доказывают обратный маршрут.

- [GetIfTable2](https://learn.microsoft.com/windows/win32/api/netioapi/nf-netioapi-getiftable2)
- [GetIPStatistics](https://learn.microsoft.com/dotnet/api/system.net.networkinformation.networkinterface.getipstatistics)
- [GetBestRoute2](https://learn.microsoft.com/windows/win32/api/netioapi/nf-netioapi-getbestroute2)
- [MIB_IPINTERFACE_ROW](https://learn.microsoft.com/windows/win32/api/netioapi/ns-netioapi-mib_ipinterface_row)
- [IcmpSendEcho2Ex](https://learn.microsoft.com/windows/win32/api/icmpapi/nf-icmpapi-icmpsendecho2ex)
